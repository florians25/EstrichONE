using EstrichOne.Api.Modules.Documentation.Exports;
using NetVips;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>Woher ein Original kam: lokal, vom Storage (Speicher-Auslagerung) oder vom Archivserver (ausgelagerte Akte).</summary>
public enum OriginalSource
{
    Local,
    Offload,
    Archive,
}

/// <summary>
/// Original einer Datei für Auslieferung, ZIP, Bericht und Vorschauen. Liegt es weder lokal noch auf dem Storage, ist die
/// Akte ausgelagert: Dann wird es auf Anforderung vom Archivserver geholt (gegen die SHA-256 geprüft, zwischengespeichert in
/// <c>.offload-cache/archive</c>). Wirft <see cref="OffloadUnavailableException"/> bzw. <see cref="ArchiveUnavailableException"/>.
/// </summary>
internal sealed class OriginalFiles(
    LocalFileStorage storage, OffloadService offload, ArchiveFileCache archiveCache, IServiceProvider services, IConfiguration configuration)
{
    /// <summary>Obergrenze des Archiv-Zwischenspeichers (<c>EstrichOne:Archive:CacheLimitMb</c>, Standard 2048 MB).</summary>
    private long LimitBytes => (configuration.GetValue<long?>("EstrichOne:Archive:CacheLimitMb") ?? 2048) * 1024 * 1024;

    public async Task<(string Path, OriginalSource Source)> LocateAsync(FileRecord file, CancellationToken cancellationToken)
    {
        var key = file.StorageKey ?? throw new ArchiveUnavailableException("Die Datei ist noch nicht vollständig hochgeladen.", notFound: true);
        var path = await offload.OriginalPathAsync(key, cancellationToken);
        if (path is not null && File.Exists(path))
        {
            return (path, path == storage.PathOf(key) ? OriginalSource.Local : OriginalSource.Offload);
        }

        if (archiveCache.Cached(file.Id) is { } cached)
        {
            return (cached, OriginalSource.Archive);
        }

        var retrieval = services.GetService<IArchiveRetrieval>()
            ?? throw new ArchiveUnavailableException("Die Datei liegt im Archiv, das Archiv ist aber nicht eingerichtet.");
        var download = await retrieval.ConnectAsync(cancellationToken);
        var loaded = await archiveCache.GetAsync(file.Id, file.Sha256, LimitBytes, (target, ct) => download(file.Id, target, ct), cancellationToken);
        return (loaded, OriginalSource.Archive);
    }

    /// <summary>
    /// Fehlende Vorschaustufen (thumb, display) einer ausgelagerten Datei aus dem Original neu erzeugen. <c>false</c>, wenn
    /// das Bild nicht lesbar ist.
    /// </summary>
    public async Task<bool> EnsureVariantsAsync(FileRecord file, CancellationToken cancellationToken)
    {
        var missing = VariantWorker.KeptWhenArchived.Where(size => !File.Exists(storage.VariantPath(file.Id, size.Name))).ToList();
        if (missing.Count == 0)
        {
            return true;
        }

        var (path, _) = await LocateAsync(file, cancellationToken);
        try
        {
            await VariantWorker.RenderAsync(storage, file.Id, path, missing, cancellationToken);
            return true;
        }
        catch (VipsException)
        {
            return false;
        }
    }
}
