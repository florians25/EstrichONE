// Integrationstests laufen unter Linux (CI); kurze Aufrufe ohne Abbruch-Token.
#pragma warning disable xUnit1051, CA1416
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Mail;

/// <summary>
/// E-Mails an Kunden aus Bauakte und Kundenseite: Empfänger, Vorlagen, Anhänge aus der Bauakte, Signatur, Verlauf,
/// Sperre ohne eingerichtetes Konto, Schalter für automatische E-Mails und Versand über Microsoft 365 (Graph, simuliert).
/// </summary>
public sealed class CustomerMailTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string SmtpPassword = "geheim-smtp-123";
    private const string GraphSecret = "graph-geheimnis-nur-test";
    private ApiFactory _factory = null!;
    private SmtpSink _smtp = null!;
    private HttpClient _admin = null!;
    private readonly FakeGraph _graph = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, configureServices: services =>
            services.AddHttpClient(GraphMailSender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _graph));
        _smtp = new SmtpSink("buero@firma.de", SmtpPassword);
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private async Task SmtpAsync()
    {
        using var saved = await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = _smtp.Port, security = "none", userName = "buero@firma.de", password = SmtpPassword,
            clearPassword = false, fromAddress = "buero@firma.de", fromName = "Estrichbau Test", replyTo = (string?)null,
        });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Versandprotokoll_suchen_erneut_senden_abbrechen_loeschen()
    {
        async Task<MailLogPage> SearchAsync(string query = "") => (await _admin.GetFromJsonAsync<MailLogPage>($"/api/v1/mail/log/search{query}", TestJson.Options, Ct))!;
        async Task<MailLogActionResult> ActAsync(string action, params Guid[] ids)
        {
            using var response = await _admin.PostAsJsonAsync("/api/v1/mail/log/actions", new { action, ids }, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<MailLogActionResult>(TestJson.Options, Ct))!;
        }

        // Einträge unmittelbar anlegen: ohne Konto sendet niemand.
        var now = DateTimeOffset.UtcNow;
        var waiting = MailLogEntry.Queue("erika@example.org", "Termin 100%", "Text", null, CustomerMailCategories.Message, null, null, null, now);
        var failed = MailLogEntry.Queue("max@example.org", "Zugang", "Einmalpasswort 123", MailTemplateKeys.UserWelcome, null, null, null, "Plan.pdf", now);
        failed.Failed("Postfach unbekannt", now, permanent: true);
        var sent = MailLogEntry.Queue("max@example.org", "Unterlagen", "Text", null, CustomerMailCategories.Document, null, null, null, now);
        sent.Sent(now);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            db.AddRange(waiting, failed, sent);
            await db.SaveChangesAsync(Ct);
        }

        var all = await SearchAsync();
        all.Total.ShouldBe(3);
        all.Counts.ShouldBe(new MailLogCounts(1, 1, 1, 0));
        (await SearchAsync("?status=failed")).Items.ShouldHaveSingleItem().Error.ShouldBe("Postfach unbekannt");
        (await SearchAsync("?search=100%25")).Items.ShouldHaveSingleItem().Id.ShouldBe(waiting.Id);
        (await SearchAsync("?search=plan.PDF")).Items.ShouldHaveSingleItem().Id.ShouldBe(failed.Id);
        (await SearchAsync("?kind=customer&take=1")).ShouldSatisfyAllConditions(p => p.Total.ShouldBe(2), p => p.Items.Count.ShouldBe(1));
        (await _admin.GetStringAsync("/api/v1/mail/log/search", Ct)).ShouldNotContain("Einmalpasswort"); // Inhalte bleiben verborgen

        (await ActAsync("retry", failed.Id, sent.Id)).ShouldBe(new MailLogActionResult(1, 1)); // Gesendetes hat keinen Inhalt mehr
        (await ActAsync("delete", waiting.Id, sent.Id)).ShouldBe(new MailLogActionResult(1, 1)); // Wartendes erst abbrechen
        (await ActAsync("cancel", waiting.Id)).Done.ShouldBe(1);
        (await SearchAsync("?status=skipped")).Items.ShouldHaveSingleItem().HasContent.ShouldBeFalse();
        (await ActAsync("delete", waiting.Id)).Done.ShouldBe(1);

        using var tooShort = await _admin.PostAsJsonAsync("/api/v1/mail/log/cleanup", new { olderThanDays = 1 }, Ct);
        tooShort.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using var denied = await office.GetAsync("/api/v1/mail/log/search", Ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private Task<HttpResponseMessage> GraphAsync(string? secret = GraphSecret, string tenant = "00000000-0000-4000-8000-0000000000aa") =>
        _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "", port = 587, security = "startTls", userName = (string?)null, password = (string?)null, clearPassword = false,
            fromAddress = "", fromName = "Estrichbau Test", replyTo = (string?)null, transport = "graph", graphTenantId = tenant,
            graphClientId = "00000000-0000-4000-8000-0000000000bb", graphAuth = "secret", graphSecret = secret, graphCertificate = (string?)null,
            graphMailbox = "buero@firma.example", graphSaveToSentItems = true,
        });

    private async Task<(Guid Bauakte, Guid Customer)> BauakteAsync(string title = "EFH Sonnenhang")
    {
        var customer = Guid.CreateVersion7();
        using (var created = await _admin.PostAsJsonAsync("/api/v1/contacts", new
               {
                   id = customer, kind = "person", name = "Erika Muster", salutation = "Frau",
                   email = "erika.muster@example.org",
               }, TestJson.Options))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        }

        var id = Guid.CreateVersion7();
        using (var created = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
               {
                   id, title, street = "Am Hang 3", postalCode = "84028", city = "Landshut", customerId = customer,
               }, TestJson.Options))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        }

        (await _admin.PutAsJsonAsync($"/api/v1/bauakten/{id}/parties/{Guid.CreateVersion7()}", new
        {
            role = "architect", name = "Architekturbüro Beispiel", email = "planung@example.org",
        }, TestJson.Options)).EnsureSuccessStatusCode();
        return (id, customer);
    }

    private async Task<Guid> FileAsync(Guid bauakte, string name)
    {
        var content = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n" + name);
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id, bauakteId = bauakte, kind = "document", originalName = name, contentType = "application/pdf", sizeBytes = (long)content.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), category = "plan",
        })).EnsureSuccessStatusCode();
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new("application/octet-stream");
        (await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body)).EnsureSuccessStatusCode();
        return id;
    }

    private async Task<List<MailLogEntry>> LogAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<MailLogEntry>().AsNoTracking().OrderBy(m => m.CreatedAt).ToListAsync();
    }

    private async Task<CustomerMailHistoryItem> WaitForAsync(Guid bauakte, Guid mail, string status)
    {
        for (var i = 0; i < 150; i++)
        {
            var item = (await _admin.GetFromJsonAsync<List<CustomerMailHistoryItem>>($"/api/v1/bauakten/{bauakte}/mails", TestJson.Options))!
                .Single(m => m.Id == mail);
            if (item.Status == status)
            {
                return item;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Mail {mail} nicht im Status {status}.");
    }

    [Fact]
    public async Task WithoutAccount_ComposeShowsHint_SendIsRefused_NothingQueued()
    {
        var (bauakte, _) = await BauakteAsync();
        var compose = (await _admin.GetFromJsonAsync<CustomerMailCompose>($"/api/v1/bauakten/{bauakte}/mail/compose", TestJson.Options))!;
        compose.Configured.ShouldBeFalse();
        compose.Hint.ShouldNotBeNullOrWhiteSpace();

        using var send = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail",
            new { to = new[] { new { address = "erika.muster@example.org" } }, subject = "Termin", body = "Hallo" });
        send.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await LogAsync()).ShouldNotContain(m => m.Status == MailStatus.Queued || m.Status == MailStatus.Sent);
    }

    [Fact]
    public async Task FromBauakte_RecipientsTemplatesAttachments_SignatureAndHistory()
    {
        await SmtpAsync();
        var (bauakte, customer) = await BauakteAsync();
        var plan = await FileAsync(bauakte, "Grundriss EG.pdf");

        var compose = (await _admin.GetFromJsonAsync<CustomerMailCompose>($"/api/v1/bauakten/{bauakte}/mail/compose", TestJson.Options))!;
        compose.Configured.ShouldBeTrue();
        compose.SenderAddress.ShouldBe("buero@firma.de");
        compose.Recipients.ShouldContain(r => r.Address == "erika.muster@example.org" && r.Preselected);
        compose.Recipients.ShouldContain(r => r.Address == "planung@example.org" && !r.Preselected);
        compose.Templates.Select(t => t.Key).ShouldContain(MailTemplateKeys.CustomerDocuments);
        var template = compose.Templates.Single(t => t.Key == MailTemplateKeys.CustomerDocuments);
        template.Subject.ShouldContain("EFH Sonnenhang");
        template.Body.ShouldContain("Sehr geehrte Frau Muster");
        compose.Attachments.ShouldContain(a => a.Key == $"file:{plan}");
        compose.Attachments.ShouldContain(a => a.Key == "report:bauakte");

        using var preview = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail/preview",
            new { subject = template.Subject, body = template.Body, attachments = new[] { $"file:{plan}" } });
        preview.StatusCode.ShouldBe(HttpStatusCode.OK, await preview.Content.ReadAsStringAsync());
        var shown = (await preview.Content.ReadFromJsonAsync<CustomerMailPreview>(TestJson.Options))!;
        shown.Text.ShouldContain("- Grundriss EG.pdf");
        shown.Text.ShouldContain("Estrichbau Test");

        using var sent = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail", new
        {
            to = new[] { new { address = "erika.muster@example.org", name = "Erika Muster" } },
            cc = new[] { new { address = "planung@example.org", name = (string?)null } },
            subject = template.Subject, body = template.Body, attachments = new[] { $"file:{plan}" }, templateKey = template.Key,
        });
        sent.StatusCode.ShouldBe(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        var result = (await sent.Content.ReadFromJsonAsync<CustomerMailSendResponse>(TestJson.Options))!;
        result.Outcome.ShouldBe("queued");

        (await _smtp.WaitForAsync(1, TimeSpan.FromSeconds(20))).ShouldBe(1);
        var message = _smtp.Messages.Single();
        message.To.ShouldBe(["erika.muster@example.org", "planung@example.org"], ignoreOrder: true);
        message.Data.ShouldContain("Grundriss EG.pdf");
        message.Data.ShouldContain("text/html");

        var item = await WaitForAsync(bauakte, result.MailId!.Value, "sent");
        item.AttachmentNames.ShouldBe("Grundriss EG.pdf");
        item.Cc.ShouldBe("planung@example.org");

        // Verlauf der Bauakte und Kundenseite.
        var history = (await _admin.GetFromJsonAsync<JsonArray>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options))!;
        history.ToJsonString().ShouldContain("E-Mail");
        (await _admin.GetFromJsonAsync<List<CustomerMailHistoryItem>>($"/api/v1/contacts/{customer}/mails", TestJson.Options))!
            .ShouldContain(m => m.Id == result.MailId);

        // Inhalt wird nach dem Versand nicht aufbewahrt.
        (await LogAsync()).Single(m => m.Id == result.MailId).HtmlBody.ShouldBeNull();
    }

    [Fact]
    public async Task InvalidRecipients_HeaderInjection_AndForeignAttachments_AreRejected()
    {
        await SmtpAsync();
        var (bauakte, _) = await BauakteAsync();
        var (other, _) = await BauakteAsync("Fremde Baustelle");
        var foreign = await FileAsync(other, "Fremd.pdf");

        foreach (var address in new[] { "kein-mail", "a@example.org\r\nBcc: boese@example.org", "a@example.org, b@example.org", "<a@example.org>" })
        {
            using var bad = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail",
                new { to = new[] { new { address } }, subject = "Hallo", body = "Text" });
            bad.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, address);
        }

        using var injected = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail",
            new { to = new[] { new { address = "erika.muster@example.org" } }, subject = "Hallo\r\nBcc: boese@example.org", body = "Text" });
        if (injected.StatusCode == HttpStatusCode.OK)
        {
            (await _smtp.WaitForAsync(1, TimeSpan.FromSeconds(20))).ShouldBe(1);
            _smtp.Messages.Single().To.ShouldBe(["erika.muster@example.org"]);
            // Der Zeilenumbruch wird entfernt: keine zusätzliche Kopfzeile, nur Text im Betreff.
            _smtp.Messages.Single().Data.Split('\n').ShouldNotContain(line => line.StartsWith("Bcc:", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            injected.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        using var stolen = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail",
            new { to = new[] { new { address = "erika.muster@example.org" } }, subject = "Pläne", body = "Text", attachments = new[] { $"file:{foreign}" } });
        stolen.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await stolen.Content.ReadAsStringAsync()).ShouldContain("nicht (mehr) verfügbar");
    }

    [Fact]
    public async Task SiteWorker_WithoutPermission_IsForbidden()
    {
        await SmtpAsync();
        var (bauakte, _) = await BauakteAsync();
        using var worker = await _factory.CreateClientAsAsync("monteur", TestRoles.FieldLeadId);
        using var compose = await worker.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/mail/compose", UriKind.Relative));
        compose.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var send = await worker.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail",
            new { to = new[] { new { address = "erika.muster@example.org" } }, subject = "Hallo", body = "Text" });
        send.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AutomaticMails_OffByDefault_PerTypeSwitch_PortalMailsSkippedUntilEnabled()
    {
        // Je Schritt ein eigener Bereich (wie je Anfrage bzw. Hintergrundauftrag): Einstellungen werden frisch gelesen.
        async Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            return await action(scope.ServiceProvider);
        }

        Task<CustomerMailResult> SendAsync(CustomerMailMessage message) =>
            WithAsync(sp => sp.GetRequiredService<ICustomerMailSender>().SendAsync(message, Ct));
        Task<Guid?> PortalAsync() => WithAsync(sp => sp.GetRequiredService<IMailService>()
            .QueueTemplateAsync(MailTemplateKeys.SubcontractorShared, "nu@example.org", new Dictionary<string, string?>(), cancellationToken: Ct));

        var automatic = new CustomerMailMessage([new("erika.muster@example.org")], "Bestätigung", "Text",
            Trigger: CustomerMailTrigger.Automatic, AutomaticType: AutomaticMailTypes.Confirmations, Category: CustomerMailCategories.Confirmation);

        (await SendAsync(automatic)).Outcome.ShouldBe(CustomerMailOutcome.NotConfigured);

        await SmtpAsync();
        var availability = await WithAsync(sp => sp.GetRequiredService<ICustomerMailSender>().GetAvailabilityAsync(Ct));
        availability.Configured.ShouldBeTrue();
        availability.AutomaticEnabled.ShouldBeFalse();
        (await SendAsync(automatic)).Outcome.ShouldBe(CustomerMailOutcome.AutomaticDisabled);
        (await PortalAsync()).ShouldBeNull();
        (await LogAsync()).Count(m => m.Status == MailStatus.Skipped).ShouldBeGreaterThanOrEqualTo(2);

        var settings = (await _admin.GetFromJsonAsync<MailSettingsDto>("/api/v1/mail/settings", TestJson.Options))!;
        settings.AutomaticCustomerMails.ShouldBeFalse();

        using var portalOnly = await _admin.PutAsJsonAsync("/api/v1/mail/automatic", new { enabled = true, types = new[] { AutomaticMailTypes.Portal } });
        portalOnly.StatusCode.ShouldBe(HttpStatusCode.OK, await portalOnly.Content.ReadAsStringAsync());
        (await SendAsync(automatic)).Outcome.ShouldBe(CustomerMailOutcome.AutomaticDisabled, "Bestätigungen sind nicht eingeschaltet.");
        (await PortalAsync()).ShouldNotBeNull();

        using var all = await _admin.PutAsJsonAsync("/api/v1/mail/automatic",
            new { enabled = true, types = new[] { AutomaticMailTypes.Portal, AutomaticMailTypes.Confirmations } });
        all.EnsureSuccessStatusCode();
        var queued = await SendAsync(automatic);
        queued.Outcome.ShouldBe(CustomerMailOutcome.Queued);
        (await WithAsync(sp => sp.GetRequiredService<ICustomerMailSender>().GetStatusAsync(queued.MailId!.Value, Ct)))!.State
            .ShouldBeOneOf(CustomerMailState.Queued, CustomerMailState.Sent);

        // Manuelle Mails brauchen nur das Konto.
        using var off = await _admin.PutAsJsonAsync("/api/v1/mail/automatic", new { enabled = false, types = Array.Empty<string>() });
        off.EnsureSuccessStatusCode();
        (await SendAsync(automatic with { Trigger = CustomerMailTrigger.Manual, AutomaticType = null })).Outcome.ShouldBe(CustomerMailOutcome.Queued);
    }

    [Fact]
    public async Task Signature_CompanyTemplate_UserOverride_Preview()
    {
        await SmtpAsync();
        using var company = await _admin.PutAsJsonAsync("/api/v1/mail/signature", new
        {
            enabled = true, text = "{{benutzer.name}}\n{{benutzer.mobil}}\n{{firma.name}}", html = "<p><b>{{benutzer.name}}</b><br>{{firma.name}}</p><script>alert(1)</script>",
            logo = false, allowUserSignatures = true,
        });
        company.StatusCode.ShouldBe(HttpStatusCode.OK, await company.Content.ReadAsStringAsync());

        using var preview = await _admin.PostAsJsonAsync("/api/v1/mail/signature/preview", new { text = "{{benutzer.name}}\n{{benutzer.mobil}}", html = "<b>{{benutzer.name}}</b>", logo = false });
        var shown = (await preview.Content.ReadFromJsonAsync<MailSignaturePreview>(TestJson.Options))!;
        shown.Text.ShouldNotContain("{{");
        shown.Text.Split('\n').Length.ShouldBe(1, "Zeilen mit leeren Platzhaltern entfallen.");
        shown.Html.ShouldContain("<b>");

        var stored = (await _admin.GetFromJsonAsync<MailSignatureDto>("/api/v1/mail/signature", TestJson.Options))!;
        stored.Html.ShouldNotContain("<script");

        using var mine = await _admin.PutAsJsonAsync("/api/v1/mail/my-signature", new { text = "Persönlich\n{{benutzer.name}}", html = (string?)null });
        mine.StatusCode.ShouldBe(HttpStatusCode.OK, await mine.Content.ReadAsStringAsync());
        (await _admin.GetFromJsonAsync<MyMailSignatureDto>("/api/v1/mail/my-signature", TestJson.Options))!.Customized.ShouldBeTrue();

        var (bauakte, _) = await BauakteAsync();
        using var mailPreview = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail/preview", new { subject = "Hallo", body = "Text" });
        (await mailPreview.Content.ReadFromJsonAsync<CustomerMailPreview>(TestJson.Options))!.Text.ShouldContain("Persönlich");

        (await _admin.DeleteAsync(new Uri("/api/v1/mail/my-signature", UriKind.Relative))).EnsureSuccessStatusCode();
        (await _admin.GetFromJsonAsync<MyMailSignatureDto>("/api/v1/mail/my-signature", TestJson.Options))!.Customized.ShouldBeFalse();
    }

    [Fact]
    public async Task ExchangeOnline_SecretEncrypted_TestConnection_SendsViaGraph()
    {
        using var saved = await GraphAsync();
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var body = await saved.Content.ReadAsStringAsync();
        body.ShouldNotContain(GraphSecret);
        var settings = (await saved.Content.ReadFromJsonAsync<MailSettingsDto>(TestJson.Options))!;
        settings.Configured.ShouldBeTrue();
        settings.Transport.ShouldBe(MailTransport.Graph);
        settings.HasGraphSecret.ShouldBeTrue();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var account = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<MailAccount>().SingleAsync();
            account.ProtectedGraphSecret.ShouldNotBeNull();
            account.ProtectedGraphSecret.ShouldNotContain(GraphSecret);
        }

        (await _admin.GetStringAsync(new Uri("/api/v1/mail/settings", UriKind.Relative))).ShouldNotContain(GraphSecret);

        // Speichern ohne Geheimnis behält es.
        using var again = await GraphAsync(secret: null);
        (await again.Content.ReadFromJsonAsync<MailSettingsDto>(TestJson.Options))!.HasGraphSecret.ShouldBeTrue();

        using var test = await _admin.PostAsync(new Uri("/api/v1/mail/test-connection", UriKind.Relative), null);
        test.StatusCode.ShouldBe(HttpStatusCode.OK, await test.Content.ReadAsStringAsync());
        var connection = (await test.Content.ReadFromJsonAsync<GraphConnectionTestResult>(TestJson.Options))!;
        connection.Ok.ShouldBeTrue(connection.Error);
        connection.MailSendGranted.ShouldBeTrue();
        _graph.Requests.ShouldContain(r => r.Url.Contains("/oauth2/v2.0/token", StringComparison.Ordinal) && r.Body.Contains("client_secret=" + GraphSecret, StringComparison.Ordinal));

        var (bauakte, _) = await BauakteAsync();
        var plan = await FileAsync(bauakte, "Grundriss EG.pdf");
        using var sent = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail", new
        {
            to = new[] { new { address = "erika.muster@example.org", name = "Erika Muster" } }, subject = "Pläne", body = "Anbei die Pläne.",
            attachments = new[] { $"file:{plan}" },
        });
        sent.StatusCode.ShouldBe(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        var result = (await sent.Content.ReadFromJsonAsync<CustomerMailSendResponse>(TestJson.Options))!;
        await WaitForAsync(bauakte, result.MailId!.Value, "sent");

        var send = _graph.Requests.Single(r => r.Url.EndsWith("/users/buero%40firma.example/sendMail", StringComparison.Ordinal));
        send.Authorization.ShouldBe("Bearer " + FakeGraph.Token);
        var json = JsonNode.Parse(send.Body)!;
        json["saveToSentItems"]!.GetValue<bool>().ShouldBeTrue();
        json["message"]!["toRecipients"]![0]!["emailAddress"]!["address"]!.GetValue<string>().ShouldBe("erika.muster@example.org");
        json["message"]!["attachments"]![0]!["name"]!.GetValue<string>().ShouldBe("Grundriss EG.pdf");
        json["message"]!["body"]!["contentType"]!.GetValue<string>().ShouldBe("html", StringCompareShould.IgnoreCase);
    }

    [Fact]
    public async Task ExchangeOnline_MissingPermission_FailedMailCanBeRetried()
    {
        _graph.SendStatus = HttpStatusCode.Forbidden;
        (await GraphAsync()).EnsureSuccessStatusCode();
        var (bauakte, _) = await BauakteAsync();
        using var sent = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail",
            new { to = new[] { new { address = "erika.muster@example.org" } }, subject = "Hallo", body = "Text" });
        var result = (await sent.Content.ReadFromJsonAsync<CustomerMailSendResponse>(TestJson.Options))!;
        var failed = await WaitForAsync(bauakte, result.MailId!.Value, "failed");
        failed.Error.ShouldNotBeNullOrWhiteSpace();
        failed.CanRetry.ShouldBeTrue();

        _graph.SendStatus = HttpStatusCode.Accepted;
        using var retry = await _admin.PostAsync(new Uri($"/api/v1/bauakten/{bauakte}/mails/{result.MailId}/retry", UriKind.Relative), null);
        retry.IsSuccessStatusCode.ShouldBeTrue(await retry.Content.ReadAsStringAsync());
        await WaitForAsync(bauakte, result.MailId!.Value, "sent");
    }

    [Fact]
    public async Task ExchangeOnline_SendAs_UsesChosenMailbox_CompanyName_ClearErrorWithoutPermission()
    {
        (await GraphAsync()).EnsureSuccessStatusCode();
        using (var senders = await _admin.PutAsJsonAsync("/api/v1/mail/senders", new
               {
                   addresses = new object[]
                   {
                       new { address = "info@firma.example", displayName = (string?)null, sendAs = true },
                       new { address = "dispo@firma.example", displayName = (string?)null, sendAs = true },
                   },
               }))
        {
            senders.StatusCode.ShouldBe(HttpStatusCode.OK, await senders.Content.ReadAsStringAsync());
        }

        var (bauakte, _) = await BauakteAsync();
        using var sent = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/mail", new
        {
            to = new[] { new { address = "erika.muster@example.org" } }, subject = "Termin", body = "Text", senderAddress = "info@firma.example",
        });
        sent.StatusCode.ShouldBe(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        await WaitForAsync(bauakte, (await sent.Content.ReadFromJsonAsync<CustomerMailSendResponse>(TestJson.Options))!.MailId!.Value, "sent");

        // Aus dem gewählten Postfach („Senden als“), Anzeigename der Betrieb.
        var send = _graph.Requests.Single(r => r.Url.EndsWith("/users/info%40firma.example/sendMail", StringComparison.Ordinal));
        var from = JsonNode.Parse(send.Body)!["message"]!["from"]!["emailAddress"]!;
        from["address"]!.GetValue<string>().ShouldBe("info@firma.example");
        from["name"]!.GetValue<string>().ShouldBe("Estrichbau Test");
        JsonNode.Parse(send.Body)!["message"]!["replyTo"].ShouldBeNull();

        // Postfach ohne Berechtigung der App-Registrierung: verständliche Meldung beim Testknopf.
        _graph.AllowedMailboxes = ["buero@firma.example", "info@firma.example"];
        using var test = await _admin.PostAsJsonAsync("/api/v1/mail/senders/test", new { address = "dispo@firma.example", to = "chef@firma.example" });
        var result = (await test.Content.ReadFromJsonAsync<TestMailResult>(TestJson.Options))!;
        result.Ok.ShouldBeFalse();
        result.Error!.ShouldContain("Senden als dispo@firma.example ist bei Microsoft 365 nicht berechtigt");
    }

    /// <summary>Simuliert Anmeldung (Client Credentials) und Microsoft Graph, ohne Netzwerk.</summary>
    private sealed class FakeGraph : HttpMessageHandler
    {
        public static readonly string Token = Jwt("""{"roles":["Mail.Send"],"aud":"https://graph.microsoft.com"}""");

        public ConcurrentQueue<(string Url, string Body, string? Authorization)> Requests { get; } = new();

        public HttpStatusCode SendStatus { get; set; } = HttpStatusCode.Accepted;

        /// <summary>Postfächer, auf die die App-Registrierung zugreifen darf (Zugriffsrichtlinie); leer = alle.</summary>
        public HashSet<string>? AllowedMailboxes { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Enqueue((url, body, request.Headers.Authorization?.ToString()));
            if (url.Contains("/oauth2/v2.0/token", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.OK, new JsonObject { ["access_token"] = Token, ["expires_in"] = 3599, ["token_type"] = "Bearer" });
            }

            if (url.EndsWith("/sendMail", StringComparison.Ordinal))
            {
                var mailbox = Uri.UnescapeDataString(url.Split("/users/")[1].Split('/')[0]);
                if (AllowedMailboxes is { } allowed && !allowed.Contains(mailbox))
                {
                    return Json(HttpStatusCode.Forbidden, new JsonObject { ["error"] = new JsonObject { ["code"] = "ErrorAccessDenied", ["message"] = "Access to OData is disabled." } });
                }

                return SendStatus == HttpStatusCode.Accepted
                    ? new HttpResponseMessage(HttpStatusCode.Accepted)
                    : Json(SendStatus, new JsonObject { ["error"] = new JsonObject { ["code"] = "ErrorAccessDenied", ["message"] = "Access is denied." } });
            }

            return Json(HttpStatusCode.NotFound, new JsonObject { ["error"] = new JsonObject { ["code"] = "ResourceNotFound" } });
        }

        private static HttpResponseMessage Json(HttpStatusCode status, JsonObject body) =>
            new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

        private static string Jwt(string payload) =>
            $"{B64("""{"alg":"none","typ":"JWT"}""")}.{B64(payload)}.c2ln";

        private static string B64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    [Fact]
    public void Mitteilungen_bleiben_schlicht_und_maskieren_Eingaben()
    {
        var body = CustomerMailHtml.FromText("Guten Tag,") + CustomerMailHtml.Rows([("Neuer Termin", "Estrich <b>", "08:00 Uhr"), ("2 neue Dokumente", "a.pdf\nb.pdf", null)])
            + CustomerMailHtml.Facts([("Baustelle", "Neubau <i>"), ("Auftrag", null)]) + CustomerMailHtml.Button("Im Kundenportal ansehen", "https://kunde.example.org/x");
        var html = new CustomerMailLayout("Fußnote").Html(body, null, "Estrichbau Muster");

        html.ShouldContain(">Baustelle</td>");
        html.ShouldContain(">Neubau &lt;i&gt;</td>");
        html.ShouldNotContain("Auftrag");
        html.ShouldNotContain("<img");
        html.ShouldContain("<strong>Neuer Termin: Estrich &lt;b&gt;</strong><br>08:00&nbsp;Uhr");
        html.ShouldContain("<strong>2 neue Dokumente</strong><br>a.pdf<br>b.pdf");
        html.ShouldContain("Estrichbau Muster");
    }
}
