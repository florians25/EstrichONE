using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Identity.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Identity.Passwords;

/// <summary>Benutzer mit lokalem Passwort anlegen und Passwörter ändern.</summary>
internal sealed class UserAccounts(EstrichOneDbContext db, PasswordHasher hasher, SessionService sessions, TimeProvider clock,
    IOptions<AuthenticationSettings> options) : IUserAccounts
{
    private const string OneTimeAlphabet = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task<User> CreateLocalUserAsync(string displayName, string userName, string? email, string password,
        bool mustChangePassword, CancellationToken cancellationToken)
    {
        var problem = PasswordPolicy.Validate(password, userName, email);
        if (problem is not null)
        {
            throw new PasswordRejectedException(problem);
        }

        var user = User.Create(Guid.CreateVersion7(), displayName, userName, email);
        if (await db.Set<User>().AnyAsync(u => u.NormalizedUserName == user.NormalizedUserName
                || (user.NormalizedEmail != null && u.NormalizedEmail == user.NormalizedEmail), cancellationToken))
        {
            throw new DuplicateUserException();
        }

        db.Add(user);
        db.Add(new LocalCredential(user.Id, hasher.Hash(password), clock.GetUtcNow(), mustChangePassword));
        await db.SaveChangesAsync(cancellationToken);
        return user;
    }

    public async Task<bool> VerifyPasswordAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        var credential = await db.Set<LocalCredential>().AsNoTracking().SingleOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        // Ohne Zugangsdaten trotzdem rechnen: gleiche Antwortzeit, keine Rückschlüsse.
        return hasher.Verify(password, credential?.PasswordHash) && credential is not null;
    }

    public async Task<string> ResetPasswordAsync(Guid userId, CancellationToken cancellationToken)
    {
        var password = GenerateOneTimePassword();
        var credential = await db.Set<LocalCredential>().SingleOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        if (credential is null)
        {
            db.Add(new LocalCredential(userId, hasher.Hash(password), clock.GetUtcNow(), mustChange: true));
        }
        else
        {
            credential.Change(hasher.Hash(password), clock.GetUtcNow(), mustChange: true);
        }

        await sessions.RevokeAllAsync(userId, null, "password_reset", cancellationToken);
        return password;
    }

    public async Task SetPasswordAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().SingleAsync(u => u.Id == userId, cancellationToken);
        var problem = PasswordPolicy.Validate(password, user.UserName, user.Email);
        if (problem is not null)
        {
            throw new PasswordRejectedException(problem);
        }

        var credential = await db.Set<LocalCredential>().SingleOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        if (credential is null)
        {
            db.Add(new LocalCredential(userId, hasher.Hash(password), clock.GetUtcNow(), mustChange: false));
        }
        else
        {
            credential.Change(hasher.Hash(password), clock.GetUtcNow(), mustChange: false);
        }

        await sessions.RevokeAllAsync(userId, null, "password_reset", cancellationToken);
    }

    public async Task SetActiveAsync(Guid userId, bool active, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().SingleAsync(u => u.Id == userId, cancellationToken);
        if (active)
        {
            user.Activate();
        }
        else
        {
            user.Deactivate();
            await sessions.RevokeAllAsync(userId, null, "user_disabled", cancellationToken);
        }
    }

    public async Task<IReadOnlyDictionary<Guid, LoginLockout>> GetLoginLockoutsAsync(IReadOnlyCollection<User> users,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var windowStart = now - settings.FailedLoginWindow;
        var owners = new Dictionary<string, Guid>();
        foreach (var user in users)
        {
            owners.TryAdd(user.NormalizedUserName, user.Id);
            if (user.NormalizedEmail is not null)
            {
                owners.TryAdd(user.NormalizedEmail, user.Id);
            }
        }

        var keys = owners.Keys.ToList();
        var failures = await db.Set<FailedLogin>().AsNoTracking()
            .Where(f => keys.Contains(f.NormalizedLogin) && f.At > windowStart)
            .Select(f => new { f.NormalizedLogin, f.At })
            .ToListAsync(cancellationToken);
        return failures
            .GroupBy(f => owners[f.NormalizedLogin])
            .ToDictionary(g => g.Key, g => LoginLockouts.Evaluate(g.Select(f => f.At), now, settings));
    }

    public async Task<int> ClearFailedLoginsAsync(User user, CancellationToken cancellationToken)
    {
        var userName = user.NormalizedUserName;
        var email = user.NormalizedEmail;
        return await db.Set<FailedLogin>()
            .Where(f => f.NormalizedLogin == userName || (email != null && f.NormalizedLogin == email))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public string GenerateOneTimePassword()
    {
        // 14 Zeichen aus 55: ca. 81 Bit – auch ohne Pflichtwechsel nicht zu erraten.
        Span<char> chars = stackalloc char[14];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = OneTimeAlphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(OneTimeAlphabet.Length)];
        }

        return $"{chars[..7]}-{chars[7..]}";
    }
}

/// <summary>Regel der Kontosperre (wie in <see cref="LoginService"/>): gesperrt ab der Höchstzahl Fehlversuche im Zeitfenster.</summary>
internal static class LoginLockouts
{
    public static LoginLockout Evaluate(IEnumerable<DateTimeOffset> failures, DateTimeOffset now, AuthenticationSettings settings)
    {
        var windowStart = now - settings.FailedLoginWindow;
        var recent = failures.Where(at => at > windowStart).OrderByDescending(at => at).ToList();
        var max = settings.MaxFailedLoginsPerAccount;
        // Gesperrt, bis der max-jüngste Fehlversuch aus dem Fenster fällt (dann sind es weniger als max).
        DateTimeOffset? lockedUntil = max > 0 && recent.Count >= max ? recent[max - 1] + settings.FailedLoginWindow : null;
        return new LoginLockout(recent.Count, lockedUntil);
    }
}
