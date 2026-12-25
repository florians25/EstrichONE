using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.CustomerAccess.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>Anfragen des angemeldeten Kunden: über den verknüpften Kunden oder dieselbe E-Mail-Adresse, nur mit eingeschalteter Statusseite.</summary>
internal sealed class InquiryPortalSource(EstrichOneDbContext db, InquiryService service, TimeProvider clock) : ICustomerPortalSource
{
    public string ModuleKey => AppModules.Calls;

    public async Task<IReadOnlyList<CustomerPortalItem>> ListAsync(CustomerPortalViewer viewer, CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow() - InquiryService.StatusPageLifetime;
#pragma warning disable CA1304, CA1311, CA1862 // Wird als lower() in der Datenbank ausgeführt
        var calls = await db.Set<CallRecord>().AsNoTracking().Where(c => c.Kind == CallKind.Inquiry && c.StatusTokenHash != null && c.UpdatedAt > since
                && (c.CustomerId == viewer.ContactId || (c.CustomerId == null && c.CallerEmail != null && c.CallerEmail.ToLower() == viewer.Email)))
            .OrderByDescending(c => c.CalledAt).Take(20).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return calls.Select(c => (Call: c, Token: service.TokenOf(c))).Where(x => x.Token is not null)
            .Select(x => new CustomerPortalItem(string.IsNullOrWhiteSpace(x.Call.Subject) ? "Anfrage" : x.Call.Subject, $"Anfrage {x.Call.Number}", x.Call.CalledAt,
                InquiryPages.StatusName(x.Call.InquiryStatus), $"/anfrage/{x.Token}", null, false)).ToList();
    }
}
