namespace EstrichOne.Api.Modules.Bauakten.Exports;

public sealed record RoomReportRow(string Name, string? Floor, decimal? AreaSquareMeters, string? ScreedType, int? ThicknessMillimeters,
    int? InsulationMillimeters, bool UnderfloorHeating, string Status, Guid Id = default);

public sealed record CustomerReportInfo(string Name, string? CustomerNumber, string? Street, string? PostalCode, string? City, string? Phone, string? Email);

public sealed record BauakteReportInfo(
    Guid Id, string? Number, string Title, BauakteStatus Status, string? Street, string? PostalCode, string? City, string? Description,
    DateOnly? PlannedStart, DateOnly? PlannedEnd, string? SiteContactName, string? SiteContactPhone, string? SiteNotes,
    CustomerReportInfo? Customer, string CreatedByName, DateTimeOffset CreatedAt, string? ResponsibleName, IReadOnlyList<string> Team,
    IReadOnlyList<RoomReportRow> Rooms, InitialInspectionWaiverInfo? InitialInspectionWaiver = null, BauaktePhase Phase = BauaktePhase.Ordered);

/// <summary>Vermerk „Erstbegehung nicht erforderlich“ für Ausdrucke.</summary>
public sealed record InitialInspectionWaiverInfo(string? ByName, DateTimeOffset? At, string? Reason);

/// <summary>Stammdaten, Kunde, Team und Räume einer Bauakte für Ausdrucke (Bauakte-PDF).</summary>
public interface IBauakteReportSource
{
    Task<BauakteReportInfo?> GetAsync(Guid bauakteId, CancellationToken cancellationToken);

    /// <summary>Zuständige Person und Mitglieder (Empfänger von Benachrichtigungen zur Bauakte).</summary>
    Task<IReadOnlyList<Guid>> TeamUserIdsAsync(Guid bauakteId, CancellationToken cancellationToken);
}
