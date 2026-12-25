using EstrichOne.Api.Infrastructure.Http;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Portal;

namespace EstrichOne.Api.Modules.CustomerAccess;

/// <summary>
/// Kundenportal mit Anmeldung (/kunde). Der Reverse Proxy leitet die Adressen hierher, im Betrieb über den Container „portal“. Die Sitzung steckt in
/// einem eigenen Cookie, das nur für /kunde gilt und mit der Anmeldung im Büro nichts zu tun hat.
/// </summary>
internal static class PublicCustomerEndpoints
{
    public const string ViewPolicy = "customer-view";
    public const string SendPolicy = "customer-send";
    public const string Cookie = CustomerPortal.SessionCookie;
    private const string LoginFailed = "E-Mail-Adresse oder Passwort stimmt nicht. Nach fünf Fehlversuchen ist die Anmeldung für 15 Minuten gesperrt.";

    public static void Map(IEndpointRouteBuilder api)
    {
        var open = api.MapGroup("/public/customer").AllowAnonymous().ExcludeFromDescription().DisableAntiforgery().AddEndpointFilter(GuardAsync);
        var view = open.MapGroup(string.Empty).RequireRateLimiting(ViewPolicy);
        view.MapGet("/", OverviewAsync);
        view.MapGet("/anmelden", (HttpContext http, CancellationToken ct) => SendAsync(http, f => new CustomerPage(f, Login: new CustomerLoginView(null, null, null)), ct));
        view.MapGet("/vergessen", (HttpContext http, CancellationToken ct) => SendAsync(http, f => new CustomerPage(f, Forgot: new CustomerForgotView(null, null, false)), ct));
        view.MapGet("/passwort", LinkAsync);
        view.MapGet("/konto", AccountAsync);
        view.MapGet("/baustelle/{id:guid}", SiteAsync);
        view.MapGet("/baustelle/{id:guid}/termine.ics", CalendarAsync);
        view.MapGet("/datei/{id:guid}/{fileId:guid}", FileAsync);
        view.MapGet("/{**rest}", (HttpContext http, CancellationToken ct) => NoticeAsync(http, "Seite nicht gefunden", "Diese Seite gibt es im Kundenportal nicht.", true, ct));

        var send = open.MapGroup(string.Empty).RequireRateLimiting(SendPolicy);
        send.MapPost("/anmelden", LoginAsync);
        send.MapPost("/vergessen", ForgotAsync);
        send.MapPost("/passwort", SetPasswordAsync);
        send.MapPost("/konto", ChangePasswordAsync);
        send.MapPost("/konto/benachrichtigungen", MailUpdatesAsync);
        send.MapPost("/baustelle/{id:guid}", MessageAsync);
        view.MapPost("/abmelden", LogoutAsync);
    }

    private static async ValueTask<object?> GuardAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Robots-Tag"] = "noindex";
        if (!(await http.RequestServices.GetRequiredService<ISystemSettings>().GetAsync(http.RequestAborted)).Modules.IsEnabled(AppModules.CustomerPortal))
        {
            return await NoticeAsync(http, "Kundenportal nicht verfügbar", "Das Kundenportal mit Anmeldung ist zurzeit ausgeschaltet. Bitte nehmen Sie direkt Kontakt mit uns auf.", false, http.RequestAborted);
        }

        // Eingaben nur von den eigenen Seiten: Browser melden die Herkunft selbst, fremde Seiten können den Wert nicht fälschen.
        return HttpMethods.IsPost(http.Request.Method) && http.Request.Headers["Sec-Fetch-Site"].ToString() is not ("" or "same-origin")
            ? await NoticeAsync(http, "Eingabe nicht angenommen", "Bitte öffnen Sie das Kundenportal direkt und versuchen Sie es noch einmal.", true, http.RequestAborted, StatusCodes.Status403Forbidden)
            : await next(context);
    }

    private static async Task<IResult> SendAsync(HttpContext http, Func<PortalFrame, CustomerPage> build, CancellationToken cancellationToken, int status = StatusCodes.Status200OK)
    {
        var page = build(await PortalFrames.ReadAsync(http, PortalFrames.DefaultColor, cancellationToken) with { Embedded = false });
        if (http.Request.Headers.Accept.Any(a => a?.Contains(CustomerPage.MediaType, StringComparison.Ordinal) == true))
        {
            return Results.Json(page, CustomerPage.Json, CustomerPage.MediaType, status);
        }

        var nonce = PortalFrames.Nonce();
        http.Items[SecurityHeadersMiddleware.PagePolicyKey] = PortalFrames.Policy(nonce);
        return Results.Content(page.Render(nonce), "text/html; charset=utf-8", null, status);
    }

    private static Task<IResult> NoticeAsync(HttpContext http, string title, string text, bool toLogin, CancellationToken cancellationToken, int status = StatusCodes.Status404NotFound) =>
        SendAsync(http, f => new CustomerPage(f, Notice: new CustomerNoticeView(title, text, toLogin)), cancellationToken, status);

    private static Task<IResult> MissingAsync(HttpContext http, CancellationToken cancellationToken) =>
        NoticeAsync(http, "Nicht gefunden", "Diese Baustelle oder Datei gibt es nicht oder sie ist nicht mehr für Sie freigegeben.", true, cancellationToken);

    private static IResult ToLogin() => Results.LocalRedirect("~/kunde/anmelden");

    private static void SetCookie(HttpContext http, string token, TimeSpan? remembered) => http.Response.Cookies.Append(Cookie, token, new CookieOptions
    {
        Path = "/kunde", HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, IsEssential = true, MaxAge = remembered,
    });

    private static Task<CustomerAccount?> CurrentAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken) =>
        service.CurrentAsync(http.Request.Cookies[Cookie], cancellationToken);

    private static async Task<IFormCollection?> FormAsync(HttpContext http, CancellationToken cancellationToken) =>
        http.Request.HasFormContentType && http.Request.ContentLength is null or <= 32 * 1024 ? await http.Request.ReadFormAsync(cancellationToken) : null;

    // Anmeldung

    private static async Task<IResult> LoginAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        var form = await FormAsync(http, cancellationToken);
        if (await service.VerifyAsync(form?["email"], form?["passwort"], cancellationToken) is not { } account)
        {
            return await SendAsync(http, f => new CustomerPage(f, Login: new CustomerLoginView(form?["email"], LoginFailed, null)), cancellationToken, StatusCodes.Status422UnprocessableEntity);
        }

        var remember = form?["merken"].ToString() == "ja";
        SetCookie(http, await service.SignInAsync(account, remember ? CustomerAccessService.RememberedLifetime : CustomerAccessService.SessionLifetime, cancellationToken),
            remember ? CustomerAccessService.RememberedLifetime : null);
        return Results.LocalRedirect("~/kunde");
    }

    private static async Task<IResult> LogoutAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        await service.SignOutAsync(http.Request.Cookies[Cookie], cancellationToken);
        http.Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/kunde", HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax });
        return await SendAsync(http, f => new CustomerPage(f, Login: new CustomerLoginView(null, null, "Sie sind abgemeldet.")), cancellationToken);
    }

    private static async Task<IResult> ForgotAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        var email = (await FormAsync(http, cancellationToken))?["email"].ToString();
        if (string.IsNullOrWhiteSpace(email))
        {
            return await SendAsync(http, f => new CustomerPage(f, Forgot: new CustomerForgotView(null, "Bitte Ihre E-Mail-Adresse angeben.", false)), cancellationToken, StatusCodes.Status422UnprocessableEntity);
        }

        await service.RequestResetAsync(email, service.PortalUrl(http.Request), cancellationToken);
        return await SendAsync(http, f => new CustomerPage(f, Forgot: new CustomerForgotView(null, null, true)), cancellationToken);
    }

    private static Task<IResult> LinkInvalidAsync(HttpContext http, CancellationToken cancellationToken) => NoticeAsync(http, "Link nicht gültig",
        "Dieser Link ist abgelaufen oder wurde bereits verwendet. Auf der Anmeldeseite können Sie unter „Passwort vergessen“ einen neuen anfordern.", true, cancellationToken);

    private static async Task<IResult> LinkAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        var link = http.Request.Query["link"].ToString();
        return await service.ByLinkAsync(link, cancellationToken) is { } account
            ? await SendAsync(http, f => new CustomerPage(f, Password: new CustomerPasswordView(link, account.Email, account.PasswordHash is null, null)), cancellationToken)
            : await LinkInvalidAsync(http, cancellationToken);
    }

    private static async Task<IResult> SetPasswordAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        var form = await FormAsync(http, cancellationToken);
        var link = form?["link"].ToString();
        if (await service.ByLinkAsync(link, cancellationToken) is not { } account)
        {
            return await LinkInvalidAsync(http, cancellationToken);
        }

        if (await service.SetPasswordAsync(account, form?["neu"], form?["wiederholung"], cancellationToken) is { } problem)
        {
            return await SendAsync(http, f => new CustomerPage(f, Password: new CustomerPasswordView(link, account.Email, account.PasswordHash is null, problem)), cancellationToken,
                StatusCodes.Status422UnprocessableEntity);
        }

        SetCookie(http, await service.SignInAsync(account, CustomerAccessService.SessionLifetime, cancellationToken), null);
        return Results.LocalRedirect("~/kunde");
    }

    private static async Task<IResult> AccountAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken) =>
        await CurrentAsync(http, service, cancellationToken) is not { } account ? ToLogin()
            : await SendAsync(http, f => new CustomerPage(f, Account: new CustomerAccountView(account.Name, account.Email, null, http.Request.Query["geaendert"] == "1", account.MailUpdates, http.Request.Query["gespeichert"] == "1")), cancellationToken);

    private static async Task<IResult> ChangePasswordAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        if (await CurrentAsync(http, service, cancellationToken) is not { } account)
        {
            return ToLogin();
        }

        var form = await FormAsync(http, cancellationToken);
        var problem = await service.VerifyAsync(account.Email, form?["alt"], cancellationToken) is null
            ? "Das bisherige Passwort stimmt nicht. Nach fünf Fehlversuchen ist der Zugang für 15 Minuten gesperrt."
            : await service.SetPasswordAsync(account, form?["neu"], form?["wiederholung"], cancellationToken);
        if (problem is not null)
        {
            return await SendAsync(http, f => new CustomerPage(f, Account: new CustomerAccountView(account.Name, account.Email, problem, false, account.MailUpdates)), cancellationToken, StatusCodes.Status422UnprocessableEntity);
        }

        SetCookie(http, await service.SignInAsync(account, CustomerAccessService.SessionLifetime, cancellationToken), null);
        return Results.LocalRedirect("~/kunde/konto?geaendert=1");
    }

    private static async Task<IResult> MailUpdatesAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        if (await CurrentAsync(http, service, cancellationToken) is not { } account)
        {
            return ToLogin();
        }

        await service.SetMailUpdatesAsync(account, (await FormAsync(http, cancellationToken))?["neuigkeiten"].ToString() == "ja", cancellationToken);
        return Results.LocalRedirect("~/kunde/konto?gespeichert=1");
    }

    // Seiten

    private static async Task<IResult> OverviewAsync(HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        if (await CurrentAsync(http, service, cancellationToken) is not { } account)
        {
            return ToLogin();
        }

        var view = await service.OverviewAsync(account, cancellationToken);
        return await SendAsync(http, f => new CustomerPage(f, Overview: view), cancellationToken);
    }

    private static async Task<IResult> SiteAsync(Guid id, HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        if (await CurrentAsync(http, service, cancellationToken) is not { } account)
        {
            return ToLogin();
        }

        if (await service.ShareAsync(account, id, cancellationToken) is not var (share, bauakte))
        {
            return await MissingAsync(http, cancellationToken);
        }

        var view = await service.SiteAsync(account, share, bauakte, null, null, http.Request.Query["gesendet"] == "1", cancellationToken);
        return await SendAsync(http, f => new CustomerPage(f, Site: view), cancellationToken);
    }

    private static async Task<IResult> MessageAsync(Guid id, HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        if (await CurrentAsync(http, service, cancellationToken) is not { } account)
        {
            return ToLogin();
        }

        if (await service.ShareAsync(account, id, cancellationToken) is not var (share, bauakte) || !share.AllowMessages)
        {
            return await MissingAsync(http, cancellationToken);
        }

        var (posted, uploads, problem) = await PortalUploads.ReadAsync(http, cancellationToken);
        var text = PortalFrames.Clean(posted?["text"]);
        var error = problem ?? (text.Length == 0 ? "Bitte eine Nachricht eingeben."
                : text.Length > CustomerMessage.MaxTextLength ? $"Die Nachricht ist zu lang (höchstens {CustomerMessage.MaxTextLength} Zeichen)." : null)
            ?? await service.ReceiveAsync(account, share, bauakte, text, uploads, cancellationToken);
        if (error is not null)
        {
            var view = await service.SiteAsync(account, share, bauakte, error, text, false, cancellationToken);
            return await SendAsync(http, f => new CustomerPage(f, Site: view), cancellationToken, StatusCodes.Status422UnprocessableEntity);
        }

        return Results.LocalRedirect($"~/kunde/baustelle/{id}?gesendet=1#meldung");
    }

    private static async Task<IResult> CalendarAsync(Guid id, HttpContext http, CustomerAccessService service, ICompanyProfiles companies, CancellationToken cancellationToken)
    {
        if (await CurrentAsync(http, service, cancellationToken) is not { } account)
        {
            return ToLogin();
        }

        return await service.ShareAsync(account, id, cancellationToken) is not var (share, bauakte) ? await MissingAsync(http, cancellationToken)
            : Results.File(System.Text.Encoding.UTF8.GetBytes(service.Calendar(share, bauakte, await companies.GetDisplayNameAsync(cancellationToken))), "text/calendar; charset=utf-8", "Termine.ics");
    }

    private static async Task<IResult> FileAsync(Guid id, Guid fileId, HttpContext http, CustomerAccessService service, CancellationToken cancellationToken)
    {
        if (await CurrentAsync(http, service, cancellationToken) is not { } account)
        {
            return ToLogin();
        }

        var variant = http.Request.Query["variante"].ToString() is "thumb" or "display" ? http.Request.Query["variante"].ToString() : "original";
        try
        {
            if (await service.FileAsync(account, id, fileId, variant, cancellationToken) is not { } content)
            {
                return await MissingAsync(http, cancellationToken);
            }

            if (variant != "original")
            {
                http.Response.Headers.CacheControl = "private, max-age=3600";
            }

            return Results.File(content.Path, content.ContentType, content.Inline ? null : content.DownloadName, enableRangeProcessing: true);
        }
        catch (InvalidOperationException)
        {
            return await NoticeAsync(http, "Datei zurzeit nicht abrufbar", "Bitte versuchen Sie es später noch einmal.", true, cancellationToken, StatusCodes.Status503ServiceUnavailable);
        }
    }
}
