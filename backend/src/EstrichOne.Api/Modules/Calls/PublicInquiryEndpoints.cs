using System.Globalization;
using System.Security.Cryptography;
using EstrichOne.Api.Infrastructure.Http;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Notices.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;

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
    private const long MaxBody = (InquiryPages.MaxTotalMegabytes + 1) * 1024L * 1024L;
    private static readonly TimeSpan MinFillTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxFillTime = TimeSpan.FromHours(24);
    private static readonly Dictionary<string, string> Empty = [];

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

    private static async Task<InquiryPageFrame> FrameAsync(HttpContext http, string? color, CancellationToken cancellationToken)
    {
        var companies = http.RequestServices.GetRequiredService<ICompanyProfiles>();
        return new InquiryPageFrame(await companies.GetDisplayNameAsync(cancellationToken),
            await http.RequestServices.GetRequiredService<IPdfBranding>().HasLogoAsync(cancellationToken), color ?? InquiryForm.DefaultColor, http.Request.Query["einbetten"] == "1",
            await companies.GetProfileAsync(cancellationToken),
            http.RequestServices.GetRequiredService<IMaintenanceOutlook>().StartsWithin(TimeSpan.FromHours(1)));
    }

    private static IResult Html(HttpContext http, Func<string, string> render, IReadOnlyList<string>? framing, int status = StatusCodes.Status200OK)
    {
        var nonce = InquiryPages.Nonce();
        http.Items[SecurityHeadersMiddleware.PagePolicyKey] = InquiryPages.Policy(nonce, framing);
        return Results.Content(render(nonce), "text/html; charset=utf-8", null, status);
    }

    private static async Task<bool> ModuleOffAsync(HttpContext http, CancellationToken cancellationToken) =>
        !(await http.RequestServices.GetRequiredService<ISystemSettings>().GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Calls);

    private static async Task<IResult> UnavailableAsync(HttpContext http, IReadOnlyList<string>? framing, CancellationToken cancellationToken)
    {
        var frame = await FrameAsync(http, null, cancellationToken);
        return Html(http, nonce => InquiryPages.Notice("Formular nicht verfügbar", "Dieses Formular ist zurzeit nicht erreichbar. Bitte nehmen Sie direkt Kontakt mit uns auf.",
            frame, nonce), framing ?? [], StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> FormAsync(string key, HttpContext http, InquiryService service, IDataProtectionProvider protection, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var form = await service.FindFormAsync(key, cancellationToken);
        var preview = form is not null && IsPreview(http, form.Key, protection, clock);
        if (form is null || await ModuleOffAsync(http, cancellationToken) || (!form.Active && !preview))
        {
            return await UnavailableAsync(http, form?.Sites, cancellationToken);
        }

        var view = new InquiryFormView(form, preview ? string.Empty : NewTicket(protection, form, clock.GetUtcNow()), Empty, Empty, null, preview);
        var frame = await FrameAsync(http, form.Color, cancellationToken);
        return Html(http, nonce => InquiryPages.Form(view, frame, nonce), form.Sites);
    }

    private static async Task<IResult> SubmitAsync(string key, HttpContext http, InquiryService service, IDataProtectionProvider protection, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var form = await service.FindFormAsync(key, cancellationToken);
        if (form is null || !form.Active || await ModuleOffAsync(http, cancellationToken))
        {
            return await UnavailableAsync(http, form?.Sites, cancellationToken);
        }

        var frame = await FrameAsync(http, form.Color, cancellationToken);
        var now = clock.GetUtcNow();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);

        IResult Again(string? message, Guid? id = null, int status = StatusCodes.Status422UnprocessableEntity) => Html(http, nonce => InquiryPages.Form(
            new InquiryFormView(form, NewTicket(protection, form, now.Subtract(MinFillTime), id), values, errors, message, false), frame, nonce), form.Sites, status);

        var (posted, files, problem) = await ReadAsync(http, cancellationToken);
        if (posted is null)
        {
            return Again(problem, status: StatusCodes.Status413PayloadTooLarge);
        }

        // Automatische Einträge: freundlich danken, nichts speichern.
        if (!string.IsNullOrEmpty(posted["_webseite"]))
        {
            return Html(http, nonce => InquiryPages.Thanks(form, null, null, frame, nonce), form.Sites);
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

        if (await service.IsFloodedAsync(form.Id, cancellationToken))
        {
            return Again("Gerade gehen sehr viele Anfragen ein. Bitte versuchen Sie es später erneut oder rufen Sie uns an.", id, StatusCodes.Status429TooManyRequests);
        }

        switch (await service.RepetitionAsync(id, values, cancellationToken))
        {
            case { Number: { } number }:
                // Dieselbe Anfrage liegt schon vor: bestätigen, aber weder doppelt anlegen noch den Link zum Kundenportal zeigen.
                return Html(http, nonce => InquiryPages.Thanks(form, new InquiryReceipt(number, null, false), null, frame, nonce), form.Sites);
            case { TooMany: true }:
                return Again("Von Ihnen liegen heute bereits mehrere Anfragen vor. Bitte rufen Sie uns an, wenn Sie etwas ergänzen möchten.", id, StatusCodes.Status429TooManyRequests);
        }

        var baseUrl = service.BaseUrl(http.Request);
        var receipt = await service.SubmitAsync(form, new InquirySubmission(id, values.Where(v => v.Key[0] != '_').ToDictionary(), files), baseUrl, cancellationToken);
        return Html(http, nonce => InquiryPages.Thanks(form, receipt, receipt.StatusToken is { } token ? InquiryService.StatusUrl(baseUrl, token) : null, frame, nonce), form.Sites);
    }

    private static async Task<IResult> InvalidLinkAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var frame = await FrameAsync(http, null, cancellationToken);
        return Html(http, nonce => InquiryPages.Notice("Link nicht gültig", "Zu diesem Link gibt es keine Anfrage mehr. Bitte nehmen Sie direkt Kontakt mit uns auf.", frame, nonce),
            null, StatusCodes.Status404NotFound);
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
        return Html(http, nonce => InquiryPages.Status(call, entries, files, error, draft, sent, frame, nonce), null,
            error is null ? StatusCodes.Status200OK : StatusCodes.Status422UnprocessableEntity);
    }

    private static async Task<IResult> MessageAsync(string token, HttpContext http, InquiryService service, CancellationToken cancellationToken)
    {
        if (await ModuleOffAsync(http, cancellationToken) || await service.ResolveAsync(token, cancellationToken) is not { } call)
        {
            return await InvalidLinkAsync(http, cancellationToken);
        }

        var (posted, files, problem) = await ReadAsync(http, cancellationToken);
        var text = InquiryService.Clean(posted?["text"], true);
        var error = problem ?? (text.Length == 0 ? "Bitte eine Nachricht eingeben." : text.Length > 3000 ? "Die Nachricht ist zu lang (höchstens 3000 Zeichen)." : null)
            ?? await service.CustomerMessageAsync(call, text, files, service.BaseUrl(http.Request), cancellationToken);
        if (error is not null)
        {
            return await StatusPageAsync(http, service, call, error, text, false, cancellationToken);
        }

        // Nach dem Senden neu laden lassen, ohne die Nachricht zu wiederholen (relativ, damit jede Serveradresse stimmt).
        return Results.LocalRedirect($"~/anfrage/{token}?gesendet=1#meldung");
    }

    private static async Task<(IFormCollection? Form, IReadOnlyList<InquiryUpload> Files, string? Problem)> ReadAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var tooLarge = $"Die Dateien sind zusammen zu groß (höchstens {InquiryPages.MaxTotalMegabytes} MB).";
        if (!http.Request.HasFormContentType)
        {
            return (null, [], "Die Eingaben konnten nicht gelesen werden. Bitte noch einmal absenden.");
        }

        if (http.Request.ContentLength > MaxBody)
        {
            return (null, [], tooLarge);
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxBody;
        }

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = MaxBody, ValueLengthLimit = 64 * 1024, ValueCountLimit = 100 }, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException)
        {
            return (null, [], tooLarge);
        }

        var chosen = form.Files.Where(f => f.Length > 0).ToList();
        if (chosen.Count > InquiryPages.MaxFiles)
        {
            return (form, [], $"Bitte höchstens {InquiryPages.MaxFiles} Dateien auswählen.");
        }

        var files = new List<InquiryUpload>();
        foreach (var file in chosen)
        {
            if (file.Length > InquiryPages.MaxFileMegabytes * 1024L * 1024L)
            {
                return (form, [], $"Jede Datei darf höchstens {InquiryPages.MaxFileMegabytes} MB groß sein.");
            }

            using var memory = new MemoryStream((int)file.Length);
            await file.CopyToAsync(memory, cancellationToken);
            var content = memory.ToArray();
            var extension = InquirySpam.Extension(content);
            if (extension is null)
            {
                return (form, [], "Bitte nur Fotos (JPEG, PNG, WebP, HEIC) oder PDF-Dateien auswählen.");
            }

            if (extension == ".pdf" && InquirySpam.HasActiveContent(content))
            {
                return (form, [], "Diese PDF-Datei enthält Programmcode oder eingebettete Dateien und wird aus Sicherheitsgründen nicht angenommen. Bitte als einfache PDF oder als Foto senden.");
            }

            files.Add(new InquiryUpload(SafeName(file.FileName, extension), content));
        }

        return (form, files, null);
    }

    /// <summary>Dateiname ohne Pfad; die Endung richtet sich nach dem geprüften Inhalt, nie nach der Angabe des Absenders.</summary>
    internal static string SafeName(string name, string extension)
    {
        var last = InquiryService.Clean(name.Replace('\\', '/').Split('/')[^1], false);
        var stem = Path.GetExtension(last) is { Length: > 1 and <= 6 } ending ? last[..^ending.Length] : last;
        stem = string.Concat(stem.Where(c => !char.IsControl(c) && !"<>:\"|?*".Contains(c, StringComparison.Ordinal))).Trim(' ', '.');
        return (stem.Length == 0 ? "Datei" : stem.Length > 140 ? stem[..140] : stem) + extension;
    }
}
