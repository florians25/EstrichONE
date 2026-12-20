using EstrichOne.Api.Modules.Organization.Exports;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Http;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Work.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>
/// Ankündigung einer Datei (Schritt 1). Der Client erzeugt die ID und berechnet SHA-256 vorab – auch offline.
/// Fotos lädt die iOS-App als JPEG hoch (HEIC-Varianten sind serverseitig nicht garantiert).
/// </summary>
public sealed record AnnounceFileRequest(
    [property: Required] Guid Id,
    Guid? BauakteId,
    FileKind Kind,
    [property: Required, MaxLength(255)] string OriginalName,
    [property: Required, MaxLength(100)] string ContentType,
    [property: Range(1, long.MaxValue)] long SizeBytes,
    [property: Required, StringLength(64, MinimumLength = 64)] string Sha256,
    DateTimeOffset? CapturedAt = null,
    [property: Range(-90, 90)] double? Latitude = null,
    [property: Range(-180, 180)] double? Longitude = null,
    [property: MaxLength(500)] string? Caption = null,
    [property: MaxLength(30)] string? Category = null,
    [property: MaxLength(FileRecord.MaxFolderLength)] string? Folder = null,
    Guid? PreviousVersionId = null,
    [property: Range(0, FileRecord.MaxDurationSeconds)] double? DurationSeconds = null);

/// <summary>
/// Alle Angaben einer Datei im Büro ändern: Name, Beschriftung, Ablage (Dokumentart und Unterordner) und Bezug
/// zu Raum oder Aufgabe/Mangel derselben Bauakte. Der Inhalt bleibt unverändert.
/// </summary>
public sealed record UpdateFileDetailsRequest(
    [property: Required, MaxLength(255)] string OriginalName,
    [property: MaxLength(500)] string? Caption,
    [property: MaxLength(30)] string? Category,
    [property: MaxLength(FileRecord.MaxFolderLength)] string? Folder,
    Guid? RoomId,
    Guid? WorkItemId);

/// <summary>Beschriftung und Dokumentart nachträglich ändern.</summary>
public sealed record UpdateFileRequest([property: MaxLength(500)] string? Caption, [property: MaxLength(30)] string? Category);

/// <summary>
/// Datei mit Metadaten. <c>Archived</c>: Das Original liegt nur auf dem Archivserver (Akte ausgelagert). Vorschauen kommen
/// wie gewohnt sofort, das Original holt der Server beim Öffnen vom Archivserver (503 ARCHIVE_UNAVAILABLE, wenn er nicht erreichbar ist).
/// </summary>
public sealed record FileResponse(
    Guid Id, Guid? BauakteId, FileKind Kind, FileState State, VariantState Variants, string OriginalName, string ContentType,
    long SizeBytes, string Sha256, string? Caption, DateTimeOffset? CapturedAt, double? Latitude, double? Longitude,
    Guid UploadedByUserId, DateTimeOffset CreatedAt, long Version, string? Category = null, string? Folder = null,
    Guid? RoomId = null, Guid? WorkItemId = null, Guid? PreviousVersionId = null, bool Archived = false, int? DurationSeconds = null);

public sealed record UploadStatus(Guid Id, long ReceivedBytes, long SizeBytes, FileState State);

internal static class FileEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var files = api.MapGroup("/files").WithTags("Dateien");

        files.MapPost("/", AnnounceAsync).WithName("AnnounceFile").ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary("Datei ankündigen (Metadaten + SHA-256); idempotent über die ID")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .RequirePermission(Permissions.FilesUpload);

        files.MapPut("/{id:guid}/content", UploadAsync).WithName("UploadFileContent")
            .WithSummary("Inhalt hochladen – ganz oder ab Position (Content-Range: bytes start-ende/gesamt)")
            .Accepts<Stream>("application/octet-stream")
            .Produces<UploadStatus>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithMetadata(new DisableRequestSizeLimitAttribute())
            .RequirePermission(Permissions.FilesUpload);

        files.MapGet("/{id:guid}/upload-status", GetUploadStatusAsync).WithName("GetUploadStatus")
            .WithSummary("Bereits empfangene Bytes (zum Fortsetzen nach Abbruch)")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.FilesUpload);

        // Lesen: Die Prüfung je Datei (FindReadableAsync) entscheidet – Bauakte, eigene Datei oder Ticketanhang.
        files.MapGet("/{id:guid}", GetAsync).WithName("GetFile")
            .ProducesProblem(StatusCodes.Status404NotFound);

        files.MapGet("/{id:guid}/content", DownloadAsync).WithName("DownloadFile")
            .WithSummary("Inhalt (variant = original | large (2560 px) | display (1280 px) | thumb (320 px)); unterstützt Range für Videos")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);

        files.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateFile").ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary("Beschriftung und Dokumentart ändern")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.FilesUpload);

        files.MapPut("/{id:guid}/details", UpdateDetailsAsync).WithName("UpdateFileDetails").ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary("Name, Beschriftung, Ablage (Dokumentart, Unterordner) und Bezug zu Raum oder Mangel ändern")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.FilesUpload);

        files.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteFile").ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.FilesDelete);

        api.MapGet("/bauakten/{bauakteId:guid}/files", ListForBauakteAsync).WithName("ListBauakteFiles")
            .WithTags("Dateien")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.BauaktenRead);

        api.MapGet("/bauakten/{bauakteId:guid}/files/archive", ArchiveAsync).WithName("DownloadBauakteFilesArchive")
            .WithTags("Dateien")
            .WithSummary("Ausgewählte Dateien der Bauakte als ZIP-Archiv (ids = kommagetrennte IDs)")
            .Produces(StatusCodes.Status200OK, contentType: "application/zip")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.BauaktenRead);
    }

    private static async Task<Results<Created<FileResponse>, Ok<FileResponse>, ProblemHttpResult>> AnnounceAsync(
        AnnounceFileRequest request, FileService service, EstrichOneDbContext db, IValueLists valueLists, CancellationToken cancellationToken)
    {
        if (request.Category is { } category && !await DocumentCategories.IsKnownAsync(category, valueLists, cancellationToken))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Unbekannte Dokumentart.");
        }

        FileRecord? previous = null;
        if (request.PreviousVersionId is { } previousId)
        {
            previous = await db.Set<FileRecord>().AsNoTracking().SingleOrDefaultAsync(f => f.Id == previousId, cancellationToken);
            if (previous is null || previous.BauakteId is null || previous.BauakteId != request.BauakteId
                || previous.Kind != FileKind.Document || request.Kind != FileKind.Document)
            {
                return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED",
                    "Eine neue Fassung muss ein Dokument derselben Bauakte ersetzen.");
            }
        }

        var (file, created, failure) = await service.AnnounceAsync(request.Id, request.BauakteId, request.Kind, request.OriginalName,
            request.ContentType, request.SizeBytes, request.Sha256, request.CapturedAt, request.Latitude, request.Longitude,
            request.Caption, cancellationToken);
        if (failure is not null)
        {
            return ProblemFor(failure.Value);
        }

        if (created && request.DurationSeconds is not null)
        {
            file!.SetDuration(request.DurationSeconds);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (created && (request.Category is not null || request.Folder is not null || previous is not null))
        {
            if (previous is not null)
            {
                file!.Supersede(previous.Id);
                file.Categorize(request.Category ?? previous.Category);
                file.MoveTo(request.Folder ?? previous.Folder);
            }
            else
            {
                file!.Categorize(file.Kind == FileKind.Document ? request.Category : null);
                file.MoveTo(request.Folder);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return created ? TypedResults.Created($"/api/v1/files/{file!.Id}", ToResponse(file)) : TypedResults.Ok(ToResponse(file!));
    }

    private static async Task<Results<Ok<FileResponse>, ProblemHttpResult>> UpdateAsync(
        Guid id, UpdateFileRequest request, FileService service, EstrichOneDbContext db, IValueLists valueLists, CancellationToken cancellationToken)
    {
        if (await service.FindReadableAsync(id, cancellationToken) is not { } readable)
        {
            return ProblemFor(FileFailure.NotFound);
        }

        if (!await service.CanWriteAsync(readable, cancellationToken))
        {
            return ProblemFor(FileFailure.BauakteNotAssigned);
        }

        if (request.Category is { } category && !await DocumentCategories.IsKnownAsync(category, valueLists, cancellationToken))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Unbekannte Dokumentart.");
        }

        var file = await db.Set<FileRecord>().SingleAsync(f => f.Id == id, cancellationToken);
        for (var attempt = 1; ; attempt++)
        {
            file.Describe(string.IsNullOrWhiteSpace(request.Caption) ? null : request.Caption.Trim());
            file.Categorize(file.Kind == FileKind.Document ? request.Category : null);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return TypedResults.Ok(ToResponse(file));
            }
            catch (DbUpdateConcurrencyException) when (attempt < 5)
            {
                await db.Entry(file).ReloadAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Problem(StatusCodes.Status409Conflict, "VERSION_CONFLICT", "Die Datei wurde gerade geändert. Bitte erneut versuchen.");
            }
        }
    }

    private static async Task<Results<Ok<FileResponse>, ProblemHttpResult>> UpdateDetailsAsync(
        Guid id, UpdateFileDetailsRequest request, FileService service, EstrichOneDbContext db, IBauakteRooms rooms,
        IWorkItemReferences workItems, IValueLists valueLists, CancellationToken cancellationToken)
    {
        if (await service.FindReadableAsync(id, cancellationToken) is not { } readable)
        {
            return ProblemFor(FileFailure.NotFound);
        }

        if (!await service.CanWriteAsync(readable, cancellationToken))
        {
            return ProblemFor(FileFailure.BauakteNotAssigned);
        }

        if (request.Category is { } category && !await DocumentCategories.IsKnownAsync(category, valueLists, cancellationToken))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Unbekannte Dokumentart.");
        }

        var file = await db.Set<FileRecord>().SingleAsync(f => f.Id == id, cancellationToken);
        if ((request.RoomId is not null || request.WorkItemId is not null) && file.BauakteId is null)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Nur Dateien einer Bauakte können zugeordnet werden.");
        }

        if (request.RoomId is { } roomId && !await rooms.BelongsToAsync(file.BauakteId!.Value, roomId, cancellationToken))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Der Raum gehört nicht zu dieser Bauakte.");
        }

        if (request.WorkItemId is { } workItemId && !await workItems.BelongsToAsync(file.BauakteId!.Value, workItemId, cancellationToken))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Die Aufgabe gehört nicht zu dieser Bauakte.");
        }

        // Die Vorschaubild-Erzeugung kann die Datei gleichzeitig speichern (Versionskonflikt): neu lesen und erneut anwenden.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                file.Rename(request.OriginalName);
                file.Describe(string.IsNullOrWhiteSpace(request.Caption) ? null : request.Caption.Trim());
                file.Categorize(file.Kind == FileKind.Document ? request.Category : null);
                file.MoveTo(request.Folder);
            }
            catch (ArgumentException exception)
            {
                return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", exception.Message);
            }

            file.Link(request.RoomId, request.WorkItemId);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateConcurrencyException) when (attempt < 5)
            {
                await db.Entry(file).ReloadAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Problem(StatusCodes.Status409Conflict, "VERSION_CONFLICT", "Die Datei wurde gerade geändert. Bitte erneut versuchen.");
            }
        }

        return TypedResults.Ok(ToResponse(file));
    }

    /// <summary>
    /// ZIP der Originale (Massendownload). Erst in eine temporäre Datei, dann ausgeliefert – Kestrel erlaubt kein
    /// synchrones Schreiben in die Antwort, ZipArchive schreibt synchron.
    /// </summary>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> ArchiveAsync(
        Guid bauakteId, [FromQuery] string ids, EstrichOneDbContext db, IBauakteAccess access, OriginalFiles originals,
        IUserPermissions permissions, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "BAUAKTE_NOT_FOUND", "Bauakte nicht gefunden");
        }

        var wanted = (ids ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => Guid.TryParse(value, out var parsed) ? parsed : Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0 || wanted.Count > 500 || wanted.Contains(Guid.Empty))
        {
            return Problem(StatusCodes.Status400BadRequest, "BAD_REQUEST", "Bitte 1 bis 500 gültige Datei-IDs angeben.");
        }

        var files = await (await VisibleKindsAsync(db.Set<FileRecord>().AsNoTracking(), permissions, currentUser, cancellationToken))
            .Where(f => f.BauakteId == bauakteId && wanted.Contains(f.Id) && f.State == FileState.Stored && f.StorageKey != null)
            .OrderBy(f => f.CapturedAt ?? f.CreatedAt).ToListAsync(cancellationToken);
        if (files.Count == 0)
        {
            return ProblemFor(FileFailure.NotFound);
        }

        // Ausgelagerte Originale vorab vom Storage bzw. Archivserver holen: Ist er nicht erreichbar, klare Meldung statt eines halben ZIP.
        var paths = new Dictionary<Guid, string>();
        try
        {
            foreach (var file in files)
            {
                paths[file.Id] = (await originals.LocateAsync(file, cancellationToken)).Path;
            }
        }
        catch (OffloadUnavailableException exception)
        {
            return OffloadProblem(exception);
        }
        catch (Exports.ArchiveUnavailableException exception)
        {
            return ArchiveProblem(exception);
        }

        var temp = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920,
            FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        using (var zip = new System.IO.Compression.ZipArchive(temp, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var entry = zip.CreateEntry(UniqueName(file, used), System.IO.Compression.CompressionLevel.Fastest);
                entry.LastWriteTime = file.CapturedAt ?? file.CreatedAt;
                await using var target = entry.Open();
                await using var content = File.OpenRead(paths[file.Id]);
                await content.CopyToAsync(target, cancellationToken);
            }
        }

        temp.Position = 0;
        return TypedResults.File(temp, "application/zip", $"Bauakte-Dateien-{DateTime.UtcNow:yyyyMMdd-HHmm}.zip");
    }

    /// <summary>Ordner und Dateiname im Archiv, doppelte Namen mit Zähler.</summary>
    internal static string UniqueName(FileRecord file, ISet<string> used)
    {
        var folder = file.Kind switch
        {
            FileKind.Photo => "Fotos",
            FileKind.Video => "Videos",
            _ => string.Join('/', new[] { "Dokumente", file.Folder }.Where(part => !string.IsNullOrEmpty(part))),
        };
        var name = string.Concat(Path.GetFileName(file.OriginalName).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        var candidate = $"{folder}/{name}";
        for (var counter = 2; !used.Add(candidate); counter++)
        {
            candidate = $"{folder}/{stem} ({counter}){extension}";
        }

        return candidate;
    }

    private static async Task<Results<Ok<FileResponse>, Accepted<UploadStatus>, ProblemHttpResult>> UploadAsync(
        Guid id, HttpRequest request, FileService service, CancellationToken cancellationToken)
    {
        long? offset = null;
        if (request.Headers.ContentRange.Count > 0)
        {
            if (!ContentRangeHeaderValue.TryParse(request.Headers.ContentRange.ToString(), out var range) || range.From is null)
            {
                return Problem(StatusCodes.Status400BadRequest, "INVALID_CONTENT_RANGE", "Content-Range ist ungültig.");
            }

            offset = range.From;
        }

        var (file, received, failure) = await service.UploadAsync(id, request.Body, offset, cancellationToken);
        if (failure == FileFailure.OffsetMismatch)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Falsche Position",
                detail: "Der Upload muss an der gemeldeten Position fortgesetzt werden.",
                extensions: new Dictionary<string, object?> { ["code"] = "OFFSET_MISMATCH", ["receivedBytes"] = received });
        }

        if (failure is not null)
        {
            return ProblemFor(failure.Value);
        }

        return file!.State == FileState.Stored
            ? TypedResults.Ok(ToResponse(file))
            : TypedResults.Accepted($"/api/v1/files/{id}/upload-status", new UploadStatus(id, received, file.SizeBytes, file.State));
    }

    private static async Task<Results<Ok<UploadStatus>, ProblemHttpResult>> GetUploadStatusAsync(
        Guid id, FileService service, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var received = await service.ReceivedBytesAsync(id, cancellationToken);
        if (received is null)
        {
            return ProblemFor(FileFailure.NotFound);
        }

        var file = await db.Set<FileRecord>().AsNoTracking().SingleAsync(f => f.Id == id, cancellationToken);
        return TypedResults.Ok(new UploadStatus(id, received.Value, file.SizeBytes, file.State));
    }

    private static async Task<Results<Ok<FileResponse>, ProblemHttpResult>> GetAsync(Guid id, FileService service, CancellationToken cancellationToken) =>
        await service.FindReadableAsync(id, cancellationToken) is { } file ? TypedResults.Ok(ToResponse(file)) : ProblemFor(FileFailure.NotFound);

    private static async Task<Results<PhysicalFileHttpResult, ProblemHttpResult>> DownloadAsync(
        Guid id, FileService service, LocalFileStorage storage, OriginalFiles originals, HttpContext http, CancellationToken cancellationToken,
        [FromQuery] string variant = "original")
    {
        var file = await service.FindReadableAsync(id, cancellationToken);
        if (file is not { State: FileState.Stored, StorageKey: not null })
        {
            return ProblemFor(FileFailure.NotFound);
        }

        if (variant is "thumb" or "display" or "large")
        {
            switch (file.Variants)
            {
                case VariantState.Ready:
                    // Ältere Dateien haben noch keine Stufe „large“, ausgelagerte Akten behalten nur thumb und display:
                    // dann die größte vorhandene.
                    var path = storage.VariantPath(id, variant);
                    if (variant == "large" && !File.Exists(path))
                    {
                        path = storage.VariantPath(id, "display");
                    }

                    if (!File.Exists(path))
                    {
                        // Vor dieser Version ausgelagerte Akten: Vorschau einmal aus dem Original vom Archivserver erzeugen.
                        try
                        {
                            if (!await originals.EnsureVariantsAsync(file, cancellationToken))
                            {
                                return Problem(StatusCodes.Status404NotFound, "VARIANT_NOT_AVAILABLE", "Für diese Datei gibt es keine Vorschau.");
                            }
                        }
                        catch (OffloadUnavailableException exception)
                        {
                            return OffloadProblem(exception);
                        }
                        catch (Exports.ArchiveUnavailableException exception)
                        {
                            return ArchiveProblem(exception);
                        }

                        path = storage.VariantPath(id, variant == "large" ? "display" : variant);
                    }

                    return TypedResults.PhysicalFile(path, "image/webp", enableRangeProcessing: true);
                case VariantState.Pending:
                    return Problem(StatusCodes.Status404NotFound, "VARIANT_PENDING", "Die Vorschau wird gerade erzeugt.");
                case VariantState.NotApplicable:
                    return Problem(StatusCodes.Status404NotFound, "VARIANT_NOT_AVAILABLE", "Für diesen Dateityp gibt es keine Vorschau.");
                case VariantState.Failed:
                    break; // Original ausliefern
            }
        }
        else if (variant != "original")
        {
            return Problem(StatusCodes.Status400BadRequest, "UNKNOWN_VARIANT", "Erlaubt: original, large, display, thumb.");
        }

        var contentType = file.DetectedContentType switch
        {
            "application/zip" => "application/octet-stream",
            { } detected => detected,
            null => "application/octet-stream",
        };
        var inline = contentType.StartsWith("image/", StringComparison.Ordinal) || contentType.StartsWith("video/", StringComparison.Ordinal)
            || contentType == "application/pdf";
        if (inline)
        {
            // Vorschau im Web (PDF im eingebetteten Rahmen derselben Herkunft), siehe SecurityHeadersMiddleware.
            http.Items[SecurityHeadersMiddleware.AllowSameOriginFramingKey] = true;
        }

        string original;
        OriginalSource source;
        try
        {
            (original, source) = await originals.LocateAsync(file, cancellationToken);
        }
        catch (OffloadUnavailableException exception)
        {
            return OffloadProblem(exception);
        }
        catch (Exports.ArchiveUnavailableException exception)
        {
            return ArchiveProblem(exception);
        }

        if (source != OriginalSource.Local)
        {
            // Hinweis für Clients: Original kam vom Storage (Speicher-Auslagerung) bzw. vom Archivserver (ausgelagerte Akte).
            http.Response.Headers["X-EstrichOne-Storage"] = source == OriginalSource.Archive ? "archive" : "offload";
        }

        // Range (Videos) wie bei lokalen Dateien: Das Original liegt nach dem ersten Abruf im Zwischenspeicher.
        return TypedResults.PhysicalFile(original, contentType, fileDownloadName: inline ? null : file.OriginalName, enableRangeProcessing: true);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, FileService service, EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await service.FindReadableAsync(id, cancellationToken) is not { } readable)
        {
            return ProblemFor(FileFailure.NotFound);
        }

        if (!await service.CanWriteAsync(readable, cancellationToken))
        {
            return ProblemFor(FileFailure.BauakteNotAssigned);
        }

        var file = await db.Set<FileRecord>().SingleAsync(f => f.Id == id, cancellationToken);
        file.Delete(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<List<FileResponse>>, ProblemHttpResult>> ListForBauakteAsync(
        Guid bauakteId, EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, ICurrentUser currentUser,
        CancellationToken cancellationToken, [FromQuery] string? kind = null)
    {
        if (!await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "BAUAKTE_NOT_FOUND", "Bauakte nicht gefunden");
        }

        var query = (await VisibleKindsAsync(db.Set<FileRecord>().AsNoTracking(), permissions, currentUser, cancellationToken))
            .Where(f => f.BauakteId == bauakteId);
        if (!string.IsNullOrEmpty(kind))
        {
            // Groß- und Kleinschreibung egal (photo, Photo); unbekannte Werte sind ein Fehler statt einer leeren Liste.
            if (!Enum.TryParse<FileKind>(kind, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed) || int.TryParse(kind, out _))
            {
                return Problem(StatusCodes.Status400BadRequest, "BAD_REQUEST", "Erlaubt: photo, video, document.");
            }

            query = query.Where(f => f.Kind == parsed);
        }

        var files = await query.OrderByDescending(f => f.CapturedAt ?? f.CreatedAt).ToListAsync(cancellationToken);
        return TypedResults.Ok(files.Select(ToResponse).ToList());
    }

    /// <summary>
    /// Ohne „Dokumente sehen“ nur Fotos, Videos und eigene Dokumente (Pläne, Protokolle, Belege bleiben dem Büro vorbehalten).
    /// </summary>
    internal static async Task<IQueryable<FileRecord>> VisibleKindsAsync(IQueryable<FileRecord> query, IUserPermissions permissions,
        ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (await permissions.HasAsync(Permissions.DocumentsRead, cancellationToken))
        {
            return query;
        }

        var me = currentUser.UserId;
        return query.Where(f => f.Kind != FileKind.Document || f.UploadedByUserId == me);
    }

    internal static FileResponse ToResponse(FileRecord f) => new(f.Id, f.BauakteId, f.Kind, f.State, f.Variants, f.OriginalName,
        f.ContentType, f.SizeBytes, f.Sha256, f.Caption, f.CapturedAt, f.Latitude, f.Longitude, f.UploadedByUserId, f.CreatedAt, f.Version,
        f.Category, f.Folder, f.RoomId, f.WorkItemId, f.PreviousVersionId, f.ContentArchivedAt is not null, f.DurationSeconds);

    private static ProblemHttpResult ProblemFor(FileFailure failure) => failure switch
    {
        FileFailure.NotFound => Problem(StatusCodes.Status404NotFound, "FILE_NOT_FOUND", "Datei nicht gefunden"),
        FileFailure.BauakteNotFound => Problem(StatusCodes.Status404NotFound, "BAUAKTE_NOT_FOUND", "Bauakte nicht gefunden"),
        FileFailure.BauakteNotAssigned => BauakteWriteProblems.NotAssigned(),
        FileFailure.IdConflict => Problem(StatusCodes.Status409Conflict, "ID_CONFLICT", "Unter dieser ID existiert bereits eine andere Datei."),
        FileFailure.TooLarge => Problem(StatusCodes.Status413PayloadTooLarge, "FILE_TOO_LARGE", "Die Datei ist zu groß."),
        FileFailure.ChecksumMismatch => Problem(StatusCodes.Status422UnprocessableEntity, "CHECKSUM_MISMATCH",
            "Der Inhalt passt nicht zur angekündigten Prüfsumme. Bitte erneut hochladen."),
        FileFailure.TypeNotAllowed => Problem(StatusCodes.Status422UnprocessableEntity, "FILE_TYPE_NOT_ALLOWED",
            "Dieser Dateityp ist nicht erlaubt."),
        FileFailure.ImageTooLarge => Problem(StatusCodes.Status422UnprocessableEntity, "IMAGE_TOO_LARGE",
            $"Das Bild ist zu groß (höchstens {Infrastructure.Media.ImageSafety.MaxPixels / 1_000_000} Megapixel, Kante bis {Infrastructure.Media.ImageSafety.MaxEdge} Pixel)."),
        _ => Problem(StatusCodes.Status400BadRequest, "BAD_REQUEST", "Ungültige Anfrage"),
    };

    /// <summary>Original liegt auf dem Storage, der gerade nicht erreichbar ist (503, Code OFFLOAD_UNAVAILABLE, Retry-After).</summary>
    internal static ProblemHttpResult OffloadProblem(OffloadUnavailableException exception) =>
        TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Datei liegt auf dem Storage", detail: exception.Message,
            extensions: new Dictionary<string, object?> { ["code"] = "OFFLOAD_UNAVAILABLE" });

    /// <summary>
    /// Original liegt nur auf dem Archivserver (ausgelagerte Akte), der gerade nicht erreichbar ist: 503 mit Code
    /// ARCHIVE_UNAVAILABLE. Fehlt die Datei dort, 404 mit Code ARCHIVE_NOT_FOUND.
    /// </summary>
    internal static ProblemHttpResult ArchiveProblem(Exports.ArchiveUnavailableException exception) => exception.NotFound
        ? TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Datei im Archiv nicht gefunden", detail: exception.Message,
            extensions: new Dictionary<string, object?> { ["code"] = "ARCHIVE_NOT_FOUND" })
        : TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Archiv nicht erreichbar", detail: exception.Message,
            extensions: new Dictionary<string, object?> { ["code"] = "ARCHIVE_UNAVAILABLE" });

    private static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}
