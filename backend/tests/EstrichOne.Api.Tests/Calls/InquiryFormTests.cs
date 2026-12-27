using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Calls;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

#pragma warning disable CA1861 // Anfragekörper im Test

namespace EstrichOne.Api.Tests.Calls;

/// <summary>Webformulare: Eingang als Anfrage, E-Mail an den Betrieb, Bestätigung nur wenn eingeschaltet, Kundenportal, Schutz, Umwandlung.</summary>
public partial class InquiryFormTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;
    private HttpClient _guest = null!;
    private SmtpSink _smtp = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:Authentication:RequestsPerMinutePerAddress"] = "100000",
            ["EstrichOne:Inquiries:ViewsPerMinutePerAddress"] = "100000",
            ["EstrichOne:Inquiries:SubmissionsPerTenMinutesPerAddress"] = "100000",
        });
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
        _guest = await GuestAsync(_factory);
        _smtp = new SmtpSink();
        (await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = _smtp.Port, security = "none", userName = (string?)null, password = (string?)null,
            clearPassword = false, fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
        }, Ct)).EnsureSuccessStatusCode();
    }

    /// <summary>Weg des Kunden: hier direkt zur API, in <see cref="InquiryFormPortalTests"/> über das eigenständige Kundenportal.</summary>
    protected virtual Task<HttpClient> GuestAsync(ApiFactory factory) => Task.FromResult(factory.CreateClient(new() { AllowAutoRedirect = false }));

    public virtual async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        _admin.Dispose();
        _guest.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private static object Body(bool active = true, bool statusPage = true, string[]? sites = null, long? version = null) => new
    {
        name = "Website", title = "Estrich anfragen", active, statusPage, confirmByMail = true, version, sites = sites ?? ["https://www.firma.example/kontakt"],
        notifyEmails = new[] { "anfragen@firma.example" },
        fields = new object[]
        {
            new { key = "name", label = "Name", kind = "text", required = true },
            new { key = "email", label = "E-Mail", kind = "email", required = true },
            new { key = "phone", label = "Telefon", kind = "phone" },
            new { key = "message", label = "Nachricht", kind = "textarea" },
            new { key = "siteCity", label = "Ort", kind = "text" },
            new { key = "areaSquareMeters", label = "Fläche in m²", kind = "number" },
            new { key = "stockwerk", label = "Stockwerk", kind = "select", options = new[] { "Keller", "Erdgeschoss" } },
            new { key = "files", label = "Fotos und Pläne", kind = "files" },
        },
    };

    private async Task<InquiryFormResponse> FormAsync(object? body = null, Guid? id = null)
    {
        using var response = await _admin.PutAsJsonAsync($"/api/v1/inquiries/forms/{id ?? Guid.CreateVersion7()}", body ?? Body(), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<InquiryFormResponse>(TestJson.Options, Ct))!;
    }

    private async Task<string> TicketAsync(string key)
    {
        var html = await _guest.GetStringAsync(new Uri($"/api/v1/public/inquiries/forms/{key}", UriKind.Relative), Ct);
        return WebUtility.HtmlDecode(TicketPattern().Match(html).Groups[1].Value);
    }

    private static Dictionary<string, string> Input(string ticket) => new()
    {
        ["_kennung"] = ticket, ["_webseite"] = "", ["_einwilligung"] = "ja", ["name"] = "Petra <b>Lang</b>", ["email"] = "petra.lang@example.org",
        ["phone"] = "0871 123456", ["message"] = "Zwei Räume\nmit Fußbodenheizung", ["siteCity"] = "Landshut", ["areaSquareMeters"] = "120,5", ["stockwerk"] = "Keller",
    };

    private async Task<(HttpStatusCode Status, string Html)> PostAsync(string key, Dictionary<string, string> input, params (string Name, byte[] Content)[] files)
    {
        using var body = new MultipartFormDataContent();
        foreach (var (name, value) in input)
        {
            body.Add(new StringContent(value), name);
        }

        foreach (var (name, content) in files)
        {
            body.Add(new ByteArrayContent(content), "files", name);
        }

        using var response = await _guest.PostAsync(new Uri($"/api/v1/public/inquiries/forms/{key}", UriKind.Relative), body, Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<List<CallResponse>> InquiriesAsync() => (await _admin.GetFromJsonAsync<List<CallResponse>>("/api/v1/calls?kind=inquiry", TestJson.Options, Ct))!;

    private async Task<InquiryDetailResponse> DetailAsync(Guid id) => (await _admin.GetFromJsonAsync<InquiryDetailResponse>($"/api/v1/inquiries/{id}", TestJson.Options, Ct))!;

    private async Task AllowConfirmationAsync() =>
        (await _admin.PutAsJsonAsync("/api/v1/mail/automatic", new { enabled = true, types = new[] { "inquiries" } }, Ct)).EnsureSuccessStatusCode();

    private async Task<string> MailToAsync(string address, int index = 0)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < until)
        {
            var found = Mails(address);
            if (found.Count > index)
            {
                using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(found[index]));
                using var message = await MimeKit.MimeMessage.LoadAsync(stream, Ct);
                return $"{message.Subject}\n{message.ReplyTo}\n{message.TextBody}\n{message.HtmlBody}\n{string.Join('\n', message.Attachments.Select(a => a.ContentDisposition?.FileName))}";
            }

            await Task.Delay(100, Ct);
        }

        throw new TimeoutException($"Keine E-Mail an {address}.");
    }

    private List<string> Mails(string address)
    {
        lock (_smtp.Messages)
        {
            return _smtp.Messages.Where(m => m.To.Any(t => t.Contains(address, StringComparison.OrdinalIgnoreCase))).Select(m => m.Data).ToList();
        }
    }

    [Fact]
    public async Task Zentrale_ohne_feste_Person_informiert_die_Adresse_und_laesst_sich_zuteilen()
    {
        var form = await FormAsync();
        form.ResponsibleUserId.ShouldBeNull();
        form.ResponsibleName.ShouldBe("Zentrale");
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));

        (await PostAsync(form.Key, Input(ticket), ("Grundriss.png", Png))).Status.ShouldBe(HttpStatusCode.OK);

        var call = (await InquiriesAsync()).ShouldHaveSingleItem();
        call.HandledByUserId.ShouldBeNull();
        call.HandledByName.ShouldBe("Zentrale");
        (await DetailAsync(call.Id)).Files.ShouldHaveSingleItem();
        (await MailToAsync("anfragen@firma.example")).ShouldContain(call.Number!);
        (await _admin.GetStringAsync(new Uri("/api/v1/inquiries/" + call.Id, UriKind.Relative), Ct)).ShouldNotContain("handledByUserId");

        var me = (await _admin.GetFromJsonAsync<UserSummaryDto>("/api/v1/auth/me", TestJson.Options, Ct))!.Id;
        foreach (var (user, name) in new (Guid?, string?)[] { (me, null), (null, "Zentrale") })
        {
            using var assigned = await _admin.PutAsJsonAsync($"/api/v1/inquiries/{call.Id}/responsible", new { userId = user }, Ct);
            assigned.EnsureSuccessStatusCode();
            var now = (await InquiriesAsync()).ShouldHaveSingleItem();
            now.HandledByUserId.ShouldBe(user);
            now.HandledByName.ShouldBe(name ?? now.HandledByName);
        }
    }

    [Fact]
    public async Task Spam_loescht_alles_zum_Absender_und_sperrt_ihn()
    {
        await AllowConfirmationAsync();
        var form = await FormAsync();
        async Task<HttpStatusCode> SendAsync(string message, string email = "petra.lang@example.org", params (string Name, byte[] Content)[] files)
        {
            var input = Input(await TicketAsync(form.Key));
            (input["message"], input["email"]) = (message, email);
            _factory.Clock.Advance(TimeSpan.FromSeconds(5));
            return (await PostAsync(form.Key, input, files)).Status;
        }

        await SendAsync("Erste", files: [("Grundriss.png", Png)]);
        await SendAsync("Noch etwas");
        await SendAsync("Andere", "jemand.anders@example.org");
        var calls = await InquiriesAsync();
        calls.Count.ShouldBe(3);
        var spam = calls.First(c => c.CallerEmail != "jemand.anders@example.org");
        (await _admin.GetFromJsonAsync<OpenInquiryCount>("/api/v1/inquiries/open-count", TestJson.Options, Ct))!.Count.ShouldBe(3);

        using var response = await _admin.PostAsJsonAsync($"/api/v1/inquiries/{spam.Id}/spam", new { }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<InquirySpamResult>(TestJson.Options, Ct))!.Deleted.ShouldBe(2);

        (await InquiriesAsync()).ShouldHaveSingleItem().CallerEmail.ShouldBe("jemand.anders@example.org");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            (await db.Set<CallRecord>().IgnoreQueryFilters().CountAsync(c => c.CallerEmail == spam.CallerEmail, Ct)).ShouldBe(0);
            (await db.Set<InquiryFile>().CountAsync(Ct)).ShouldBe(0);
            (await db.Set<FileRecord>().IgnoreQueryFilters().CountAsync(Ct)).ShouldBe(0);
            (await db.Set<MailLogEntry>().CountAsync(m => m.To == spam.CallerEmail || m.ReplyTo == spam.CallerEmail, Ct)).ShouldBe(0);
            var blocked = await db.Set<BlockedInquirySender>().SingleAsync(Ct);
            blocked.Hint.ShouldContain("***@");
            blocked.Hint.ShouldNotBe(spam.CallerEmail);
        }

        // Gesperrt: gleiche Dankseite, aber keine neue Anfrage. Nach dem Aufheben geht es wieder.
        (await SendAsync("Dritter Versuch")).ShouldBe(HttpStatusCode.OK);
        (await InquiriesAsync()).Count.ShouldBe(1);
        var entry = (await _admin.GetFromJsonAsync<List<BlockedInquirySenderResponse>>("/api/v1/inquiries/blocked", TestJson.Options, Ct))!.ShouldHaveSingleItem();
        (await _admin.DeleteAsync(new Uri($"/api/v1/inquiries/blocked/{entry.Id}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await SendAsync("Vierter Versuch");
        (await InquiriesAsync()).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("+49 871 123456", "0871 123456", true)]
    [InlineData("0049 871 123456", "0871/123456", true)]
    [InlineData("0871 123456", "0871 123457", false)]
    public void Gesperrte_Nummern_gelten_in_jeder_Schreibweise(string first, string second, bool same) =>
        (BlockedInquirySender.Hash(null, first) == BlockedInquirySender.Hash(null, second)).ShouldBe(same);

    [Fact]
    public async Task Zentrale_braucht_eine_Adresse()
    {
        using var response = await _admin.PutAsJsonAsync($"/api/v1/inquiries/forms/{Guid.CreateVersion7()}", new
        {
            name = "Website", title = "Anfrage", confirmByMail = false, statusPage = false,
            fields = new object[] { new { key = "name", label = "Name", kind = "text", required = true }, new { key = "email", label = "E-Mail", kind = "email", required = true } },
        }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>(Ct))!["detail"]!.GetValue<string>().ShouldContain("zuständige Person");
    }

    [Fact]
    public async Task Submission_CreatesInquiry_WithAnswersAndFiles_InformsOffice_AndSendsNothingToCustomerByDefault()
    {
        var form = await FormAsync();
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));

        var (status, html) = await PostAsync(form.Key, Input(ticket), ("Grundriss.png", Png));
        var repeated = await PostAsync(form.Key, Input(ticket), ("Grundriss.png", Png));

        status.ShouldBe(HttpStatusCode.OK);
        var call = (await InquiriesAsync()).ShouldHaveSingleItem();
        html.ShouldContain(call.Number!);
        html.ShouldContain("/anfrage/");
        repeated.Html.ShouldContain(call.Number!);
        call.CallerName.ShouldBe("Petra <b>Lang</b>");
        call.AreaSquareMeters.ShouldBe(120.5m);
        call.Source.ShouldBe(CallSource.Website);
        call.FormName.ShouldBe("Website");
        var detail = await DetailAsync(call.Id);
        detail.Answers.ShouldBe([new InquiryAnswer("Stockwerk", "Keller")]);
        var file = detail.Files.ShouldHaveSingleItem();
        file.Name.ShouldBe("Grundriss.png");
        (await _admin.GetAsync(new Uri($"/api/v1/files/{file.Id}/content", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var worker = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
        (await worker.GetAsync(new Uri($"/api/v1/files/{file.Id}/content", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var mail = await MailToAsync("anfragen@firma.example");
        mail.ShouldContain(call.Number!);
        mail.ShouldContain("petra.lang@example.org");
        mail.ShouldContain("Stockwerk: Keller");
        mail.ShouldContain("Grundriss.png");
        mail.ShouldContain("In EstrichONE &#246;ffnen");
        mail.ShouldContain("Petra &lt;b&gt;Lang&lt;/b&gt;</td>");
        Mails("petra.lang@example.org").ShouldBeEmpty();
        detail.Entries.ShouldContain(e => e.Kind == InquiryEntryKind.Mail && e.Text!.Contains("nicht gesendet", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Confirmation_IsSentWhenAllowed_WithStatusLink_WithoutCustomerText()
    {
        await AllowConfirmationAsync();
        var form = await FormAsync();
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        await PostAsync(form.Key, Input(ticket));

        var call = (await InquiriesAsync()).Single();
        var mail = await MailToAsync("petra.lang@example.org");
        mail.ShouldContain(call.Number!);
        mail.ShouldNotContain("Fußbodenheizung");
        mail.ShouldNotContain("Lang</b>");
        var token = StatusPattern().Match(mail).Groups[1].Value;
        (await DetailAsync(call.Id)).StatusUrl!.ShouldEndWith(token);
        (await _guest.GetStringAsync(new Uri($"/api/v1/public/inquiries/status/{token}", UriKind.Relative), Ct)).ShouldContain(call.Number!);
    }

    [Fact]
    public async Task StatusChange_NotifiesCustomer_OnlyWhenReleased_AndOnlyOncePerStatus()
    {
        var form = await FormAsync();
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        await PostAsync(form.Key, Input(ticket));
        var id = (await InquiriesAsync()).Single().Id;
        async Task SetAsync(string status, bool notify = true) =>
            (await _admin.PostAsJsonAsync($"/api/v1/calls/{id}/status", new { status, notifyCustomer = notify }, Ct)).EnsureSuccessStatusCode();
        async Task<List<string>> LogAsync() => (await DetailAsync(id)).Entries.Where(e => e.Kind == InquiryEntryKind.Mail && e.Text!.StartsWith("Kunde", StringComparison.Ordinal)).Select(e => e.Text!).ToList();

        // Ab Werk und auch mit freigegebener Eingangsbestätigung: kein Versand.
        await AllowConfirmationAsync();
        (await DetailAsync(id)).UpdateMails.ShouldBe(InquiryUpdateMails.NotReleased);
        await SetAsync("inProgress");
        (await LogAsync()).ShouldBeEmpty();
        await SetAsync("open");

        (await _admin.PutAsJsonAsync("/api/v1/mail/automatic", new { enabled = true, types = new[] { "inquiryUpdates" } }, Ct)).EnsureSuccessStatusCode();
        (await DetailAsync(id)).UpdateMails.ShouldBe(InquiryUpdateMails.On);
        await SetAsync("inProgress");
        await SetAsync("open");
        await SetAsync("inProgress");
        await SetAsync("cancelled", notify: false);

        (await LogAsync()).ShouldBe(["Kunde benachrichtigt: Ihre Anfrage ist in Bearbeitung"]);
        var mail = await MailToAsync("petra.lang@example.org");
        mail.ShouldContain("Ihre Anfrage ist in Bearbeitung");
        mail.ShouldContain("/anfrage/");
        mail.ShouldNotContain("Lang</b>");
    }

    [Fact]
    public async Task StatusPage_ShowsMessages_AcceptsAnswer_AndCanBeSwitchedOff()
    {
        var form = await FormAsync();
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        var (_, html) = await PostAsync(form.Key, Input(ticket));
        var status = new Uri($"/api/v1/public/inquiries/status/{StatusPattern().Match(html).Groups[1].Value}", UriKind.Relative);
        var id = (await InquiriesAsync()).Single().Id;

        (await _admin.PostAsJsonAsync($"/api/v1/inquiries/{id}/notes", new { text = "Interne Kalkulation" }, Ct)).EnsureSuccessStatusCode();
        (await DetailAsync(id)).Inquiry.InquiryStatus.ShouldBe(InquiryStatus.Open); // eine interne Notiz ändert den Stand nicht
        (await _admin.PostAsJsonAsync($"/api/v1/inquiries/{id}/messages", new { text = "Passt Ihnen Dienstag?", byMail = true }, Ct)).EnsureSuccessStatusCode();
        (await DetailAsync(id)).Inquiry.InquiryStatus.ShouldBe(InquiryStatus.InProgress);
        using (var answer = new MultipartFormDataContent { { new StringContent("Ja, <script>gern</script>"), "text" }, { new ByteArrayContent(Png), "files", "Foto.png" } })
        using (var sent = await _guest.PostAsync(status, answer, Ct))
        {
            sent.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            sent.Headers.Location!.ToString().ShouldStartWith("/anfrage/");
        }

        var page = await _guest.GetStringAsync(status, Ct);
        var detail = await DetailAsync(id);
        page.ShouldContain("in Bearbeitung");
        page.ShouldContain("Passt Ihnen Dienstag?");
        page.ShouldContain("<span>Kundenportal</span>");
        page.ShouldContain("120,5 m");
        foreach (var own in new[] { "Stockwerk", "Keller", "Petra &lt;b&gt;Lang&lt;/b&gt;", "0871 123456", "petra.lang@example.org", "Zwei R", "Ihre Nachricht" })
        {
            page.ShouldContain(own);
        }

        // Das Büro nutzt das Nachrichtenfeld auch als Ticket-Notiz: Im Kundenportal bleibt der Wortlaut des Kunden.
        (await _admin.PutAsJsonAsync($"/api/v1/calls/{id}", new { id, kind = "inquiry", source = "website", callerName = "Petra Lang", callerEmail = "petra.lang@example.org", notes = "Rabatt nur intern" }, Ct))
            .EnsureSuccessStatusCode();
        var edited = await _guest.GetStringAsync(status, Ct);
        edited.ShouldNotContain("Rabatt");
        edited.ShouldContain("Zwei R");
        page.ShouldContain("Ja, &lt;script&gt;gern&lt;/script&gt;");
        page.ShouldNotContain("Interne Kalkulation");
        (await MailToAsync("petra.lang@example.org")).ShouldContain("Passt Ihnen Dienstag?");
        (await MailToAsync("petra.lang@example.org")).ShouldContain("In Bearbeitung");
        var info = await MailToAsync("anfragen@firma.example", 1);
        info.ShouldContain("Kundenportal");
        info.ShouldNotContain("Stockwerk"); // kurz: nur Kontakt, Baustelle und die neue Nachricht
        detail.Inquiry.AwaitingReply.ShouldBeTrue();
        detail.Files.Count.ShouldBe(1);

        (await _admin.PutAsJsonAsync($"/api/v1/inquiries/{id}/status-page", new { enabled = false }, Ct)).EnsureSuccessStatusCode();
        using var gone = await _guest.GetAsync(status, Ct);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        WebUtility.HtmlDecode(await gone.Content.ReadAsStringAsync(Ct)).ShouldContain("Link nicht gültig");
    }

    [Fact]
    public async Task InvalidInput_KeepsValues_AndNothingIsStored()
    {
        var form = await FormAsync();
        var ticket = await TicketAsync(form.Key);
        var tooFast = await PostAsync(form.Key, Input(ticket));
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        var bad = Input(ticket);
        bad["email"] = "petra.lang";
        bad["stockwerk"] = "Dachboden";
        bad.Remove("_einwilligung");
        var wrong = await PostAsync(form.Key, bad);
        var robot = Input(ticket);
        robot["_webseite"] = "https://werbung.example";
        var trapped = await PostAsync(form.Key, robot);
        var program = await PostAsync(form.Key, Input(ticket), ("Plan.pdf", "MZ kein PDF"u8.ToArray()));
        var forged = await PostAsync(form.Key, Input("gefälscht"));

        tooFast.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        wrong.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        WebUtility.HtmlDecode(wrong.Html).ShouldContain("gültige E-Mail-Adresse");
        wrong.Html.ShouldContain("Petra &lt;b&gt;Lang&lt;/b&gt;");
        wrong.Html.ShouldNotContain("Dachboden");
        trapped.Status.ShouldBe(HttpStatusCode.OK);
        program.Html.ShouldContain("nur Fotos");
        forged.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await InquiriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Advertising_AndUnwantedFiles_AreRefusedWithReason()
    {
        var form = await FormAsync();
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        async Task<string> RefusedAsync(string? field = null, string value = "", params (string, byte[])[] files)
        {
            var input = Input(ticket);
            if (field is not null)
            {
                input[field] = value;
            }

            var (status, html) = await PostAsync(form.Key, input, files);
            status.ShouldBe(HttpStatusCode.UnprocessableEntity);
            return WebUtility.HtmlDecode(html);
        }

        (await RefusedAsync("name", "Gewinn unter www.werbung.example")).ShouldContain("Bitte ohne Internetadresse ausfüllen.");
        (await RefusedAsync("message", "http://a.example http://b.example http://c.example http://d.example")).ShouldContain("höchstens 3 Internetadressen");
        (await RefusedAsync("message", "[url=http://a.example]Angebot[/url]")).ShouldContain("ohne Formatierungscode");
        (await RefusedAsync(files: ("Plan.pdf", "%PDF-1.7 1 0 obj <</OpenAction <</S /JavaScript /JS (app.alert(1))>>>>"u8.ToArray()))).ShouldContain("Programmcode");
        (await RefusedAsync(files: ("Plan.zip", [0x50, 0x4B, 3, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]))).ShouldContain("nur Fotos");
        (await InquiriesAsync()).ShouldBeEmpty();

        // Die Endung folgt dem Inhalt, nicht der Angabe des Absenders.
        var (accepted, _) = await PostAsync(form.Key, Input(ticket), ("C:\\Bilder\\Foto.pdf.exe", Png));
        accepted.ShouldBe(HttpStatusCode.OK);
        (await DetailAsync((await InquiriesAsync()).Single().Id)).Files.Single().Name.ShouldBe("Foto.pdf.png");
    }

    [Fact]
    public async Task SameMessage_IsStoredOnce_AndSubmissionsPerAddressAreLimited()
    {
        var form = await FormAsync();
        async Task<(HttpStatusCode Status, string Html)> SendAsync(string message)
        {
            var input = Input(await TicketAsync(form.Key));
            input["message"] = message;
            _factory.Clock.Advance(TimeSpan.FromSeconds(5));
            return await PostAsync(form.Key, input);
        }

        await SendAsync("Anfrage 0");
        var number = (await InquiriesAsync()).Single().Number!;
        var again = await SendAsync("Anfrage 0");
        again.Status.ShouldBe(HttpStatusCode.OK);
        again.Html.ShouldContain(number);
        again.Html.ShouldNotContain("/anfrage/"); // Link zum Kundenportal nur beim ersten Absenden
        for (var i = 1; i < 5; i++)
        {
            (await SendAsync($"Anfrage {i}")).Status.ShouldBe(HttpStatusCode.OK);
        }

        (await SendAsync("Anfrage 5")).Status.ShouldBe(HttpStatusCode.TooManyRequests);
        (await InquiriesAsync()).Count.ShouldBe(5);
        _factory.Clock.Advance(TimeSpan.FromHours(25));
        (await SendAsync("Anfrage 5")).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task FirstAndLastName_AreStoredTogether_AndSiteBelongsToContactStep()
    {
        var form = await FormAsync(new
        {
            name = "Lang", title = "Anfrage stellen", notifyEmails = new[] { "anfragen@firma.example" },
            fields = new object[]
            {
                new { key = "projectType", label = "Projektart", kind = "select", options = new[] { "Neubau", "Anbau / Erweiterung" } },
                new { key = "underfloorHeating", label = "Fußbodenheizung", kind = "checkbox" },
                new { key = "firstName", label = "Vorname", kind = "text", required = true },
                new { key = "name", label = "Nachname", kind = "text" },
                new { key = "email", label = "E-Mail", kind = "email", required = true },
                new { key = "siteCity", label = "Ort", kind = "text" },
                new { key = "message", label = "Ihre Nachricht", kind = "textarea" },
            },
        });
        var html = await _guest.GetStringAsync(new Uri($"/api/v1/public/inquiries/forms/{form.Key}", UriKind.Relative), Ct);
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));

        var (status, _) = await PostAsync(form.Key, new Dictionary<string, string>
        {
            ["_kennung"] = ticket, ["_einwilligung"] = "ja", ["projectType"] = "Neubau", ["underfloorHeating"] = "ja", ["firstName"] = "Markus", ["name"] = "Huber",
            ["email"] = "markus.huber@example.org", ["siteCity"] = "Musterstadt", ["message"] = "Neubau",
        });

        status.ShouldBe(HttpStatusCode.OK);
        var call = (await InquiriesAsync()).ShouldHaveSingleItem();
        call.CallerName.ShouldBe("Markus Huber");
        (await DetailAsync(call.Id)).Answers.Select(a => a.Label).ShouldBe(["Projektart", "Fußbodenheizung"]);
        html.ShouldNotContain(">Baustelle</legend>");
        html.ShouldContain(">Nachricht</legend>");
    }

    [Fact]
    public async Task LongForm_IsGroupedIntoSteps_AndKeepsOrderOfFields()
    {
        object[] fields =
        [
            new { key = "screedType", label = "Gewünschter Estrich", kind = "select", required = true, options = new[] { "Zementestrich", "Weiß ich noch nicht" } },
            new { key = "message", label = "Nachricht", kind = "textarea", placeholder = "Ihr \"Vorhaben\"" },
            new { key = "siteStreet", label = "Straße", kind = "text" },
            new { key = "sitePostalCode", label = "PLZ", kind = "text", half = true },
            new { key = "siteCity", label = "Ort", kind = "text", half = true },
            new { key = "name", label = "Name", kind = "text", required = true },
            new { key = "email", label = "E-Mail", kind = "email", required = true },
        ];
        var form = await FormAsync(new { name = "Lang", title = "Estrich anfragen", notifyEmails = new[] { "buero@example.org" }, fields });
        var plain = await FormAsync(new { name = "Lang", title = "Estrich anfragen", notifyEmails = new[] { "buero@example.org" }, fields, steps = false });

        var html = WebUtility.HtmlDecode(await _guest.GetStringAsync(new Uri($"/api/v1/public/inquiries/forms/{form.Key}", UriKind.Relative), Ct));
        var undivided = await _guest.GetStringAsync(new Uri($"/api/v1/public/inquiries/forms/{plain.Key}", UriKind.Relative), Ct);

        form.Steps.ShouldBeTrue();
        html.ShouldContain("novalidate data-schritte>");
        var titles = new[] { ">Ihr Projekt</legend>", ">Baustelle</legend>", ">Ihre Kontaktdaten</legend>" }.Select(t => html.IndexOf(t, StringComparison.Ordinal)).ToList();
        titles.ShouldAllBe(i => i > 0);
        titles.ShouldBeInOrder();
        html.ShouldContain("type=\"radio\" name=\"screedType\" value=\"Zementestrich\" required");
        html.ShouldContain("placeholder=\"Ihr \"Vorhaben\"\"");
        undivided.ShouldNotContain("novalidate data-schritte>");
        undivided.ShouldContain("<legend");
    }

    [Fact]
    public async Task FormPage_MayBeFramedOnlyByListedSites_AndInactiveFormNeedsPreview()
    {
        var form = await FormAsync();
        using var page = await _guest.GetAsync(new Uri($"/api/v1/public/inquiries/forms/{form.Key}?einbetten=1", UriKind.Relative), Ct);
        var policy = page.Headers.GetValues("Content-Security-Policy").Single();
        policy.ShouldEndWith("frame-ancestors 'self' https://www.firma.example https://firma.example");
        policy.ShouldNotContain("unsafe-inline");
        page.Headers.Contains("X-Frame-Options").ShouldBeFalse();
        form.EmbedCode.ShouldContain($"/formular/{form.Key}?einbetten=1");

        var off = await FormAsync(Body(active: false, version: form.Version), form.Id);
        (await _guest.GetAsync(new Uri($"/api/v1/public/inquiries/forms/{form.Key}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _guest.GetStringAsync(new Uri($"/api/v1/public/inquiries/forms{off.PreviewUrl["/formular".Length..]}", UriKind.Relative), Ct)).ShouldContain("Vorschau");
        using var stale = await _admin.PutAsJsonAsync($"/api/v1/inquiries/forms/{form.Id}", Body(version: form.Version), Ct);
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        (await office.PutAsJsonAsync($"/api/v1/inquiries/forms/{Guid.CreateVersion7()}", Body(), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("https://firma.example/kontakt", true)]
    [InlineData("https://www.firma.example/", true)]
    [InlineData("https://andere.example/seite", false)]
    public async Task Eingebettet_auf_fremder_Website_steht_statt_des_Formulars_ein_Hinweis(string referer, bool allowed)
    {
        var form = await FormAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/v1/public/inquiries/forms/{form.Key}?einbetten=1", UriKind.Relative));
        request.Headers.Referrer = new Uri(referer);
        using var page = await _guest.SendAsync(request, Ct);
        var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync(Ct));

        page.StatusCode.ShouldBe(allowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden);
        html.Contains("<form", StringComparison.Ordinal).ShouldBe(allowed);
        html.Contains("https://andere.example", StringComparison.Ordinal).ShouldBe(!allowed);
        page.Headers.GetValues("Content-Security-Policy").Single().EndsWith('*').ShouldBe(!allowed);
        // Cloudflare darf Adressen nicht durch „[email protected]“ ersetzen.
        html.ShouldContain("<!--email_off-->");
    }

    [Theory]
    [InlineData("https://*.firma.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://a.example; script-src *")]
    public async Task Sites_ThatWouldBreakThePolicy_AreRejected(string site)
    {
        using var response = await _admin.PutAsJsonAsync($"/api/v1/inquiries/forms/{Guid.CreateVersion7()}", Body(sites: [site]), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Convert_TakesAnswersAndFiles_IntoBauakteWithChosenStatus()
    {
        var form = await FormAsync();
        var ticket = await TicketAsync(form.Key);
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        await PostAsync(form.Key, Input(ticket), ("Grundriss.png", Png));
        var id = (await InquiriesAsync()).Single().Id;

        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        using var response = await _admin.PostAsJsonAsync($"/api/v1/calls/{id}/convert", new { title = "Neubau Lang", siteStreet = "Am Hang 3", status = "inquiry" }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var result = (await response.Content.ReadFromJsonAsync<ConvertInquiryResponse>(TestJson.Options, Ct))!;

        result.FilesCopied.ShouldBe(1);
        result.FilesFailed.ShouldBe(0);
        var bauakte = (await _admin.GetFromJsonAsync<EstrichOne.Api.Modules.Bauakten.BauakteDetail>($"/api/v1/bauakten/{result.BauakteId}", TestJson.Options, Ct))!;
        bauakte.Title.ShouldBe("Neubau Lang");
        bauakte.Street.ShouldBe("Am Hang 3");
        bauakte.City.ShouldBe("Landshut");
        bauakte.Status.ShouldBe(BauakteStatus.Inquiry);
        // Bekannte Angaben stehen in den Feldern der Bauakte und nicht noch einmal in den Bemerkungen.
        bauakte.Project!.Floors.ShouldBe("KG");
        bauakte.Project.TotalArea.ShouldBe(120.5m);
        bauakte.SiteContactName.ShouldBe("Petra <b>Lang</b>");
        bauakte.SiteContactPhone.ShouldBe("0871 123456");
        bauakte.SiteContactEmail.ShouldBe("petra.lang@example.org");
        bauakte.Description!.ShouldContain("Zwei Räume");
        bauakte.Description!.ShouldNotContain("Keller");
        bauakte.Description!.ShouldNotContain("120,5");
        (await DetailAsync(id)).Entries[0].Kind.ShouldBe(InquiryEntryKind.Converted);
    }

    [Fact]
    public async Task Projektart_und_eindeutige_Angaben_kommen_in_die_Basisdaten()
    {
        var form = await FormAsync(new
        {
            name = "Bauvorhaben", title = "Estrich anfragen", active = true, statusPage = true, confirmByMail = true, notifyEmails = new[] { "anfragen@firma.example" },
            fields = new object[]
            {
                new { key = "name", label = "Name", kind = "text", required = true },
                new { key = "email", label = "E-Mail", kind = "email", required = true },
                new { key = "projectType", label = "Projektart", kind = "select", options = new[] { "Neubau", "Anbau / Erweiterung" } },
                new { key = "screedType", label = "Estrichart", kind = "select", options = new[] { "Beratung gewünscht", "Zementestrich" } },
                new { key = "areaSquareMeters", label = "Fläche in m²", kind = "number" },
                new { key = "underfloorHeating", label = "Fußbodenheizung vorhanden oder geplant", kind = "checkbox" },
                new { key = "dicke", label = "Nenndicke (mm)", kind = "number" },
                new { key = "etage", label = "Etage", kind = "text" },
            },
        });
        var chosen = await ConvertAsync(new { title = "Haus eins", projectType = "renovation" });
        chosen.ProjectType.ShouldBe("renovation");

        var project = await ConvertAsync(new { title = "Haus zwei" });
        project.NominalThicknessMm.ShouldBe(65);
        project.Floors.ShouldBeNull();
        project.ProjectType.ShouldBe("extension");
        project.ScreedType.ShouldBe("ct");
        project.TotalArea.ShouldBe(120.5m);
        project.UnderfloorHeating.ShouldBe(true);
        project.Construction.ShouldBeNull();

        async Task<BauakteProject> ConvertAsync(object request)
        {
            var known = (await InquiriesAsync()).Select(i => i.Id).ToHashSet();
            var ticket = await TicketAsync(form.Key);
            _factory.Clock.Advance(TimeSpan.FromSeconds(5));
            await PostAsync(form.Key, new()
            {
                ["_kennung"] = ticket, ["_webseite"] = "", ["_einwilligung"] = "ja", ["name"] = $"Petra Lang {known.Count}", ["email"] = $"petra{known.Count}@example.org",
                ["projectType"] = "Anbau / Erweiterung", ["screedType"] = "Zementestrich", ["areaSquareMeters"] = "120,5", ["underfloorHeating"] = "ja", ["dicke"] = "65", ["etage"] = "Zwischengeschoss",
            });
            var id = (await InquiriesAsync()).Single(i => !known.Contains(i.Id)).Id;
            using (var unknown = await _admin.PostAsJsonAsync($"/api/v1/calls/{id}/convert", new { title = "Haus", projectType = "gibtEsNicht" }, Ct))
            {
                unknown.IsSuccessStatusCode.ShouldBeFalse();
            }

            using var response = await _admin.PostAsJsonAsync($"/api/v1/calls/{id}/convert", request, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            var bauakteId = (await response.Content.ReadFromJsonAsync<ConvertInquiryResponse>(TestJson.Options, Ct))!.BauakteId;
            return (await _admin.GetFromJsonAsync<EstrichOne.Api.Modules.Bauakten.BauakteDetail>($"/api/v1/bauakten/{bauakteId}", TestJson.Options, Ct))!.Project!;
        }
    }

    [Fact]
    public async Task Fehlende_Angaben_stehen_in_der_Mail_und_lassen_sich_beim_Umwandeln_ergaenzen()
    {
        var form = await FormAsync();
        var input = Input(await TicketAsync(form.Key));
        input["phone"] = "";
        input.Remove("stockwerk");
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        await PostAsync(form.Key, input, ("Grundriss.png", Png));

        var mail = await MailToAsync("anfragen@firma.example");
        foreach (var line in new[] { "Formular: Website", "Telefon: keine Angabe", "Fläche: 120,5 m²", "Baustelle: Landshut", "Stockwerk: keine Angabe", "Dateien: Grundriss.png" })
        {
            mail.ShouldContain(line);
        }

        var call = (await InquiriesAsync()).Single();
        async Task<HttpResponseMessage> ConvertAsync(string email) => await _admin.PostAsJsonAsync($"/api/v1/calls/{call.Id}/convert", new
        {
            siteStreet = "Am Hang 3", sitePostalCode = "84028", phone = "0871 555", email, areaSquareMeters = 999, screedType = "Heizestrich", desiredStart = "2027-03-01", siteAddressForCustomer = true,
        }, Ct);
        using (var refused = await ConvertAsync("keine Adresse"))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        using var response = await ConvertAsync("andere@example.org");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var result = (await response.Content.ReadFromJsonAsync<ConvertInquiryResponse>(TestJson.Options, Ct))!;
        result.Inquiry.CallerPhone.ShouldBe("0871 555");
        result.Inquiry.CallerEmail.ShouldBe("petra.lang@example.org"); // Angaben des Kunden bleiben
        result.Inquiry.AreaSquareMeters.ShouldBe(120.5m);
        var bauakte = (await _admin.GetFromJsonAsync<EstrichOne.Api.Modules.Bauakten.BauakteDetail>($"/api/v1/bauakten/{result.BauakteId}", TestJson.Options, Ct))!;
        bauakte.PostalCode.ShouldBe("84028");
        bauakte.Project!.Construction.ShouldBe("heated");
        bauakte.Project.DesiredDate.ShouldBe(new DateOnly(2027, 3, 1));
        var customer = (await _admin.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>($"/api/v1/contacts/{result.Inquiry.CustomerId}", TestJson.Options, Ct))!;
        customer["street"]!.GetValue<string>().ShouldBe("Am Hang 3");
        customer["phone"]!.GetValue<string>().ShouldBe("0871 555");
    }

    [Theory]
    [InlineData("", "2027-01-11", "Wunschtermin: Montag, 11.01.2027", null)]
    [InlineData("Passt das?", "2027-01-11", "Wunschtermin: Montag, 11.01.2027\n\nPasst das?", null)]
    [InlineData("Hallo", "", "Hallo", null)]
    [InlineData("Hallo", "2026-01-01", "Hallo", "Vergangenheit")]
    [InlineData("Hallo", "morgen", "Hallo", "gültiges Datum")]
    [InlineData("", null, "", "Wunschtermin wählen")]
    public void Wunschtermin_ist_Teil_der_Nachricht(string text, string? wish, string expected, string? problem)
    {
        var result = InquiryPages.ReadMessage(text, wish, new DateOnly(2026, 12, 26), 3000);
        result.Text.ShouldBe(expected);
        (result.Problem ?? string.Empty).ShouldContain(problem ?? string.Empty);
        (result.Problem is null).ShouldBe(problem is null);
    }

    [GeneratedRegex("name=\"_kennung\" value=\"([^\"]+)\"")]
    private static partial Regex TicketPattern();

    [GeneratedRegex("/anfrage/([A-Za-z0-9_-]{43})")]
    private static partial Regex StatusPattern();

    private sealed record UserSummaryDto(Guid Id);
}
