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
/// Sitzungen und Anmeldedaten gibt er nicht weiter. Alles außer <c>/api/v1/public</c> beantwortet er mit 404.
/// Einstellungen: <c>EstrichOne:Portal:ApiUrl</c>, <c>EstrichOne:Portal:StatusPath</c> (Hinweisseite, solange die API nicht läuft).
/// </summary>
public static class CustomerPortal
{
    private const long MaxBody = 30L * 1024 * 1024;
    private const int ConnectAttempts = 5;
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
        var page = http.Request.Path.StartsWithSegments("/api/v1/public/inquiries");
        try
        {
            using var response = await SendAsync(http, client, page);
            http.Response.StatusCode = (int)response.StatusCode;
            foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
            {
                if (!NotForwarded.Contains(name))
                {
                    http.Response.Headers[name] = new StringValues(values.ToArray());
                }
            }

            if (response.Content.Headers.ContentType?.MediaType == InquiryPage.MediaType)
            {
                await RenderAsync(http, response);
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
    private static async Task<HttpResponseMessage> SendAsync(HttpContext http, HttpClient client, bool page)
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

            request.Headers.Host = http.Request.Host.Value;
            request.Headers.Accept.Clear();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(page ? InquiryPage.MediaType : "application/json"));
            if (!page && http.Request.Headers.Accept.Count > 0)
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

    private static async Task RenderAsync(HttpContext http, HttpResponseMessage response)
    {
        var page = await response.Content.ReadFromJsonAsync<InquiryPage>(InquiryPage.Json, http.RequestAborted)
            ?? throw new HttpRequestException("Leere Antwort der API.");
        var nonce = InquiryPages.Nonce();
        http.Response.Headers.ContentLength = null;
        http.Response.Headers.Remove("X-Frame-Options");
        http.Response.Headers.ContentSecurityPolicy = InquiryPages.Policy(nonce, page.Framing);
        http.Response.ContentType = "text/html; charset=utf-8";
        await http.Response.WriteAsync(page.Render(nonce), http.RequestAborted);
    }

    private static async Task NoticeAsync(HttpContext http, string status)
    {
        var file = Path.Combine(status, CustomerNotice.FileName);
        http.Response.Headers.ContentSecurityPolicy = CustomerNotice.Policy;
        http.Response.Headers.XContentTypeOptions = "nosniff";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        http.Response.Headers["X-Robots-Tag"] = "noindex";
        http.Response.ContentType = "text/html; charset=utf-8";
        await http.Response.WriteAsync(File.Exists(file) ? await File.ReadAllTextAsync(file, http.RequestAborted) : CustomerNotice.Build(null), http.RequestAborted);
    }

    private static Task ProblemAsync(HttpContext http) => Results.Problem(statusCode: http.Response.StatusCode, title: "Server nicht erreichbar",
        detail: "EstrichONE ist gerade nicht erreichbar. Bitte in Kürze erneut versuchen.",
        extensions: new Dictionary<string, object?> { ["code"] = "SERVER_UNAVAILABLE" }).ExecuteAsync(http);
}
