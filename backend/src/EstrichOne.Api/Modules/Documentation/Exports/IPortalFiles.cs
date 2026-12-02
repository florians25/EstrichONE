namespace EstrichOne.Api.Modules.Documentation.Exports;

/// <summary>Datei einer Bauakte, wie sie das Subunternehmerportal braucht (ohne Speicherort und Prüfsumme).</summary>
/// <param name="Kind">photo, video oder document.</param>
/// <param name="HasPreview">Vorschaubilder (thumb, display) liegen vor.</param>
public sealed record PortalFileInfo(
    Guid Id, Guid BauakteId, string Kind, string Name, string ContentType, long SizeBytes, string? Caption, string? Category, string? Folder,
    DateTimeOffset? CapturedAt, DateTimeOffset CreatedAt, Guid UploadedByUserId, Guid? PreviousVersionId, bool HasPreview);

/// <summary>Auszuliefernde Datei: Pfad auf dem Server, Typ und (bei Download) Dateiname.</summary>
public sealed record PortalFileContent(string Path, string ContentType, string? DownloadName, bool Inline);

/// <summary>Ergebnis eines Uploads; bei Fehlern <see cref="ErrorCode"/> (FILE_TOO_LARGE, FILE_TYPE_NOT_ALLOWED, IMAGE_TOO_LARGE).</summary>
public sealed record PortalUploadResult(PortalFileInfo? File, string? ErrorCode, string? Error);

/// <summary>
/// Dateizugriff für das Subunternehmerportal. Der Aufrufer prüft Freigabe, Zeitraum und Bereich vorher selbst
/// (Modul Subunternehmer); hier gibt es keine weitere Rechteprüfung, aber jede Datei muss zur genannten Bauakte gehören.
/// </summary>
public interface IPortalFiles
{
    /// <summary>Fertig hochgeladene Dateien der Bauakte (neueste zuerst), ohne ersetzte Fassungen von Dokumenten.</summary>
    Task<IReadOnlyList<PortalFileInfo>> ListAsync(Guid bauakteId, CancellationToken cancellationToken);

    /// <summary>
    /// Inhalt einer Datei der Bauakte (<paramref name="variant"/>: original, display, thumb). <c>null</c>, wenn es sie dort
    /// nicht gibt oder die Vorschau fehlt. Liegt das Original auf einem nicht erreichbaren Storage, kommt
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    Task<PortalFileContent?> ContentAsync(Guid bauakteId, Guid fileId, string variant, CancellationToken cancellationToken);

    /// <summary>
    /// Nimmt eine Datei des angemeldeten Portalkontos an (ganz, ohne Teilstücke), prüft Größe, Typ und Bildgröße und legt sie
    /// in der Bauakte ab (Dokumente im Ordner <paramref name="folder"/>, Dokumentart „Sonstiges“).
    /// </summary>
    Task<PortalUploadResult> StoreAsync(Guid bauakteId, string kind, string originalName, string contentType, Stream content, string? caption,
        string? folder, CancellationToken cancellationToken);
}
