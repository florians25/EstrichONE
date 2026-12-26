using System.Globalization;
using System.Net;
using System.Text;
using EstrichOne.Api.Modules.Notices.Exports;
using EstrichOne.Api.Modules.Organization.Exports;

namespace EstrichOne.Api.Modules.Notices;

/// <summary>
/// Hinweisseite für Kunden während Wartung, Update und Wiederherstellung: Statt Webformular und Kundenportal steht dort, wie sie den
/// Betrieb direkt erreichen (E-Mail und Telefon aus den Firmendaten). Die Seite liegt zusätzlich als Datei im Statusverzeichnis,
/// damit Caddy sie auch zeigt, solange die API nicht läuft (deploy/Caddyfile, <c>kundenhinweis</c>).
/// Sie enthält keine Eingaben und keine Anmeldung und darf deshalb auf jeder Website im Rahmen erscheinen.
/// </summary>
public sealed partial class CustomerNotice(UpdateMaintenanceReader updates, IServiceScopeFactory scopes, ILogger<CustomerNotice> logger) : BackgroundService
{
    public const string FileName = "kundenhinweis.html";
    public const string Policy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors *";
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);
    private static readonly string[] CustomerPages = ["/api/v1/public/inquiries", "/api/v1/public/customer"];

    private CompanyInfo? _company;

    public string Html { get; private set; } = Build(null);

    public static bool IsCustomerPage(PathString path) => CustomerPages.Any(p => path.StartsWithSegments(p));

    /// <summary>Firmendaten neu lesen; schreibt die Datei nur bei einer Änderung.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        _company = await scope.ServiceProvider.GetRequiredService<ICompanyProfiles>().GetProfileAsync(cancellationToken);
        Html = Build(_company);
        if (updates.Path is not { } state || Path.GetDirectoryName(state) is not { Length: > 0 } directory || !Directory.Exists(directory))
        {
            return;
        }

        var file = Path.Combine(directory, FileName);
        if (File.Exists(file) && await File.ReadAllTextAsync(file, cancellationToken) == Html)
        {
            return;
        }

        await File.WriteAllTextAsync(file + ".tmp", Html, cancellationToken);
        File.Move(file + ".tmp", file, overwrite: true);
    }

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

    private static Task WriteAsync(HttpContext context, string html)
    {
        // Die Wartungssperre steht vor den übrigen Middlewares, die Kopfzeilen setzt die Seite daher selbst.
        context.Response.Headers.ContentSecurityPolicy = Policy;
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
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

    internal static string Build(CompanyInfo? company, PortalClosure? closure = null)
    {
        static string E(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);
        var contact = new StringBuilder();
        if (company?.Email is { Length: > 0 } email)
        {
            contact.Append("<a class=\"knopf\" href=\"mailto:").Append(E(Uri.EscapeDataString(email).Replace("%40", "@", StringComparison.Ordinal)))
                .Append("?subject=Anfrage\">E-Mail schreiben</a><p>E-Mail: <a href=\"mailto:").Append(E(Uri.EscapeDataString(email).Replace("%40", "@", StringComparison.Ordinal)))
                .Append("?subject=Anfrage\">").Append(E(email)).Append("</a></p>");
        }

        if (company?.Phone is { Length: > 0 } phone)
        {
            contact.Append("<p>Telefon: <a href=\"tel:").Append(E(string.Concat(phone.Where(c => char.IsAsciiDigit(c) || c == '+')))).Append("\">").Append(E(phone)).Append("</a></p>");
        }

        var way = company?.Email is { Length: > 0 } ? "Bitte senden Sie uns Ihre Anfrage in dieser Zeit direkt per E-Mail."
            : "Bitte nehmen Sie in dieser Zeit direkt Kontakt mit uns auf.";
        var title = closure?.Title ?? "Wartungsarbeiten";
        var until = closure?.EndsAt is { } end
            ? $"<p><strong>Voraussichtlich wieder verfügbar ab {TimeZoneInfo.ConvertTime(end, Berlin).ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture)} Uhr.</strong></p>" : string.Empty;
        var text = closure?.Message is { } message ? $"<p>{E(message).ReplaceLineEndings("<br>")}</p><p>{way}</p>" : $"<p>Diese Seite ist gerade nicht verfügbar. {way}</p>";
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
            body{margin:0;background:#e9f0f9;color:#12233d;font:16px/1.5 "IBM Plex Sans","Segoe UI",system-ui,-apple-system,Roboto,Arial,sans-serif}
            .leiste{min-height:48px;padding:14px max(16px,calc((100% - 640px) / 2));background:#0c1f3d;color:#fff;font-size:14px;line-height:20px;font-weight:600}
            main{max-width:640px;margin:48px auto;padding:32px;background:#fff;border-top:3px solid #0f62fe}
            h1{margin:0 0 12px;font-size:32px;line-height:1.25;font-weight:400}
            p{margin:0 0 12px}a{color:#0f62fe;overflow-wrap:anywhere}.klein{margin:24px 0 0;padding-top:16px;border-top:1px solid #d9e2ee;color:#4a5b73;font-size:14px}
            .knopf{display:inline-block;margin:12px 0 24px;padding:12px 64px 12px 16px;background:#0f62fe;color:#fff;text-decoration:none}
            @media(max-width:671px){main{margin:8px 0 0;padding:24px 16px}h1{font-size:26px}.knopf{display:block} }
            </style>
            </head>
            <body><!--email_off-->
            {{(company?.Name is { Length: > 0 } name ? $"<div class=\"leiste\">{E(name)}</div>" : string.Empty)}}
            <main>
            <h1>{{title}}</h1>
            {{text}}
            {{until}}
            {{contact}}
            <p class="klein">Haben Sie eben etwas abgeschickt? Dann ist es noch nicht bei uns angekommen. Diese Seite lädt automatisch neu, sobald alles wieder verfügbar ist.</p>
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
