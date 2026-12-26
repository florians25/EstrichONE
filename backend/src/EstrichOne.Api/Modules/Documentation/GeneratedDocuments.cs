using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Documentation;

internal sealed class GeneratedDocuments(FileService files, IAuditLog audit, TimeProvider clock, EstrichOneDbContext db, System.Threading.Channels.Channel<Guid> variants,
    OriginalFiles originals, LocalFileStorage storage, OffloadService offload)
    : IGeneratedDocuments
{
    public async Task<Guid> StoreAsync(Guid bauakteId, Guid uploadedBy, string fileName, byte[] pdf, string category, string? folder, string? caption,
        CancellationToken cancellationToken)
    {
        var name = string.Join("-", fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        var file = await files.StoreGeneratedAsync(bauakteId, uploadedBy, name, "application/pdf", pdf, category, folder, caption, clock.GetUtcNow(), cancellationToken);
        audit.Record("bauakte.file_added", uploadedBy, "bauakte", bauakteId.ToString(), new Dictionary<string, string?> { ["kind"] = "Document", ["generated"] = "true" });
        return file.Id;
    }

    public async Task<Guid> StoreLooseAsync(Guid uploadedBy, string fileName, byte[] pdf, CancellationToken cancellationToken)
    {
        var name = string.Join("-", fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        var file = await files.StoreGeneratedAsync(null, uploadedBy, name, "application/pdf", pdf, null, null, null, clock.GetUtcNow(), cancellationToken);
        return file.Id;
    }

    public async Task<Guid> StoreAttachmentAsync(Guid bauakteId, Guid uploadedBy, string fileName, string contentType, byte[] content, bool photo,
        string? caption, CancellationToken cancellationToken, string? folder = null)
    {
        var name = string.Join("-", fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        var file = await files.StoreGeneratedAsync(bauakteId, uploadedBy, name.Length == 0 ? "Anhang" : name, contentType, content,
            photo ? null : folder is null ? "chat" : "other", photo ? null : folder, caption, clock.GetUtcNow(), cancellationToken, photo ? FileKind.Photo : FileKind.Document);
        audit.Record("bauakte.file_added", uploadedBy, "bauakte", bauakteId.ToString(),
            new Dictionary<string, string?> { ["kind"] = file.Kind.ToString(), ["source"] = folder is null ? "chat" : "customer_portal" });
        await db.SaveChangesAsync(cancellationToken);
        if (file.Variants == VariantState.Pending)
        {
            variants.Writer.TryWrite(file.Id);
        }

        return file.Id;
    }

    public async Task<Guid?> StoreLooseAttachmentAsync(Guid uploadedBy, string fileName, byte[] content, CancellationToken cancellationToken)
    {
        var detected = ContentSniffer.Detect(content);
        if (detected is not ("image/jpeg" or "image/png" or "image/webp" or "image/heic" or "application/pdf"))
        {
            return null;
        }

        // Endung passend zum erkannten Inhalt, damit eine Datei nicht als etwas anderes gespeichert wird.
        var extension = detected switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", "image/heic" => ".heic", _ => ".pdf" };
        var name = string.Concat(Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]).Where(c => !char.IsControl(c) && !"<>:\"|?*".Contains(c, StringComparison.Ordinal))).Trim();
        name = name.Length == 0 ? "Datei" : name.Length > 120 ? name[..120] : name;
        var kind = detected == "application/pdf" ? FileKind.Document : FileKind.Photo;
        var file = await files.StoreGeneratedAsync(null, uploadedBy, name + extension, detected, content, null, null, null, clock.GetUtcNow(), cancellationToken, kind);
        return file.Id;
    }

    public async Task RemoveLooseAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var file in await db.Set<FileRecord>().Where(f => fileIds.Contains(f.Id) && f.BauakteId == null).ToListAsync(cancellationToken))
        {
            file.Delete(now);
        }
    }

    public async Task EraseLooseAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken)
    {
        var records = await db.Set<FileRecord>().IgnoreQueryFilters().AsNoTracking().Where(f => fileIds.Contains(f.Id) && f.BauakteId == null)
            .Select(f => new { f.Id, f.StorageKey }).ToListAsync(cancellationToken);
        var ids = records.Select(f => f.Id).ToList();
        await db.Set<FileRecord>().IgnoreQueryFilters().Where(f => f.PreviousVersionId != null && ids.Contains(f.PreviousVersionId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(f => f.PreviousVersionId, (Guid?)null), cancellationToken);
        await db.Set<FileRecord>().IgnoreQueryFilters().Where(f => ids.Contains(f.Id)).ExecuteDeleteAsync(cancellationToken);
        foreach (var record in records)
        {
            foreach (var size in VariantWorker.Sizes)
            {
                Discard(storage.VariantPath(record.Id, size.Name));
            }

            // Dubletten teilen sich die Ablage: das Original bleibt, solange eine andere Datei es benutzt.
            if (record.StorageKey is { } key && !await db.Set<FileRecord>().IgnoreQueryFilters().AnyAsync(f => f.StorageKey == key, cancellationToken))
            {
                Discard(storage.PathOf(key));
                await offload.DiscardAsync(key, cancellationToken);
            }
        }
    }

    /// <summary>Fehlt schon der Ordner, würde File.Delete einen Fehler melden.</summary>
    private static void Discard(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public async Task<bool> CopyLooseToBauakteAsync(Guid fileId, Guid bauakteId, Guid uploadedBy, string? caption, CancellationToken cancellationToken)
    {
        var file = await db.Set<FileRecord>().AsNoTracking()
            .SingleOrDefaultAsync(f => f.Id == fileId && f.BauakteId == null && f.State == FileState.Stored, cancellationToken);
        if (file?.StorageKey is null)
        {
            return false;
        }

        string path;
        try
        {
            (path, _) = await originals.LocateAsync(file, cancellationToken);
        }
        catch (Exception exception) when (exception is OffloadUnavailableException or ArchiveUnavailableException)
        {
            return false;
        }

        if (!File.Exists(path))
        {
            return false;
        }

        var content = await File.ReadAllBytesAsync(path, cancellationToken);
        var copy = await files.StoreGeneratedAsync(bauakteId, uploadedBy, file.OriginalName, file.DetectedContentType ?? file.ContentType, content, null, null, caption,
            clock.GetUtcNow(), cancellationToken, file.Kind);
        audit.Record("bauakte.file_added", uploadedBy, "bauakte", bauakteId.ToString(),
            new Dictionary<string, string?> { ["kind"] = copy.Kind.ToString(), ["source"] = "inquiry" });
        await db.SaveChangesAsync(cancellationToken);
        if (copy.Variants == VariantState.Pending)
        {
            variants.Writer.TryWrite(copy.Id);
        }

        return true;
    }
}
