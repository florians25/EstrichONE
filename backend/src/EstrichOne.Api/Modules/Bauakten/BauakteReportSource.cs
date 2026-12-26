using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

internal sealed class BauakteReportSource(EstrichOneDbContext db) : IBauakteReportSource
{
    private static readonly Dictionary<RoomStatus, string> RoomStatusText = new()
    {
        [RoomStatus.Planned] = "geplant", [RoomStatus.Laid] = "eingebracht", [RoomStatus.Ready] = "belegreif",
    };

    private static readonly Dictionary<BauaktePartyRole, string> PartyRoleText = new()
    {
        [BauaktePartyRole.Client] = "Bauherr/Kunde", [BauaktePartyRole.SiteContact] = "Ansprechpartner vor Ort", [BauaktePartyRole.SiteManager] = "Bauleiter",
        [BauaktePartyRole.Architect] = "Architekt", [BauaktePartyRole.Planner] = "Planer", [BauaktePartyRole.GeneralContractor] = "Generalunternehmer",
        [BauaktePartyRole.Supplier] = "Lieferant", [BauaktePartyRole.Subcontractor] = "Gewerk / Nachunternehmer", [BauaktePartyRole.Other] = "Sonstige",
    };

    private static readonly Dictionary<ContactPhoneKind, string> PhoneKindText = new()
    {
        [ContactPhoneKind.Mobile] = "Mobil", [ContactPhoneKind.Landline] = "Festnetz", [ContactPhoneKind.Office] = "Büro", [ContactPhoneKind.Fax] = "Fax",
        [ContactPhoneKind.Private] = "privat",
    };

    public async Task<BauakteBaseData?> BaseDataAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        var bauakte = await db.Set<Bauakte>().AsNoTracking().Include(b => b.Sections).SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken);
        if (bauakte is null)
        {
            return null;
        }

        var parties = (await BauaktePartyEndpoints.ListOfAsync(db, bauakteId, cancellationToken))
            .Select(p => new PartyReportRow(PartyRoleText.GetValueOrDefault(p.Role, p.Role.ToString()), p.Name, p.Company,
                Phones(p.Phones ?? []), [.. (p.Emails ?? []).Select(Email)], p.Address, p.Note, p.IsPrimary))
            .ToList();
        CustomerDetailsRow? customer = null;
        if (bauakte.CustomerId is { } customerId
            && await db.Set<Contact>().AsNoTracking().Include(c => c.Persons).SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken) is { } c)
        {
            // Die Listen sind führend (mit Art und Bezeichnung); Telefon und E-Mail des Kopfs nur, falls dort nicht enthalten (ältere Kunden).
            var phones = c.Phones.Concat(c.Phone is null ? [] : [new ContactPhone(ContactPhoneKind.Landline, c.Phone, "Telefon")]).ToList();
            var emails = c.Emails.Concat(c.Email is null ? [] : [new ContactEmail(c.Email)])
                .DistinctBy(e => e.Address, StringComparer.OrdinalIgnoreCase).ToList();
            customer = new CustomerDetailsRow(c.Id, Phones(phones), [.. emails.Select(Email)], Address(c.BillingAddress), Address(c.DeliveryAddress),
                [.. c.Persons.OrderBy(x => x.Name, StringComparer.CurrentCulture).Select(x => new CustomerPersonRow(x.Name, x.Function, x.Phone, x.Email))]);
        }

        return new BauakteBaseData(bauakte.Latitude, bauakte.Longitude, bauakte.SiteContactEmail, bauakte.CancellationReason, bauakte.ReviewReason,
            bauakte.UpdatedAt, bauakte.Project, [.. bauakte.Sections.OrderBy(x => x.SortOrder).Select(x => x.Name)], parties, customer);
    }

    /// <summary>Nummern mit Art bzw. Bezeichnung, z. B. „0871 12345 (Mobil)“; gleiche Nummern nur einmal.</summary>
    private static List<string> Phones(IEnumerable<ContactPhone> phones) =>
    [
        .. phones.Where(p => !string.IsNullOrWhiteSpace(p.Number))
            .DistinctBy(p => new string([.. p.Number.Where(ch => char.IsDigit(ch) || ch == '+')]))
            .Select(p => $"{p.Number.Trim()} ({(string.IsNullOrWhiteSpace(p.Label) ? PhoneKindText.GetValueOrDefault(p.Kind, "Telefon") : p.Label.Trim())})"),
    ];

    private static string Email(ContactEmail email) =>
        string.IsNullOrWhiteSpace(email.Label) ? email.Address : $"{email.Address} ({email.Label.Trim()})";

    private static string? Address(ContactAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        var place = string.Join(' ', new[] { address.PostalCode, address.City }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var text = string.Join(", ", new[] { address.Name, address.Street, place }.Where(v => !string.IsNullOrWhiteSpace(v)));
        return text.Length == 0 ? null : text;
    }

    public async Task<IReadOnlyList<Guid>> TeamUserIdsAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        var bauakte = await db.Set<Bauakte>().AsNoTracking().Include(b => b.Members).SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken);
        return bauakte is null ? [] : bauakte.Members.Select(m => m.UserId).Append(bauakte.ResponsibleUserId ?? Guid.Empty)
            .Where(id => id != Guid.Empty).Distinct().ToList();
    }

    public async Task<BauakteReportInfo?> GetAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        var bauakte = await db.Set<Bauakte>().AsNoTracking().Include(b => b.Members).SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken);
        if (bauakte is null)
        {
            return null;
        }

        var customer = bauakte.CustomerId is { } customerId
            ? await db.Set<Contact>().AsNoTracking().Where(c => c.Id == customerId)
                .Select(c => new CustomerReportInfo(c.Name, c.CustomerNumber, c.Street, c.PostalCode, c.City, c.Phone, c.Email))
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        var userIds = bauakte.Members.Select(m => m.UserId).Append(bauakte.CreatedByUserId).Append(bauakte.ResponsibleUserId ?? Guid.Empty).Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var screedTypes = await db.Set<ScreedType>().AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Designation ?? t.Name, cancellationToken);
        var rooms = (await db.Set<Room>().AsNoTracking().Where(r => r.BauakteId == bauakteId).ToListAsync(cancellationToken))
            .OrderBy(r => r.Floor, StringComparer.CurrentCulture).ThenBy(r => r.Name, StringComparer.CurrentCulture)
            .Select(r => new RoomReportRow(r.Name, r.Floor, r.AreaSquareMeters, r.ScreedTypeId is { } t ? screedTypes.GetValueOrDefault(t) : null,
                r.ThicknessMillimeters, r.InsulationMillimeters, r.UnderfloorHeating, RoomStatusText.GetValueOrDefault(r.Status, r.Status.ToString()), r.Id))
            .ToList();
        return new BauakteReportInfo(bauakte.Id, bauakte.Number, bauakte.Title, bauakte.Status, bauakte.Street, bauakte.PostalCode, bauakte.City,
            bauakte.Description, bauakte.PlannedStart, bauakte.PlannedEnd, bauakte.SiteContactName, bauakte.SiteContactPhone, bauakte.SiteNotes,
            customer, (string.IsNullOrWhiteSpace(bauakte.CreatedByName) ? null : bauakte.CreatedByName) ?? names.GetValueOrDefault(bauakte.CreatedByUserId) ?? "?", bauakte.CreatedAt,
            bauakte.ResponsibleUserId is { } r ? names.GetValueOrDefault(r) : null,
            bauakte.Members.Select(m => names.GetValueOrDefault(m.UserId)).OfType<string>().Order(StringComparer.CurrentCulture).ToList(), rooms,
            bauakte.InitialInspectionWaived
                ? new InitialInspectionWaiverInfo(bauakte.InitialInspectionWaivedByName, bauakte.InitialInspectionWaivedAt, bauakte.InitialInspectionWaivedReason)
                : null, bauakte.Phase, bauakte.OriginNote);
    }
}
