using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Calls;

public sealed record InquiryEntryResponse(Guid Id, InquiryEntryKind Kind, string? Text, InquiryStatus? Status, string? UserName, DateTimeOffset At);

public sealed record InquiryFileResponse(Guid Id, string Name, string ContentType, long SizeBytes);

/// <param name="StatusUrl">Link zum Kundenportal; null, wenn es nicht eingeschaltet ist.</param>
/// <param name="CanMail">E-Mail-Konto eingerichtet und Adresse vorhanden.</param>
/// <param name="UpdateMails">Bekommt der Anfragende bei einem neuen Stand eine E-Mail?</param>
public sealed record InquiryDetailResponse(CallResponse Inquiry, IReadOnlyList<InquiryAnswer> Answers, IReadOnlyList<InquiryEntryResponse> Entries,
    IReadOnlyList<InquiryFileResponse> Files, string? StatusUrl, bool CanMail, InquiryUpdateMails UpdateMails);

public sealed record InquiryNoteRequest([property: Required, MaxLength(InquiryEntry.MaxText)] string Text);

/// <param name="ByMail">Zusätzlich als E-Mail senden; sonst nur im Kundenportal.</param>
public sealed record InquiryMessageRequest([property: Required, MaxLength(InquiryEntry.MaxText)] string Text, bool ByMail = true);

public sealed record AssignInquiryRequest(Guid? UserId);

public sealed record InquiryStatusPageRequest(bool Enabled);

/// <param name="Url">Öffentliche Adresse des Formulars.</param>
/// <param name="PreviewUrl">Vorschau im Büro (relativ, eine Stunde gültig, auch bei ausgeschaltetem Formular).</param>
/// <param name="EmbedCode">Fertiger Code für die Website.</param>
public sealed record InquiryFormResponse(Guid Id, string Key, string Name, string Title, string? Intro, string SubmitText, string? ThanksText, string ConsentText,
    string? PrivacyUrl, string Color, bool ShowLogo, bool Active, IReadOnlyList<InquiryFormField> Fields, IReadOnlyList<string> Sites, IReadOnlyList<string> NotifyEmails,
    Guid? ResponsibleUserId, string? ResponsibleName, bool ConfirmByMail, string? ConfirmText, bool StatusPage, bool Steps, long Version, DateTimeOffset UpdatedAt, string Url,
    string PreviewUrl, string EmbedCode, int Inquiries, DateTimeOffset? LastInquiryAt);

/// <param name="Version">Gelesener Stand beim Ändern; weicht er ab, antwortet der Server mit 409.</param>
public sealed record SaveInquiryFormRequest(
    [property: Required, MaxLength(200)] string Name,
    [property: Required, MaxLength(200)] string Title,
    [property: Required] IReadOnlyList<InquiryFormField> Fields,
    [property: MaxLength(4000)] string? Intro = null,
    [property: MaxLength(60)] string? SubmitText = null,
    [property: MaxLength(4000)] string? ThanksText = null,
    [property: MaxLength(2000)] string? ConsentText = null,
    [property: MaxLength(500)] string? PrivacyUrl = null,
    [property: MaxLength(7)] string? Color = null,
    bool ShowLogo = true,
    bool Active = true,
    IReadOnlyList<string>? Sites = null,
    IReadOnlyList<string>? NotifyEmails = null,
    Guid? ResponsibleUserId = null,
    bool ConfirmByMail = true,
    [property: MaxLength(4000)] string? ConfirmText = null,
    bool StatusPage = true,
    bool Steps = true,
    long? Version = null);

public sealed record OpenInquiryCount(int Count);

/// <param name="Deleted">Endgültig gelöschte Anfragen des Absenders.</param>
/// <param name="Blocked">Gekürzte Anzeige des gesperrten Absenders; null ohne E-Mail und Telefon.</param>
public sealed record InquirySpamResult(int Deleted, string? Blocked);

public sealed record BlockedInquirySenderResponse(Guid Id, string Hint, DateTimeOffset BlockedAt);

/// <summary>Anfragen bearbeiten (Verlauf, Nachrichten, Zuständigkeit, Kundenportal) und Webformulare verwalten.</summary>
internal static class InquiryEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/inquiries").WithTags("Anfragen und Webformulare").RequireModule(AppModules.Calls);

        var forms = group.MapGroup("/forms");
        forms.MapGet("/", ListFormsAsync).WithName("ListInquiryForms").WithSummary("Webformulare mit Link, Einbettungscode und Zahl der Eingänge")
            .RequirePermission(Permissions.ContactsRead);
        forms.MapGet("/{id:guid}", GetFormAsync).WithName("GetInquiryForm").ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.ContactsRead);
        forms.MapPut("/{id:guid}", SaveFormAsync).WithName("SaveInquiryForm").WithSummary("Webformular anlegen oder ändern")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.SettingsManage);
        forms.MapDelete("/{id:guid}", DeleteFormAsync).WithName("DeleteInquiryForm").WithSummary("Webformular löschen; eingegangene Anfragen bleiben")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.SettingsManage);

        group.MapGet("/{id:guid}", GetAsync).WithName("GetInquiry").WithSummary("Anfrage mit Zusatzangaben, Verlauf, Dateien und Link zum Kundenportal")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.ContactsRead);
        group.MapPost("/{id:guid}/notes", NoteAsync).WithName("AddInquiryNote").WithSummary("Interne Notiz (für den Kunden nicht sichtbar)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.ContactsEdit);
        group.MapPost("/{id:guid}/messages", MessageAsync).WithName("SendInquiryMessage").WithSummary("Nachricht an den Kunden (Kundenportal und auf Wunsch E-Mail)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.ContactsEdit);
        group.MapPut("/{id:guid}/responsible", AssignAsync).WithName("AssignInquiry").ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.ContactsEdit);
        group.MapPut("/{id:guid}/status-page", StatusPageAsync).WithName("SetInquiryStatusPage").WithSummary("Kundenportal ein- oder ausschalten (aus: Link gilt nicht mehr)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.ContactsEdit);
        group.MapGet("/open-count", OpenCountAsync).WithName("CountOpenInquiries").WithSummary("Neue Anfragen und Anfragen, deren Kunde auf Antwort wartet (Zahl im Menü)")
            .RequirePermission(Permissions.ContactsRead);
        group.MapPost("/{id:guid}/spam", SpamAsync).WithName("ReportInquirySpam").WithSummary("Absender sperren, seine Anfragen mit allen Daten endgültig löschen")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.ContactsEdit);
        group.MapGet("/blocked", BlockedAsync).WithName("ListBlockedInquirySenders").WithSummary("Gesperrte Absender (gekürzt)").RequirePermission(Permissions.ContactsRead);
        group.MapDelete("/blocked/{id:guid}", UnblockAsync).WithName("UnblockInquirySender").ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.ContactsEdit);
    }

    private static async Task<Ok<OpenInquiryCount>> OpenCountAsync(EstrichOneDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(new OpenInquiryCount(await db.Set<CallRecord>().CountAsync(c => c.Kind == CallKind.Inquiry
            && (c.InquiryStatus == InquiryStatus.Open || (c.InquiryStatus == InquiryStatus.InProgress && c.AwaitingReply)), cancellationToken)));

    private static async Task<Results<Ok<InquirySpamResult>, ProblemHttpResult>> SpamAsync(Guid id, EstrichOneDbContext db, InquiryBlocking blocking, ICurrentUser user,
        CancellationToken cancellationToken)
    {
        if (await FindAsync(db, id, cancellationToken) is not { } call)
        {
            return CallEndpoints.NotFound();
        }

        if (call.ConvertedBauakteId is not null)
        {
            return CallEndpoints.Validation("Aus dieser Anfrage ist eine Bauakte entstanden. Sie lässt sich nicht als Spam melden.");
        }

        var (deleted, hint) = await blocking.ReportAsync(call, user.UserId, cancellationToken);
        return TypedResults.Ok(new InquirySpamResult(deleted, hint));
    }

    private static async Task<Ok<List<BlockedInquirySenderResponse>>> BlockedAsync(EstrichOneDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.Set<BlockedInquirySender>().AsNoTracking().OrderByDescending(b => b.BlockedAt).Take(500)
            .Select(b => new BlockedInquirySenderResponse(b.Id, b.Hint, b.BlockedAt)).ToListAsync(cancellationToken));

    private static async Task<Results<NoContent, ProblemHttpResult>> UnblockAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken) =>
        await db.Set<BlockedInquirySender>().Where(b => b.Id == id).ExecuteDeleteAsync(cancellationToken) == 0 ? CallEndpoints.NotFound() : TypedResults.NoContent();

    private static Task<CallRecord?> FindAsync(EstrichOneDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Set<CallRecord>().SingleOrDefaultAsync(c => c.Id == id && c.Kind == CallKind.Inquiry, cancellationToken);

    private static async Task<InquiryDetailResponse> DetailAsync(CallRecord call, EstrichOneDbContext db, InquiryService service, IStoredFiles storedFiles, IMailService mail,
        HttpRequest request, CancellationToken cancellationToken)
    {
        var entries = await db.Set<InquiryEntry>().AsNoTracking().Where(e => e.InquiryId == call.Id).OrderByDescending(e => e.At).ThenByDescending(e => e.Id).ToListAsync(cancellationToken);
        var userIds = entries.Select(e => e.UserId).OfType<Guid>().Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var ids = await db.Set<InquiryFile>().AsNoTracking().Where(f => f.InquiryId == call.Id).Select(f => f.FileId).ToListAsync(cancellationToken);
        var files = await storedFiles.FindAsync(ids, cancellationToken);
        var token = service.TokenOf(call);
        return new InquiryDetailResponse((await CallEndpoints.ToResponsesAsync(db, [call], cancellationToken))[0], call.Answers,
            entries.Select(e => new InquiryEntryResponse(e.Id, e.Kind, e.Text, e.Status, e.UserId is { } u ? users.GetValueOrDefault(u) : null, e.At)).ToList(),
            files.Values.OrderBy(f => f.Id).Select(f => new InquiryFileResponse(f.Id, f.OriginalName, f.ContentType, f.SizeBytes)).ToList(),
            token is null ? null : InquiryService.StatusUrl(service.BaseUrl(request), token), call.CallerEmail is not null && await mail.IsConfiguredAsync(cancellationToken),
            await service.UpdateMailsAsync(call, cancellationToken));
    }

    private static async Task<Results<Ok<InquiryDetailResponse>, ProblemHttpResult>> GetAsync(Guid id, EstrichOneDbContext db, InquiryService service, IStoredFiles files,
        IMailService mail, HttpRequest http, CancellationToken cancellationToken) =>
        await FindAsync(db, id, cancellationToken) is { } call
            ? TypedResults.Ok(await DetailAsync(call, db, service, files, mail, http, cancellationToken))
            : CallEndpoints.NotFound();

    private static async Task<Results<Ok<InquiryDetailResponse>, ProblemHttpResult>> NoteAsync(Guid id, InquiryNoteRequest request, EstrichOneDbContext db, InquiryService service,
        ICurrentUser user, IStoredFiles files, IMailService mail, HttpRequest http, CancellationToken cancellationToken)
    {
        if (await FindAsync(db, id, cancellationToken) is not { } call)
        {
            return CallEndpoints.NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return CallEndpoints.Validation("Bitte einen Text eingeben.");
        }

        service.Record(id, InquiryEntryKind.Note, request.Text, user.UserId);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await DetailAsync(call, db, service, files, mail, http, cancellationToken));
    }

    private static async Task<Results<Ok<InquiryDetailResponse>, ProblemHttpResult>> MessageAsync(Guid id, InquiryMessageRequest request, EstrichOneDbContext db,
        InquiryService service, ICurrentUser user, IStoredFiles files, IMailService mail, HttpRequest http, CancellationToken cancellationToken)
    {
        if (await FindAsync(db, id, cancellationToken) is not { } call)
        {
            return CallEndpoints.NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return CallEndpoints.Validation("Bitte einen Text eingeben.");
        }

        if (request.ByMail && call.CallerEmail is null)
        {
            return CallEndpoints.Validation("Zur Anfrage ist keine E-Mail-Adresse hinterlegt.");
        }

        if (!request.ByMail && call.StatusTokenHash is null)
        {
            return CallEndpoints.Validation("Ohne Kundenportal erreicht die Nachricht den Kunden nur als E-Mail.");
        }

        var result = await service.MessageAsync(call, request.Text, request.ByMail, user.UserId, service.BaseUrl(http), cancellationToken);
        return result is { IsQueued: false }
            ? CallEndpoints.Validation(result.Message ?? "Die E-Mail konnte nicht gesendet werden.", "MAIL_NOT_SENT")
            : TypedResults.Ok(await DetailAsync(call, db, service, files, mail, http, cancellationToken));
    }

    private static async Task<Results<Ok<InquiryDetailResponse>, ProblemHttpResult>> AssignAsync(Guid id, AssignInquiryRequest request, EstrichOneDbContext db,
        InquiryService service, ICurrentUser user, IStoredFiles files, IMailService mail, HttpRequest http, CancellationToken cancellationToken)
    {
        if (await FindAsync(db, id, cancellationToken) is not { } call)
        {
            return CallEndpoints.NotFound();
        }

        var name = request.UserId is null ? CallEndpoints.Central
            : await db.Set<User>().AsNoTracking().Where(u => u.Id == request.UserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
        if (name is null)
        {
            return CallEndpoints.Validation("Diesen Benutzer gibt es nicht.");
        }

        if (call.HandledByUserId != request.UserId)
        {
            call.Assign(request.UserId);
            service.Record(id, InquiryEntryKind.Assigned, name, user.UserId);
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.Ok(await DetailAsync(call, db, service, files, mail, http, cancellationToken));
    }

    private static async Task<Results<Ok<InquiryDetailResponse>, ProblemHttpResult>> StatusPageAsync(Guid id, InquiryStatusPageRequest request, EstrichOneDbContext db,
        InquiryService service, IStoredFiles files, IMailService mail, HttpRequest http, CancellationToken cancellationToken)
    {
        if (await FindAsync(db, id, cancellationToken) is not { } call)
        {
            return CallEndpoints.NotFound();
        }

        if (request.Enabled)
        {
            service.OpenStatusPage(call);
        }
        else
        {
            call.CloseStatusPage();
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await DetailAsync(call, db, service, files, mail, http, cancellationToken));
    }

    // Webformulare

    private static async Task<List<InquiryFormResponse>> FormsAsync(IReadOnlyList<InquiryForm> forms, EstrichOneDbContext db, InquiryService service,
        IDataProtectionProvider protection, TimeProvider clock, HttpRequest request, CancellationToken cancellationToken)
    {
        var ids = forms.Select(f => f.Id).ToList();
        var userIds = forms.Select(f => f.ResponsibleUserId).OfType<Guid>().Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var counts = await db.Set<CallRecord>().AsNoTracking().Where(c => c.FormId != null && ids.Contains(c.FormId.Value)).GroupBy(c => c.FormId!.Value)
            .Select(g => new { g.Key, Count = g.Count(), Last = g.Max(c => c.CalledAt) }).ToDictionaryAsync(g => g.Key, cancellationToken);
        var baseUrl = service.BaseUrl(request);
        return forms.Select(f =>
        {
            var url = $"{baseUrl}/formular/{f.Key}";
            var count = counts.GetValueOrDefault(f.Id);
            return new InquiryFormResponse(f.Id, f.Key, f.Name, f.Title, f.Intro, f.SubmitText, f.ThanksText, f.ConsentText, f.PrivacyUrl, f.Color, f.ShowLogo, f.Active, f.Fields,
                f.Sites, f.NotifyEmails, f.ResponsibleUserId, f.ResponsibleUserId is { } responsible ? users.GetValueOrDefault(responsible) : CallEndpoints.Central, f.ConfirmByMail, f.ConfirmText, f.StatusPage, f.Steps, f.Version, f.UpdatedAt, url,
                $"/formular/{f.Key}?vorschau={PublicInquiryEndpoints.PreviewToken(protection, f.Key, clock.GetUtcNow())}", EmbedCode(f, baseUrl), count?.Count ?? 0, count?.Last);
        }).ToList();
    }

    /// <summary>Rahmen mit Titel und kleinem Skript, das die Höhe an den Inhalt anpasst; ohne Skript bleibt der Rahmen mit fester Höhe benutzbar.</summary>
    private static string EmbedCode(InquiryForm form, string baseUrl) => $$"""
        <iframe id="anfrage-{{form.Key}}" src="{{baseUrl}}/formular/{{form.Key}}?einbetten=1" title="{{CustomerMailHtml.Encode(form.Title)}}" style="width:100%;height:760px;border:0" loading="lazy"></iframe>
        <script>
        (function () {
          var rahmen = document.getElementById("anfrage-{{form.Key}}"), leisten = [];
          addEventListener("message", function (e) {
            if (e.origin !== "{{baseUrl}}" || !e.data || e.data.estrichoneFormular !== "{{form.Key}}") return;
            if (e.data.hoehe) rahmen.style.height = e.data.hoehe + 8 + "px";
            if (!("eingabe" in e.data)) return;
            // Feste Leisten am unteren Rand verdecken am Handy sonst das Formular, solange die Tastatur offen ist.
            leisten.forEach(function (l) { l[0].style.visibility = l[1]; });
            leisten = !e.data.eingabe || !matchMedia("(pointer: coarse)").matches ? [] : Array.from(document.body.querySelectorAll("*")).filter(function (x) {
              var r = x.getBoundingClientRect();
              return getComputedStyle(x).position === "fixed" && !x.contains(rahmen) && r.height > 0 && r.height < innerHeight / 2 && r.top > innerHeight / 2;
            }).map(function (x) { var l = [x, x.style.visibility]; x.style.visibility = "hidden"; return l; });
          });
        })();
        </script>
        """;

    private static async Task<Ok<List<InquiryFormResponse>>> ListFormsAsync(EstrichOneDbContext db, InquiryService service, IDataProtectionProvider protection, TimeProvider clock,
        HttpRequest request, CancellationToken cancellationToken) =>
        TypedResults.Ok(await FormsAsync(await db.Set<InquiryForm>().AsNoTracking().OrderBy(f => f.Name).ToListAsync(cancellationToken), db, service, protection, clock, request, cancellationToken));

    private static async Task<Results<Ok<InquiryFormResponse>, ProblemHttpResult>> GetFormAsync(Guid id, EstrichOneDbContext db, InquiryService service,
        IDataProtectionProvider protection, TimeProvider clock, HttpRequest request, CancellationToken cancellationToken) =>
        await db.Set<InquiryForm>().AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, cancellationToken) is { } form
            ? TypedResults.Ok((await FormsAsync([form], db, service, protection, clock, request, cancellationToken))[0])
            : FormNotFound();

    private static async Task<Results<Ok<InquiryFormResponse>, ProblemHttpResult>> SaveFormAsync(Guid id, SaveInquiryFormRequest request, EstrichOneDbContext db,
        InquiryService service, IDataProtectionProvider protection, TimeProvider clock, ICurrentUser user, IAuditLog audit, HttpRequest http, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            return CallEndpoints.Validation("Die ID fehlt.");
        }

        var form = await db.Set<InquiryForm>().IgnoreQueryFilters().SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (form?.DeletedAt is not null)
        {
            return FormNotFound();
        }

        var created = form is null;
        if (form is null)
        {
            form = InquiryForm.Create(id);
            db.Add(form);
        }
        else if (request.Version is { } version && version != form.Version)
        {
            return Changed();
        }

        if (request.ResponsibleUserId is { } responsible && !await db.Set<User>().AnyAsync(u => u.Id == responsible, cancellationToken))
        {
            return CallEndpoints.Validation("Den zuständigen Benutzer gibt es nicht.");
        }

        try
        {
            form.Update(new InquiryFormDetails(request.Name, request.Title, request.Intro, request.SubmitText, request.ThanksText, request.ConsentText, request.PrivacyUrl,
                request.Color, request.ShowLogo, request.Active, request.Fields, request.Sites ?? [], request.NotifyEmails ?? [], request.ResponsibleUserId, request.ConfirmByMail,
                request.ConfirmText, request.StatusPage, request.Steps, user.UserId));
        }
        catch (ArgumentException exception)
        {
            return CallEndpoints.Validation(exception.Message);
        }

        audit.Record(created ? "inquiry_form.created" : "inquiry_form.changed", user.UserId, "inquiryForm", id.ToString(),
            new Dictionary<string, string?> { ["name"] = form.Name, ["active"] = form.Active ? "true" : "false" });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Changed();
        }

        return TypedResults.Ok((await FormsAsync([form], db, service, protection, clock, http, cancellationToken))[0]);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteFormAsync(Guid id, EstrichOneDbContext db, TimeProvider clock, ICurrentUser user, IAuditLog audit,
        CancellationToken cancellationToken)
    {
        if (await db.Set<InquiryForm>().SingleOrDefaultAsync(f => f.Id == id, cancellationToken) is not { } form)
        {
            return FormNotFound();
        }

        form.Delete(clock.GetUtcNow());
        audit.Record("inquiry_form.deleted", user.UserId, "inquiryForm", id.ToString(), new Dictionary<string, string?> { ["name"] = form.Name });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static ProblemHttpResult Changed() => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Inzwischen geändert",
        detail: "Das Formular wurde inzwischen von jemand anderem geändert. Bitte neu laden.", extensions: new Dictionary<string, object?> { ["code"] = "VERSION_CONFLICT" });

    private static ProblemHttpResult FormNotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Nicht gefunden",
        detail: "Dieses Formular gibt es nicht mehr.", extensions: new Dictionary<string, object?> { ["code"] = "INQUIRY_FORM_NOT_FOUND" });
}
