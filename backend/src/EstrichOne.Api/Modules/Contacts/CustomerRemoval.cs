using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Contacts;

/// <summary>
/// Kunden entfernen, dessen Gegenstück anderswo gelöscht wurde, mit denselben Regeln wie <see cref="ContactLifecycle"/>:
/// Bezüge kommen von allen <see cref="ICustomerReferenceSource"/>; Bauakten (auch archiviert oder im Papierkorb) schützen
/// den Kunden vollständig.
/// </summary>
internal sealed class CustomerRemoval(EstrichOneDbContext db, IEnumerable<ICustomerReferenceSource> sources, IAuditLog audit, TimeProvider clock)
    : ICustomerRemoval
{
    private const string BauaktenKind = "bauakten";

    public async Task<CustomerRemovalResult> CheckAsync(Guid contactId, CancellationToken cancellationToken)
    {
        var contact = await db.Set<Contact>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == contactId, cancellationToken);
        return contact is null || contact.DeletedAt is not null
            ? new CustomerRemovalResult(CustomerRemovalAction.NotFound, 0)
            : Decide(await ContactLifecycle.FindReferencesAsync(sources, contactId, cancellationToken));
    }

    public async Task<CustomerRemovalResult> RemoveAsync(Guid contactId, Guid? actor, string reason, CancellationToken cancellationToken)
    {
        var contact = await db.Set<Contact>().Include(c => c.Persons).SingleOrDefaultAsync(c => c.Id == contactId, cancellationToken);
        if (contact is null || contact.DeletedAt is not null)
        {
            return new CustomerRemovalResult(CustomerRemovalAction.NotFound, 0);
        }

        var referenceSources = sources.ToList();
        var result = Decide(await ContactLifecycle.FindReferencesAsync(referenceSources, contactId, cancellationToken));
        var number = contact.CustomerNumber;
        switch (result.Action)
        {
            case CustomerRemovalAction.Deleted:
                var persons = contact.Persons.Count;
                var name = contact.Name;
                foreach (var source in referenceSources)
                {
                    await source.AnonymizeAsync(contactId, "Gelöschter Kunde", cancellationToken);
                }

                contact.Purge(clock.GetUtcNow());
                audit.Record("contact.deleted", actor, "contact", contactId.ToString(), new Dictionary<string, string?>
                {
                    ["customerNumber"] = number, ["persons"] = persons.ToString(CultureInfo.InvariantCulture), ["name"] = name, ["reason"] = reason,
                    ["auto"] = actor is null ? "true" : null,
                });
                break;
            case CustomerRemovalAction.Archived:
                if (contact.ArchivedAt is null)
                {
                    contact.Archive(clock.GetUtcNow());
                    audit.Record("contact.archived", actor, "contact", contactId.ToString(), new Dictionary<string, string?>
                    {
                        ["customerNumber"] = number, ["name"] = contact.Name, ["reason"] = reason, ["auto"] = actor is null ? "true" : null,
                    });
                }

                break;
        }

        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private static CustomerRemovalResult Decide(List<CustomerReference> references)
    {
        var bauakten = references.Where(r => r.Kind == BauaktenKind).Sum(r => r.Count);
        return bauakten > 0 ? new CustomerRemovalResult(CustomerRemovalAction.Kept, bauakten)
            : references.Count == 0 ? new CustomerRemovalResult(CustomerRemovalAction.Deleted, 0)
            : new CustomerRemovalResult(CustomerRemovalAction.Archived, 0);
    }
}
