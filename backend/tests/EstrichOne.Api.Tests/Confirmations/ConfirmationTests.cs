using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Audit;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Confirmations;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

#pragma warning disable CA1861 // Anfragekörper im Test

namespace EstrichOne.Api.Tests.Confirmations;

/// <summary>
/// Bestätigungen per E-Mail: Lebenslauf des Links (einmalig, befristet, widerrufbar, erneut senden), strikte Ablehnung aller
/// anderen Links ohne Daten, Bindung an die Prüfsumme des Dokuments, Code per E-Mail, Nachweis-PDF, Verlauf, Protokoll und Rechte.
/// </summary>
public sealed partial class ConfirmationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;
    private SmtpSink _smtp = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:Authentication:RequestsPerMinutePerAddress"] = "100000",
            ["EstrichOne:Confirmations:RequestsPerMinutePerAddress"] = "100000",
        });
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
        _smtp = new SmtpSink();
        (await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = _smtp.Port, security = "none", userName = (string?)null, password = (string?)null,
            clearPassword = false, fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
        }, Ct)).EnsureSuccessStatusCode();
        await ModuleAsync(true);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private async Task ModuleAsync(bool on) =>
        (await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["confirmations"] = on } }, Ct))
        .EnsureSuccessStatusCode();

    private async Task<Guid> BauakteAsync(string title)
    {
        using var response = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
        {
            id = Guid.CreateVersion7(), title, street = "Hauptstraße 1", postalCode = "84028", city = "Landshut",
        }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonObject>(TestJson.Options, Ct))!["id"]!.GetValue<Guid>();
    }

    private static byte[] Pdf(string name) => System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n" + name);

    private async Task<Guid> FileAsync(Guid bauakte, byte[] content, string name, string contentType = "application/pdf")
    {
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id, bauakteId = bauakte, kind = "document", originalName = name, contentType, sizeBytes = (long)content.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), category = "protocol",
        }, Ct)).EnsureSuccessStatusCode();
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new("application/octet-stream");
        (await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body, Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private async Task<List<ConfirmationDto>> RequestAsync(Guid bauakte, Guid file, params string[] emails)
    {
        using var response = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/confirmations", new
        {
            fileId = file, recipients = emails.Select(e => new { email = e, name = "Karin Kunde" }).ToArray(), message = "Bitte bis Freitag bestätigen.",
        }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<List<ConfirmationDto>>(TestJson.Options, Ct))!;
    }

    /// <summary>Betreff und Text der n-ten Mail an <paramref name="to"/> (MIME dekodiert).</summary>
    private async Task<string> MailToAsync(string to, int index = 0)
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < until)
        {
            List<string> found;
            lock (_smtp.Messages)
            {
                found = _smtp.Messages.Where(m => m.To.Any(t => t.Contains(to, StringComparison.OrdinalIgnoreCase))).Select(m => m.Data).ToList();
            }

            if (found.Count > index)
            {
                using var raw = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(found[index]));
                var message = await MimeKit.MimeMessage.LoadAsync(raw, Ct);
                return $"Subject: {message.Subject}\n{message.TextBody}\n{message.HtmlBody}";
            }

            await Task.Delay(100, Ct);
        }

        throw new TimeoutException($"Keine Mail Nr. {index + 1} an {to}.");
    }

    private static string TokenOf(string mail) => LinkPattern().Match(mail).Groups[1].Value;

    [GeneratedRegex("/bestaetigen/([A-Za-z0-9_-]{43})")]
    private static partial Regex LinkPattern();

    private HttpClient Anonymous() => _factory.CreateClient();

    private static async Task ExpectInvalidAsync(HttpResponseMessage response)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            var body = await response.Content.ReadAsStringAsync(Ct);
            body.ShouldContain("LINK_INVALID");
            body.ShouldNotContain("@");
            response.Headers.CacheControl?.NoStore.ShouldBeTrue();
        }
    }

    private static Task<HttpResponseMessage> DecideAsync(HttpClient client, string token, bool confirm = true, bool accepted = true, string name = "Karin Kunde",
        string? comment = null, string? code = null) =>
        client.PostAsJsonAsync($"/api/v1/public/confirmations/{token}/decision", new { confirm, accepted, name, comment, code }, Ct);

    private async Task<T> InScopeAsync<T>(Func<EstrichOneDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>());
    }

    [Fact]
    public async Task Confirm_StoresEvidence_IsSingleUse_AndShowsInHistory()
    {
        var bauakte = await BauakteAsync("EFH Sonnenhang");
        var content = Pdf("Abnahmeprotokoll");
        var file = await FileAsync(bauakte, content, "Abnahmeprotokoll.pdf");
        var created = await RequestAsync(bauakte, file, "kunde@example.org");
        created.Single().State.ShouldBe(ConfirmationState.Open);
        created.Single().DocumentSha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(content)));

        var mail = await MailToAsync("kunde@example.org");
        mail.ShouldContain("Bitte um Best");
        mail.ShouldContain("antwort=ablehnen");
        mail.ShouldContain("Abnahmeprotokoll.pdf"); // Anhang
        // HTML mit Schaltflächen und Signatur des Absenders, protokolliert als Kundenmail im Verlauf der Bauakte.
        mail.ShouldMatch(@"(?s).*>Best(ä|&#228;)tigen</a>.*");
        mail.ShouldContain(">Ablehnen</a>");
        mail.ShouldContain("antwort=ablehnen\"");
        var logged = await InScopeAsync(db => db.Set<MailLogEntry>().AsNoTracking().Where(m => m.BauakteId == bauakte).ToListAsync(Ct));
        logged.ShouldHaveSingleItem().Category.ShouldBe(CustomerMailCategories.Confirmation);
        (await InScopeAsync(db => db.Set<AuditEvent>().AsNoTracking()
            .CountAsync(a => a.Action == "bauakte.mail_queued" && a.EntityId == bauakte.ToString(), Ct))).ShouldBe(1);
        var token = TokenOf(mail);
        token.Length.ShouldBe(43);

        // Das Geheimnis steht nirgends in der Datenbank, nur sein Hash.
        var stored = await InScopeAsync(db => db.Set<ConfirmationRequest>().AsNoTracking().SingleAsync(r => r.Id == created[0].Id, Ct));
        stored.TokenHash.ShouldBe(ConfirmationTokens.Hash(token));
        stored.TokenHash.ShouldNotContain(token);

        using var client = Anonymous();
        var view = await client.GetFromJsonAsync<PublicConfirmationView>($"/api/v1/public/confirmations/{token}", TestJson.Options, Ct);
        view!.DocumentName.ShouldBe("Abnahmeprotokoll.pdf");
        view.RecipientEmail.ShouldBe("k***@example.org");
        view.Message.ShouldBe("Bitte bis Freitag bestätigen.");
        using (var document = await client.GetAsync(new Uri($"/api/v1/public/confirmations/{token}/document", UriKind.Relative), Ct))
        {
            document.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await document.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(content);
            document.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        }

        // Ohne Häkchen keine Bestätigung, ohne Begründung keine Ablehnung.
        using (var missing = await DecideAsync(client, token, accepted: false))
        {
            missing.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        using (var noReason = await DecideAsync(client, token, confirm: false, accepted: false))
        {
            noReason.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        client.DefaultRequestHeaders.UserAgent.ParseAdd("Testbrowser/1.0");
        using (var ok = await DecideAsync(client, token, comment: "Passt so."))
        {
            ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync(Ct));
            (await ok.Content.ReadFromJsonAsync<PublicConfirmationResult>(TestJson.Options, Ct))!.State.ShouldBe(ConfirmationState.Confirmed);
        }

        // Einmalig: Danach ist der Link für alles ungültig.
        await ExpectInvalidAsync(await client.GetAsync(new Uri($"/api/v1/public/confirmations/{token}", UriKind.Relative), Ct));
        await ExpectInvalidAsync(await client.GetAsync(new Uri($"/api/v1/public/confirmations/{token}/document", UriKind.Relative), Ct));
        await ExpectInvalidAsync(await DecideAsync(client, token, confirm: false, comment: "doch nicht"));

        var list = (await _admin.GetFromJsonAsync<List<ConfirmationDto>>($"/api/v1/bauakten/{bauakte}/confirmations", TestJson.Options, Ct))!;
        var done = list.Single();
        done.State.ShouldBe(ConfirmationState.Confirmed);
        done.DecisionName.ShouldBe("Karin Kunde");
        done.EvidenceFileId.ShouldNotBeNull();
        var request = await InScopeAsync(db => db.Set<ConfirmationRequest>().AsNoTracking().SingleAsync(r => r.Id == done.Id, Ct));
        request.DecisionUserAgent!.ShouldContain("Testbrowser");

        var evidence = await InScopeAsync(db => db.Set<FileRecord>().AsNoTracking().SingleAsync(f => f.Id == done.EvidenceFileId, Ct));
        evidence.BauakteId.ShouldBe(bauakte);
        evidence.Folder.ShouldBe("Bestätigungen");
        evidence.OriginalName.ShouldStartWith("Bestätigungsnachweis Abnahmeprotokoll");
        using (var pdf = await _admin.GetAsync(new Uri($"/api/v1/confirmations/{done.Id}/evidence.pdf", UriKind.Relative), Ct))
        {
            pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
            var text = PdfText.Of(await pdf.Content.ReadAsByteArrayAsync(Ct), "bestaetigungsnachweis");
            text.ShouldContain("Bestätigungsnachweis");
            text.ShouldContain("Karin Kunde");
            text.ShouldContain("kunde@example.org");
            text.ShouldContain(done.DocumentSha256[..16]);
            text.ShouldContain("einfache elektronische Signatur");
        }

        var events = (await _admin.GetFromJsonAsync<List<ConfirmationEventDto>>($"/api/v1/confirmations/{done.Id}/events", TestJson.Options, Ct))!;
        events.Select(e => e.Kind).ShouldContain(ConfirmationEventKinds.Opened);
        events.Select(e => e.Kind).ShouldContain(ConfirmationEventKinds.DocumentViewed);
        events.Select(e => e.Kind).ShouldContain(ConfirmationEventKinds.Confirmed);
        events.Count(e => e.Kind == ConfirmationEventKinds.Denied).ShouldBe(3);

        var history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options, Ct))!;
        history.ShouldContain(h => h.Action == "bauakte.confirmation_requested" && h.Text.Contains("kunde@example.org"));
        history.ShouldContain(h => h.Action == "bauakte.confirmation_confirmed" && h.Text.Contains("Karin Kunde"));

        var inbox = await _admin.GetFromJsonAsync<JsonObject>("/api/v1/notifications", TestJson.Options, Ct);
        inbox!["items"]!.AsArray().Select(i => i!["title"]!.GetValue<string>()).ShouldContain(t => t.Contains("Dokument bestätigt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnknownMalformedRevokedAndExpiredLinks_AreRejected_WithoutData_AndLogged()
    {
        var bauakte = await BauakteAsync("MFH Am Bach");
        var file = await FileAsync(bauakte, Pdf("Regiebericht"), "Regiebericht.pdf");
        using var client = Anonymous();

        var random = ConfirmationTokens.NewToken();
        await ExpectInvalidAsync(await client.GetAsync(new Uri($"/api/v1/public/confirmations/{random}", UriKind.Relative), Ct));
        await ExpectInvalidAsync(await client.GetAsync(new Uri("/api/v1/public/confirmations/kurz", UriKind.Relative), Ct));
        await ExpectInvalidAsync(await DecideAsync(client, random));
        await ExpectInvalidAsync(await client.PostAsync(new Uri($"/api/v1/public/confirmations/{random}/code", UriKind.Relative), null, Ct));

        var denied = await InScopeAsync(db => db.Set<ConfirmationEvent>().AsNoTracking().Where(e => e.RequestId == null && e.Kind == ConfirmationEventKinds.Denied)
            .ToListAsync(Ct));
        denied.Count.ShouldBeGreaterThanOrEqualTo(4);
        denied.ShouldAllBe(e => e.Detail!.StartsWith("unknown:"));
        (await InScopeAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(a => a.Action == "confirmation.link_denied", Ct))).ShouldBeGreaterThanOrEqualTo(4);

        // Widerrufen: sofort ungültig.
        var revoked = (await RequestAsync(bauakte, file, "widerruf@example.org")).Single();
        var revokedToken = TokenOf(await MailToAsync("widerruf@example.org"));
        (await _admin.PostAsync(new Uri($"/api/v1/confirmations/{revoked.Id}/revoke", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await ExpectInvalidAsync(await client.GetAsync(new Uri($"/api/v1/public/confirmations/{revokedToken}", UriKind.Relative), Ct));
        (await _admin.PostAsync(new Uri($"/api/v1/confirmations/{revoked.Id}/revoke", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Erneut senden: alter Link ungültig, neuer gültig.
        var resend = (await RequestAsync(bauakte, file, "neu@example.org")).Single();
        var first = TokenOf(await MailToAsync("neu@example.org"));
        (await _admin.PostAsync(new Uri($"/api/v1/confirmations/{resend.Id}/resend", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = TokenOf(await MailToAsync("neu@example.org", 1));
        second.ShouldNotBe(first);
        await ExpectInvalidAsync(await client.GetAsync(new Uri($"/api/v1/public/confirmations/{first}", UriKind.Relative), Ct));
        (await client.GetAsync(new Uri($"/api/v1/public/confirmations/{second}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Abgelaufen: nach der Frist ungültig, Stand „abgelaufen“.
        _factory.Clock.Advance(TimeSpan.FromDays(15));
        _admin.Dispose();
        _admin = await _factory.CreateClientAsAsync("chefin2", StandardRoles.AdministratorId);
        await ExpectInvalidAsync(await client.GetAsync(new Uri($"/api/v1/public/confirmations/{second}", UriKind.Relative), Ct));
        await ExpectInvalidAsync(await DecideAsync(client, second));
        var expired = (await _admin.GetFromJsonAsync<List<ConfirmationDto>>("/api/v1/confirmations?state=open", TestJson.Options, Ct))!;
        expired.Single(c => c.Id == resend.Id).State.ShouldBe(ConfirmationState.Expired);
        var reasons = await InScopeAsync(db => db.Set<ConfirmationEvent>().AsNoTracking().Where(e => e.Kind == ConfirmationEventKinds.Denied && e.RequestId != null)
            .Select(e => e.Detail!).ToListAsync(Ct));
        reasons.ShouldContain(r => r.StartsWith("closed:"));
        reasons.ShouldContain(r => r.StartsWith("expired:"));
    }

    [Fact]
    public async Task ChangedDocument_InvalidatesRequest()
    {
        var bauakte = await BauakteAsync("Halle Nord");
        var file = await FileAsync(bauakte, Pdf("Leistungsbestätigung"), "Leistungsbestätigung.pdf");
        var request = (await RequestAsync(bauakte, file, "geaendert@example.org")).Single();
        var token = TokenOf(await MailToAsync("geaendert@example.org"));

        // Inhalt auf dem Speicher verändert (Manipulation oder Austausch): Prüfsumme passt nicht mehr.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var record = await db.Set<FileRecord>().AsNoTracking().SingleAsync(f => f.Id == file, Ct);
            var path = scope.ServiceProvider.GetRequiredService<LocalFileStorage>().PathOf(record.StorageKey!);
            await File.WriteAllBytesAsync(path, Pdf("Leistungsbestätigung, nachträglich geändert"), Ct);
        }

        using var client = Anonymous();
        await ExpectInvalidAsync(await client.GetAsync(new Uri($"/api/v1/public/confirmations/{token}", UriKind.Relative), Ct));
        await ExpectInvalidAsync(await DecideAsync(client, token));
        var list = (await _admin.GetFromJsonAsync<List<ConfirmationDto>>($"/api/v1/bauakten/{bauakte}/confirmations", TestJson.Options, Ct))!;
        list.Single(c => c.Id == request.Id).State.ShouldBe(ConfirmationState.Invalidated);
        var history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options, Ct))!;
        history.ShouldContain(h => h.Action == "bauakte.confirmation_invalidated");
    }

    [Fact]
    public async Task Reject_WithReason_AndCodeRequired_ForConfirm()
    {
        var bauakte = await BauakteAsync("Praxis Mitte");
        var file = await FileAsync(bauakte, Pdf("Auftragsbestätigung"), "Auftragsbestätigung.pdf");
        using var client = Anonymous();

        var reject = (await RequestAsync(bauakte, file, "ablehnung@example.org")).Single();
        var rejectToken = TokenOf(await MailToAsync("ablehnung@example.org"));
        using (var ok = await DecideAsync(client, rejectToken, confirm: false, accepted: false, comment: "Fläche im Bad stimmt nicht."))
        {
            ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var rejected = (await _admin.GetFromJsonAsync<List<ConfirmationDto>>("/api/v1/confirmations?state=closed", TestJson.Options, Ct))!.Single(c => c.Id == reject.Id);
        rejected.State.ShouldBe(ConfirmationState.Rejected);
        rejected.DecisionComment.ShouldBe("Fläche im Bad stimmt nicht.");

        (await _admin.PutAsJsonAsync("/api/v1/confirmations/settings", new { requireCode = true, validityDays = 7, attachDocument = false }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var coded = (await RequestAsync(bauakte, file, "code@example.org")).Single();
        coded.RequireCode.ShouldBeTrue();
        coded.ExpiresAt.ShouldBeLessThan(_factory.Clock.GetUtcNow().AddDays(7.1));
        var token = TokenOf(await MailToAsync("code@example.org"));
        using (var withoutCode = await DecideAsync(client, token))
        {
            withoutCode.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await withoutCode.Content.ReadAsStringAsync(Ct)).ShouldContain("CODE_INVALID");
        }

        (await client.PostAsync(new Uri($"/api/v1/public/confirmations/{token}/code", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var codeMail = await MailToAsync("code@example.org", 1);
        var code = Regex.Match(codeMail, @"\b(\d{6})\b").Groups[1].Value;
        code.Length.ShouldBe(6);
        var wrong = code == "000000" ? "111111" : "000000";
        (await DecideAsync(client, token, code: wrong)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using (var ok = await DecideAsync(client, token, code: code))
        {
            ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync(Ct));
        }

        var done = await InScopeAsync(db => db.Set<ConfirmationRequest>().AsNoTracking().SingleAsync(r => r.Id == coded.Id, Ct));
        done.DecisionCodeVerified.ShouldBeTrue();
        done.CodeHash.ShouldBeNull();
    }

    [Fact]
    public async Task Rules_Permission_Module_Mail_AndDocumentType()
    {
        var bauakte = await BauakteAsync("Rechte");
        var pdf = await FileAsync(bauakte, Pdf("Bericht"), "Bericht.pdf");
        var text = await FileAsync(bauakte, [(byte)'P', (byte)'K', 3, 4, 20, 0, 0, 0, 0, 0], "Plaene.zip", "application/zip");

        using (var notPdf = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/confirmations", new { fileId = text, recipients = new[] { new { email = "a@example.org" } } }, Ct))
        {
            notPdf.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        using (var badMail = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/confirmations", new { fileId = pdf, recipients = new[] { new { email = "kein-mail" } } }, Ct))
        {
            badMail.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        // Baustellenrolle hat das Recht nicht.
        using var worker = await _factory.CreateClientAsAsync("monteur", StandardRoles.SiteWorkerId);
        using (var forbidden = await worker.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/confirmations", new { fileId = pdf, recipients = new[] { new { email = "a@example.org" } } }, Ct))
        {
            forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // Büro erhält das Recht (Standardrolle und Migration).
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        (await office.GetAsync(new Uri("/api/v1/confirmations", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Frist als Tag: gilt bis 23:59:59 Ortszeit (Berlin), gespeichert in UTC.
        var day = DateOnly.FromDateTime(_factory.Clock.GetUtcNow().UtcDateTime).AddDays(3);
        using (var dated = await office.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/confirmations", new
        {
            fileId = pdf, recipients = new[] { new { email = "frist@example.org" } }, expiresOn = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        }, Ct))
        {
            dated.StatusCode.ShouldBe(HttpStatusCode.Created, await dated.Content.ReadAsStringAsync(Ct));
            var expires = (await dated.Content.ReadFromJsonAsync<List<ConfirmationDto>>(TestJson.Options, Ct))!.Single().ExpiresAt;
            var local = TimeZoneInfo.ConvertTime(expires, EstrichOne.Api.Infrastructure.Pdf.PdfReport.Berlin);
            (DateOnly.FromDateTime(local.DateTime), local.TimeOfDay).ShouldBe((day, new TimeSpan(23, 59, 59)));
        }

        var request = (await RequestAsync(bauakte, pdf, "modul@example.org")).Single();
        var token = TokenOf(await MailToAsync("modul@example.org"));
        await ModuleAsync(false);
        using (var client = Anonymous())
        using (var off = await client.GetAsync(new Uri($"/api/v1/public/confirmations/{token}", UriKind.Relative), Ct))
        {
            off.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await off.Content.ReadAsStringAsync(Ct)).ShouldNotContain("modul@example.org");
        }

        (await office.GetAsync(new Uri("/api/v1/confirmations", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        // Administratoren dürfen bei abgeschaltetem Modul noch lesen, aber nichts auslösen.
        (await _admin.PostAsync(new Uri($"/api/v1/confirmations/{request.Id}/resend", UriKind.Relative), null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await ModuleAsync(true);
        request.State.ShouldBe(ConfirmationState.Open);

        // Ohne E-Mail-Konto keine Anfrage (der Link wird nie im Büro angezeigt).
        (await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = false, host = "127.0.0.1", port = _smtp.Port, security = "none", userName = (string?)null, password = (string?)null,
            clearPassword = false, fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
        }, Ct)).EnsureSuccessStatusCode();
        using (var noMail = await _admin.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/confirmations", new { fileId = pdf, recipients = new[] { new { email = "a@example.org" } } }, Ct))
        {
            noMail.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await noMail.Content.ReadAsStringAsync(Ct)).ShouldContain("MAIL_NOT_CONFIGURED");
        }
    }

    [Fact]
    public void Tokens_Have256Bits_AndStrictFormat()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => ConfirmationTokens.NewToken()).ToList();
        tokens.Distinct().Count().ShouldBe(200);
        tokens.ShouldAllBe(t => ConfirmationTokens.LooksValid(t));
        ConfirmationTokens.LooksValid(tokens[0] + "x").ShouldBeFalse();
        ConfirmationTokens.LooksValid(tokens[0][..42] + "!").ShouldBeFalse();
        ConfirmationTokens.LooksValid(null).ShouldBeFalse();
        ConfirmationTokens.NewCode().Length.ShouldBe(6);
        PublicConfirmationEndpoints.Mask("karin@example.org").ShouldBe("k***@example.org");
        EstrichOne.Api.Infrastructure.Http.LogRedaction.Path($"/api/v1/public/confirmations/{tokens[0]}/document").ShouldNotContain(tokens[0]);
    }
}
