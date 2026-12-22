namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>Fläche eines Raums mit Estrichaufbau (für Vorschläge anderer Module, z. B. Angebotspositionen).</summary>
/// <param name="ScreedType">Name der Estrichart aus den Stammdaten, falls gesetzt.</param>
/// <param name="Laid">Estrich eingebracht (Stand „eingebracht“ oder „belegreif“); Grundlage des Abschlagsvorschlags.</param>
public sealed record BauakteRoomArea(Guid Id, string Name, string? Floor, decimal? AreaSquareMeters, string? ScreedType, int? ThicknessMillimeters,
    bool Laid = false, bool Heated = false);

/// <summary>Fläche aus einem anderen Modul (Aufmaß) für „Räume und Flächen“.</summary>
/// <param name="Key">Kennung beim Aufrufer (Rückgabe der Zuordnung).</param>
/// <param name="RoomId">Vorhandener Raum; ohne Angabe wird ein Raum angelegt.</param>
public sealed record BauakteRoomUpdate(Guid Key, Guid? RoomId, string Name, string? Floor, decimal AreaSquareMeters, string? ScreedType, int? ThicknessMillimeters,
    bool Heated);

/// <summary>Prüft Bezüge anderer Module auf Räume einer Bauakte (z. B. Foto aus einem Raum).</summary>
public interface IBauakteRooms
{
    Task<bool> BelongsToAsync(Guid bauakteId, Guid roomId, CancellationToken cancellationToken);

    /// <summary>Räume der Bauakte mit Fläche und Aufbau („Räume und Flächen“), sortiert wie in der Bauakte.</summary>
    Task<IReadOnlyList<BauakteRoomArea>> AreasAsync(Guid bauakteId, CancellationToken cancellationToken);

    /// <summary>
    /// Flächen, Dicken und Aufbau übernehmen; Bereich, Dämmung, Status und Notizen der Räume bleiben. Wird mit dem nächsten SaveChanges
    /// gespeichert. Liefert die Räume je Kennung des Aufrufers.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Guid>> ApplyAreasAsync(Guid bauakteId, IReadOnlyList<BauakteRoomUpdate> updates, CancellationToken cancellationToken);
}
