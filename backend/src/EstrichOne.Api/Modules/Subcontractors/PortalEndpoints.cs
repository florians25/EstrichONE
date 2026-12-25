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
/// <param name="HasLogo">Firmenlogo des Betriebs vorhanden (GET /company/logo).</param>
/// <param name="Contact">Anschrift, Telefon und E-Mail des Betriebs.</param>
public sealed record PortalProfile(string CompanyName, string SubcontractorName, string? Trade, string DisplayName, PortalMap Map, bool HasLogo = false,
    CompanyInfo? Contact = null);

/// <summary>Freigegebene Bereiche einer Baustelle.</summary>
public sealed record PortalAreas(bool Plans, bool Documents, bool Info, bool Appointments, bool Photos, bool Upload, bool Messages);

public sealed record PortalAppointment(Guid Id, DateOnly Date, DateOnly? EndDate, TimeOnly? StartTime, TimeOnly? EndTime, string Title, string? Note);

/// <param name="NewFiles">Pläne, Dokumente und Fotos, die seit dem letzten Besuch dazugekommen sind.</param>
/// <param name="UnreadMessages">Ungelesene Antworten des Büros.</param>
/// <param name="EndsInDays">Freigabe endet in höchstens 7 Tagen: Tage bis zum letzten Tag (0 = heute), sonst <c>null</c>.</param>
public sealed record PortalSite(
    Guid Id, string? Number, string Title, string? Street, string? PostalCode, string? City, double? Latitude, double? Longitude,
    DateOnly? ValidFrom, DateOnly? ValidUntil, PortalAreas Areas, PortalAppointment? NextAppointment, int NewFiles = 0, int UnreadMessages = 0,
    int? EndsInDays = null);

public sealed record PortalContact(string Role, string Name, string? Phone, string? Email);

/// <param name="Own">Von der eigenen Firma hochgeladen.</param>
/// <param name="Group">Gruppe in der Liste: Ordner, sonst Dokumentart (z. B. „Pläne“).</param>
/// <param name="IsNew">Seit dem letzten Besuch dazugekommen.</param>
public sealed record PortalFile(Guid Id, string Kind, string Name, string ContentType, long SizeBytes, string? Caption, string? Folder,
    DateTimeOffset CreatedAt, bool HasPreview, bool Own, string? Category = null, string? Group = null, bool IsNew = false);

/// <param name="ReadAt">Vom Empfänger gelesen (eigene Nachricht vom Büro, Antwort des Büros vom Subunternehmer).</param>
public sealed record PortalMessage(Guid Id, bool FromOffice, string AuthorName, string Text, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt = null);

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
    IReadOnlyList<PortalMessage> Messages, DateTimeOffset? LastVisitAt = null);

public sealed record PortalPasswordResetRequest([property: Required, MaxLength(User.MaxEmailLength)] string Login);

public sealed record PortalPasswordResetConfirm([property: Required, MaxLength(200)] string Token, [property: Required, MaxLength(200)] string NewPassword);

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
        portal.MapGet("/sites/{id:guid}/appointments.ics", SiteCalendarAsync).WithName("GetPortalSiteCalendar")
            .WithSummary("Termine der Baustelle als Kalenderdatei (iCalendar)").Produces(StatusCodes.Status200OK, contentType: "text/calendar")
            .ProducesProblem(StatusCodes.Status404NotFound);
        portal.MapGet("/appointments.ics", CalendarAsync).WithName("GetPortalCalendar")
            .WithSummary("Alle Termine der freigegebenen Baustellen als Kalenderdatei (iCalendar)").Produces(StatusCodes.Status200OK, contentType: "text/calendar");

        // Passwort vergessen: ohne Anmeldung, nur für Portalkonten, gleiche Antwort für unbekannte Adressen.
        var reset = api.MapGroup("/portal/password-reset").WithTags("Subunternehmerportal").AllowAnonymous().RequireRateLimiting("auth");
        reset.MapPost("/request", PortalPasswordResets.RequestAsync).WithName("RequestPortalPasswordReset")
            .WithSummary("Link zum Zurücksetzen des Passworts per E-Mail anfordern (Antwort immer 202)");
        reset.MapPost("/confirm", PortalPasswordResets.ConfirmAsync).WithName("ConfirmPortalPasswordReset")
            .WithSummary("Neues Passwort mit dem Link aus der E-Mail setzen").ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesValidationProblem();

        portal.MapPost("/sites/{id:guid}/messages", MessageAsync).WithName("SendPortalMessage")
            .WithSummary("Rückmeldung bzw. Nachricht an das Büro")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<PortalProfile>> ProfileAsync(PortalScope scope, ICompanyProfiles company, ISystemSettings settings,
        EstrichOneDbContext db, ICurrentUser current, IPdfBranding branding, CancellationToken cancellationToken)
    {
        var firm = (await scope.CompanyAsync(cancellationToken))!;
        var map = (await settings.GetAsync(cancellationToken)).Map;
        var name = await db.Set<User>().AsNoTracking().Where(u => u.Id == current.UserId).Select(u => u.DisplayName).SingleAsync(cancellationToken);
        return TypedResults.Ok(new PortalProfile(await company.GetDisplayNameAsync(cancellationToken), firm.Name, firm.Trade, name,
            new PortalMap(map.TileUrl, map.Attribution, map.MaxZoom), await branding.HasLogoAsync(cancellationToken),
            await company.GetProfileAsync(cancellationToken)));
    }

    private static async Task<Ok<List<PortalSite>>> SitesAsync(PortalScope scope, PortalView view, ICurrentUser current, CancellationToken cancellationToken) =>
        TypedResults.Ok(await view.SitesAsync(await scope.SharesAsync(cancellationToken), current.UserId, cancellationToken));

    private static async Task<Results<Ok<PortalSiteDetail>, ProblemHttpResult>> SiteAsync(
        Guid id, PortalScope scope, PortalView view, EstrichOneDbContext db, ICurrentUser current, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await scope.ShareForAsync(id, cancellationToken) is not { } share)
        {
            return NotFound();
        }

        // Besuch vermerken: Antwort zeigt „Neu“ gegenüber dem vorigen Besuch; Antworten des Büros gelten als gelesen.
        var now = clock.GetUtcNow();
        var visit = await db.Set<SubcontractorVisit>().SingleOrDefaultAsync(v => v.UserId == current.UserId && v.BauakteId == id, cancellationToken);
        var previous = visit?.LastSeenAt;
        var detail = await view.DetailAsync(share, previous, cancellationToken);
        if (visit is null)
        {
            db.Add(SubcontractorVisit.Create(current.UserId, id, now));
        }
        else
        {
            visit.Seen(now);
        }

        if (share.AllowMessages)
        {
            await db.Set<SubcontractorMessage>().Where(m => m.ShareId == share.Id && m.FromOffice && m.ReadAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.ReadAt, now), cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(detail);
    }

    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> SiteCalendarAsync(
        Guid id, PortalScope scope, EstrichOneDbContext db, ICompanyProfiles company, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await scope.ShareForAsync(id, cancellationToken) is not { } share)
        {
            return NotFound();
        }

        return await CalendarOfAsync([share], db, company, clock, cancellationToken);
    }

    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> CalendarAsync(
        PortalScope scope, EstrichOneDbContext db, ICompanyProfiles company, TimeProvider clock, CancellationToken cancellationToken) =>
        await CalendarOfAsync(await scope.SharesAsync(cancellationToken), db, company, clock, cancellationToken);

    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> CalendarOfAsync(IReadOnlyList<SubcontractorShare> shares, EstrichOneDbContext db,
        ICompanyProfiles company, TimeProvider clock, CancellationToken cancellationToken)
    {
        var visible = shares.Where(s => s.ShowAppointments).ToList();
        var shareIds = visible.Select(s => s.Id).ToList();
        var bauakteIds = visible.Select(s => s.BauakteId).ToList();
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => bauakteIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);
        var byShare = visible.ToDictionary(s => s.Id, s => s.BauakteId);
        var appointments = await db.Set<SubcontractorAppointment>().AsNoTracking().Where(a => shareIds.Contains(a.ShareId)).OrderBy(a => a.Date)
            .ToListAsync(cancellationToken);
        var text = PortalView.Calendar(appointments.Where(a => bauakten.ContainsKey(byShare[a.ShareId]))
            .Select(a => (PortalView.ToPortal(a), bauakten[byShare[a.ShareId]])), await company.GetDisplayNameAsync(cancellationToken), clock.GetUtcNow());
        return TypedResults.Text(text, "text/calendar; charset=utf-8", System.Text.Encoding.UTF8);
    }

    private static async Task<Results<PhysicalFileHttpResult, ProblemHttpResult>> ContentAsync(
        Guid id, Guid fileId, PortalScope scope, PortalView view, IPortalFiles files, HttpContext http, CancellationToken cancellationToken,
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

        var visible = await view.FilesAsync(share, null, cancellationToken);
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
        return TypedResults.Created($"/api/v1/portal/sites/{id}/files/{file.Id}/content", new PortalFile(file.Id, file.Kind, file.Name, file.ContentType,
            file.SizeBytes, file.Caption, file.Kind == "document" ? file.Folder : null, file.CreatedAt, file.HasPreview, true, file.Category,
            file.Kind == "document" ? file.Folder : null));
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

    private static ProblemHttpResult NotFound() => Problem(StatusCodes.Status404NotFound, "PORTAL_SITE_NOT_FOUND", "Baustelle nicht gefunden oder nicht (mehr) freigegeben.");

    private static ProblemHttpResult FileNotFound() => Problem(StatusCodes.Status404NotFound, "FILE_NOT_FOUND", "Datei nicht gefunden.");

    internal static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}
