using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Http;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Subcontractors;

public sealed record PortalMap(string TileUrl, string Attribution, int MaxZoom);

/// <param name="CompanyName">Betrieb, der das Portal anbietet.</param>
/// <param name="SubcontractorName">Firma des angemeldeten Subunternehmers.</param>
public sealed record PortalProfile(string CompanyName, string SubcontractorName, string? Trade, string DisplayName, PortalMap Map);

/// <summary>Freigegebene Bereiche einer Baustelle.</summary>
public sealed record PortalAreas(bool Plans, bool Documents, bool Info, bool Appointments, bool Photos, bool Upload, bool Messages);

public sealed record PortalAppointment(Guid Id, DateOnly Date, DateOnly? EndDate, TimeOnly? StartTime, TimeOnly? EndTime, string Title, string? Note);

public sealed record PortalSite(
    Guid Id, string? Number, string Title, string? Street, string? PostalCode, string? City, double? Latitude, double? Longitude,
    DateOnly? ValidFrom, DateOnly? ValidUntil, PortalAreas Areas, PortalAppointment? NextAppointment);

public sealed record PortalContact(string Role, string Name, string? Phone, string? Email);

/// <param name="Own">Von der eigenen Firma hochgeladen.</param>
public sealed record PortalFile(Guid Id, string Kind, string Name, string ContentType, long SizeBytes, string? Caption, string? Folder,
    DateTimeOffset CreatedAt, bool HasPreview, bool Own);

public sealed record PortalMessage(Guid Id, bool FromOffice, string AuthorName, string Text, DateTimeOffset CreatedAt);

/// <summary>
/// Baustelle im Portal. Nur freigegebene Bereiche sind gefüllt; ohne Freigabe bleiben Listen leer und Texte <c>null</c>.
/// Keine Preise, keine Kundendaten, keine internen Notizen.
/// </summary>
/// <param name="SiteNotes">„Hinweise und Zugang“ der Bauakte (Bereich Infos und Hinweise).</param>
/// <param name="Info">Hinweis des Büros an den Subunternehmer (Bereich Infos und Hinweise).</param>
/// <param name="Uploads">Fotos und Dokumente der eigenen Firma.</param>
public sealed record PortalSiteDetail(
    PortalSite Site, IReadOnlyList<PortalContact> Contacts, string? SiteNotes, string? Info, IReadOnlyList<PortalAppointment> Appointments,
    IReadOnlyList<PortalFile> Plans, IReadOnlyList<PortalFile> Documents, IReadOnlyList<PortalFile> Photos, IReadOnlyList<PortalFile> Uploads,
    IReadOnlyList<PortalMessage> Messages);

public sealed record PortalMessageRequest([property: Required, MaxLength(SubcontractorMessage.MaxTextLength)] string Text);

/// <summary>
/// Subunternehmerportal (docs/subunternehmerportal.md): nur für Portalkonten, nur heute gültige Freigaben. Eine fremde oder
/// nicht (mehr) freigegebene Bauakte und jede Datei außerhalb der freigegebenen Bereiche ergeben 404.
/// </summary>
internal static class PortalEndpoints
{
    public const string AccountRequiredCode = "PORTAL_ACCOUNT_REQUIRED";

    public static void Map(IEndpointRouteBuilder api)
    {
        var portal = api.MapGroup("/portal").WithTags("Subunternehmerportal").RequirePortalUser().RequireModule(AppModules.Subcontractors)
            .AddEndpointFilter(async (context, next) =>
            {
                // Nur Portalkonten mit aktiver Firma: Mitarbeiter benutzen die Bauakte, nicht das Portal.
                var scope = context.HttpContext.RequestServices.GetRequiredService<PortalScope>();
                if (await scope.CompanyAsync(context.HttpContext.RequestAborted) is null)
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Kein Portalzugang",
                        detail: "Das Subunternehmerportal ist nur mit einem Zugang eines aktiven Subunternehmers erreichbar.",
                        extensions: new Dictionary<string, object?> { ["code"] = AccountRequiredCode });
                }

                return await next(context);
            });

        portal.MapGet("/me", ProfileAsync).WithName("GetPortalProfile").WithSummary("Eigene Firma, Betrieb und Kartenkacheln");
        portal.MapGet("/sites", SitesAsync).WithName("ListPortalSites").WithSummary("Heute freigegebene Baustellen");
        portal.MapGet("/sites/{id:guid}", SiteAsync).WithName("GetPortalSite")
            .WithSummary("Baustelle mit Adresse, Ansprechpartnern und den freigegebenen Bereichen")
            .ProducesProblem(StatusCodes.Status404NotFound);
        portal.MapGet("/sites/{id:guid}/files/{fileId:guid}/content", ContentAsync).WithName("DownloadPortalFile")
            .WithSummary("Datei aus einem freigegebenen Bereich (variant = original | display | thumb; download = true als Anhang)")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);
        portal.MapPost("/sites/{id:guid}/files", UploadAsync).WithName("UploadPortalFile")
            .WithSummary("Foto oder Dokument hochladen (Inhalt im Körper; kind = photo | document, name, caption)")
            // Jeder Inhaltstyp (Foto, PDF, Dokument); geprüft wird der Inhalt selbst.
            .Accepts<Stream>("application/octet-stream", "*/*")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithMetadata(new DisableRequestSizeLimitAttribute());
        portal.MapPost("/sites/{id:guid}/messages", MessageAsync).WithName("SendPortalMessage")
            .WithSummary("Rückmeldung bzw. Nachricht an das Büro")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<PortalProfile>> ProfileAsync(PortalScope scope, ICompanyProfiles company, ISystemSettings settings,
        EstrichOneDbContext db, ICurrentUser current, CancellationToken cancellationToken)
    {
        var firm = (await scope.CompanyAsync(cancellationToken))!;
        var map = (await settings.GetAsync(cancellationToken)).Map;
        var name = await db.Set<User>().AsNoTracking().Where(u => u.Id == current.UserId).Select(u => u.DisplayName).SingleAsync(cancellationToken);
        return TypedResults.Ok(new PortalProfile(await company.GetDisplayNameAsync(cancellationToken), firm.Name, firm.Trade, name,
            new PortalMap(map.TileUrl, map.Attribution, map.MaxZoom)));
    }

    private static async Task<Ok<List<PortalSite>>> SitesAsync(PortalScope scope, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var shares = await scope.SharesAsync(cancellationToken);
        var ids = shares.Select(s => s.BauakteId).ToList();
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);
        var shareIds = shares.Where(s => s.ShowAppointments).Select(s => s.Id).ToList();
        var today = scope.Today;
        var next = (await db.Set<SubcontractorAppointment>().AsNoTracking()
                .Where(a => shareIds.Contains(a.ShareId) && (a.EndDate ?? a.Date) >= today).ToListAsync(cancellationToken))
            .GroupBy(a => a.ShareId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Date).ThenBy(a => a.StartTime).First());
        return TypedResults.Ok(shares.Where(s => bauakten.ContainsKey(s.BauakteId))
            .Select(s => Site(bauakten[s.BauakteId], s, next.GetValueOrDefault(s.Id)))
            .OrderBy(s => s.NextAppointment?.Date ?? DateOnly.MaxValue).ThenBy(s => s.Number).ToList());
    }

    private static async Task<Results<Ok<PortalSiteDetail>, ProblemHttpResult>> SiteAsync(
        Guid id, PortalScope scope, EstrichOneDbContext db, IPortalFiles files, CancellationToken cancellationToken)
    {
        if (await scope.ShareForAsync(id, cancellationToken) is not { } share)
        {
            return NotFound();
        }

        var bauakte = await db.Set<Bauakte>().AsNoTracking().SingleAsync(b => b.Id == id, cancellationToken);
        var appointments = share.ShowAppointments
            ? (await db.Set<SubcontractorAppointment>().AsNoTracking().Where(a => a.ShareId == share.Id).OrderBy(a => a.Date).ThenBy(a => a.StartTime)
                .ToListAsync(cancellationToken)).Select(ToPortal).ToList()
            : [];
        var today = scope.Today;
        var next = appointments.FirstOrDefault(a => (a.EndDate ?? a.Date) >= today);

        var contacts = new List<PortalContact>();
        if (bauakte.ResponsibleUserId is { } responsible
            && await db.Set<User>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == responsible && u.IsActive, cancellationToken) is { } lead)
        {
            contacts.Add(new PortalContact("Bauleitung", lead.DisplayName, lead.Phone, lead.Email));
        }

        if (!string.IsNullOrWhiteSpace(bauakte.SiteContactName) || !string.IsNullOrWhiteSpace(bauakte.SiteContactPhone))
        {
            contacts.Add(new PortalContact("Ansprechpartner vor Ort", bauakte.SiteContactName ?? "Ansprechpartner", bauakte.SiteContactPhone,
                bauakte.SiteContactEmail));
        }

        var visible = await VisibleFilesAsync(scope, share, files, cancellationToken);
        var messages = new List<PortalMessage>();
        if (share.AllowMessages)
        {
            var list = await db.Set<SubcontractorMessage>().AsNoTracking().Where(m => m.ShareId == share.Id).OrderBy(m => m.CreatedAt)
                .ToListAsync(cancellationToken);
            var authors = list.Select(m => m.AuthorUserId).Distinct().ToList();
            var names = await db.Set<User>().AsNoTracking().Where(u => authors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
            messages = list.Select(m => new PortalMessage(m.Id, m.FromOffice, names.GetValueOrDefault(m.AuthorUserId, "?"), m.Text, m.CreatedAt)).ToList();
        }

        return TypedResults.Ok(new PortalSiteDetail(Site(bauakte, share, next), contacts,
            share.ShowInfo ? bauakte.SiteNotes : null, share.ShowInfo ? share.Info : null, appointments,
            visible.Plans, visible.Documents, visible.Photos, visible.Uploads, messages));
    }

    private static async Task<Results<PhysicalFileHttpResult, ProblemHttpResult>> ContentAsync(
        Guid id, Guid fileId, PortalScope scope, IPortalFiles files, HttpContext http, CancellationToken cancellationToken,
        [FromQuery] string variant = "original", [FromQuery] bool download = false)
    {
        if (variant is not ("original" or "display" or "thumb"))
        {
            return Problem(StatusCodes.Status400BadRequest, "UNKNOWN_VARIANT", "Erlaubt: original, display, thumb.");
        }

        if (await scope.ShareForAsync(id, cancellationToken) is not { } share)
        {
            return NotFound();
        }

        var visible = await VisibleFilesAsync(scope, share, files, cancellationToken);
        if (!visible.All.Contains(fileId))
        {
            return FileNotFound();
        }

        PortalFileContent? content;
        try
        {
            content = await files.ContentAsync(id, fileId, variant, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Datei liegt auf dem Storage", detail: exception.Message,
                extensions: new Dictionary<string, object?> { ["code"] = "OFFLOAD_UNAVAILABLE" });
        }

        if (content is null)
        {
            return variant == "original" ? FileNotFound() : Problem(StatusCodes.Status404NotFound, "VARIANT_NOT_AVAILABLE", "Keine Vorschau vorhanden.");
        }

        var inline = content.Inline && !download;
        if (inline)
        {
            http.Items[SecurityHeadersMiddleware.AllowSameOriginFramingKey] = true;
        }

        return TypedResults.PhysicalFile(content.Path, content.ContentType, fileDownloadName: inline ? null : content.DownloadName,
            enableRangeProcessing: true);
    }

    private static async Task<Results<Created<PortalFile>, ProblemHttpResult>> UploadAsync(
        Guid id, HttpRequest request, PortalScope scope, IPortalFiles files, PortalFeedback feedback, CancellationToken cancellationToken,
        [FromQuery] string kind = "photo", [FromQuery] string? name = null, [FromQuery] string? caption = null)
    {
        if (await scope.ShareForAsync(id, cancellationToken) is not { } share)
        {
            return NotFound();
        }

        if (!share.AllowUpload)
        {
            return Problem(StatusCodes.Status403Forbidden, "PORTAL_UPLOAD_DISABLED", "Für diese Baustelle ist das Hochladen nicht freigegeben.");
        }

        var company = (await scope.CompanyAsync(cancellationToken))!;
        var fileName = string.IsNullOrWhiteSpace(name) ? (kind == "photo" ? "Foto.jpg" : "Dokument") : name;
        var result = await files.StoreAsync(id, kind, fileName, request.ContentType ?? "application/octet-stream", request.Body,
            caption is { Length: > 500 } ? caption[..500] : caption, $"Subunternehmer/{company.Name}", cancellationToken);
        if (result.File is not { } file)
        {
            var status = result.ErrorCode == "FILE_TOO_LARGE" ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status422UnprocessableEntity;
            return Problem(status, result.ErrorCode ?? "VALIDATION_FAILED", result.Error ?? "Die Datei wurde abgelehnt.");
        }

        await feedback.UploadedAsync(share, company, file, cancellationToken);
        return TypedResults.Created($"/api/v1/portal/sites/{id}/files/{file.Id}/content", ToPortal(file, true));
    }

    private static async Task<Results<Created<PortalMessage>, ProblemHttpResult>> MessageAsync(
        Guid id, PortalMessageRequest request, PortalScope scope, PortalFeedback feedback, EstrichOneDbContext db, ICurrentUser current,
        CancellationToken cancellationToken)
    {
        if (await scope.ShareForAsync(id, cancellationToken) is not { } share)
        {
            return NotFound();
        }

        if (!share.AllowMessages)
        {
            return Problem(StatusCodes.Status403Forbidden, "PORTAL_MESSAGES_DISABLED", "Für diese Baustelle sind Nachrichten nicht freigegeben.");
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Bitte eine Nachricht eingeben.");
        }

        var company = (await scope.CompanyAsync(cancellationToken))!;
        var message = await feedback.MessageAsync(share, company, request.Text, cancellationToken);
        var author = await db.Set<User>().AsNoTracking().Where(u => u.Id == current.UserId).Select(u => u.DisplayName).SingleAsync(cancellationToken);
        return TypedResults.Created($"/api/v1/portal/sites/{id}", new PortalMessage(message.Id, false, author, message.Text, message.CreatedAt));
    }

    internal sealed record VisibleFiles(
        List<PortalFile> Plans, List<PortalFile> Documents, List<PortalFile> Photos, List<PortalFile> Uploads, HashSet<Guid> All);

    /// <summary>
    /// Sichtbare Dateien einer Freigabe: Pläne (Dokumentart „Plan“), einzeln freigegebene Dokumente (auch deren neue Fassung),
    /// Fotos der Bauakte ohne Uploads anderer Subunternehmer, eigene Uploads immer.
    /// </summary>
    internal static async Task<VisibleFiles> VisibleFilesAsync(PortalScope scope, SubcontractorShare share, IPortalFiles files,
        CancellationToken cancellationToken)
    {
        var all = await files.ListAsync(share.BauakteId, cancellationToken);
        var own = await scope.CompanyUsersAsync(share.SubcontractorId, cancellationToken);
        var otherPortalUploads = await scope.OtherPortalUploadersAsync(all.Select(f => f.UploadedByUserId).Distinct().ToList(), own, cancellationToken);
        var shared = share.DocumentFileIds.ToHashSet();

        var uploads = all.Where(f => own.Contains(f.UploadedByUserId)).Select(f => ToPortal(f, true)).ToList();
        var foreign = all.Where(f => !own.Contains(f.UploadedByUserId) && !otherPortalUploads.Contains(f.UploadedByUserId)).ToList();
        var plans = share.ShowPlans
            ? foreign.Where(f => f.Kind == "document" && f.Category == "plan").Select(f => ToPortal(f, false)).ToList()
            : [];
        var documents = share.ShowDocuments
            ? foreign.Where(f => f.Kind == "document" && f.Category is not ("offer" or "order" or "invoice")
                    && (shared.Contains(f.Id) || (f.PreviousVersionId is { } previous && shared.Contains(previous))))
                .Where(f => plans.All(p => p.Id != f.Id)).Select(f => ToPortal(f, false)).ToList()
            : [];
        var photos = share.ShowPhotos ? foreign.Where(f => f.Kind == "photo").Select(f => ToPortal(f, false)).ToList() : [];
        var ids = plans.Concat(documents).Concat(photos).Concat(uploads).Select(f => f.Id).ToHashSet();
        return new VisibleFiles(plans, documents, photos, uploads, ids);
    }

    private static PortalSite Site(Bauakte b, SubcontractorShare s, PortalAppointment? next) => new(
        b.Id, b.Number, b.Title, b.Street, b.PostalCode, b.City, b.Latitude, b.Longitude, s.ValidFrom, s.ValidUntil,
        new PortalAreas(s.ShowPlans, s.ShowDocuments, s.ShowInfo, s.ShowAppointments, s.ShowPhotos, s.AllowUpload, s.AllowMessages),
        s.ShowAppointments ? next : null);

    private static PortalSite Site(Bauakte b, SubcontractorShare s, SubcontractorAppointment? next) => Site(b, s, next is null ? null : ToPortal(next));

    internal static PortalAppointment ToPortal(SubcontractorAppointment a) => new(a.Id, a.Date, a.EndDate, a.StartTime, a.EndTime, a.Title, a.Note);

    private static PortalFile ToPortal(PortalFileInfo f, bool own) =>
        new(f.Id, f.Kind, f.Name, f.ContentType, f.SizeBytes, f.Caption, f.Kind == "document" ? f.Folder : null, f.CreatedAt, f.HasPreview, own);

    private static ProblemHttpResult NotFound() => Problem(StatusCodes.Status404NotFound, "PORTAL_SITE_NOT_FOUND", "Baustelle nicht gefunden oder nicht (mehr) freigegeben.");

    private static ProblemHttpResult FileNotFound() => Problem(StatusCodes.Status404NotFound, "FILE_NOT_FOUND", "Datei nicht gefunden.");

    internal static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}
