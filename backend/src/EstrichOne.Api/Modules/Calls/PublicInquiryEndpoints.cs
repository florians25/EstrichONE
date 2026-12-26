using System.Globalization;
using System.Security.Cryptography;
using EstrichOne.Api.Infrastructure.Http;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Portal;
using Microsoft.AspNetCore.DataProtection;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>
/// Seiten für Kunden ohne Anmeldung: Webformular (/formular/{key}) und Kundenportal (/anfrage/{token}); der Reverse Proxy leitet beide Adressen
/// hierher. Schutz: Grenze je Adresse, unsichtbares Feld, signierte Kennung mit Mindestzeit, Grenze je Formular,
/// Prüfung auf Werbung, Dateien nur als PDF oder Bild und nach Inhalt geprüft.
/// </summary>
internal static class PublicInquiryEndpoints
{
    public const string ViewPolicy = "inquiry-view";
    public const string SendPolicy = "inquiry-send";
    private static readonly TimeSpan MinFillTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxFillTime = TimeSpan.FromHours(24);
    private static readonly Dictionary<string, string> Empty = [];

    /// <summary>Reine Hinweise ohne Formular dürfen überall erscheinen, sonst zeigt der Browser seine eigene Sperrmeldung.</summary>
    private static readonly string[] Anywhere = ["*"];

    public static void Map(IEndpointRouteBuilder api)
    {
        var open = api.MapGroup("/public/inquiries").AllowAnonymous().ExcludeFromDescription().AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            context.HttpContext.Response.Headers["X-Robots-Tag"] = "noindex";
            return await next(context);
        });
        open.MapGet("/forms/{key}", FormAsync).RequireRateLimiting(ViewPolicy);
        open.MapPost("/forms/{key}", SubmitAsync).RequireRateLimiting(SendPolicy).DisableAntiforgery();
        open.MapGet("/start", StartAsync).RequireRateLimiting(ViewPolicy);
        open.MapGet("/status/{token}", StatusAsync).RequireRateLimiting(ViewPolicy);
        open.MapPost("/status/{token}", MessageAsync).RequireRateLimiting(SendPolicy).DisableAntiforgery();
    }

    private static IDataProtector Tickets(IDataProtectionProvider protection) => protection.CreateProtector("EstrichOne.Inquiries.Ticket.v1");

    /// <summary>Link zur Vorschau eines Formulars im Büro (auch wenn es noch ausgeschaltet ist), eine Stunde gültig.</summary>
    public static string PreviewToken(IDataProtectionProvider protection, string key, DateTimeOffset now) =>
        Tickets(protection).Protect($"vorschau|{key}|{now.AddHours(1).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}");

    private static bool IsPreview(HttpContext http, string key, IDataProtectionProvider protection, TimeProvider clock) =>
        Read(protection, http.Request.Query["vorschau"]) is ["vorschau", var k, var until] && k == key
        && long.TryParse(until, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > clock.GetUtcNow().ToUnixTimeSeconds();

    private static string NewTicket(IDataProtectionProvider protection, InquiryForm form, DateTimeOffset now, Guid? id = null) =>
        Tickets(protection).Protect($"{form.Key}|{(id ?? Guid.CreateVersion7(now)):N}|{now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}");

    private static string[]? Read(IDataProtectionProvider protection, string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 1000)
        {
            return null;
        }

        try
        {
            return Tickets(protection).Unprotect(value).Split('|');
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static Task<PortalFrame> FrameAsync(HttpContext http, string? color, CancellationToken cancellationToken) =>
        PortalFrames.ReadAsync(http, color ?? InquiryForm.DefaultColor, cancellationToken);

    /// <summary>Als Daten für den Container „portal“, sonst als fertige Seite.</summary>
    private static IResult Send(HttpContext http, InquiryPage page, int status = StatusCodes.Status200OK)
    {
        if (http.Request.Headers.Accept.Contains(InquiryPage.MediaType))
        {
            return Results.Json(page, InquiryPage.Json, InquiryPage.MediaType, status);
        }

        var nonce = InquiryPages.Nonce();
        http.Items[SecurityHeadersMiddleware.PagePolicyKey] = InquiryPages.Policy(nonce, page.Framing);
        return Results.Content(page.Render(nonce), "text/html; charset=utf-8", null, status);
    }

    private static async Task<bool> ModuleOffAsync(HttpContext http, CancellationToken cancellationToken) =>
        !(await http.RequestServices.GetRequiredService<ISystemSettings>().GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Calls);

    private static async Task<IResult> UnavailableAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var frame = await FrameAsync(http, null, cancellationToken);
        return Send(http, new InquiryPage(frame, Anywhere, Notice: new InquiryNoticeView("Formular nicht verfügbar",
            "Dieses Formular ist zurzeit nicht erreichbar. Bitte nehmen Sie direkt Kontakt mit uns auf.")), StatusCodes.Status404NotFound);
    }

    /// <summary>Herkunft der Website, die das Formular einbettet, obwohl sie nicht freigegeben ist; null, wenn alles stimmt oder nicht erkennbar.</summary>
    private static string? ForeignSite(HttpContext http, InquiryForm form)
    {
        if (http.Request.Query["einbetten"] != "1" || !Uri.TryCreate(http.Request.Headers.Referer, UriKind.Absolute, out var from) || from.Scheme is not ("https" or "http")
            || string.Equals(from.Host, http.Request.Host.Host, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var origin = from.GetLeftPart(UriPartial.Authority);
        return form.Allows(origin) ? null : origin;
    }

    private static async Task<IResult> FormAsync(string key, HttpContext http, InquiryService service, IDataProtectionProvider protection, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var form = await service.FindFormAsync(key, cancellationToken);
        var preview = form is not null && IsPreview(http, form.Key, protection, clock);
        if (form is null || await ModuleOffAsync(http, cancellationToken) || (!form.Active && !preview))
        {
            return await UnavailableAsync(http, cancellationToken);
        }

        if (!preview && ForeignSite(http, form) is { } site)
        {
            return Send(http, new InquiryPage(await FrameAsync(http, form.Color, cancellationToken), Anywhere, Notice: new InquiryNoticeView("Formular noch nicht freigegeben",
                $"Diese Website darf das Formular noch nicht zeigen: {site}\n\nFür den Betreiber: Tragen Sie die Adresse in EstrichONE unter Anfragen, Webformulare im Formular bei „Website und Datenschutz“ ein.")),
                StatusCodes.Status403Forbidden);
        }

        var view = new InquiryFormView(InquiryFormText.Of(form), preview ? string.Empty : NewTicket(protection, form, clock.GetUtcNow()), Empty, Empty, null, preview);
        var frame = await FrameAsync(http, form.Color, cancellationToken);
        return Send(http, new InquiryPage(frame, form.Framing(), Form: view));
    }

    private static async Task<IResult> SubmitAsync(string key, HttpContext http, InquiryService service, IDataProtectionProvider protection, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var form = await service.FindFormAsync(key, cancellationToken);
        if (form is null || !form.Active || await ModuleOffAsync(http, cancellationToken))
        {
            return await UnavailableAsync(http, cancellationToken);
        }

        var frame = await FrameAsync(http, form.Color, cancellationToken);
        var text = InquiryFormText.Of(form);
        var now = clock.GetUtcNow();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);

        IResult Again(string? message, Guid? id = null, int status = StatusCodes.Status422UnprocessableEntity) => Send(http, new InquiryPage(
            frame, form.Framing(), Form: new InquiryFormView(text, NewTicket(protection, form, now.Subtract(MinFillTime), id), values, errors, message, false)), status);
        IResult Thanks(string? number, bool mailQueued = false, string? statusUrl = null) =>
            Send(http, new InquiryPage(frame, form.Framing(), Thanks: new InquiryThanksView(text, number, mailQueued, statusUrl)));

        var (posted, files, problem) = await PortalUploads.ReadAsync(http, cancellationToken);
        if (posted is null)
        {
            return Again(problem, status: StatusCodes.Status413PayloadTooLarge);
        }

        // Automatische Einträge: freundlich danken, nichts speichern.
        if (!string.IsNullOrEmpty(posted["_webseite"]))
        {
            return Thanks(null);
        }

        foreach (var field in form.Fields)
        {
            if (field.Kind == InquiryFieldKind.Files)
            {
                if (problem is not null || (field.Required && files.Count == 0))
                {
                    errors[field.Key] = problem ?? "Bitte mindestens eine Datei auswählen.";
                }

                continue;
            }

            var (value, error) = InquiryService.Check(field, posted[field.Key]);
            if (value is not null)
            {
                values[field.Key] = value;
                error ??= InquirySpam.Check(field, value);
            }

            if (error is not null)
            {
                errors[field.Key] = error;
            }
        }

        // Ohne Dateifeld nimmt das Formular keine Dateien an.
        if (form.Fields.All(f => f.Kind != InquiryFieldKind.Files))
        {
            files = [];
        }

        if (InquiryService.Clean(posted["_einwilligung"], false).Length > 0)
        {
            values["_einwilligung"] = "ja";
        }
        else
        {
            errors["_einwilligung"] = "Bitte bestätigen, damit wir Ihre Anfrage bearbeiten dürfen.";
        }

        if (errors.Count == 0 && !values.ContainsKey(InquiryFieldKeys.Email) && !values.ContainsKey(InquiryFieldKeys.Phone))
        {
            errors[form.Fields.First(f => f.Key is InquiryFieldKeys.Email or InquiryFieldKeys.Phone).Key] = "Bitte E-Mail oder Telefon angeben, damit wir antworten können.";
        }

        var ticket = Read(protection, posted["_kennung"]);
        var id = Guid.Empty;
        var valid = ticket is [var k, var i, var t] && k == form.Key && Guid.TryParseExact(i, "N", out id)
            && long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var opened)
            && now - DateTimeOffset.FromUnixTimeSeconds(opened) is var age && age >= MinFillTime && age <= MaxFillTime;
        if (errors.Count > 0)
        {
            var note = files.Count > 0 ? "Bitte prüfen Sie die markierten Felder und wählen Sie Ihre Dateien erneut aus." : null;
            return Again(note, valid ? id : null);
        }

        if (!valid)
        {
            return Again("Das Formular war zu lange oder zu kurz geöffnet. Bitte senden Sie es noch einmal ab.");
        }

        // Gesperrte Absender: freundlich danken, nichts speichern und nichts verraten.
        if (await http.RequestServices.GetRequiredService<InquiryBlocking>().IsBlockedAsync(values.GetValueOrDefault(InquiryFieldKeys.Email),
            values.GetValueOrDefault(InquiryFieldKeys.Phone), cancellationToken))
        {
            return Thanks(null);
        }

        if (await service.IsFloodedAsync(form.Id, cancellationToken))
        {
            return Again("Gerade gehen sehr viele Anfragen ein. Bitte versuchen Sie es später erneut oder rufen Sie uns an.", id, StatusCodes.Status429TooManyRequests);
        }

        switch (await service.RepetitionAsync(id, values, cancellationToken))
        {
            case { Number: { } number }:
                // Dieselbe Anfrage liegt schon vor: bestätigen, aber weder doppelt anlegen noch den Link zum Kundenportal zeigen.
                return Thanks(number);
            case { TooMany: true }:
                return Again("Von Ihnen liegen heute bereits mehrere Anfragen vor. Bitte rufen Sie uns an, wenn Sie etwas ergänzen möchten.", id, StatusCodes.Status429TooManyRequests);
        }

        var baseUrl = service.BaseUrl(http.Request);
        var receipt = await service.SubmitAsync(form, new InquirySubmission(id, values.Where(v => v.Key[0] != '_').ToDictionary(), files), baseUrl, service.OfficeUrl(http.Request), cancellationToken);
        return Thanks(receipt.Number, receipt.MailQueued, receipt.StatusToken is { } token ? InquiryService.StatusUrl(baseUrl, token) : null);
    }

    /// <summary>Startseite der Kundenportal-Domain: mit eingeschaltetem Kundenbereich die Anmeldung, sonst der Hinweis auf den persönlichen Link.</summary>
    private static async Task<IResult> StartAsync(HttpContext http, CancellationToken cancellationToken) =>
        (await http.RequestServices.GetRequiredService<ISystemSettings>().GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.CustomerPortal) ? Results.LocalRedirect("~/kunde") :
        Send(http, new InquiryPage(await FrameAsync(http, null, cancellationToken), null, Notice: new InquiryNoticeView("Kundenportal",
            "Hier sehen Sie den Stand Ihrer Anfrage und geben Dokumente frei.\n\nBitte öffnen Sie dazu den persönlichen Link aus unserer E-Mail. Sie finden die E-Mail nicht mehr? "
            + "Melden Sie sich bei uns, wir senden Ihnen den Link gern erneut.")));

    private static async Task<IResult> InvalidLinkAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var frame = await FrameAsync(http, null, cancellationToken);
        return Send(http, new InquiryPage(frame, null, Notice: new InquiryNoticeView("Link nicht gültig",
            "Zu diesem Link gibt es keine Anfrage mehr. Bitte nehmen Sie direkt Kontakt mit uns auf.")), StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> StatusAsync(string token, HttpContext http, InquiryService service, CancellationToken cancellationToken) =>
        await ModuleOffAsync(http, cancellationToken) || await service.ResolveAsync(token, cancellationToken) is not { } call
            ? await InvalidLinkAsync(http, cancellationToken)
            : await StatusPageAsync(http, service, call, null, null, http.Request.Query["gesendet"] == "1", cancellationToken);

    private static async Task<IResult> StatusPageAsync(HttpContext http, InquiryService service, CallRecord call, string? error, string? draft, bool sent,
        CancellationToken cancellationToken)
    {
        var entries = await service.PublicEntriesAsync(call.Id, cancellationToken);
        var files = await service.PublicFileNamesAsync(call.Id, http.RequestServices.GetRequiredService<IStoredFiles>(), cancellationToken);
        var frame = await FrameAsync(http, await service.ColorAsync(call.FormId, cancellationToken), cancellationToken) with { Embedded = false };
        var view = new InquiryStatusView(call.Number ?? string.Empty, call.CalledAt, call.InquiryStatus, call.Subject, call.SiteStreet, call.SitePostalCode, call.SiteCity,
            call.AreaSquareMeters, call.ScreedType, call.DesiredStart,
            entries.Select(e => new InquiryMessageView(e.Kind == InquiryEntryKind.CustomerMessage, e.Text ?? string.Empty, e.At)).ToList(), files, error, draft, sent);
        return Send(http, new InquiryPage(frame, null, Inquiry: view),
            error is null ? StatusCodes.Status200OK : StatusCodes.Status422UnprocessableEntity);
    }

    private static async Task<IResult> MessageAsync(string token, HttpContext http, InquiryService service, CancellationToken cancellationToken)
    {
        if (await ModuleOffAsync(http, cancellationToken) || await service.ResolveAsync(token, cancellationToken) is not { } call)
        {
            return await InvalidLinkAsync(http, cancellationToken);
        }

        var (posted, files, problem) = await PortalUploads.ReadAsync(http, cancellationToken);
        var (text, invalid) = PortalFrames.Message(http, posted, 3000);
        var error = problem ?? invalid
            ?? await service.CustomerMessageAsync(call, text, files, service.OfficeUrl(http.Request), cancellationToken);
        if (error is not null)
        {
            return await StatusPageAsync(http, service, call, error, text, false, cancellationToken);
        }

        // Nach dem Senden neu laden lassen, ohne die Nachricht zu wiederholen (relativ, damit jede Serveradresse stimmt).
        return Results.LocalRedirect($"~/anfrage/{token}?gesendet=1#meldung");
    }
}
