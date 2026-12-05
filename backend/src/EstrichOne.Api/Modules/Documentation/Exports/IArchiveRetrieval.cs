namespace EstrichOne.Api.Modules.Documentation.Exports;

/// <summary>
/// Archivserver nicht gekoppelt, nicht erreichbar oder Datei dort nicht auffindbar. Nichts ist verloren: Das Original liegt
/// unveränderbar im Archiv. Die API antwortet mit 503 und <c>code = ARCHIVE_UNAVAILABLE</c> (bzw. 404, wenn es fehlt).
/// </summary>
public sealed class ArchiveUnavailableException(string message, bool notFound = false, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>Der Archivserver kennt die Datei nicht (404 statt 503).</summary>
    public bool NotFound { get; } = notFound;
}

/// <summary>Lädt das Original einer Datei vom Archivserver in <paramref name="target"/> (ohne Datenbankzugriff).</summary>
public delegate Task ArchiveDownload(Guid fileId, Stream target, CancellationToken cancellationToken);

/// <summary>
/// Abruf ausgelagerter Originale vom gekoppelten Archivserver (Modul Archiv). Ausgelagerte Akten bleiben so in Web und
/// Apps lesbar, ohne die ganze Akte zurückzuholen.
/// </summary>
public interface IArchiveRetrieval
{
    /// <summary>Verbindung vorbereiten. Wirft <see cref="ArchiveUnavailableException"/>, wenn kein Archivserver gekoppelt ist.</summary>
    Task<ArchiveDownload> ConnectAsync(CancellationToken cancellationToken);
}
