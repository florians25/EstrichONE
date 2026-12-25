using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.CustomerAccess.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>
/// Offene Bestätigungen im Kundenportal, bewusst nur als Hinweis: Bestätigt wird ausschließlich über den Link aus der E-Mail, darauf beruht der
/// Nachweis (<see cref="ConfirmationEvidence"/>).
/// </summary>
internal sealed class ConfirmationPortalSource(EstrichOneDbContext db, TimeProvider clock) : ICustomerPortalSource
{
    public string ModuleKey => AppModules.Confirmations;

    public async Task<IReadOnlyList<CustomerPortalItem>> ListAsync(CustomerPortalViewer viewer, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
#pragma warning disable CA1304, CA1311, CA1862 // Wird als lower() in der Datenbank ausgeführt
        var open = await db.Set<ConfirmationRequest>().AsNoTracking()
            .Where(r => r.Status == ConfirmationStatus.Open && r.ExpiresAt > now && r.RecipientEmail.ToLower() == viewer.Email)
            .OrderBy(r => r.ExpiresAt).Take(20).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return open.Select(r => new CustomerPortalItem(r.DocumentName, "Dokument bestätigen", r.LastSentAt ?? r.RequestedAt, "Offen", null,
            "Bitte öffnen Sie zum Bestätigen den Link in unserer E-Mail.", true, r.BauakteId)).ToList();
    }
}
