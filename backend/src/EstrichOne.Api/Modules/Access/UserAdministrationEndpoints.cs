using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Access;

/// <param name="FailedLoginCount">Fehlgeschlagene Anmeldungen im laufenden Zeitfenster.</param>
/// <param name="LockedUntil">Automatische Sperre nach zu vielen Fehlversuchen bis zu diesem Zeitpunkt (unabhängig von <c>IsActive</c>).</param>
/// <param name="LockReason">Grund der automatischen Sperre (Text für die Anzeige), sonst leer.</param>
/// <param name="LastSeenAt">Zuletzt online, auf wenige Minuten genau; leer, solange sich niemand angemeldet hat.</param>
/// <param name="IsOnline">Gerade aktiv (Zugriff in den letzten fünf Minuten).</param>
/// <param name="LastClient">Zuletzt benutztes Programm: web, desktop, ios, android oder other.</param>
public sealed record UserListItem(
    Guid Id, string DisplayName, string UserName, string? Email, string? Phone, bool IsActive, DateTimeOffset? LastLoginAt,
    IReadOnlyList<Guid> RoleIds, long Version, bool TwoFactorEnabled = false, int FailedLoginCount = 0, DateTimeOffset? LockedUntil = null,
    string? LockReason = null, bool IsPortalUser = false, DateTimeOffset? LastSeenAt = null, bool IsOnline = false, string? LastClient = null);

public sealed record CreateUserRequest(
    [property: Required, MaxLength(User.MaxNameLength)] string DisplayName,
    [property: Required, MaxLength(User.MaxUserNameLength)] string UserName,
    [property: MaxLength(User.MaxEmailLength), EmailAddress] string? Email,
    [property: MaxLength(50)] string? Phone,
    [property: Required] IReadOnlyList<Guid> RoleIds);

public sealed record UpdateUserRequest(
    [property: Required, MaxLength(User.MaxNameLength)] string DisplayName,
    [property: MaxLength(User.MaxEmailLength), EmailAddress] string? Email,
    [property: MaxLength(50)] string? Phone);

/// <param name="OneTimePassword">Nur in dieser Antwort sichtbar; muss bei der ersten Anmeldung ersetzt werden.</param>
/// <param name="LetterEmailed">Zugangsbrief (PDF) per E-Mail verschickt (Einstellungen → Benachrichtigungen, E-Mail-Konto).</param>
public sealed record UserWithPassword(UserListItem User, string OneTimePassword, bool LetterEmailed = false);

public sealed record AccessLetterRequest([property: Required, MaxLength(200)] string Password, bool Reset = false);

/// <summary>Benutzerverwaltung im Web (docs/reengineering/17, Abschnitt 2: Einmalpasswort + Zwangswechsel).</summary>
internal static class UserAdministrationEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").WithTags("Benutzer").RequirePermission(Permissions.UsersManage);

        users.MapGet("/", ListAsync).WithName("ListUsers");
        users.MapPost("/", CreateAsync).WithName("CreateUser")
            .WithSummary("Benutzer mit Einmalpasswort anlegen")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        users.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateUser").ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/reset-password", ResetPasswordAsync).WithName("ResetUserPassword")
            .WithSummary("Einmalpasswort vergeben; beendet alle Sitzungen des Benutzers")
            .ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/access-letter", LetterAsync).WithName("GetAccessLetter")
            .WithSummary("Zugangsbrief als PDF (DIN 5008) mit dem gerade vergebenen Einmalpasswort")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        users.MapPost("/{id:guid}/deactivate", (Guid id, UserAdministration admin, CancellationToken ct) => admin.SetActiveAsync(id, false, ct))
            .WithName("DeactivateUser").WithSummary("Konto deaktivieren; alle Sitzungen enden sofort")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        users.MapPost("/{id:guid}/activate", (Guid id, UserAdministration admin, CancellationToken ct) => admin.SetActiveAsync(id, true, ct))
            .WithName("ActivateUser").ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/unlock", UnlockAsync).WithName("UnlockUser")
            .WithSummary("Automatische Sperre nach Fehlversuchen sofort aufheben; setzt den Zähler der Fehlversuche zurück")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);
        users.MapPost("/{id:guid}/two-factor/reset", ResetTwoFactorAsync).WithName("ResetUserTwoFactor")
            .WithSummary("Zwei-Faktor-Anmeldung zurücksetzen (Handy verloren); beendet alle Sitzungen des Benutzers")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Results<Ok<UserListItem>, ProblemHttpResult>> ResetTwoFactorAsync(
        Guid id, ITwoFactorState twoFactor, UserAdministration admin, EstrichOneDbContext db, ICurrentUser current, IAuditLog audit,
        PrivilegeGuard guard, CancellationToken cancellationToken)
    {
        if (!await db.Set<User>().AnyAsync(u => u.Id == id, cancellationToken))
        {
            return NotFound();
        }

        if (!await guard.MayManageUserAsync(id, cancellationToken))
        {
            return PrivilegeGuard.Denied();
        }

        await twoFactor.ResetAsync(id, cancellationToken);
        audit.Record(AuditActions.TwoFactorReset, current.UserId, "user", id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await admin.ListAsync(id, cancellationToken)).Single());
    }

    private static async Task<Results<Ok<UserListItem>, ProblemHttpResult>> UnlockAsync(
        Guid id, IUserAccounts accounts, UserAdministration admin, EstrichOneDbContext db, ICurrentUser current, IAuditLog audit,
        PrivilegeGuard guard, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        if (!await guard.MayManageUserAsync(id, cancellationToken))
        {
            return PrivilegeGuard.Denied();
        }

        var before = (await accounts.GetLoginLockoutsAsync([user], cancellationToken)).GetValueOrDefault(id);
        var cleared = await accounts.ClearFailedLoginsAsync(user, cancellationToken);
        audit.Record("users.unlocked", current.UserId, "user", id.ToString(), new Dictionary<string, string?>
        {
            ["failedAttempts"] = cleared.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["lockedUntil"] = before?.LockedUntil?.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await admin.ListAsync(id, cancellationToken)).Single());
    }

    private static async Task<Ok<List<UserListItem>>> ListAsync(UserAdministration admin, CancellationToken cancellationToken) =>
        TypedResults.Ok(await admin.ListAsync(null, cancellationToken));

    private static async Task<Results<Created<UserWithPassword>, ProblemHttpResult>> CreateAsync(
        CreateUserRequest request, IUserAccounts accounts, IRoleAssignments roles, UserAdministration admin, EstrichOneDbContext db,
        ICurrentUser current, IAuditLog audit, AccessLetterService letters, PrivilegeGuard guard, HttpRequest http, CancellationToken cancellationToken)
    {
        var roleIds = request.RoleIds.Distinct().ToList();
        if (roleIds.Contains(PortalRoles.SubcontractorRoleId))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, PortalRoles.Code, PortalRoles.Message);
        }

        if (await db.Set<Role>().CountAsync(r => roleIds.Contains(r.Id), cancellationToken) != roleIds.Count)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "UNKNOWN_ROLE", "Mindestens eine der Rollen existiert nicht.");
        }

        if (!await guard.MayAssignRolesAsync(Guid.Empty, roleIds, cancellationToken))
        {
            return PrivilegeGuard.Denied();
        }

        var password = accounts.GenerateOneTimePassword();
        User user;
        try
        {
            user = await accounts.CreateLocalUserAsync(request.DisplayName, request.UserName, request.Email, password,
                mustChangePassword: true, cancellationToken);
        }
        catch (DuplicateUserException exception)
        {
            return Problem(StatusCodes.Status409Conflict, "USER_EXISTS", exception.Message);
        }
        catch (PasswordRejectedException)
        {
            // Das Einmalpasswort enthält zufällig den Anmeldenamen: sehr selten, einfach neu würfeln.
            password = accounts.GenerateOneTimePassword();
            user = await accounts.CreateLocalUserAsync(request.DisplayName, request.UserName, request.Email, password, true, cancellationToken);
        }

        await roles.SetRolesAsync(user.Id, roleIds, cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.Phone))
        {
            user.ChangeContact(user.Email, request.Phone);
        }

        audit.Record("users.created", current.UserId, "user", user.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        var item = (await admin.ListAsync(user.Id, cancellationToken)).Single();
        var emailed = await letters.MailAsync(user, password, letters.ServerUrl(http), reset: false, cancellationToken);
        return TypedResults.Created($"/api/v1/users/{user.Id}", new UserWithPassword(item, password, emailed));
    }

    private static async Task<Results<Ok<UserListItem>, ProblemHttpResult>> UpdateAsync(
        Guid id, UpdateUserRequest request, UserAdministration admin, EstrichOneDbContext db, ICurrentUser current, IAuditLog audit,
        PrivilegeGuard guard, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        // E-Mail ändern erlaubt „Passwort vergessen“-artige Übernahmen – nur bei Konten ohne höhere Rechte.
        if (!await guard.MayManageUserAsync(id, cancellationToken))
        {
            return PrivilegeGuard.Denied();
        }

        var normalizedEmail = string.IsNullOrWhiteSpace(request.Email) ? null : User.Normalize(request.Email);
        if (normalizedEmail is not null && await db.Set<User>().AnyAsync(u => u.Id != id && u.NormalizedEmail == normalizedEmail, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "USER_EXISTS", "Diese E-Mail-Adresse ist bereits vergeben.");
        }

        user.Rename(request.DisplayName);
        user.ChangeContact(request.Email, request.Phone);
        audit.Record("users.updated", current.UserId, "user", id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await admin.ListAsync(id, cancellationToken)).Single());
    }

    private static async Task<Results<Ok<UserWithPassword>, ProblemHttpResult>> ResetPasswordAsync(
        Guid id, IUserAccounts accounts, UserAdministration admin, EstrichOneDbContext db, ICurrentUser current, IAuditLog audit,
        AccessLetterService letters, PrivilegeGuard guard, HttpRequest http, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        if (!await guard.MayManageUserAsync(id, cancellationToken))
        {
            return PrivilegeGuard.Denied();
        }

        var password = await accounts.ResetPasswordAsync(id, cancellationToken);
        audit.Record("users.password_reset", current.UserId, "user", id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        var emailed = await letters.MailAsync(user, password, letters.ServerUrl(http), reset: true, cancellationToken);
        return TypedResults.Ok(new UserWithPassword((await admin.ListAsync(id, cancellationToken)).Single(), password, emailed));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> LetterAsync(
        Guid id, AccessLetterRequest request, IUserAccounts accounts, AccessLetterService letters, EstrichOneDbContext db, ICurrentUser current,
        IAuditLog audit, HttpRequest http, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        // Nur mit dem gerade vergebenen Passwort: der Server speichert es nicht im Klartext.
        if (!await accounts.VerifyPasswordAsync(id, request.Password, cancellationToken))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "PASSWORD_MISMATCH", "Das Einmalpasswort passt nicht (mehr) zu diesem Benutzer.");
        }

        var pdf = await letters.RenderAsync(user, request.Password, letters.ServerUrl(http), request.Reset, cancellationToken);
        audit.Record("users.letter_printed", current.UserId, "user", id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.File(pdf, "application/pdf", $"Zugangsbrief {user.UserName}.pdf");
    }

    internal static ProblemHttpResult NotFound() => Problem(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "Benutzer nicht gefunden.");

    internal static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}

internal sealed class UserAdministration(EstrichOneDbContext db, IUserAccounts accounts, ICurrentUser current, IAuditLog audit,
    PrivilegeGuard guard, ITwoFactorState twoFactor, IUserActivity activity)
{
    public async Task<List<UserListItem>> ListAsync(Guid? onlyId, CancellationToken cancellationToken)
    {
        var users = await db.Set<User>().AsNoTracking()
            .Where(u => onlyId == null || u.Id == onlyId)
            .OrderBy(u => u.DisplayName)
            .ToListAsync(cancellationToken);
        var ids = users.Select(u => u.Id).ToList();
        var roles = (await db.Set<UserRole>().AsNoTracking().Where(r => ids.Contains(r.UserId)).ToListAsync(cancellationToken))
            .ToLookup(r => r.UserId, r => r.RoleId);
        var withTwoFactor = await twoFactor.EnabledUsersAsync(cancellationToken);
        var lockouts = await accounts.GetLoginLockoutsAsync(users, cancellationToken);
        var lastSeen = await activity.GetAsync(ids, cancellationToken);
        return users.Select(u =>
        {
            var seen = lastSeen.GetValueOrDefault(u.Id);
            var lockout = lockouts.GetValueOrDefault(u.Id);
            return new UserListItem(u.Id, u.DisplayName, u.UserName, u.Email, u.Phone, u.IsActive, u.LastLoginAt,
                roles[u.Id].ToList(), u.Version, withTwoFactor.Contains(u.Id), lockout?.FailedAttempts ?? 0, lockout?.LockedUntil,
                lockout?.LockedUntil is null ? null : $"Zu viele Fehlversuche ({lockout.FailedAttempts} falsche Anmeldungen)", u.IsPortalUser,
                seen?.LastSeenAt, seen?.Online ?? false, seen?.Client);
        }).ToList();
    }

    public async Task<Results<Ok<UserListItem>, ProblemHttpResult>> SetActiveAsync(Guid id, bool active, CancellationToken cancellationToken)
    {
        if (!await db.Set<User>().AnyAsync(u => u.Id == id, cancellationToken))
        {
            return UserAdministrationEndpoints.NotFound();
        }

        if (!await guard.MayManageUserAsync(id, cancellationToken))
        {
            return PrivilegeGuard.Denied();
        }

        if (!active)
        {
            if (id == current.UserId)
            {
                return UserAdministrationEndpoints.Problem(StatusCodes.Status409Conflict, "CANNOT_DEACTIVATE_SELF",
                    "Das eigene Konto kann nicht deaktiviert werden.");
            }

            var isAdministrator = await db.Set<UserRole>().AnyAsync(r => r.UserId == id && r.RoleId == StandardRoles.AdministratorId, cancellationToken);
            var otherAdministrators = await db.Set<UserRole>()
                .Where(r => r.RoleId == StandardRoles.AdministratorId && r.UserId != id)
                .Join(db.Set<User>().Where(u => u.IsActive), r => r.UserId, u => u.Id, (r, _) => r)
                .AnyAsync(cancellationToken);
            if (isAdministrator && !otherAdministrators)
            {
                return UserAdministrationEndpoints.Problem(StatusCodes.Status409Conflict, "LAST_ADMINISTRATOR",
                    "Mindestens ein aktiver Benutzer muss die Rolle Administrator behalten.");
            }
        }

        await accounts.SetActiveAsync(id, active, cancellationToken);
        audit.Record(active ? "users.activated" : "users.deactivated", current.UserId, "user", id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ListAsync(id, cancellationToken)).Single());
    }
}
