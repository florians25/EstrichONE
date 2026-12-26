namespace EstrichOne.Api.Modules.Bauakten.Exports;

public sealed record RoomReportRow(string Name, string? Floor, decimal? AreaSquareMeters, string? ScreedType, int? ThicknessMillimeters,
    int? InsulationMillimeters, bool UnderfloorHeating, string Status, Guid Id = default);

public sealed record CustomerReportInfo(string Name, string? CustomerNumber, string? Street, string? PostalCode, string? City, string? Phone, string? Email);

public sealed record BauakteReportInfo(
    Guid Id, string? Number, string Title, BauakteStatus Status, string? Street, string? PostalCode, string? City, string? Description,
    DateOnly? PlannedStart, DateOnly? PlannedEnd, string? SiteContactName, string? SiteContactPhone, string? SiteNotes,
    CustomerReportInfo? Customer, string CreatedByName, DateTimeOffset CreatedAt, string? ResponsibleName, IReadOnlyList<string> Team,
    IReadOnlyList<RoomReportRow> Rooms, InitialInspectionWaiverInfo? InitialInspectionWaiver = null, BauaktePhase Phase = BauaktePhase.Ordered,
    string? OriginNote = null);

/// <summary>Vermerk „Erstbegehung nicht erforderlich“ für Ausdrucke.</summary>
public sealed record InitialInspectionWaiverInfo(string? ByName, DateTimeOffset? At, string? Reason);

/// <summary>Beteiligter (Bauherr, Bauleiter, Architekt …) für Ausdrucke; Telefon und E-Mail aus Bauakte und verknüpftem Kontakt.</summary>
public sealed record PartyReportRow(string Role, string Name, string? Company, IReadOnlyList<string> Phones, IReadOnlyList<string> Emails,
    string? Address, string? Note, bool IsPrimary);

/// <summary>Ansprechpartner beim Kunden.</summary>
public sealed record CustomerPersonRow(string Name, string? Function, string? Phone, string? Email);

/// <summary>Weitere Kundendaten für den Block „Basisdaten“: alle Nummern und Adressen, abweichende Anschriften, Ansprechpartner.</summary>
public sealed record CustomerDetailsRow(Guid Id, IReadOnlyList<string> Phones, IReadOnlyList<string> Emails, string? BillingAddress,
    string? DeliveryAddress, IReadOnlyList<CustomerPersonRow> Persons);

/// <summary>Alle übrigen Stammdaten der Bauakte für den Block „Basisdaten“ des Bauakte-PDFs.</summary>
public sealed record BauakteBaseData(
    double? Latitude, double? Longitude, string? SiteContactEmail, string? CancellationReason, string? ReviewReason, DateTimeOffset UpdatedAt,
    BauakteProject Project, IReadOnlyList<string> Sections, IReadOnlyList<PartyReportRow> Parties, CustomerDetailsRow? Customer);

/// <summary>Stammdaten, Kunde, Team und Räume einer Bauakte für Ausdrucke (Bauakte-PDF).</summary>
public interface IBauakteReportSource
{
    Task<BauakteReportInfo?> GetAsync(Guid bauakteId, CancellationToken cancellationToken);

    /// <summary>Übrige Stammdaten (Koordinaten, Kennwerte, Beteiligte, Kundendetails) für den Block „Basisdaten“.</summary>
    Task<BauakteBaseData?> BaseDataAsync(Guid bauakteId, CancellationToken cancellationToken);

    /// <summary>Zuständige Person und Mitglieder (Empfänger von Benachrichtigungen zur Bauakte).</summary>
    Task<IReadOnlyList<Guid>> TeamUserIdsAsync(Guid bauakteId, CancellationToken cancellationToken);
}
