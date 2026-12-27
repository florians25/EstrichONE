using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Calls;
using EstrichOne.Api.Modules.Notices;
using Microsoft.Extensions.Primitives;

namespace EstrichOne.Api.Portal;

/// <summary>
/// Kundenportal als eigener Container (Befehl <c>portal</c>): Webformular und Kundenportal baut er selbst auf und tauscht die Daten nur über die API aus,
/// so wie die Apps. Freigabelinks (Abnahme, Dokument bestätigen) reicht er weiter. Er kennt weder Datenbank noch Dateien noch Schlüssel;
/// Sitzungen des Büros gibt er nie weiter, nur das eigene Cookie des Kundenportals und nur an dessen Seiten. Alles außer <c>/api/v1/public</c> beantwortet er mit 404.
/// Einstellungen: <c>EstrichOne:Portal:ApiUrl</c>, <c>EstrichOne:Portal:StatusPath</c> (Hinweisseite, solange die API nicht läuft).
/// </summary>
public static class CustomerPortal
{
    /// <summary>Sitzung eines Kunden; gilt nur unter /kunde und hat mit der Anmeldung im Büro nichts zu tun.</summary>
    public const string SessionCookie = "eo_kunde";
    private const string CustomerPath = "/api/v1/public/customer";
    private const long MaxBody = 30L * 1024 * 1024;
    private const int ConnectAttempts = 5;
    /// <summary>Zeigen eine Wartung oder ein Update an (deploy/README.md, „Störungsseite und Wartungsmodus“).</summary>
    private static readonly string[] PlannedFiles = ["wartung.json", "update-maintenance.json", "migration-status.json"];
    private static readonly HashSet<string> NotForwarded = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Authorization", "TE", "Trailer", "Transfer-Encoding", "Upgrade", "Expect",
        "Accept", "Accept-Encoding", "Authorization", "Cookie", "Set-Cookie", "Host",
    };

    /// <param name="api">Nur für Tests: Weg zur API.</param>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null, HttpMessageHandler? api = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = MaxBody;
        });
        configure?.Invoke(builder);
        var status = builder.Configuration["EstrichOne:Portal:StatusPath"] ?? "/status";
        var client = new HttpClient(api ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3), PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        })
        {
            BaseAddress = new Uri(builder.Configuration["EstrichOne:Portal:ApiUrl"] ?? "http://api:8080"), Timeout = TimeSpan.FromMinutes(3),
        };
        var app = builder.Build();
        app.Lifetime.ApplicationStopped.Register(client.Dispose);
        app.MapGet("/health/live", () => "ok");
        app.Map("/api/v1/public/{**rest}", (HttpContext http) => ForwardAsync(http, client, status));
        return app;
    }

    private static async Task ForwardAsync(HttpContext http, HttpClient client, string status)
    {
        var customer = http.Request.Path.StartsWithSegments(CustomerPath);
        var page = customer || http.Request.Path.StartsWithSegments("/api/v1/public/inquiries");
        try
        {
            using var response = await SendAsync(http, client, !page ? null : customer ? CustomerPage.MediaType : InquiryPage.MediaType);
            if (page && (int)response.StatusCode >= 500 && response.Content.Headers.ContentType?.MediaType is not "text/html")
            {
                // Fehler der API: Der Kunde sieht die Störungsseite, keine technische Antwort.
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers.RetryAfter = "30";
                http.Response.StatusCode = (int)response.StatusCode;
                await NoticeAsync(http, status);
                return;
            }

            http.Response.StatusCode = (int)response.StatusCode;
            foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
            {
                if (!NotForwarded.Contains(name))
                {
                    http.Response.Headers[name] = new StringValues(values.ToArray());
                }
            }

            if (customer && response.Headers.TryGetValues("Set-Cookie", out var cookies))
            {
                http.Response.Headers.SetCookie = cookies.Where(c => c.StartsWith(SessionCookie + "=", StringComparison.Ordinal)).ToArray();
            }

            switch (response.Content.Headers.ContentType?.MediaType)
            {
                case InquiryPage.MediaType:
                    var inquiry = await ReadAsync<InquiryPage>(http, response);
                    await RenderAsync(http, inquiry.Framing, inquiry.Render);
                    return;
                case CustomerPage.MediaType:
                    await RenderAsync(http, null, (await ReadAsync<CustomerPage>(http, response)).Render);
                    return;
            }

            await response.Content.CopyToAsync(http.Response.Body, http.RequestAborted);
        }
        catch (Exception exception) when (!http.Response.HasStarted && !http.RequestAborted.IsCancellationRequested
            && exception is HttpRequestException or TaskCanceledException or IOException)
        {
            http.Response.Clear();
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.RetryAfter = "30";
            http.Response.StatusCode = exception is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status502BadGateway;
            await (page ? NoticeAsync(http, status) : ProblemAsync(http));
        }
    }

    /// <summary>Kommt keine Verbindung zustande (Neustart der API), einige Male wiederholen; gesendet wurde dann noch nichts.</summary>
    private static async Task<HttpResponseMessage> SendAsync(HttpContext http, HttpClient client, string? pageType)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(new HttpMethod(http.Request.Method), http.Request.Path.ToUriComponent() + http.Request.QueryString.ToUriComponent());
            if (http.Request.ContentLength > 0 || http.Request.Headers.TransferEncoding.Count > 0)
            {
                request.Content = new StreamContent(http.Request.Body);
            }

            foreach (var (name, values) in http.Request.Headers)
            {
                if (!NotForwarded.Contains(name) && !request.Headers.TryAddWithoutValidation(name, values.ToArray()))
                {
                    request.Content?.Headers.TryAddWithoutValidation(name, values.ToArray());
                }
            }

            if (pageType == CustomerPage.MediaType && http.Request.Cookies[SessionCookie] is { Length: 64 } session && session.All(char.IsAsciiHexDigitLower))
            {
                request.Headers.TryAddWithoutValidation("Cookie", $"{SessionCookie}={session}");
            }

            request.Headers.Host = http.Request.Host.Value;
            request.Headers.Accept.Clear();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(pageType ?? "application/json"));
            if (pageType is null && http.Request.Headers.Accept.Count > 0)
            {
                request.Headers.Remove("Accept");
                request.Headers.TryAddWithoutValidation("Accept", http.Request.Headers.Accept.ToArray());
            }

            try
            {
                return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, http.RequestAborted);
            }
            catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConnectionError && attempt < ConnectAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), http.RequestAborted);
            }
        }
    }

    private static async Task<T> ReadAsync<T>(HttpContext http, HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(InquiryPage.Json, http.RequestAborted) ?? throw new HttpRequestException("Leere Antwort der API.");

    private static async Task RenderAsync(HttpContext http, IReadOnlyList<string>? framing, Func<string, string> render)
    {
        var nonce = InquiryPages.Nonce();
        http.Response.Headers.ContentLength = null;
        http.Response.Headers.Remove("X-Frame-Options");
        http.Response.Headers.ContentSecurityPolicy = InquiryPages.Policy(nonce, framing);
        http.Response.ContentType = "text/html; charset=utf-8";
        await http.Response.WriteAsync(render(nonce), http.RequestAborted);
    }

    private static async Task NoticeAsync(HttpContext http, string status)
    {
        // Angekündigte Wartung oder laufendes Update: Wartungsseite; sonst ist es eine Störung.
        var outage = !PlannedFiles.Any(name => File.Exists(Path.Combine(status, name)));
        var file = Path.Combine(status, outage ? CustomerNotice.OutageFileName : CustomerNotice.FileName);
        http.Response.Headers.ContentSecurityPolicy = CustomerNotice.Policy;
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        http.Response.Headers["X-Robots-Tag"] = "noindex";
        http.Response.ContentType = "text/html; charset=utf-8";
        await http.Response.WriteAsync(File.Exists(file) ? await File.ReadAllTextAsync(file, http.RequestAborted) : CustomerNotice.Build(null, outage: outage), http.RequestAborted);
    }

    private static Task ProblemAsync(HttpContext http) => Results.Problem(statusCode: http.Response.StatusCode, title: "Server nicht erreichbar",
        detail: "EstrichONE ist gerade nicht erreichbar. Bitte in Kürze erneut versuchen.",
        extensions: new Dictionary<string, object?> { ["code"] = "SERVER_UNAVAILABLE" }).ExecuteAsync(http);
}
