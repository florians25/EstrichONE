namespace EstrichOne.Api.Modules.Documentation.Exports;

/// <summary>Ein Dokument der Bauakte samt Inhalt, wie es gespeichert ist (genau diese Bytes).</summary>
/// <param name="Superseded">Es gibt eine neuere Fassung des Dokuments.</param>
public sealed record DocumentContent(Guid FileId, Guid BauakteId, string Name, string ContentType, string? Category, string? Folder, byte[] Content,
    bool Superseded);

/// <summary>
/// Liest den Inhalt eines Dokuments einer Bauakte für Module, die ihn prüfen oder weitergeben (z. B. Bestätigungen per E-Mail:
/// SHA-256 der exakten Bytes). Keine Rechteprüfung; der Aufrufer prüft vorher selbst.
/// </summary>
public interface IDocumentContents
{
    /// <summary>
    /// Inhalt des Dokuments <paramref name="fileId"/> der Bauakte <paramref name="bauakteId"/>; <c>null</c>, wenn es dort kein fertig
    /// gespeichertes Dokument (kein Foto, kein Video) mit dieser ID gibt, es gelöscht ist oder größer als <paramref name="maxBytes"/>.
    /// Ist der Inhalt ausgelagert und der Speicher nicht erreichbar, kommt <see cref="InvalidOperationException"/>.
    /// </summary>
    Task<DocumentContent?> ReadAsync(Guid bauakteId, Guid fileId, long maxBytes, CancellationToken cancellationToken);
}
