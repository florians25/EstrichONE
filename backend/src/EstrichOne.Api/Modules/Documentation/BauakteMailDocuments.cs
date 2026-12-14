using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>Dokumente der Bauakte als Mailanhang: gespeicherte Dokumente (neueste Fassung) und frisch erzeugte Berichte.</summary>
internal sealed class BauakteMailDocuments(
    EstrichOneDbContext db, IBauakteAccess access, FileService files, OriginalFiles originals, BauakteReportBuilder reports,
    IGeneratedDocuments generated, ICurrentUser currentUser) : IBauakteMailDocuments
{
    public const string BauakteReport = "report:bauakte";
    public const string DiaryReport = "report:diary";
    private const int ReportPhotos = 24;

    private static readonly Dictionary<string, string> FolderGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Anlage"] = "Protokolle", ["Abnahmen"] = "Protokolle", ["Berichte"] = "Berichte", ["Schreiben"] = "Schreiben",
    };

    public async Task<IReadOnlyList<MailableDocument>> ListAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return [];
        }

        var list = new List<MailableDocument> { new(BauakteReport, "Bauakte als PDF (aktueller Stand, mit Fotos)", "Neu erzeugen", null, null) };
        if (await db.Set<DiaryEntry>().AnyAsync(d => d.BauakteId == bauakteId, cancellationToken))
        {
            list.Add(new MailableDocument(DiaryReport, "Bautagebuch-Bericht (aktueller Stand)", "Neu erzeugen", null, null));
        }

        var stored = await db.Set<FileRecord>().AsNoTracking()
            .Where(f => f.BauakteId == bauakteId && f.Kind == FileKind.Document && f.State == FileState.Stored
                && !db.Set<FileRecord>().Any(n => n.PreviousVersionId == f.Id))
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new { f.Id, f.OriginalName, f.Folder, f.Category, f.SizeBytes, f.CreatedAt })
            .Take(500).ToListAsync(cancellationToken);
        list.AddRange(stored.Select(f => new MailableDocument($"file:{f.Id}", f.OriginalName,
            f.Folder is { } folder ? FolderGroups.GetValueOrDefault(folder, folder) : f.Category == "protocol" ? "Protokolle" : "Dokumente",
            f.SizeBytes, f.CreatedAt)));
        return list;
    }

    public async Task<IReadOnlyList<MailAttachment>?> LoadAsync(Guid bauakteId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return null;
        }

        var result = new List<MailAttachment>();
        foreach (var key in keys.Distinct(StringComparer.Ordinal))
        {
            if (key == BauakteReport || key == DiaryReport)
            {
                var diary = key == DiaryReport;
                var parts = diary ? new HashSet<string>(["uebersicht", "tagebuch"], StringComparer.OrdinalIgnoreCase) : BauakteReportBuilder.AllParts;
                var report = await reports.BuildAsync(bauakteId, parts, diary ? 0 : ReportPhotos, cancellationToken);
                if (report is null)
                {
                    return null;
                }

                var name = diary ? "Bautagebuch-Bericht.pdf" : "Bauaktenbericht.pdf";
                await generated.StoreAsync(bauakteId, currentUser.UserId, name, report.Value.Pdf, "protocol", "Berichte",
                    diary ? "Bautagebuch-Bericht (per E-Mail gesendet)" : "Bauakte als PDF (per E-Mail gesendet)", cancellationToken);
                result.Add(new MailAttachment(diary ? "Bautagebuch.pdf" : report.Value.FileName, "application/pdf", report.Value.Pdf));
                continue;
            }

            if (!key.StartsWith("file:", StringComparison.Ordinal) || !Guid.TryParse(key[5..], out var fileId))
            {
                return null;
            }

            var file = await files.FindReadableAsync(fileId, cancellationToken);
            if (file is not { State: FileState.Stored, StorageKey: not null } || file.BauakteId != bauakteId || file.Kind != FileKind.Document)
            {
                return null;
            }

            var (path, _) = await originals.LocateAsync(file, cancellationToken);
            var contentType = file.DetectedContentType is { } detected && detected != "application/zip" ? detected : "application/octet-stream";
            result.Add(new MailAttachment(file.OriginalName, contentType, await File.ReadAllBytesAsync(path, cancellationToken)));
        }

        return result;
    }
}
