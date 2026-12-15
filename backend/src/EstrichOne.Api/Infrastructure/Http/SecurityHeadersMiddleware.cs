namespace EstrichOne.Api.Infrastructure.Http;

/// <summary>
/// Sicherheitsheader für alle API-Antworten. HSTS setzt der Reverse Proxy (Caddy),
/// weil nur er weiß, ob die Verbindung nach außen verschlüsselt ist.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    /// <summary>
    /// Setzt ein Endpunkt diesen Eintrag in <see cref="HttpContext.Items"/>, darf die Antwort in einem Rahmen derselben
    /// Herkunft angezeigt werden (Dokumentvorschau im Web). Alle anderen Antworten bleiben unrahmbar.
    /// </summary>
    public const string AllowSameOriginFramingKey = "EstrichOne.AllowSameOriginFraming";

    /// <summary>
    /// Fehlerkennung jeder Antwort (gleich der <c>traceId</c> im Problem-JSON und im Server-Log): Web und Apps bieten sie bei
    /// Serverfehlern zum Kopieren an („Details kopieren“), damit die Administration den Eintrag im Log findet.
    /// </summary>
    public const string RequestIdHeader = "X-Request-Id";

    public Task InvokeAsync(HttpContext context)
    {
        var requestId = System.Diagnostics.Activity.Current?.Id ?? context.TraceIdentifier;
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers[RequestIdHeader] = requestId;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            if (context.Items.ContainsKey(AllowSameOriginFramingKey))
            {
                headers.XFrameOptions = "SAMEORIGIN";
                headers.ContentSecurityPolicy = "default-src 'none'; img-src 'self' data:; media-src 'self'; style-src 'unsafe-inline'; object-src 'self'; frame-ancestors 'self'";
            }
            else
            {
                headers.XFrameOptions = "DENY";
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            }

            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
