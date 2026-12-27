using System.Globalization;
using System.Net;
using System.Text;
using EstrichOne.Api.Modules.Notices.Exports;
using EstrichOne.Api.Modules.Organization.Exports;

namespace EstrichOne.Api.Modules.Notices;

/// <summary>
/// Hinweisseite für Kunden während Wartung, Update und Wiederherstellung sowie bei einer technischen Störung: Statt Webformular und Kundenportal steht dort, wie sie den
/// Betrieb direkt erreichen (E-Mail und Telefon aus den Firmendaten). Die Seite liegt zusätzlich als Datei im Statusverzeichnis,
/// damit Caddy und der Container des Kundenportals sie auch zeigen, solange die API nicht läuft (deploy/Caddyfile, <c>kundenhinweis</c>
/// und <c>kundenstoerung</c>).
/// Sie enthält keine Eingaben und keine Anmeldung und darf deshalb auf jeder Website im Rahmen erscheinen.
/// </summary>
public sealed partial class CustomerNotice(UpdateMaintenanceReader updates, IServiceScopeFactory scopes, ILogger<CustomerNotice> logger) : BackgroundService
{
    public const string FileName = "kundenhinweis.html";
    /// <summary>Dieselbe Seite für eine Störung ohne angekündigte Wartung.</summary>
    public const string OutageFileName = "kundenstoerung.html";
    public const string Policy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors *";
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);
    private static readonly string[] CustomerPages = ["/api/v1/public/inquiries", "/api/v1/public/customer"];

    private CompanyInfo? _company;

    public string Html { get; private set; } = Build(null);

    private string _outage = Build(null, outage: true);

    public static bool IsCustomerPage(PathString path) => CustomerPages.Any(p => path.StartsWithSegments(p));

    /// <summary>Firmendaten neu lesen; schreibt die Datei nur bei einer Änderung.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        _company = await scope.ServiceProvider.GetRequiredService<ICompanyProfiles>().GetProfileAsync(cancellationToken);
        Html = Build(_company);
        _outage = Build(_company, outage: true);
        if (updates.Path is not { } state || Path.GetDirectoryName(state) is not { Length: > 0 } directory || !Directory.Exists(directory))
        {
            return;
        }

        await SaveAsync(Path.Combine(directory, FileName), Html, cancellationToken);
        await SaveAsync(Path.Combine(directory, OutageFileName), _outage, cancellationToken);
    }

    private static async Task SaveAsync(string file, string html, CancellationToken cancellationToken)
    {
        if (File.Exists(file) && await File.ReadAllTextAsync(file, cancellationToken) == html)
        {
            return;
        }

        await File.WriteAllTextAsync(file + ".tmp", html, cancellationToken);
        File.Move(file + ".tmp", file, overwrite: true);
    }

    /// <summary>Unerwarteter Fehler auf einer Kundenseite: Störungsseite mit den Kontaktdaten des Betriebs statt technischer Antwort.</summary>
    public Task WriteOutageAsync(HttpContext context) => WriteAsync(context, _outage, StatusCodes.Status500InternalServerError);

    /// <summary>Sperre des Kundenportals: Kundenseiten bekommen die Hinweisseite, Freigabelinks und Subunternehmerportal 503 <c>PORTAL_CLOSED</c>.</summary>
    public async Task WriteClosedAsync(HttpContext context, PortalClosure closure)
    {
        // Firmendaten der letzten Aktualisierung (höchstens zwei Minuten alt); direkt nach dem Start einmal nachladen.
        if (_company is null)
        {
            await RefreshAsync(context.RequestAborted);
        }

        if (closure.EndsAt is { } end)
        {
            context.Response.Headers.RetryAfter = Math.Max(60, (int)(end - DateTimeOffset.UtcNow).TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        if (IsCustomerPage(context.Request.Path))
        {
            await WriteAsync(context, Build(_company, closure));
            return;
        }

        context.Response.Headers.CacheControl = "no-store";
        await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: closure.Title,
            detail: closure.Message ?? "Diese Seite ist vorübergehend nicht verfügbar. Bitte nehmen Sie in dieser Zeit direkt Kontakt mit uns auf.",
            extensions: new Dictionary<string, object?> { ["code"] = "PORTAL_CLOSED", ["endsAt"] = closure.EndsAt, ["contact"] = _company }).ExecuteAsync(context);
    }

    public Task WriteAsync(HttpContext context) => WriteAsync(context, Html);

    private static Task WriteAsync(HttpContext context, string html, int status = StatusCodes.Status503ServiceUnavailable)
    {
        // Die Wartungssperre steht vor den übrigen Middlewares, die Kopfzeilen setzt die Seite daher selbst.
        context.Response.Headers.ContentSecurityPolicy = Policy;
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Robots-Tag"] = "noindex";
        if (string.IsNullOrEmpty(context.Response.Headers.RetryAfter))
        {
            context.Response.Headers.RetryAfter = "60";
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        return context.Response.WriteAsync(html, context.RequestAborted);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RefreshAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Datenbank gerade nicht erreichbar oder Verzeichnis nicht schreibbar: der letzte Stand bleibt gültig.
                LogNotRefreshed(logger, exception);
            }

            try
            {
                await Task.Delay(Interval, TimeProvider.System, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    internal static string Build(CompanyInfo? company, PortalClosure? closure = null, bool outage = false)
    {
        static string E(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);
        var rows = new StringBuilder();
        void Row(string label, string value) => rows.Append("<div><dt>").Append(label).Append("</dt><dd>").Append(value).Append("</dd></div>");
        if (closure?.EndsAt is { } end)
        {
            Row("Verfügbar", $"voraussichtlich ab {TimeZoneInfo.ConvertTime(end, Berlin).ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture)} Uhr");
        }

        if (company?.Phone is { Length: > 0 } phone)
        {
            Row("Telefon", $"<a href=\"tel:{E(string.Concat(phone.Where(c => char.IsAsciiDigit(c) || c == '+')))}\">{E(phone)}</a>");
        }

        if (company?.Email is { Length: > 0 } email)
        {
            Row("E-Mail", $"<a href=\"mailto:{E(Uri.EscapeDataString(email).Replace("%40", "@", StringComparison.Ordinal))}?subject=Anfrage\">{E(email)}</a>");
        }

        var way = company?.Email is { Length: > 0 } ? "Bitte senden Sie uns Ihre Anfrage in dieser Zeit direkt per E-Mail."
            : "Bitte nehmen Sie in dieser Zeit direkt Kontakt mit uns auf.";
        var title = closure?.Title ?? (outage ? "Technische Störung" : "Wartungsarbeiten");
        var text = closure?.Message is { } message ? $"<p>{E(message).ReplaceLineEndings("<br>")}</p><p>{way}</p>" 
            : outage ? $"<p>Diese Seite ist wegen einer technischen Störung gerade nicht verfügbar. {way}</p>"
            : $"<p>Diese Seite ist gerade nicht verfügbar. {way}</p>";
        return $$"""
            <!doctype html>
            <html lang="de">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex">
            <meta http-equiv="refresh" content="60">
            <title>{{title}}</title>
            <style>
            *{box-sizing:border-box}
            body{margin:0;min-height:100vh;display:grid;place-items:center;padding:24px 16px;background:#f2f4f7;color:#12233d;font:16px/1.5 "IBM Plex Sans","Segoe UI",system-ui,-apple-system,Roboto,Arial,sans-serif}
            main{width:100%;max-width:520px;padding:32px 40px 40px;background:#fff;border:1px solid #dce2ea;overflow-wrap:anywhere}
            .betrieb{margin:0 -40px 32px;padding:0 40px 24px;border-bottom:1px solid #dce2ea;font-weight:600;line-height:1.4}
            h1{margin:0 0 12px;font-size:24px;line-height:1.3;font-weight:600}
            p{margin:0 0 12px}a{color:#0f62fe}
            dl{margin:24px 0 0;border-bottom:1px solid #dce2ea}dl div{display:grid;grid-template-columns:120px minmax(0,1fr);gap:16px;align-items:baseline;padding:10px 0;border-top:1px solid #dce2ea}
            dt{color:#4a5b73;font-size:14px}dd{margin:0}
            .klein{margin:24px 0 0;color:#4a5b73;font-size:14px}
            @media(max-width:560px){body{padding:0;place-items:stretch;background:#fff}main{border:0;padding:24px 16px}.betrieb{margin:0 -16px 24px;padding:0 16px 20px}h1{font-size:22px}dl div{grid-template-columns:104px minmax(0,1fr)} }
            </style>
            </head>
            <body><!--email_off-->
            <main>
            {{(company?.Name is { Length: > 0 } name ? $"<div class=\"betrieb\">{E(name)}</div>" : string.Empty)}}
            <h1>{{title}}</h1>
            {{text}}
            {{(rows.Length > 0 ? $"<dl>{rows}</dl>" : string.Empty)}}
            <p class="klein">Zuletzt gesendete Eingaben sind möglicherweise nicht angekommen. Die Seite wird automatisch neu geladen.</p>
            </main><!--/email_off-->
            </body>
            </html>
            """;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hinweisseite für Kunden nicht erneuert.")]
    private static partial void LogNotRefreshed(ILogger logger, Exception exception);
}

internal sealed class MaintenanceOutlook(NoticeStore store, UpdateMaintenanceReader updates, TimeProvider clock) : IMaintenanceOutlook
{
    public UpcomingPause? StartsWithin(TimeSpan period, PathString page)
    {
        var now = clock.GetUtcNow();
        if (updates.Current() is { Blocking: false } update)
        {
            return new UpcomingPause(update.PhaseEndsAt ?? now, "Wartungsarbeiten");
        }

        var closure = store.Instance.Portal is { } portal && portal.Covers(page) ? new UpcomingPause(portal.StartsAt, portal.Title) : null;
        return new[] { store.Current.Maintenance, store.Instance.Maintenance }.OfType<MaintenanceWindow>().Select(w => new UpcomingPause(w.StartsAt, "Wartungsarbeiten"))
            .Append(closure).OfType<UpcomingPause>().Where(p => p.At > now && p.At - now <= period).MinBy(p => p.At);
    }
}
