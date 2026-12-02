using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Access;

/// <summary>
/// Lädt die Rechte des angemeldeten Benutzers einmal je Anfrage. Ist die Zwei-Faktor-Pflicht für Administratoren
/// eingeschaltet und für dieses Konto noch keine Zwei-Faktor-Anmeldung eingerichtet, fehlen die Verwaltungsrechte
/// (<see cref="Permissions.Privileged"/>), bis sie eingerichtet ist (Konto → Sicherheit).
/// </summary>
internal sealed class UserPermissions(EstrichOneDbContext db, ICurrentUser currentUser, Organization.Exports.ISystemSettings settings,
    ITwoFactorState twoFactor) : IUserPermissions
{
    private IReadOnlySet<string>? _cache;

    public async Task<IReadOnlySet<string>> GetAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        var userId = currentUser.UserId;

        // Portalkonten (Subunternehmer) haben nie Rechte, auch wenn ihrer Rolle welche zugeordnet wurden.
        if (currentUser.IsPortalUser || await db.Set<User>().AnyAsync(u => u.Id == userId && u.IsPortalUser, cancellationToken))
        {
            _cache = new HashSet<string>(StringComparer.Ordinal);
            return _cache;
        }

        var codes = await db.Set<UserRole>()
            .Where(userRole => userRole.UserId == userId)
            .Join(db.Set<RoleGrant>(), userRole => userRole.RoleId, grant => grant.RoleId, (_, grant) => grant.Permission)
            .Distinct()
            .ToListAsync(cancellationToken);
        var granted = codes.ToHashSet(StringComparer.Ordinal);
        if (granted.Overlaps(Permissions.Privileged)
            && (await settings.GetAsync(cancellationToken)).Session.RequireTwoFactorForAdmins
            && !await twoFactor.IsEnabledAsync(userId, cancellationToken))
        {
            granted.ExceptWith(Permissions.Privileged);
        }

        _cache = granted;
        return _cache;
    }
}

public sealed class PermissionRequirement(params string[] anyOf) : IAuthorizationRequirement
{
    public string Permission { get; } = anyOf[0];

    /// <summary>Es genügt eines dieser Rechte.</summary>
    public IReadOnlyList<string> AnyOf { get; } = anyOf;
}

internal sealed class PermissionHandler(IUserPermissions permissions) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && (await permissions.GetAsync(CancellationToken.None)) is var granted && requirement.AnyOf.Any(granted.Contains))
        {
            context.Succeed(requirement);
        }
    }
}
