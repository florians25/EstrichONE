using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.CustomerAccess;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Notices;
using EstrichOne.Api.Portal;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

#pragma warning disable CA1861 // Anfragekörper im Test

namespace EstrichOne.Api.Tests.CustomerAccess;

/// <summary>
/// Kundenportal mit Anmeldung über den Container „portal“: Modul zunächst aus, Einladung, Anmeldung mit Sperre, strikte Trennung der Kunden,
/// Freigabe je Bauakte, Nachrichten mit Dateien und Freigabe der Abnahme.
/// </summary>
public sealed partial class CustomerPortalAccessTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Password = "Regen Tisch Lampe 48";
    private ApiFactory _factory = null!;
    private WebApplication _portal = null!;
    private HttpClient _admin = null!;
    private SmtpSink _smtp = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:CustomerPortal:SubmissionsPerTenMinutesPerAddress"] = "100000",
        });
        _portal = CustomerPortal.Build([], b => b.WebHost.UseTestServer(), _factory.Server.CreateHandler());
        await _portal.StartAsync(Ct);
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
        _smtp = new SmtpSink();
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _portal.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private sealed record Answer(HttpStatusCode Status, string Html, string? Cookie, string? Location, string? SetCookie);

    private async Task<Answer> SendAsync(HttpMethod method, string path, string? cookie = null, HttpContent? content = null, string? site = "same-origin")
    {
        using var client = _portal.GetTestClient();
        using var request = new HttpRequestMessage(method, "/api/v1/public/customer" + path) { Content = content };
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"andere=1; {CustomerPortal.SessionCookie}={cookie}");
        }

        if (site is not null)
        {
            request.Headers.Add("Sec-Fetch-Site", site);
        }

        using var response = await client.SendAsync(request, Ct);
        var set = response.Headers.TryGetValues("Set-Cookie", out var values) ? values.Single() : null;
        return new Answer(response.StatusCode, await response.Content.ReadAsStringAsync(Ct), set is null ? null : CookiePattern().Match(set).Groups[1].Value,
            response.Headers.Location?.ToString(), set);
    }

    private Task<Answer> PostAsync(string path, string? cookie, params (string Key, string Value)[] input) =>
        SendAsync(HttpMethod.Post, path, cookie, new FormUrlEncodedContent(input.Select(x => KeyValuePair.Create(x.Key, x.Value))));

    private async Task EnableAsync(bool on = true, params string[] more) => (await _admin.PutAsJsonAsync("/api/v1/settings/modules",
        new { modules = more.Append("customerPortal").ToDictionary(x => x, _ => on) }, Ct)).EnsureSuccessStatusCode();

    private async Task MailAsync() => (await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
    {
        enabled = true, host = "127.0.0.1", port = _smtp.Port, security = "none", userName = (string?)null, password = (string?)null,
        clearPassword = false, fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
    }, Ct)).EnsureSuccessStatusCode();

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private async Task<Guid> CustomerAsync(string name)
    {
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/contacts", new { id, kind = "person", name }, Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private async Task<Guid> BauakteAsync(string title, Guid? customer)
    {
        var created = await ReadAsync<BauakteDetail>(_admin.PostAsJsonAsync("/api/v1/bauakten",
            new { id = Guid.CreateVersion7(), title, customerId = customer, street = "Am Hang 3", postalCode = "84028", city = "Landshut" }, Ct));
        return created.Id;
    }

    private async Task<Guid> FileAsync(Guid bauakte, string name, string category)
    {
        var content = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n" + name);
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id, bauakteId = bauakte, kind = "document", originalName = name, contentType = "application/pdf", sizeBytes = (long)content.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), category,
        }, Ct)).EnsureSuccessStatusCode();
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new("application/octet-stream");
        (await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body, Ct)).EnsureSuccessStatusCode();
        return id;
    }

    /// <summary>Legt einen Zugang an und richtet ihn wie der Kunde ein; liefert die Sitzung.</summary>
    private async Task<(CustomerAccountResponse Account, string Session)> AccountAsync(Guid customer, string email)
    {
        var created = await ReadAsync<CustomerInviteResponse>(_admin.PostAsJsonAsync($"/api/v1/customer-portal/customers/{customer}/accounts", new { name = "Markus Huber", email, sendMail = false }, Ct));
        created.Link.ShouldNotBeNull().ShouldContain("/kunde/passwort?link=");
        var link = created.Link![(created.Link.IndexOf('=', StringComparison.Ordinal) + 1)..];
        (await SendAsync(HttpMethod.Get, "/passwort?link=" + link)).Html.ShouldContain("Willkommen im Kundenportal");
        (await PostAsync("/passwort", null, ("link", link), ("neu", "kurz"), ("wiederholung", "kurz"))).Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var done = await PostAsync("/passwort", null, ("link", link), ("neu", Password), ("wiederholung", Password));
        done.Status.ShouldBe(HttpStatusCode.Redirect, done.Html);
        done.Location.ShouldBe("/kunde");
        (await SendAsync(HttpMethod.Get, "/passwort?link=" + link)).Status.ShouldBe(HttpStatusCode.NotFound); // nur einmal gültig
        return (created.Account, done.Cookie!);
    }

    private Task<HttpResponseMessage> ShareAsync(Guid bauakte, Guid[]? files = null, object[]? appointments = null, bool messages = true, long version = 0, bool notify = false, string? info = null) =>
        _admin.PutAsJsonAsync($"/api/v1/customer-portal/bauakten/{bauakte}", new { info, allowMessages = messages, appointments = appointments ?? [], fileIds = files ?? [], version, notifyByMail = notify }, Ct);

    [Fact]
    public async Task Modul_ist_zunaechst_aus()
    {
        (await SendAsync(HttpMethod.Get, "/")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, "/anmelden")).Html.ShouldContain("Kundenportal nicht verf");
        (await _admin.DeleteAsync(new Uri($"/api/v1/customer-portal/bauakten/{Guid.NewGuid()}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await EnableAsync();
        var start = await SendAsync(HttpMethod.Get, "/");
        start.Status.ShouldBe(HttpStatusCode.Redirect);
        start.Location.ShouldBe("/kunde/anmelden");
        var unknown = await SendAsync(HttpMethod.Get, "/baustelle/keine-kennung");
        unknown.Status.ShouldBe(HttpStatusCode.NotFound);
        unknown.Html.ShouldContain("Seite nicht gefunden");
        (await SendAsync(HttpMethod.Get, "/anmelden")).Html.ShouldContain("Passwort vergessen");
    }

    [Fact]
    public async Task Anmeldung_Sperre_nach_Fehlversuchen_Abmelden_und_Sperren_durch_das_Buero()
    {
        await EnableAsync();
        var customer = await CustomerAsync("Familie Huber");
        var (account, session) = await AccountAsync(customer, "Markus.Huber@example.org");
        account.Email.ShouldBe("markus.huber@example.org");
        (await SendAsync(HttpMethod.Get, "", session)).Html.ShouldContain("Guten Tag, Markus Huber");

        // Das Cookie gilt nur für /kunde, ist für Skripte unsichtbar und keine Sitzung im Büro.
        var login = await PostAsync("/anmelden", null, ("email", " MARKUS.huber@example.org "), ("passwort", Password));
        login.Status.ShouldBe(HttpStatusCode.Redirect);
        login.SetCookie!.ShouldContain("path=/kunde", Case.Insensitive);
        login.SetCookie!.ShouldContain("httponly", Case.Insensitive);
        login.SetCookie!.ShouldContain("secure", Case.Insensitive);
        login.SetCookie!.ShouldContain("samesite=lax", Case.Insensitive);
        using (var office = _factory.CreateClient())
        {
            office.WithToken(login.Cookie!);
            (await office.GetAsync(new Uri("/api/v1/bauakten", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        // Unbekannte Adresse und falsches Passwort sind nicht zu unterscheiden.
        var unknown = await PostAsync("/anmelden", null, ("email", "niemand@example.org"), ("passwort", Password));
        var wrong = await PostAsync("/anmelden", null, ("email", "niemand@example.org"), ("passwort", "falsch"));
        unknown.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        NoncePattern().Replace(wrong.Html, "").ShouldBe(NoncePattern().Replace(unknown.Html, ""));

        for (var i = 0; i < 5; i++)
        {
            (await PostAsync("/anmelden", null, ("email", "markus.huber@example.org"), ("passwort", "falsch"))).Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        (await PostAsync("/anmelden", null, ("email", "markus.huber@example.org"), ("passwort", Password))).Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        _factory.Clock.Advance(TimeSpan.FromMinutes(16));
        var again = await PostAsync("/anmelden", null, ("email", "markus.huber@example.org"), ("passwort", Password), ("merken", "ja"));
        again.Status.ShouldBe(HttpStatusCode.Redirect);

        // Passwort ändern beendet alle anderen Sitzungen.
        (await PostAsync("/konto", again.Cookie, ("alt", "falsch"), ("neu", "Neues Haus Garten 77"), ("wiederholung", "Neues Haus Garten 77"))).Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var changed = await PostAsync("/konto", again.Cookie, ("alt", Password), ("neu", "Neues Haus Garten 77"), ("wiederholung", "Neues Haus Garten 77"));
        changed.Location.ShouldBe("/kunde/konto?geaendert=1");
        (await SendAsync(HttpMethod.Get, "", session)).Status.ShouldBe(HttpStatusCode.Redirect);
        (await SendAsync(HttpMethod.Get, "", changed.Cookie)).Status.ShouldBe(HttpStatusCode.OK);

        (await PostAsync("/abmelden", changed.Cookie)).Html.ShouldContain("Sie sind abgemeldet");
        (await SendAsync(HttpMethod.Get, "", changed.Cookie)).Status.ShouldBe(HttpStatusCode.Redirect);

        _admin.WithToken((await _admin.LoginOkAsync("chefin")).AccessToken); // die Uhr ist vorgestellt
        var last = await PostAsync("/anmelden", null, ("email", "markus.huber@example.org"), ("passwort", "Neues Haus Garten 77"));
        (await _admin.PostAsJsonAsync($"/api/v1/customer-portal/accounts/{account.Id}/active", new { active = false }, Ct)).EnsureSuccessStatusCode();
        (await SendAsync(HttpMethod.Get, "", last.Cookie)).Status.ShouldBe(HttpStatusCode.Redirect);
        (await PostAsync("/anmelden", null, ("email", "markus.huber@example.org"), ("passwort", "Neues Haus Garten 77"))).Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Sitzung_laeuft_ab_und_fremde_Seiten_koennen_nichts_senden()
    {
        await EnableAsync();
        var (_, session) = await AccountAsync(await CustomerAsync("Familie Huber"), "huber@example.org");
        (await SendAsync(HttpMethod.Post, "/abmelden", session, new FormUrlEncodedContent([]), "cross-site")).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, "", session)).Status.ShouldBe(HttpStatusCode.OK);
        _factory.Clock.Advance(TimeSpan.FromHours(13));
        (await SendAsync(HttpMethod.Get, "", session)).Status.ShouldBe(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Kunde_sieht_nur_freigegebene_Baustellen_und_Dateien_des_eigenen_Auftrags()
    {
        await EnableAsync();
        var huber = await CustomerAsync("Familie Huber");
        var lang = await CustomerAsync("Petra Lang");
        var (own, second, foreign) = (await BauakteAsync("Neubau Huber", huber), await BauakteAsync("Garage Huber", huber), await BauakteAsync("Neubau Lang", lang));
        var (plan, secret, offer) = (await FileAsync(own, "Merkblatt.pdf", "other"), await FileAsync(own, "Intern.pdf", "other"), await FileAsync(own, "Angebot.pdf", "offer"));
        var foreignFile = await FileAsync(foreign, "Lang.pdf", "other");
        var (_, session) = await AccountAsync(huber, "huber@example.org");
        var (_, other) = await AccountAsync(lang, "lang@example.org");

        // Vor der Freigabe ist nichts zu sehen.
        (await SendAsync(HttpMethod.Get, "", session)).Html.ShouldNotContain("Neubau Huber");
        (await SendAsync(HttpMethod.Get, $"/baustelle/{own}", session)).Status.ShouldBe(HttpStatusCode.NotFound);

        (await ShareAsync(own, [offer])).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ShareAsync(own, [foreignFile])).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var today = DateOnly.FromDateTime(_factory.Clock.GetUtcNow().DateTime);
        (await ShareAsync(own, appointments: [new { date = today, endDate = today.AddDays(-1), title = "Verlegung" }])).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var saved = (await ReadAsync<CustomerShareResult>(ShareAsync(own, [plan],
            [new { date = today.AddDays(5), startTime = "08:00:00", endTime = "12:00:00", title = "Estrich verlegen; Zugang", note = "Bitte Fenster geschlossen halten" }], info: "Nicht betreten <b>")));
        saved.MailInfo.ShouldBeNull();
        saved.Share.Shared.ShouldBeTrue();
        saved.Share.ActiveAccounts.ShouldBe(1);
        saved.Share.Files.Select(f => f.Name).ShouldNotContain("Angebot.pdf");
        (await ShareAsync(own, version: saved.Share.Version + 7)).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        var overview = await SendAsync(HttpMethod.Get, "", session);
        overview.Html.ShouldContain("Neubau Huber");
        overview.Html.ShouldNotContain("Garage Huber");
        overview.Html.ShouldNotContain("Neubau Lang");
        var page = await SendAsync(HttpMethod.Get, $"/baustelle/{own}", session);
        page.Html.ShouldContain("Nicht betreten &lt;b&gt;");
        page.Html.ShouldContain("Merkblatt.pdf");
        page.Html.ShouldNotContain("Intern.pdf");
        page.Html.ShouldNotContain("Angebot.pdf");
        page.Html.ShouldContain("Estrich verlegen");
        (await SendAsync(HttpMethod.Get, $"/baustelle/{own}/termine.ics", session)).Html.ShouldContain("SUMMARY:Estrich verlegen\\; Zugang");

        (await SendAsync(HttpMethod.Get, $"/datei/{own}/{plan}", session)).Html.ShouldStartWith("%PDF");
        foreach (var (path, cookie) in new[]
        {
            ($"/datei/{own}/{secret}", session), ($"/datei/{own}/{offer}", session), ($"/datei/{own}/{foreignFile}", session), ($"/datei/{foreign}/{foreignFile}", session),
            ($"/baustelle/{second}", session), ($"/baustelle/{own}", other), ($"/datei/{own}/{plan}", other), ($"/baustelle/{own}/termine.ics", other),
        })
        {
            (await SendAsync(HttpMethod.Get, path, cookie)).Status.ShouldBe(HttpStatusCode.NotFound, path);
        }

        (await SendAsync(HttpMethod.Get, $"/datei/{own}/{plan}")).Status.ShouldBe(HttpStatusCode.Redirect);

        // Wechselt der Kunde der Bauakte, endet die Sicht des bisherigen, ohne dass der neue etwas erbt.
        var detail = await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{own}", TestJson.Options, Ct);
        using (var update = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{own}") { Content = JsonContent.Create(new { title = "Neubau Huber", customerId = lang, status = detail!.Status, phase = detail.Phase }, options: TestJson.Options) })
        {
            update.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{detail.Version}\""));
            using var updated = await _admin.SendAsync(update, Ct);
            updated.StatusCode.ShouldBe(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync(Ct));
        }

        (await SendAsync(HttpMethod.Get, $"/baustelle/{own}", session)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, $"/baustelle/{own}", other)).Status.ShouldBe(HttpStatusCode.NotFound);
        (await _admin.GetFromJsonAsync<CustomerShareResponse>($"/api/v1/customer-portal/bauakten/{own}", TestJson.Options, Ct))!.Shared.ShouldBeFalse();
    }

    [Fact]
    public async Task Nachrichten_mit_Dateien_in_beide_Richtungen_und_Antwort_per_Mail()
    {
        await EnableAsync();
        await MailAsync();
        var customer = await CustomerAsync("Familie Huber");
        var bauakte = await BauakteAsync("Neubau Huber", customer);
        var (_, session) = await AccountAsync(customer, "huber@example.org");
        (await ShareAsync(bauakte)).EnsureSuccessStatusCode();

        Task<Answer> WriteAsync(string text, string name, byte[] content)
        {
            var body = new MultipartFormDataContent { { new StringContent(text), "text" } };
            if (name.Length > 0)
            {
                body.Add(new ByteArrayContent(content), "files", name);
            }

            return SendAsync(HttpMethod.Post, $"/baustelle/{bauakte}", session, body);
        }

        var refused = await WriteAsync("Anbei ein Programm", "Foto.jpg", "MZ kein Bild"u8.ToArray());
        refused.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        refused.Html.ShouldContain("Anbei ein Programm");
        (await WriteAsync("  ", "", [])).Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var sent = await WriteAsync("Wann dürfen wir <i>rein</i>?", "Plan.pdf", "%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n"u8.ToArray());
        sent.Status.ShouldBe(HttpStatusCode.Redirect, sent.Html);
        sent.Location.ShouldBe($"/kunde/baustelle/{bauakte}?gesendet=1#meldung");

        var share = (await _admin.GetFromJsonAsync<CustomerShareResponse>($"/api/v1/customer-portal/bauakten/{bauakte}", TestJson.Options, Ct))!;
        var message = share.Messages.ShouldHaveSingleItem();
        message.FromOffice.ShouldBeFalse();
        message.ReadAt.ShouldBeNull();
        var file = message.FileIds.ShouldHaveSingleItem();
        (await SendAsync(HttpMethod.Get, $"/datei/{bauakte}/{file}", session)).Status.ShouldBe(HttpStatusCode.OK);

        await ReadAsync<CustomerShareResult>(_admin.PostAsJsonAsync($"/api/v1/customer-portal/bauakten/{bauakte}/messages", new { text = "Ab Donnerstag.", notifyByMail = false }, Ct));
        (await _smtp.WaitForAsync(1, TimeSpan.FromSeconds(2))).ShouldBe(0);
        (await SendAsync(HttpMethod.Get, "", session)).Html.ShouldContain("1 neue Nachricht");
        var page = await SendAsync(HttpMethod.Get, $"/baustelle/{bauakte}", session);
        page.Html.ShouldContain("Ab Donnerstag.");
        page.Html.ShouldContain("&lt;i&gt;rein&lt;/i&gt;");
        (await SendAsync(HttpMethod.Get, "", session)).Html.ShouldNotContain("neue Nachricht");

        var told = await ReadAsync<CustomerShareResult>(_admin.PostAsJsonAsync($"/api/v1/customer-portal/bauakten/{bauakte}/messages", new { text = "Bitte vorher anrufen." }, Ct));
        told.MailInfo.ShouldBe("Der Kunde ist per E-Mail informiert.");
        (await _smtp.WaitForAsync(1, TimeSpan.FromSeconds(10))).ShouldBe(1);
        _smtp.Messages[0].To.ShouldBe(["huber@example.org"]);
        _smtp.Messages[0].Data.ShouldContain("Bitte vorher anrufen.");
        _smtp.Messages[0].Data.ShouldContain("Nachricht von");
        (await _admin.GetStringAsync(new Uri($"/api/v1/bauakten/{bauakte}/history", UriKind.Relative), Ct)).ShouldContain("Kundenportal eine Nachricht");

        // Ohne Nachrichten nimmt die Seite nichts an.
        (await ShareAsync(bauakte, messages: false, version: told.Share.Version)).EnsureSuccessStatusCode();
        (await WriteAsync("Noch etwas", "", [])).Status.ShouldBe(HttpStatusCode.NotFound);
        (await _admin.DeleteAsync(new Uri($"/api/v1/customer-portal/bauakten/{bauakte}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Get, $"/baustelle/{bauakte}", session)).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Neuigkeiten_gehen_von_selbst_per_Mail_hinaus_und_stehen_im_Portal()
    {
        await EnableAsync();
        await MailAsync();
        var customer = await CustomerAsync("Familie Huber");
        var bauakte = await BauakteAsync("Neubau Huber", customer);
        var (plan, sheet) = (await FileAsync(bauakte, "Raumplan.pdf", "other"), await FileAsync(bauakte, "Merkblatt.pdf", "other"));
        var (_, session) = await AccountAsync(customer, "huber@example.org");
        var day = DateOnly.FromDateTime(_factory.Clock.GetUtcNow().DateTime).AddDays(9);
        Task<CustomerShareResult> SaveAsync(long version, Guid[] files, params object[] appointments) => ReadAsync<CustomerShareResult>(
            _admin.PutAsJsonAsync($"/api/v1/customer-portal/bauakten/{bauakte}", new { info = (string?)null, allowMessages = true, appointments, fileIds = files, version }, Ct));

        // Ohne weitere Angabe wird der Kunde informiert, mit dem Inhalt der Neuigkeit.
        var first = await SaveAsync(0, [plan], new { date = day, title = "Estrich verlegen" });
        first.MailInfo.ShouldBe("Der Kunde ist per E-Mail informiert.");
        first.Share.MailUpdates.ShouldBeTrue();
        first.Share.News.Select(n => n.Kind).ShouldBe(["shared", "appointment", "document"], ignoreOrder: true);
        first.Share.News.ShouldAllBe(n => n.Mailed);
        (await _smtp.WaitForAsync(1, TimeSpan.FromSeconds(10))).ShouldBe(1);
        _smtp.Messages[0].Data.ShouldContain("Raumplan.pdf");
        _smtp.Messages[0].Data.ShouldContain("Neuer Termin: Estrich verlegen");
        _smtp.Messages[0].Data.ShouldNotContain("Merkblatt.pdf");

        // Nichts geändert: keine E-Mail. Geänderter Termin: nur diese Änderung.
        var same = await SaveAsync(first.Share.Version, [plan], new { date = day, title = "Estrich verlegen" });
        same.MailInfo.ShouldNotBeNull().ShouldContain("nichts ge");
        var moved = await SaveAsync(same.Share.Version, [plan], new { date = day.AddDays(1), title = "Estrich verlegen" });
        (await _smtp.WaitForAsync(2, TimeSpan.FromSeconds(10))).ShouldBe(2);
        _smtp.Messages[1].Data.ShouldContain("Bisher: ");
        _smtp.Messages[1].Data.ShouldNotContain("Raumplan.pdf");
        var page = await SendAsync(HttpMethod.Get, $"/baustelle/{bauakte}", session);
        page.Html.ShouldContain("Neuigkeiten");
        page.Html.ShouldContain("Bisher: ");

        // Abbestellt: Neues steht weiter im Portal, aber es geht keine E-Mail hinaus.
        (await PostAsync("/konto/benachrichtigungen", session)).Location.ShouldBe("/kunde/konto?gespeichert=1");
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var quiet = await SaveAsync(moved.Share.Version, [plan, sheet], new { date = day.AddDays(1), title = "Estrich verlegen" });
        quiet.MailInfo.ShouldNotBeNull().ShouldContain("abbestellt");
        quiet.Share.News[0].Mailed.ShouldBeFalse();
        (await PostAsync("/konto/benachrichtigungen", session, ("neuigkeiten", "ja"))).Status.ShouldBe(HttpStatusCode.Redirect);
        (await SendAsync(HttpMethod.Get, "", session)).Html.ShouldContain("Neues Dokument");
        (await _smtp.WaitForAsync(3, TimeSpan.FromSeconds(2))).ShouldBe(2);
    }

    [Fact]
    public async Task Neuer_Stand_wird_nach_zehn_Minuten_genau_einmal_gemeldet()
    {
        await EnableAsync();
        await MailAsync();
        var customer = await CustomerAsync("Familie Huber");
        var bauakte = await BauakteAsync("Neubau Huber", customer);
        var (_, session) = await AccountAsync(customer, "huber@example.org");
        var shared = await ReadAsync<CustomerShareResult>(ShareAsync(bauakte));

        async Task PhaseAsync(string phase)
        {
            var detail = await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{bauakte}", TestJson.Options, Ct);
            using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{bauakte}") { Content = JsonContent.Create(new { title = detail!.Title, customerId = customer, status = detail.Status, phase }, options: TestJson.Options) };
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{detail.Version}\""));
            using var response = await _admin.SendAsync(request, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        }

        async Task<int> CheckAsync()
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<CustomerAccessService>().AnnounceStatusAsync(Ct);
        }

        // Versehentlich gewechselt und zurückgenommen: keine Meldung.
        await PhaseAsync("inProgress");
        await CheckAsync();
        await PhaseAsync("ordered");
        await CheckAsync();
        _factory.Clock.Advance(TimeSpan.FromMinutes(5));
        await PhaseAsync("inProgress");
        await CheckAsync();
        _factory.Clock.Advance(TimeSpan.FromMinutes(8));
        await CheckAsync();
        (await _smtp.WaitForAsync(1, TimeSpan.FromSeconds(2))).ShouldBe(0);
        _factory.Clock.Advance(TimeSpan.FromMinutes(3));
        await CheckAsync();
        await CheckAsync();
        (await _smtp.WaitForAsync(2, TimeSpan.FromSeconds(4))).ShouldBe(1);
        _smtp.Messages[0].Data.ShouldContain("Neuer Stand: In Ausf");
        (await SendAsync(HttpMethod.Get, $"/baustelle/{bauakte}", session)).Html.ShouldContain("Neuer Stand: In Ausf");
        _admin.WithToken((await _admin.LoginOkAsync("chefin")).AccessToken); // die Uhr ist vorgestellt
        (await _admin.GetFromJsonAsync<CustomerShareResponse>($"/api/v1/customer-portal/bauakten/{bauakte}", TestJson.Options, Ct))!.Version.ShouldBe(shared.Share.Version);
    }

    [Fact]
    public async Task Einladung_und_neues_Passwort_per_Mail_ohne_Auskunft_ueber_Zugaenge()
    {
        await EnableAsync();
        await MailAsync();
        var customer = await CustomerAsync("Familie Huber");
        var invited = await ReadAsync<CustomerInviteResponse>(_admin.PostAsJsonAsync($"/api/v1/customer-portal/customers/{customer}/accounts", new { name = "Markus Huber", email = "huber@example.org", sendMail = true }, Ct));
        invited.Link.ShouldBeNull();
        (await _smtp.WaitForAsync(1, TimeSpan.FromSeconds(10))).ShouldBe(1);
        (await _admin.PostAsJsonAsync($"/api/v1/customer-portal/customers/{customer}/accounts", new { name = "Zweiter", email = "HUBER@example.org", sendMail = false }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        _factory.Clock.Advance(TimeSpan.FromMinutes(6));
        var known = await PostAsync("/vergessen", null, ("email", "huber@example.org"));
        var unknown = await PostAsync("/vergessen", null, ("email", "niemand@example.org"));
        NoncePattern().Replace(known.Html, "").ShouldBe(NoncePattern().Replace(unknown.Html, ""));
        await PostAsync("/vergessen", null, ("email", "huber@example.org")); // zu schnell, keine weitere E-Mail
        (await _smtp.WaitForAsync(3, TimeSpan.FromSeconds(3))).ShouldBe(2);
    }

    [Fact]
    public async Task Abnahme_oeffnet_sich_aus_dem_Portal_nur_solange_der_Freigabelink_gilt()
    {
        await EnableAsync(true, "acceptance");
        var customer = await CustomerAsync("Familie Huber");
        var bauakte = await BauakteAsync("Neubau Huber", customer);
        var (_, session) = await AccountAsync(customer, "huber@example.org");
        (await ShareAsync(bauakte)).EnsureSuccessStatusCode();
        var id = Guid.CreateVersion7();
        await _admin.PushAsync(SyncClient.Op("acceptance.create", id, new { bauakteId = bauakte, result = "accepted" }));
        (await SendAsync(HttpMethod.Get, "", session)).Html.ShouldNotContain("/abnahme/");
        (await _admin.PostAsJsonAsync($"/api/v1/acceptances/{id}/customer-link", new { }, Ct)).EnsureSuccessStatusCode();

        var token = AcceptancePattern().Match((await SendAsync(HttpMethod.Get, "", session)).Html).Groups[1].Value;
        token.ShouldNotBeEmpty();
        using var guest = _factory.CreateClient();
        (await guest.GetFromJsonAsync<PublicAcceptanceView>($"/api/v1/public/acceptances/{token}", TestJson.Options, Ct))!.BauakteTitle.ShouldBe("Neubau Huber");
        (await guest.GetAsync(new Uri($"/api/v1/public/acceptances/{token[..^3]}abc", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        _factory.Clock.Advance(TimeSpan.FromHours(13));
        (await guest.GetAsync(new Uri($"/api/v1/public/acceptances/{token}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sperre_des_Kundenportals_gilt_auch_hier()
    {
        await EnableAsync();
        (await _admin.PutAsJsonAsync("/api/v1/system/notices/admin/portal", new PortalClosure("Umzug", _factory.Clock.GetUtcNow(), null), TestJson.Options, Ct)).EnsureSuccessStatusCode();
        var closed = await SendAsync(HttpMethod.Get, "/anmelden");
        closed.Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
        closed.Html.ShouldContain("Umzug");
    }

    [Fact]
    public async Task Verwaltung_braucht_das_eigene_Recht()
    {
        await EnableAsync();
        using var site = await _factory.CreateClientAsAsync("baustelle", TestRoles.FieldLeadId);
        (await site.GetAsync(new Uri($"/api/v1/customer-portal/customers/{Guid.NewGuid()}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [GeneratedRegex("eo_kunde=([0-9a-f]{64})")]
    private static partial Regex CookiePattern();

    [GeneratedRegex("nonce=\"[^\"]+\"")]
    private static partial Regex NoncePattern();

    [GeneratedRegex("href=\"/abnahme/([^\"]+)\"")]
    private static partial Regex AcceptancePattern();
}
