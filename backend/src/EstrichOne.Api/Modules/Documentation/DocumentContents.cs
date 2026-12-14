using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Documentation.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Documentation;

internal sealed class DocumentContents(EstrichOneDbContext db, OriginalFiles originals) : IDocumentContents
{
    public async Task<DocumentContent?> ReadAsync(Guid bauakteId, Guid fileId, long maxBytes, CancellationToken cancellationToken)
    {
        var file = await db.Set<FileRecord>().AsNoTracking()
            .SingleOrDefaultAsync(f => f.Id == fileId && f.BauakteId == bauakteId && f.State == FileState.Stored && f.Kind == FileKind.Document, cancellationToken);
        if (file?.StorageKey is null || file.SizeBytes > maxBytes)
        {
            return null;
        }

        string path;
        try
        {
            (path, _) = await originals.LocateAsync(file, cancellationToken);
        }
        catch (Exception exception) when (exception is OffloadUnavailableException or ArchiveUnavailableException)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }

        var info = new FileInfo(path);
        if (!info.Exists || info.Length > maxBytes)
        {
            return null;
        }

        var content = await File.ReadAllBytesAsync(path, cancellationToken);
        var superseded = await db.Set<FileRecord>().AnyAsync(f => f.PreviousVersionId == fileId, cancellationToken);
        return new DocumentContent(file.Id, bauakteId, file.OriginalName, file.DetectedContentType ?? file.ContentType, file.Category, file.Folder, content,
            superseded);
    }
}
