using System.Security.Cryptography;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>Dateien für das Subunternehmerportal (Freigabe prüft das Modul Subunternehmer).</summary>
internal sealed class PortalFiles(
    EstrichOneDbContext db, FileService files, LocalFileStorage storage, OriginalFiles originals, ICurrentUser currentUser,
    IOptions<FileStorageSettings> settings, TimeProvider clock) : IPortalFiles
{
    public async Task<IReadOnlyList<PortalFileInfo>> ListAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        var list = await db.Set<FileRecord>().AsNoTracking()
            .Where(f => f.BauakteId == bauakteId && f.State == FileState.Stored)
            .OrderByDescending(f => f.CapturedAt ?? f.CreatedAt)
            .ToListAsync(cancellationToken);
        var superseded = list.Where(f => f.PreviousVersionId is not null).Select(f => f.PreviousVersionId!.Value).ToHashSet();
        return list.Where(f => !superseded.Contains(f.Id)).Select(ToInfo).ToList();
    }

    public async Task<PortalFileContent?> ContentAsync(Guid bauakteId, Guid fileId, string variant, CancellationToken cancellationToken)
    {
        var file = await db.Set<FileRecord>().AsNoTracking()
            .SingleOrDefaultAsync(f => f.Id == fileId && f.BauakteId == bauakteId && f.State == FileState.Stored, cancellationToken);
        if (file?.StorageKey is null)
        {
            return null;
        }

        if (variant is "thumb" or "display")
        {
            if (file.Variants == VariantState.Ready)
            {
                return new PortalFileContent(storage.VariantPath(file.Id, variant), "image/webp", null, true);
            }

            if (file.Variants != VariantState.Failed)
            {
                return null;
            }
        }

        var contentType = file.DetectedContentType switch
        {
            "application/zip" or null => "application/octet-stream",
            { } detected => detected,
        };
        var inline = contentType.StartsWith("image/", StringComparison.Ordinal) || contentType.StartsWith("video/", StringComparison.Ordinal)
            || contentType == "application/pdf";
        string path;
        try
        {
            (path, _) = await originals.LocateAsync(file, cancellationToken);
        }
        catch (Exception exception) when (exception is OffloadUnavailableException or ArchiveUnavailableException)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }

        return new PortalFileContent(path, contentType, file.OriginalName, inline);
    }

    public async Task<PortalUploadResult> StoreAsync(Guid bauakteId, string kind, string originalName, string contentType, Stream content,
        string? caption, string? folder, CancellationToken cancellationToken)
    {
        var fileKind = kind switch
        {
            "photo" => FileKind.Photo,
            "document" => FileKind.Document,
            _ => (FileKind?)null,
        };
        if (fileKind is null)
        {
            return new PortalUploadResult(null, "VALIDATION_FAILED", "Erlaubt sind Fotos und Dokumente.");
        }

        var name = Path.GetFileName((originalName ?? string.Empty).Trim());
        if (name.Length is 0 or > 255)
        {
            return new PortalUploadResult(null, "VALIDATION_FAILED", "Bitte einen Dateinamen mit höchstens 255 Zeichen angeben.");
        }

        // Erst vollständig annehmen (mit Größengrenze), dann wie ein Upload der Apps prüfen und ablegen.
        var max = settings.Value.MaxBytesFor(fileKind.Value);
        var temp = Path.Combine(Path.GetTempPath(), $"eo-portal-{Guid.NewGuid():N}");
        try
        {
            long size;
            await using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    if (target.Length + read > max)
                    {
                        return new PortalUploadResult(null, "FILE_TOO_LARGE", "Die Datei ist zu groß.");
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                size = target.Length;
            }

            if (size == 0)
            {
                return new PortalUploadResult(null, "VALIDATION_FAILED", "Die Datei ist leer.");
            }

            string sha;
            await using (var read = File.OpenRead(temp))
            {
                sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(read, cancellationToken));
            }

            var id = Guid.CreateVersion7(clock.GetUtcNow());
            var record = FileRecord.Announce(id, bauakteId, fileKind.Value, name, string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType[..Math.Min(contentType.Length, 100)],
                size, sha, currentUser.UserId, clock.GetUtcNow());
            record.Describe(string.IsNullOrWhiteSpace(caption) ? null : caption.Trim()[..Math.Min(caption.Trim().Length, 500)]);
            if (fileKind == FileKind.Document)
            {
                record.Categorize("other");
                record.MoveTo(folder);
            }

            db.Add(record);
            await db.SaveChangesAsync(cancellationToken);

            FileFailure? failure;
            FileRecord? stored;
            await using (var upload = File.OpenRead(temp))
            {
                (stored, _, failure) = await files.UploadAsync(id, upload, null, cancellationToken);
            }

            if (failure is not null || stored is null)
            {
                // Abgelehnter Inhalt: Datensatz wieder entfernen, es bleibt keine halbe Datei in der Bauakte.
                await db.Set<FileRecord>().IgnoreQueryFilters().Where(f => f.Id == id).ExecuteDeleteAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return failure switch
                {
                    FileFailure.TypeNotAllowed => new PortalUploadResult(null, "FILE_TYPE_NOT_ALLOWED", "Dieser Dateityp ist nicht erlaubt."),
                    FileFailure.ImageTooLarge => new PortalUploadResult(null, "IMAGE_TOO_LARGE", "Das Bild ist zu groß."),
                    FileFailure.TooLarge => new PortalUploadResult(null, "FILE_TOO_LARGE", "Die Datei ist zu groß."),
                    _ => new PortalUploadResult(null, "UPLOAD_FAILED", "Die Datei konnte nicht gespeichert werden. Bitte erneut versuchen."),
                };
            }

            return new PortalUploadResult(ToInfo(stored), null, null);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static PortalFileInfo ToInfo(FileRecord f) => new(f.Id, f.BauakteId!.Value, f.Kind switch
    {
        FileKind.Photo => "photo",
        FileKind.Video => "video",
        _ => "document",
    }, f.OriginalName, f.DetectedContentType ?? f.ContentType, f.SizeBytes, f.Caption, f.Category, f.Folder, f.CapturedAt, f.CreatedAt,
        f.UploadedByUserId, f.PreviousVersionId, f.Variants == VariantState.Ready);
}
