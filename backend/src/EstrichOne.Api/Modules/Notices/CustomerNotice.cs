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
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);
    private static readonly string[] CustomerPages = ["/api/v1/public/inquiries"];

    public string Html { get; private set; } = Build(null);

    public static bool IsCustomerPage(PathString path) => CustomerPages.Any(p => path.StartsWithSegments(p));

    /// <summary>Firmendaten neu lesen; schreibt die Datei nur bei einer Änderung.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        Html = Build(await scope.ServiceProvider.GetRequiredService<ICompanyProfiles>().GetProfileAsync(cancellationToken));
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

    public Task WriteAsync(HttpContext context)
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
        return context.Response.WriteAsync(Html, context.RequestAborted);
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

    internal static string Build(CompanyInfo? company)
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
        return $$"""
            <!doctype html>
            <html lang="de">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex">
            <meta http-equiv="refresh" content="60">
            <title>Wartungsarbeiten</title>
            <style>
            *{box-sizing:border-box}
            body{margin:0;padding:24px 20px;background:#fff;color:#12233d;font:16px/1.5 "IBM Plex Sans","Segoe UI",system-ui,-apple-system,Roboto,Arial,sans-serif}
            main{max-width:640px;margin:0 auto;padding:24px;background:#e5effd;border-left:3px solid #0f62fe}
            h1{margin:4px 0 12px;font-size:26px;line-height:1.25;font-weight:400}
            p{margin:0 0 12px}a{color:#0043ce}.klein{color:#4a5b73;font-size:14px}
            .knopf{display:inline-block;margin:4px 0 16px;padding:14px 48px 14px 16px;background:#0f62fe;color:#fff;text-decoration:none}
            </style>
            </head>
            <body>
            <main>
            <p class="klein">{{E(company?.Name)}}</p>
            <h1>Wartungsarbeiten</h1>
            <p>Formular und Kundenportal sind gerade nicht verfügbar. {{way}}</p>
            {{contact}}
            <p class="klein">Haben Sie eben etwas abgeschickt? Dann ist es noch nicht bei uns angekommen. Diese Seite lädt automatisch neu, sobald alles wieder verfügbar ist.</p>
            </main>
            </body>
            </html>
            """;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hinweisseite für Kunden nicht erneuert.")]
    private static partial void LogNotRefreshed(ILogger logger, Exception exception);
}

internal sealed class MaintenanceOutlook(NoticeStore store, UpdateMaintenanceReader updates, TimeProvider clock) : IMaintenanceOutlook
{
    public DateTimeOffset? StartsWithin(TimeSpan period)
    {
        var now = clock.GetUtcNow();
        if (updates.Current() is { Blocking: false } update)
        {
            return update.PhaseEndsAt ?? now;
        }

        var next = new[] { store.Current.Maintenance, store.Instance.Maintenance }.Where(w => w is not null && w.StartsAt > now && w.StartsAt - now <= period)
            .Select(w => w!.StartsAt).DefaultIfEmpty(DateTimeOffset.MaxValue).Min();
        return next == DateTimeOffset.MaxValue ? null : next;
    }
}
