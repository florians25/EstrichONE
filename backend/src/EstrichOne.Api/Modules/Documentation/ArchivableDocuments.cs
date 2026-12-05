using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Documentation.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Documentation;

internal sealed partial class ArchivableDocuments(EstrichOneDbContext db, LocalFileStorage storage, System.Threading.Channels.Channel<Guid> variants,
    OffloadService offload, TimeProvider clock, ILogger<ArchivableDocuments> logger)
    : IArchivableDocuments
{
    public IQueryable<ArchivableDocument> Query() =>
        db.Set<FileRecord>().AsNoTracking()
            .Where(file => file.State == FileState.Stored && file.DeletedAt == null && file.StorageKey != null)
            .Select(file => new ArchivableDocument
            {
                FileId = file.Id,
                BauakteId = file.BauakteId,
                Kind = file.Kind == FileKind.Document ? "document" : file.Kind == FileKind.Photo ? "photo" : "video",
                Category = file.Category,
                OriginalName = file.OriginalName,
                ContentType = file.DetectedContentType ?? file.ContentType,
                SizeBytes = file.SizeBytes,
                Sha256 = file.Sha256,
                CreatedAt = file.CreatedAt,
                ApprovedAt = db.Set<FileApproval>()
                    .Where(approval => approval.FileId == file.Id && approval.Status == ApprovalStatus.Approved)
                    .Max(approval => approval.DecidedAt),
            });

    public async Task<Stream?> OpenAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var key = await db.Set<FileRecord>().AsNoTracking()
            .Where(file => file.Id == fileId && file.State == FileState.Stored && file.DeletedAt == null)
            .Select(file => file.StorageKey).FirstOrDefaultAsync(cancellationToken);
        // Ausgelagert: vom Storage holen (geprüft). Nicht erreichbar → null, die Archivierung versucht es später erneut.
        string? path;
        try
        {
            path = key is null ? null : await offload.OriginalPathAsync(key, cancellationToken);
        }
        catch (OffloadUnavailableException)
        {
            path = null;
        }

        return path is not null && File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;
    }

    private Task<FileRecord?> RecordAsync(Guid fileId, CancellationToken cancellationToken) =>
        db.Set<FileRecord>().SingleOrDefaultAsync(file => file.Id == fileId && file.State == FileState.Stored, cancellationToken);

    public async Task<bool> HasContentAsync(Guid fileId, CancellationToken cancellationToken) =>
        await RecordAsync(fileId, cancellationToken) is { StorageKey: { } key }
        && (File.Exists(storage.PathOf(key)) || await offload.IsOffloadedAsync(key, cancellationToken));

    public async Task EvictAsync(Guid fileId, CancellationToken cancellationToken)
    {
        if (await RecordAsync(fileId, cancellationToken) is not { StorageKey: { } key } file)
        {
            return;
        }

        // Vorschauen (thumb, display) bleiben im Produktivsystem, damit Listen und Galerien in Web und Apps sofort Bilder
        // zeigen. Fehlen sie noch (Erzeugung ausstehend), jetzt aus dem Original erzeugen, solange es noch lokal liegt.
        if (file.Variants is VariantState.Ready or VariantState.Pending)
        {
            var missing = VariantWorker.KeptWhenArchived.Where(size => !File.Exists(storage.VariantPath(fileId, size.Name))).ToList();
            string? source = null;
            try
            {
                source = missing.Count == 0 ? null : await offload.OriginalPathAsync(key, cancellationToken);
            }
            catch (OffloadUnavailableException)
            {
                // Storage nicht erreichbar: Vorschau entsteht später bei Bedarf aus dem Original im Archiv.
            }

            if (source is not null && File.Exists(source))
            {
                try
                {
                    await VariantWorker.RenderAsync(storage, fileId, source, missing, cancellationToken);
                    file.SetVariants(VariantState.Ready);
                }
                catch (NetVips.VipsException exception)
                {
                    LogPreviewFailed(logger, fileId, exception.Message);
                }
            }
        }

        // Dubletten teilen sich die Ablage: das Original nur löschen, wenn keine andere Datei es benutzt. Die große Stufe
        // (2560 px) geht mit, die Großansicht nimmt dann „display“.
        var shared = await db.Set<FileRecord>().IgnoreQueryFilters().AnyAsync(f => f.StorageKey == key && f.Id != fileId, cancellationToken);
        var paths = VariantWorker.Sizes.Where(size => VariantWorker.KeptWhenArchived.All(kept => kept.Name != size.Name))
            .Select(size => storage.VariantPath(fileId, size.Name));
        foreach (var path in shared ? paths : paths.Prepend(storage.PathOf(key)))
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        if (!shared)
        {
            await offload.DiscardAsync(key, cancellationToken); // auch eine ausgelagerte Kopie aufgeben
        }

        // Kennzeichen „archiviert“ für Listen und Apps (über die Synchronisation). Gleichzeitige Änderungen: neu lesen.
        var variantState = file.Variants;
        for (var attempt = 1; ; attempt++)
        {
            if (!shared)
            {
                file.SetContentArchived(clock.GetUtcNow());
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException) when (attempt < 5)
            {
                await db.Entry(file).ReloadAsync(cancellationToken);
                if (variantState == VariantState.Ready)
                {
                    file.SetVariants(VariantState.Ready);
                }
            }
        }
    }

    public async Task<bool> RestoreAsync(Guid fileId, Stream content, CancellationToken cancellationToken)
    {
        if (await RecordAsync(fileId, cancellationToken) is not { StorageKey: { } key } file)
        {
            return false;
        }

        var path = storage.PathOf(key);
        var temp = path + ".restore";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string sha;
        await using (var target = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        using (var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            sha = Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        if (sha != file.Sha256)
        {
            File.Delete(temp);
            return false;
        }

        File.Move(temp, path, overwrite: true);
        await offload.LocalRestoredAsync(key, cancellationToken);
        file.SetContentArchived(null);
        if (file.Variants != VariantState.NotApplicable)
        {
            file.SetVariants(VariantState.Pending);
            await db.SaveChangesAsync(cancellationToken);
            await variants.Writer.WriteAsync(fileId, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vorschau vor dem Auslagern von {FileId} nicht erzeugbar: {Reason}")]
    private static partial void LogPreviewFailed(ILogger logger, Guid fileId, string reason);
}
