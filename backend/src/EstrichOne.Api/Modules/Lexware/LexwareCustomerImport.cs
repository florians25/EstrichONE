using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>Stand eines Lexware-Kontakts in der Vorschau „Kunden aus Lexware übernehmen“.</summary>
/// <param name="State">
/// <c>new</c> (kein passender Kunde in EstrichONE, wird neu angelegt), <c>linked</c> (bereits mit einem Kunden verknüpft,
/// wird übersprungen) oder <c>duplicate</c> (mögliche Dublette nach Name, Anschrift, E-Mail-Adresse oder Telefonnummer).
/// </param>
/// <param name="Match">Bester Treffer in EstrichONE (bei <c>duplicate</c>) bzw. der verknüpfte Kunde (bei <c>linked</c>).</param>
public sealed record LexwareImportPreviewItem(LexwareContactSummary Contact, string State, LexwareCustomerCandidate? Match);

/// <summary>Vorschau der Sammelübernahme: alle Kunden aus Lexware Office (alle Seiten der API) mit Stand.</summary>
/// <param name="Truncated">Mehr Kontakte als angezeigt (Obergrenze <see cref="LexwareCustomerImport.PreviewLimit"/>).</param>
public sealed record LexwareImportPreviewResponse(
    DateTimeOffset LoadedAt, int Total, int New, int Linked, int Duplicates, IReadOnlyList<LexwareImportPreviewItem> Items, bool Truncated);

/// <param name="Action">
/// <c>create</c>: als neuen Kunden anlegen, sofern beim Übernehmen keine mögliche Dublette gefunden wird (sonst übersprungen);
/// <c>createAnyway</c>: bewusst neu anlegen, auch bei möglicher Dublette; <c>link</c>: mit dem Kunden <paramref name="ContactId"/>
/// verknüpfen (zusätzlich Recht <c>invoices.assign</c>).
/// </param>
public sealed record LexwareImportItem(
    [property: Required, MaxLength(100)] string LexwareContactId, [property: MaxLength(20)] string Action = LexwareCustomerImport.Create, Guid? ContactId = null);

public sealed record StartLexwareImportRequest([property: Required, MinLength(1), MaxLength(LexwareCustomerImport.PreviewLimit)] IReadOnlyList<LexwareImportItem> Items);

/// <summary>Einzelner Kontakt, der bei der Sammelübernahme nicht übernommen wurde, mit Grund.</summary>
public sealed record LexwareImportIssue(string LexwareContactId, string Name, string Reason);

/// <summary>Stand des Hintergrundauftrags „Kunden aus Lexware übernehmen“.</summary>
/// <param name="Created">Neu angelegte und verknüpfte Kunden.</param>
/// <param name="Linked">Mit vorhandenen Kunden verknüpft.</param>
/// <param name="Skipped">Übersprungen (bereits verknüpft oder mögliche Dublette); Gründe in <paramref name="Issues"/>.</param>
public sealed record LexwareImportJobStatus(
    bool Running, int Total, int Processed, int Created, int Linked, int Skipped, int Failed, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt,
    string? Message, IReadOnlyList<LexwareImportIssue> Issues);

/// <summary>Ergebnis einer einzelnen Übernahme.</summary>
internal enum LexwareImportOutcome
{
    Created,
    Linked,
    AlreadyLinked,
    Duplicates,
    CustomerUnavailable,
}

/// <summary>
/// Gemeinsame Logik „Lexware-Kontakt wird Kunde“: Zuordnung der Felder, Dublettenprüfung gegen die Kunden in EstrichONE,
/// Kundennummer, Verknüpfung über die Lexware-Kontakt-ID und Protokoll. Genutzt von der Einzelübernahme (Kundenliste,
/// Bauaktenanlage) und der Sammelübernahme. Gespeichert wird vom Aufrufer.
/// </summary>
public sealed class LexwareCustomerImport(LexwareService lexware, ICustomerNumbers numbers, IAuditLog audit)
{
    public const string Create = "create";
    public const string CreateAnyway = "createAnyway";
    public const string Link = "link";
    public const int PreviewLimit = 5000;

    public const string New = "new";
    public const string AlreadyLinkedState = "linked";
    public const string Duplicate = "duplicate";

    /// <summary>Neuer Kunde mit den Angaben des Lexware-Kontakts (ohne Kundennummer, ohne Verknüpfung).</summary>
    public static Contact ToCustomer(LexwareContact remote)
    {
        var kind = remote.IsCompany ? ContactKind.Company : ContactKind.Person;
        var name = LexwareService.Cut(remote.Name, 200) ?? "Ohne Namen";
        var contact = Contact.Create(Guid.CreateVersion7(), kind, name);
        var phones = remote.Phones.Select(p => LexwareService.Cut(p, 50)).OfType<string>().Take(10).ToList();
        var emails = remote.Emails.Select(e => LexwareService.Cut(e, 320)).OfType<string>().Take(10).ToList();
        contact.Update(kind, name, null, LexwareService.Cut(remote.Street, 200), LexwareService.Cut(remote.PostalCode, 10), LexwareService.Cut(remote.City, 100),
            phones.FirstOrDefault(), emails.FirstOrDefault(), null);
        contact.UpdateDetails(new ContactDetails(phones.Select(p => new ContactPhone(ContactPhoneKind.Landline, p)).ToList(),
            emails.Select(e => new ContactEmail(e)).ToList(), LexwareService.Cut(remote.Salutation, 30), null, null, null,
            LexwareService.Cut(remote.VatId, 30), LexwareService.Cut(remote.TaxNumber, 30), null, null, null));
        contact.SetLexwareSync(true); // kommt aus Lexware Office und ist damit verknüpft
        return contact;
    }

    internal static LexwareCustomerSummary Summary(Contact c, string? lexwareContactId) => new(
        c.Id, c.Name, c.Kind == ContactKind.Company, c.CustomerNumber, c.BillingAddress?.Street ?? c.Street, c.BillingAddress?.PostalCode ?? c.PostalCode,
        c.BillingAddress?.City ?? c.City, c.Email, c.Phone, c.ArchivedAt is not null, lexwareContactId, c.LexwareSync);

    internal static LexwareContactSummary Summary(LexwareService lexware, LexwareSettingsRow row, LexwareContact c, Guid? linkedId = null,
        string? linkedName = null) => new(
        c.Id, c.Name, c.IsCompany, c.CustomerNumber, c.Street, c.PostalCode, c.City, c.Emails.Count > 0 ? c.Emails[0] : null, c.Phones.Count > 0 ? c.Phones[0] : null,
        lexware.ContactUrl(row, c.Id), linkedId, linkedName);

    /// <summary>Kunden in EstrichONE (ohne anonymisierte) und ihre Verknüpfungen (Kunde → Lexware-Kontakt).</summary>
    internal static async Task<(List<Contact> Customers, Dictionary<Guid, string> Links)> CustomersAsync(EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var customers = await db.Set<Contact>().AsNoTracking().Include(c => c.Persons).Where(c => c.AnonymizedAt == null).ToListAsync(cancellationToken);
        var links = await db.Set<LexwareContactLink>().AsNoTracking().ToDictionaryAsync(l => l.ContactId, l => l.LexwareContactId, cancellationToken);
        return (customers, links);
    }

    /// <summary>Mögliche Dubletten eines Lexware-Kontakts unter den Kunden in EstrichONE, beste zuerst.</summary>
    internal static List<LexwareCustomerCandidate> Candidates(LexwareContact remote, IReadOnlyList<Contact> customers, IReadOnlyDictionary<Guid, string> links,
        int limit = 25)
    {
        var byId = customers.ToDictionary(c => c.Id.ToString(), StringComparer.Ordinal);
        return LexwareMatching.Find(LexwareService.Party(remote), customers.Select(LexwareService.Party), limit).Select(r =>
        {
            var customer = byId[r.Party.Key];
            return new LexwareCustomerCandidate(Summary(customer, links.GetValueOrDefault(customer.Id)), r.Match.Score, r.Match.Reasons, r.Match.Strong);
        }).ToList();
    }

    /// <summary>
    /// Legt den Lexware-Kontakt als Kunden an, vergibt die Kundennummer, verknüpft beide und protokolliert. Die Dublettenprüfung
    /// macht der Aufrufer vorher; gespeichert wird mit dem nächsten <c>SaveChanges</c>.
    /// </summary>
    /// <exception cref="NumberRangeExhaustedException">Der Nummernkreis der Kunden ist ausgeschöpft.</exception>
    /// <exception cref="LexwareException">Der Kontakt ist bereits verknüpft (<c>ALREADY_LINKED</c>).</exception>
    public async Task<Contact> CreateAsync(LexwareContact remote, Guid userId, int duplicatesIgnored, CancellationToken cancellationToken)
    {
        var contact = ToCustomer(remote);
        await numbers.AssignIfMissingAsync(contact, cancellationToken);
        lexware.Db.Add(contact);
        await lexware.LinkAsync(contact, remote, LexwareLinkOrigin.ImportedFromLexware, userId, cancellationToken);
        audit.Record("lexware.contact_imported", userId, "contact", contact.Id.ToString(), new Dictionary<string, string?>
        {
            ["name"] = contact.Name, ["lexwareNumber"] = remote.CustomerNumber,
            ["duplicatesIgnored"] = duplicatesIgnored > 0 ? duplicatesIgnored.ToString(CultureInfo.InvariantCulture) : null,
        });
        return contact;
    }

    /// <summary>
    /// Vorschau der Sammelübernahme: alle Kunden aus Lexware Office (seitenweise geladen, Ratenbegrenzung im Client) mit
    /// Stand neu, bereits verknüpft oder mögliche Dublette. Ändert nichts.
    /// </summary>
    public async Task<LexwareImportPreviewResponse> PreviewAsync(bool refresh, CancellationToken cancellationToken)
    {
        var row = await lexware.SettingsAsync(cancellationToken);
        var (remote, loadedAt) = await lexware.ContactsAsync(row, refresh, cancellationToken);
        var (customers, links) = await CustomersAsync(lexware.Db, cancellationToken);
        var byLexware = links.ToDictionary(l => l.Value, l => l.Key, StringComparer.Ordinal);
        var customerById = customers.ToDictionary(c => c.Id);
        var customerByKey = customers.ToDictionary(c => c.Id.ToString(), StringComparer.Ordinal);

        // Bester Treffer je Lexware-Kontakt über alle Kunden (auch bereits anderweitig verknüpfte: auch das ist eine Dublette).
        var best = LexwareMatching.Pairs(remote.Select(LexwareService.Party).ToList(), customers.Select(LexwareService.Party).ToList())
            .GroupBy(p => p.Left.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Match.Strong).ThenByDescending(p => p.Match.Score).First(), StringComparer.Ordinal);

        var items = new List<LexwareImportPreviewItem>(remote.Count);
        foreach (var contact in remote.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (byLexware.TryGetValue(contact.Id, out var ownerId) && customerById.TryGetValue(ownerId, out var owner))
            {
                items.Add(new LexwareImportPreviewItem(Summary(lexware, row, contact, owner.Id, owner.Name), AlreadyLinkedState,
                    new LexwareCustomerCandidate(Summary(owner, contact.Id), 100, [], true)));
            }
            else if (best.TryGetValue(contact.Id, out var pair))
            {
                var customer = customerByKey[pair.Right.Key];
                items.Add(new LexwareImportPreviewItem(Summary(lexware, row, contact), Duplicate,
                    new LexwareCustomerCandidate(Summary(customer, links.GetValueOrDefault(customer.Id)), pair.Match.Score, pair.Match.Reasons, pair.Match.Strong)));
            }
            else
            {
                items.Add(new LexwareImportPreviewItem(Summary(lexware, row, contact), New, null));
            }
        }

        return new LexwareImportPreviewResponse(loadedAt, items.Count, items.Count(i => i.State == New), items.Count(i => i.State == AlreadyLinkedState),
            items.Count(i => i.State == Duplicate), items.Take(PreviewLimit).ToList(), items.Count > PreviewLimit);
    }

    /// <summary>
    /// Übernimmt einen Kontakt der Sammelübernahme. Idempotent: Ein bereits verknüpfter Lexware-Kontakt wird übersprungen,
    /// <c>create</c> legt bei einer (inzwischen) gefundenen Dublette unter den vorhandenen Kunden nichts an. Kunden, die derselbe
    /// Auftrag gerade angelegt hat, zählen dabei nicht: Die Vorschau hat diese Kontakte als neu gezeigt, und ähnliche Namen
    /// verschiedener Lexware-Kontakte (etwa mehrere Filialen) sollen nicht gegenseitig ausgeschlossen werden.
    /// </summary>
    internal async Task<(LexwareImportOutcome Outcome, string? Reason)> ImportOneAsync(LexwareContact remote, LexwareImportItem item, Guid userId,
        List<Contact> customers, Dictionary<Guid, string> links, LexwareChangeSyncService changes, CancellationToken cancellationToken)
    {
        var db = lexware.Db;
        if (await db.Set<LexwareContactLink>().AnyAsync(l => l.LexwareContactId == remote.Id, cancellationToken))
        {
            return (LexwareImportOutcome.AlreadyLinked, "bereits mit einem Kunden verknüpft");
        }

        if (item.Action == Link)
        {
            if (item.ContactId is not { } contactId
                || await db.Set<Contact>().SingleOrDefaultAsync(c => c.Id == contactId && c.AnonymizedAt == null, cancellationToken) is not { } customer)
            {
                return (LexwareImportOutcome.CustomerUnavailable, "der gewählte Kunde ist nicht mehr vorhanden");
            }

            if (await db.Set<LexwareContactLink>().AnyAsync(l => l.ContactId == customer.Id, cancellationToken))
            {
                return (LexwareImportOutcome.CustomerUnavailable, $"„{customer.Name}“ ist bereits mit einem anderen Lexware-Kontakt verknüpft");
            }

            customer.SetLexwareSync(true);
            await lexware.LinkAsync(customer, remote, LexwareLinkOrigin.Linked, userId, cancellationToken);
            audit.Record("lexware.contact_linked", userId, "contact", customer.Id.ToString(), new Dictionary<string, string?>
            {
                ["name"] = customer.Name, ["lexwareContact"] = remote.Name, ["lexwareNumber"] = remote.CustomerNumber, ["bulk"] = "true",
            });
            await db.SaveChangesAsync(cancellationToken);
            links[customer.Id] = remote.Id;
            try
            {
                // Erstabgleich: Unterschiede erscheinen als Abweichungen, übernommen wird nichts.
                await changes.SyncCustomerAsync(customer.Id, remote, userId, null, cancellationToken);
            }
            catch (Exception exception) when (exception is LexwareException or DbUpdateConcurrencyException)
            {
                // Die Verknüpfung steht; den Abgleich holt der Hintergrunddienst nach.
            }

            return (LexwareImportOutcome.Linked, null);
        }

        var candidates = Candidates(remote, customers, links, 3);
        if (candidates.Count > 0 && item.Action != CreateAnyway)
        {
            var first = candidates[0];
            return (LexwareImportOutcome.Duplicates, $"mögliche Dublette von „{first.Customer.Name}“ ({string.Join(", ", first.Reasons)})");
        }

        var created = await CreateAsync(remote, userId, candidates.Count, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        links[created.Id] = remote.Id;
        return (LexwareImportOutcome.Created, null);
    }
}
