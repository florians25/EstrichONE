using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>Empfänger aus Kunde (Adressen, Ansprechpartner), Ansprechpartner vor Ort und Beteiligten der Bauakte.</summary>
internal sealed class BauakteMailRecipients(EstrichOneDbContext db) : IBauakteMailRecipients
{
    public async Task<BauakteMailContext?> GetAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        var akte = await db.Set<Bauakte>().AsNoTracking().SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken);
        if (akte is null)
        {
            return null;
        }

        var customer = akte.CustomerId is { } customerId
            ? await db.Set<Contact>().AsNoTracking().Include(c => c.Persons).SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken)
            : null;
        var parties = await db.Set<BauakteParty>().AsNoTracking().Where(p => p.BauakteId == bauakteId).OrderBy(p => p.Role).ThenBy(p => p.Name)
            .ToListAsync(cancellationToken);
        var partyContactIds = parties.Where(p => p.ContactId is not null && p.Email is null).Select(p => p.ContactId!.Value).Distinct().ToList();
        var partyContacts = partyContactIds.Count == 0
            ? new Dictionary<Guid, Contact>()
            : await db.Set<Contact>().AsNoTracking().Where(c => partyContactIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);

        var recipients = new List<BauakteMailRecipient>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? name, string? address, string source, bool preselected)
        {
            if (string.IsNullOrWhiteSpace(address) || !seen.Add(address.Trim()))
            {
                return;
            }

            recipients.Add(new BauakteMailRecipient(string.IsNullOrWhiteSpace(name) ? address.Trim() : name.Trim(), address.Trim(), source, preselected));
        }

        if (customer is not null && customer.AnonymizedAt is null)
        {
            Add(customer.Name, customer.Email, "Kunde", true);
            foreach (var email in customer.Emails)
            {
                Add(customer.Name, email.Address, email.Label is { Length: > 0 } label ? $"Kunde ({label})" : "Kunde", customer.Email is null && recipients.Count == 0);
            }

            foreach (var person in customer.Persons.OrderBy(p => p.Name, StringComparer.CurrentCulture))
            {
                Add(person.Name, person.Email, person.Function is { Length: > 0 } f ? $"Ansprechpartner des Kunden ({f})" : "Ansprechpartner des Kunden", false);
            }
        }

        Add(akte.SiteContactName, akte.SiteContactEmail, "Ansprechpartner vor Ort", false);
        foreach (var party in parties)
        {
            var contact = party.ContactId is { } id ? partyContacts.GetValueOrDefault(id) : null;
            var name = party.Company is { Length: > 0 } company && company != party.Name ? $"{party.Name} ({company})" : party.Name;
            Add(name, party.Email ?? contact?.Email ?? contact?.Emails.FirstOrDefault()?.Address,
                BauakteHistoryEndpoints.PartyRole(party.Role.ToString()), false);
        }

        var site = string.Join(", ", new[] { akte.Street, $"{akte.PostalCode} {akte.City}".Trim() }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var salutation = customer is { AnonymizedAt: null } c && c.Kind == ContactKind.Person
            ? MailSalutation.For(c.Salutation, c.Title, c.Name)
            : MailSalutation.Neutral;
        return new BauakteMailContext(akte.Id, akte.Number, akte.Title, site, akte.CustomerId, customer?.Name, salutation, recipients);
    }
}
