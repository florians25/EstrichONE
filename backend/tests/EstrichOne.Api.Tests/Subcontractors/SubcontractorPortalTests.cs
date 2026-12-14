using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Subcontractors;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

#pragma warning disable CA1861 // Anfragekörper im Test

namespace EstrichOne.Api.Tests.Subcontractors;

/// <summary>
/// Subunternehmerportal: Verwaltung, Freigabe je Bauakte mit Zeitraum und Bereichen, strikte Abschottung des Portalkontos
/// (keine fremden Bauakten, Dateien, Synchronisation, Suche, Karte, Benachrichtigungen), Uploads und Nachrichten im Verlauf.
/// </summary>
public sealed class SubcontractorPortalTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string NewPassword = "Kachel-Zugang-7391!";
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:Authentication:RequestsPerMinutePerAddress"] = "100000",
        });
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task EnableModuleAsync(bool on = true) =>
        (await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["subcontractors"] = on } }, Ct))
        .EnsureSuccessStatusCode();

    private async Task<Guid> BauakteAsync(string title, Guid? responsible = null)
    {
        using var response = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
        {
            id = Guid.CreateVersion7(), title, street = "Hauptstraße 1", postalCode = "84028", city = "Landshut", latitude = 48.53, longitude = 12.15,
            siteNotes = "Schlüssel beim Hausmeister",
        }, Ct);
        response.EnsureSuccessStatusCode();
        var created = (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
        using var update = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{created.Id}")
        {
            Content = JsonContent.Create(new
            {
                title, status = "planned", street = "Hauptstraße 1", postalCode = "84028", city = "Landshut", latitude = 48.53, longitude = 12.15,
                responsibleUserId = responsible, siteContactName = "Bauleiter GU", siteContactPhone = "0871 123", siteNotes = "Schlüssel beim Hausmeister",
                phase = created.Phase,
            }, options: TestJson.Options),
        };
        update.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{created.Version}\""));
        using var updated = await _admin.SendAsync(update, Ct);
        updated.StatusCode.ShouldBe(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync(Ct));
        return created.Id;
    }

    private static byte[] Pdf(string name) => System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n" + name);

    private static byte[] Jpeg(int size) =>
        (NetVips.Image.Black(size, size, bands: 3) + new[] { 90.0, 120.0, 30.0 + size % 100 }).Cast(NetVips.Enums.BandFormat.Uchar).JpegsaveBuffer(q: 80);

    private async Task<Guid> OfficeFileAsync(Guid bauakte, byte[] content, string kind, string name, string? category)
    {
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id, bauakteId = bauakte, kind, originalName = name, contentType = kind == "photo" ? "image/jpeg" : "application/pdf",
            sizeBytes = (long)content.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), category,
        }, Ct)).EnsureSuccessStatusCode();
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new("application/octet-stream");
        (await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body, Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private async Task<(Guid Firm, Guid UserId, HttpClient Client)> SubcontractorAsync(string name, string email)
    {
        var firm = Guid.CreateVersion7();
        (await _admin.PutAsJsonAsync($"/api/v1/subcontractors/{firm}", new { name, trade = "Fliesen", email }, Ct)).EnsureSuccessStatusCode();
        using var created = await _admin.PostAsJsonAsync($"/api/v1/subcontractors/{firm}/accounts", new { displayName = $"{name} Bauleitung", email }, Ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var account = (await created.Content.ReadFromJsonAsync<SubcontractorAccountCreated>(TestJson.Options, Ct))!;
        account.PortalUrl.ShouldEndWith("/portal");

        var client = _factory.CreateClient();
        var tokens = await client.LoginOkAsync(email, account.OneTimePassword);
        tokens.MustChangePassword.ShouldBeTrue();
        tokens.User.IsPortalUser.ShouldBeTrue();
        client.WithToken(tokens.AccessToken);
        (await client.PostAsJsonAsync("/api/v1/auth/change-password", new { currentPassword = account.OneTimePassword, newPassword = NewPassword }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        client.WithToken((await client.LoginOkAsync(email, NewPassword)).AccessToken);
        return (firm, account.Account.UserId, client);
    }

    private async Task<SubcontractorShareResponse> ShareAsync(Guid firm, Guid bauakte, object? overrides = null, Guid? shareId = null)
    {
        var body = new JsonObject
        {
            ["subcontractorId"] = firm, ["bauakteId"] = bauakte, ["showPlans"] = true, ["showInfo"] = true, ["showAppointments"] = true,
            ["allowUpload"] = true, ["allowMessages"] = true, ["info"] = "Fliesen im Bad EG, Beginn nach Belegreife.",
        };
        if (overrides is not null)
        {
            foreach (var (key, value) in System.Text.Json.JsonSerializer.SerializeToNode(overrides, TestJson.Options)!.AsObject())
            {
                body[key] = value?.DeepClone();
            }
        }

        using var response = await _admin.PutAsJsonAsync($"/api/v1/subcontractors/shares/{shareId ?? Guid.CreateVersion7()}", body, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<SubcontractorShareResponse>(TestJson.Options, Ct))!;
    }

    private static async Task ExpectAsync(HttpResponseMessage response, HttpStatusCode status, string? code = null)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
            if (code is not null)
            {
                (await response.ReadProblemAsync()).Code.ShouldBe(code);
            }
        }
    }

    [Fact]
    public async Task Module_IsOffByDefault_AndManagementNeedsOwnPermission()
    {
        await ExpectAsync(await _admin.GetAsync(new Uri("/api/v1/subcontractors", UriKind.Relative), Ct), HttpStatusCode.OK); // Administrator liest weiter
        await ExpectAsync(await _admin.PutAsJsonAsync($"/api/v1/subcontractors/{Guid.CreateVersion7()}", new { name = "X" }, Ct),
            HttpStatusCode.Conflict, "MODULE_DISABLED");
        await EnableModuleAsync();
        using var site = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
        await ExpectAsync(await site.GetAsync(new Uri("/api/v1/subcontractors", UriKind.Relative), Ct), HttpStatusCode.Forbidden);
        // Mitarbeiter haben kein Portal.
        await ExpectAsync(await site.GetAsync(new Uri("/api/v1/portal/sites", UriKind.Relative), Ct), HttpStatusCode.Forbidden);
        Permissions.Exists(Permissions.SubcontractorsManage).ShouldBeTrue();
    }

    [Fact]
    public async Task Portal_ShowsOnlySharedSites_InPeriod_AndOnlySharedAreas()
    {
        await EnableModuleAsync();
        var lead = await _factory.CreateUserAsync("bauleiter", roleIds: StandardRoles.OfficeId);
        var shared = await BauakteAsync("EFH Muster", lead.Id);
        var foreign = await BauakteAsync("MFH Fremd");
        var plan = await OfficeFileAsync(shared, Pdf("plan"), "document", "Grundriss EG.pdf", "plan");
        var internalDoc = await OfficeFileAsync(shared, Pdf("intern"), "document", "Kalkulation.pdf", "office");
        var invoice = await OfficeFileAsync(shared, Pdf("rechnung"), "document", "Rechnung.pdf", "invoice");
        var photo = await OfficeFileAsync(shared, Jpeg(64), "photo", "Bad.jpg", null);
        var foreignPlan = await OfficeFileAsync(foreign, Pdf("fremd"), "document", "Fremder Plan.pdf", "plan");
        var (firm, _, sub) = await SubcontractorAsync("Fliesen Beispiel GmbH", "fliesen@example.org");

        // Ohne Freigabe: nichts.
        (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!.ShouldBeEmpty();
        await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{shared}", UriKind.Relative), Ct), HttpStatusCode.NotFound, "PORTAL_SITE_NOT_FOUND");

        // Freigabe erst ab morgen: noch nichts.
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
        var share = await ShareAsync(firm, shared, new { validFrom = tomorrow });
        share.Active.ShouldBeFalse();
        (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!.ShouldBeEmpty();

        // Ab heute, einzelnes Dokument freigeben: Rechnungen mit Preisen sind nicht freigebbar.
        await ExpectAsync(await _admin.PutAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}", new
        {
            subcontractorId = firm, bauakteId = shared, showDocuments = true, documentFileIds = new[] { invoice },
        }, Ct), HttpStatusCode.UnprocessableEntity, "DOCUMENT_NOT_SHAREABLE");
        await ExpectAsync(await _admin.PutAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}", new
        {
            subcontractorId = firm, bauakteId = shared, showDocuments = true, documentFileIds = new[] { foreignPlan },
        }, Ct), HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");
        share = await ShareAsync(firm, shared, new { validFrom = (DateOnly?)null, showPhotos = false }, share.Id);
        share.Active.ShouldBeTrue();
        await ExpectAsync(await _admin.PutAsJsonAsync($"/api/v1/subcontractors/shares/{Guid.CreateVersion7()}", new { subcontractorId = firm, bauakteId = shared }, Ct),
            HttpStatusCode.Conflict, "SHARE_EXISTS");
        (await _admin.PutAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}/appointments/{Guid.CreateVersion7()}", new
        {
            date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)), startTime = "07:30", title = "Fliesen Bad EG", note = "Material liegt im Keller",
        }, Ct)).EnsureSuccessStatusCode();

        var sites = (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!;
        sites.Select(s => s.Id).ShouldBe([shared]);
        sites[0].NextAppointment.ShouldNotBeNull().Title.ShouldBe("Fliesen Bad EG");
        sites[0].City.ShouldBe("Landshut");

        var detail = (await sub.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{shared}", TestJson.Options, Ct))!;
        detail.Plans.Select(f => f.Id).ShouldBe([plan]);
        detail.Documents.ShouldBeEmpty();
        detail.Photos.ShouldBeEmpty();
        detail.SiteNotes.ShouldBe("Schlüssel beim Hausmeister");
        detail.Info.ShouldBe("Fliesen im Bad EG, Beginn nach Belegreife.");
        detail.Contacts.Select(c => c.Role).ShouldBe(["Bauleitung", "Ansprechpartner vor Ort"]);
        detail.Appointments.Count.ShouldBe(1);
        var json = await sub.GetStringAsync(new Uri($"/api/v1/portal/sites/{shared}", UriKind.Relative), Ct);
        json.ShouldNotContain("Kalkulation");
        json.ShouldNotContain("Rechnung");
        json.ShouldNotContain(invoice.ToString());

        // Dateien: Plan ja; interne Dokumente, Rechnung, Foto (Bereich aus) und fremde Bauakten nein.
        await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{shared}/files/{plan}/content", UriKind.Relative), Ct), HttpStatusCode.OK);
        foreach (var hidden in new[] { internalDoc, invoice, photo, foreignPlan })
        {
            await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{shared}/files/{hidden}/content", UriKind.Relative), Ct), HttpStatusCode.NotFound);
        }

        await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{foreign}/files/{foreignPlan}/content", UriKind.Relative), Ct), HttpStatusCode.NotFound);
        await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{foreign}", UriKind.Relative), Ct), HttpStatusCode.NotFound);

        // Bereiche einschalten: Fotos und ein einzelnes Dokument.
        share = await ShareAsync(firm, shared, new { showPhotos = true, showDocuments = true, documentFileIds = new[] { internalDoc } }, share.Id);
        detail = (await sub.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{shared}", TestJson.Options, Ct))!;
        detail.Documents.Select(f => f.Id).ShouldBe([internalDoc]);
        detail.Photos.Select(f => f.Id).ShouldBe([photo]);

        // Bereich „Infos“ aus: keine Hinweise.
        await ShareAsync(firm, shared, new { showInfo = false, showAppointments = false }, share.Id);
        detail = (await sub.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{shared}", TestJson.Options, Ct))!;
        detail.SiteNotes.ShouldBeNull();
        detail.Info.ShouldBeNull();
        detail.Appointments.ShouldBeEmpty();

        // Zeitraum abgelaufen: Baustelle und Dateien verschwinden.
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2));
        await ShareAsync(firm, shared, new { validFrom = yesterday.AddDays(-10), validUntil = yesterday }, share.Id);
        (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!.ShouldBeEmpty();
        await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{shared}/files/{plan}/content", UriKind.Relative), Ct), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PortalAccount_ReachesNothingOutsideThePortal()
    {
        await EnableModuleAsync();
        var bauakte = await BauakteAsync("EFH Abschottung");
        var plan = await OfficeFileAsync(bauakte, Pdf("plan"), "document", "Plan.pdf", "plan");
        var (firm, userId, sub) = await SubcontractorAsync("Boden Beispiel KG", "boden@example.org");
        await ShareAsync(firm, bauakte);

        // Reguläre Schnittstellen: Bauakten, Suche, Karte, Dateien, Synchronisation, Benachrichtigungen, Verzeichnis.
        foreach (var path in new[]
        {
            "/api/v1/bauakten", "/api/v1/bauakten?search=EFH", "/api/v1/bauakten/map", $"/api/v1/bauakten/{bauakte}", $"/api/v1/bauakten/{bauakte}/files",
            $"/api/v1/bauakten/{bauakte}/history", $"/api/v1/files/{plan}", $"/api/v1/files/{plan}/content", "/api/v1/sync/pull?limit=50",
            "/api/v1/notifications", "/api/v1/notifications/unread-count", "/api/v1/directory/users", "/api/v1/settings", "/api/v1/company",
            "/api/v1/contacts", "/api/v1/planning/range?from=2026-01-01&to=2026-01-07", "/api/v1/chat/status", "/api/v1/release-notes",
        })
        {
            await ExpectAsync(await sub.GetAsync(new Uri(path, UriKind.Relative), Ct), HttpStatusCode.Forbidden, "PORTAL_ONLY");
        }

        await ExpectAsync(await sub.PostAsJsonAsync("/api/v1/sync/push", new { operations = Array.Empty<object>() }, Ct), HttpStatusCode.Forbidden, "PORTAL_ONLY");
        await ExpectAsync(await sub.PostAsJsonAsync("/api/v1/files", new { id = Guid.CreateVersion7(), bauakteId = bauakte, kind = "photo", originalName = "a.jpg",
            contentType = "image/jpeg", sizeBytes = 10, sha256 = new string('a', 64) }, Ct), HttpStatusCode.Forbidden, "PORTAL_ONLY");

        // Eigenes Konto und Abmelden bleiben erreichbar; Rechte sind leer, auch wenn der Rolle welche zugeordnet würden.
        (await sub.GetFromJsonAsync<UserSummary>("/api/v1/auth/me", TestJson.Options, Ct))!.IsPortalUser.ShouldBeTrue();
        (await sub.GetFromJsonAsync<List<string>>("/api/v1/access/me/permissions", TestJson.Options, Ct))!.ShouldBeEmpty();
        (await _admin.PutAsJsonAsync($"/api/v1/access/roles/{PortalRoles.SubcontractorRoleId}", new { name = "Subunternehmer", permissions = new[] { "bauakten.read" } }, Ct))
            .EnsureSuccessStatusCode();
        (await sub.GetFromJsonAsync<List<string>>("/api/v1/access/me/permissions", TestJson.Options, Ct))!.ShouldBeEmpty();
        await ExpectAsync(await sub.GetAsync(new Uri("/api/v1/bauakten", UriKind.Relative), Ct), HttpStatusCode.Forbidden, "PORTAL_ONLY");

        // Kein Mitarbeiter: nicht im Verzeichnis, keine weiteren Rollen, Rolle nicht frei vergebbar.
        var directory = await _admin.GetStringAsync(new Uri("/api/v1/directory/users", UriKind.Relative), Ct);
        directory.ShouldNotContain(userId.ToString());
        await ExpectAsync(await _admin.PutAsJsonAsync($"/api/v1/access/users/{userId}/roles", new { roleIds = new[] { StandardRoles.SiteWorkerId } }, Ct),
            HttpStatusCode.UnprocessableEntity, PortalRoles.Code);
        var worker = await _factory.CreateUserAsync("kolonne", roleIds: StandardRoles.SiteWorkerId);
        await ExpectAsync(await _admin.PutAsJsonAsync($"/api/v1/access/users/{worker.Id}/roles", new { roleIds = new[] { PortalRoles.SubcontractorRoleId } }, Ct),
            HttpStatusCode.UnprocessableEntity, PortalRoles.Code);
        await ExpectAsync(await _admin.PutAsJsonAsync($"/api/v1/bauakten/{bauakte}/members", new { userIds = new[] { userId } }, Ct), HttpStatusCode.UnprocessableEntity);

        // Firma deaktiviert: kein Zugang mehr.
        (await _admin.PutAsJsonAsync($"/api/v1/subcontractors/{firm}", new { name = "Boden Beispiel KG", isActive = false }, Ct)).EnsureSuccessStatusCode();
        await ExpectAsync(await sub.GetAsync(new Uri("/api/v1/portal/sites", UriKind.Relative), Ct), HttpStatusCode.Forbidden, PortalEndpoints.AccountRequiredCode);

        // Modul aus: Portal gesperrt.
        (await _admin.PutAsJsonAsync($"/api/v1/subcontractors/{firm}", new { name = "Boden Beispiel KG", isActive = true }, Ct)).EnsureSuccessStatusCode();
        await EnableModuleAsync(false);
        await ExpectAsync(await sub.GetAsync(new Uri("/api/v1/portal/sites", UriKind.Relative), Ct), HttpStatusCode.Conflict, "MODULE_DISABLED");
    }

    [Fact]
    public async Task OtherSubcontractor_SeesNeitherTheSiteNorForeignUploads()
    {
        await EnableModuleAsync();
        var bauakte = await BauakteAsync("Gemeinsame Baustelle");
        var (firmA, _, subA) = await SubcontractorAsync("Firma A", "a@example.org");
        var (firmB, _, subB) = await SubcontractorAsync("Firma B", "b@example.org");
        await ShareAsync(firmA, bauakte, new { showPhotos = true });

        using var body = new ByteArrayContent(Jpeg(48));
        body.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using var uploaded = await subA.PostAsync(new Uri($"/api/v1/portal/sites/{bauakte}/files?kind=photo&name=Fortschritt.jpg", UriKind.Relative), body, Ct);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.Created, await uploaded.Content.ReadAsStringAsync(Ct));
        var file = (await uploaded.Content.ReadFromJsonAsync<PortalFile>(TestJson.Options, Ct))!;

        // Firma B ohne Freigabe: nichts.
        await ExpectAsync(await subB.GetAsync(new Uri($"/api/v1/portal/sites/{bauakte}", UriKind.Relative), Ct), HttpStatusCode.NotFound);
        await ExpectAsync(await subB.GetAsync(new Uri($"/api/v1/portal/sites/{bauakte}/files/{file.Id}/content", UriKind.Relative), Ct), HttpStatusCode.NotFound);

        // Mit Freigabe und Fotos: die Uploads von Firma A bleiben für B unsichtbar.
        await ShareAsync(firmB, bauakte, new { showPhotos = true });
        var detail = (await subB.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{bauakte}", TestJson.Options, Ct))!;
        detail.Photos.ShouldBeEmpty();
        detail.Uploads.ShouldBeEmpty();
        await ExpectAsync(await subB.GetAsync(new Uri($"/api/v1/portal/sites/{bauakte}/files/{file.Id}/content", UriKind.Relative), Ct), HttpStatusCode.NotFound);

        // Firma A sieht ihren Upload.
        var own = (await subA.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{bauakte}", TestJson.Options, Ct))!;
        own.Uploads.Select(u => u.Id).ShouldBe([file.Id]);
    }

    [Fact]
    public async Task UploadsAndMessages_AppearInHistory_NotifyTheOffice_AndCanBeSwitchedOff()
    {
        await EnableModuleAsync();
        var lead = await _factory.CreateUserAsync("bauleitung", roleIds: StandardRoles.OfficeId);
        var bauakte = await BauakteAsync("EFH Verlauf", lead.Id);
        var (firm, _, sub) = await SubcontractorAsync("Estrich Partner GmbH", "partner@example.org");
        var share = await ShareAsync(firm, bauakte);

        using (var photo = new ByteArrayContent(Jpeg(40)))
        {
            photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            await ExpectAsync(await sub.PostAsync(new Uri($"/api/v1/portal/sites/{bauakte}/files?kind=photo&name=Bad.jpg&caption=Fertig", UriKind.Relative), photo, Ct),
                HttpStatusCode.Created);
        }

        using (var pdf = new ByteArrayContent(Pdf("aufmass")))
        {
            pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            await ExpectAsync(await sub.PostAsync(new Uri($"/api/v1/portal/sites/{bauakte}/files?kind=document&name=Aufmass.pdf", UriKind.Relative), pdf, Ct),
                HttpStatusCode.Created);
        }

        using (var disguised = new ByteArrayContent("<html><script>alert(1)</script></html>"u8.ToArray()))
        {
            disguised.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            await ExpectAsync(await sub.PostAsync(new Uri($"/api/v1/portal/sites/{bauakte}/files?kind=photo&name=x.jpg", UriKind.Relative), disguised, Ct),
                HttpStatusCode.UnprocessableEntity, "FILE_TYPE_NOT_ALLOWED");
        }

        await ExpectAsync(await sub.PostAsJsonAsync($"/api/v1/portal/sites/{bauakte}/messages", new { text = "Bad EG fertig, bitte abnehmen." }, Ct), HttpStatusCode.Created);

        // Das Büro sieht die Dateien in der Bauakte (Ordner des Subunternehmers) und den Verlauf.
        var files = await _admin.GetStringAsync(new Uri($"/api/v1/bauakten/{bauakte}/files", UriKind.Relative), Ct);
        files.ShouldContain("Subunternehmer/Estrich Partner GmbH");
        files.ShouldNotContain("x.jpg");
        var history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options, Ct))!;
        history.ShouldContain(h => h.Action == "bauakte.subcontractor_shared" && h.Text.Contains("Estrich Partner GmbH"));
        history.ShouldContain(h => h.Action == "bauakte.subcontractor_upload" && h.Text.Contains("Foto"));
        history.ShouldContain(h => h.Action == "bauakte.subcontractor_upload" && h.Text.Contains("Aufmass.pdf"));
        history.ShouldContain(h => h.Action == "bauakte.subcontractor_message");
        history.ShouldNotContain(h => h.Text.Contains("bitte abnehmen"), "Der Verlauf nennt keine Inhalte.");

        // Die Bauleitung erhält eine Benachrichtigung.
        using var leadClient = _factory.CreateClient();
        leadClient.WithToken((await leadClient.LoginOkAsync("bauleitung")).AccessToken);
        var inbox = await leadClient.GetStringAsync(new Uri("/api/v1/notifications", UriKind.Relative), Ct);
        inbox.ShouldContain("Estrich Partner GmbH");

        // Nachrichten: ungelesen, Antwort des Büros erscheint im Portal.
        (await _admin.GetFromJsonAsync<List<SubcontractorListItem>>("/api/v1/subcontractors", TestJson.Options, Ct))!.Single(s => s.Id == firm).UnreadMessages.ShouldBe(1);
        var messages = (await _admin.GetFromJsonAsync<List<SubcontractorMessageResponse>>($"/api/v1/subcontractors/shares/{share.Id}/messages", TestJson.Options, Ct))!;
        messages.Single().ReadAt.ShouldNotBeNull();
        (await _admin.PostAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}/messages", new { text = "Danke, Abnahme am Freitag." }, Ct)).EnsureSuccessStatusCode();
        var detail = (await sub.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{bauakte}", TestJson.Options, Ct))!;
        detail.Messages.Select(m => m.FromOffice).ShouldBe([false, true]);
        detail.Uploads.Count.ShouldBe(2);

        // Abschaltbar je Freigabe.
        await ShareAsync(firm, bauakte, new { allowUpload = false, allowMessages = false }, share.Id);
        using (var blocked = new ByteArrayContent(Jpeg(30)))
        {
            blocked.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            await ExpectAsync(await sub.PostAsync(new Uri($"/api/v1/portal/sites/{bauakte}/files?kind=photo", UriKind.Relative), blocked, Ct),
                HttpStatusCode.Forbidden, "PORTAL_UPLOAD_DISABLED");
        }

        await ExpectAsync(await sub.PostAsJsonAsync($"/api/v1/portal/sites/{bauakte}/messages", new { text = "x" }, Ct), HttpStatusCode.Forbidden, "PORTAL_MESSAGES_DISABLED");

        // Freigabe beenden: Verlauf, kein Zugriff mehr.
        await ExpectAsync(await _admin.DeleteAsync(new Uri($"/api/v1/subcontractors/shares/{share.Id}", UriKind.Relative), Ct), HttpStatusCode.NoContent);
        await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{bauakte}", UriKind.Relative), Ct), HttpStatusCode.NotFound);
        history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options, Ct))!;
        history.ShouldContain(h => h.Action == "bauakte.subcontractor_unshared");
    }

    [Fact]
    public async Task Accounts_CanBeLockedAndReset()
    {
        await EnableModuleAsync();
        var (firm, userId, sub) = await SubcontractorAsync("Sperr GmbH", "sperr@example.org");
        await ExpectAsync(await _admin.PostAsync(new Uri($"/api/v1/subcontractors/{firm}/accounts/{userId}/deactivate", UriKind.Relative), null, Ct), HttpStatusCode.OK);
        await ExpectAsync(await sub.GetAsync(new Uri("/api/v1/portal/sites", UriKind.Relative), Ct), HttpStatusCode.Unauthorized);
        await ExpectAsync(await _admin.PostAsync(new Uri($"/api/v1/subcontractors/{firm}/accounts/{userId}/activate", UriKind.Relative), null, Ct), HttpStatusCode.OK);
        using var reset = await _admin.PostAsync(new Uri($"/api/v1/subcontractors/{firm}/accounts/{userId}/reset-password", UriKind.Relative), null, Ct);
        reset.StatusCode.ShouldBe(HttpStatusCode.OK);
        var account = (await reset.Content.ReadFromJsonAsync<SubcontractorAccountCreated>(TestJson.Options, Ct))!;
        using var client = _factory.CreateClient();
        (await client.LoginOkAsync("sperr@example.org", account.OneTimePassword)).MustChangePassword.ShouldBeTrue();

        // Fremde Konten lassen sich über eine Firma nicht verwalten.
        var other = await _factory.CreateUserAsync("buero2", roleIds: StandardRoles.OfficeId);
        await ExpectAsync(await _admin.PostAsync(new Uri($"/api/v1/subcontractors/{firm}/accounts/{other.Id}/deactivate", UriKind.Relative), null, Ct),
            HttpStatusCode.NotFound);
        await ExpectAsync(await _admin.PostAsync(new Uri($"/api/v1/subcontractors/{firm}/accounts/{other.Id}/reset-password", UriKind.Relative), null, Ct),
            HttpStatusCode.NotFound);
    }

    private async Task<SmtpSink> MailAsync()
    {
        var smtp = new SmtpSink();
        (await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = smtp.Port, security = "none", userName = (string?)null, password = (string?)null,
            clearPassword = false, fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
        }, Ct)).EnsureSuccessStatusCode();
        // Portal-E-Mails gehen an externe Empfänger und sind daher erst nach Freigabe aktiv.
        (await _admin.PutAsJsonAsync("/api/v1/mail/automatic", new { enabled = true, types = new[] { AutomaticMailTypes.Portal } }, Ct)).EnsureSuccessStatusCode();
        return smtp;
    }

    private async Task<List<MailLogEntry>> MailsAsync(string template)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<MailLogEntry>().AsNoTracking()
            .Where(m => m.TemplateKey == template).OrderBy(m => m.CreatedAt).ToListAsync(Ct);
    }

    [Fact]
    public async Task NewSinceLastVisit_UnreadReplies_ReadStatus_AndCalendar()
    {
        await EnableModuleAsync();
        var bauakte = await BauakteAsync("EFH Neuigkeiten");
        await OfficeFileAsync(bauakte, Pdf("plan1"), "document", "Grundriss.pdf", "plan");
        var (firm, _, sub) = await SubcontractorAsync("Neu GmbH", "neu@example.org");
        var share = await ShareAsync(firm, bauakte);
        (await _admin.PutAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}/appointments/{Guid.CreateVersion7()}", new
        {
            date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3)), startTime = "07:30", endTime = "16:00", title = "Fliesen Bad, EG; Teil 1", note = "Zeile 1\nZeile 2",
        }, Ct)).EnsureSuccessStatusCode();

        // Erster Besuch: alles neu; danach nichts mehr.
        (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!.Single().NewFiles.ShouldBe(1);
        var first = (await sub.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{bauakte}", TestJson.Options, Ct))!;
        first.LastVisitAt.ShouldBeNull();
        first.Plans.Single().IsNew.ShouldBeTrue();
        first.Plans.Single().Group.ShouldBe("Pläne");
        (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!.Single().NewFiles.ShouldBe(0);

        _factory.Clock.Advance(TimeSpan.FromMinutes(5));
        await OfficeFileAsync(bauakte, Pdf("plan2"), "document", "Schnitt.pdf", "plan");
        (await _admin.PostAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}/messages", new { text = "Bitte Fliesenspiegel beachten." }, Ct)).EnsureSuccessStatusCode();
        var site = (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!.Single();
        site.NewFiles.ShouldBe(1);
        site.UnreadMessages.ShouldBe(1);
        var second = (await sub.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{bauakte}", TestJson.Options, Ct))!;
        second.LastVisitAt.ShouldNotBeNull();
        second.Plans.Single(p => p.Name == "Schnitt.pdf").IsNew.ShouldBeTrue();
        second.Plans.Single(p => p.Name == "Grundriss.pdf").IsNew.ShouldBeFalse();
        (await sub.GetFromJsonAsync<List<PortalSite>>("/api/v1/portal/sites", TestJson.Options, Ct))!.Single().UnreadMessages.ShouldBe(0);

        // Lesestatus: die Antwort des Büros gilt jetzt als gelesen, die eigene Nachricht nach dem Öffnen durch das Büro.
        (await sub.PostAsJsonAsync($"/api/v1/portal/sites/{bauakte}/messages", new { text = "Verstanden." }, Ct)).EnsureSuccessStatusCode();
        var office = (await _admin.GetFromJsonAsync<List<SubcontractorMessageResponse>>($"/api/v1/subcontractors/shares/{share.Id}/messages", TestJson.Options, Ct))!;
        office.Single(m => m.FromOffice).ReadAt.ShouldNotBeNull();
        var messages = (await sub.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/portal/sites/{bauakte}", TestJson.Options, Ct))!.Messages;
        messages.Single(m => !m.FromOffice).ReadAt.ShouldNotBeNull();

        // Kalender (iCalendar) mit maskierten Sonderzeichen; fremde Baustellen nicht.
        using var ics = await sub.GetAsync(new Uri($"/api/v1/portal/sites/{bauakte}/appointments.ics", UriKind.Relative), Ct);
        ics.StatusCode.ShouldBe(HttpStatusCode.OK);
        ics.Content.Headers.ContentType!.MediaType.ShouldBe("text/calendar");
        var text = await ics.Content.ReadAsStringAsync(Ct);
        text.ShouldContain("BEGIN:VCALENDAR");
        text.ShouldContain("SUMMARY:Fliesen Bad\\, EG\\; Teil 1");
        text.ShouldContain("DTSTART;TZID=Europe/Berlin:");
        text.ShouldContain("LOCATION:Hauptstraße 1\\, 84028 Landshut");
        (await sub.GetStringAsync(new Uri("/api/v1/portal/appointments.ics", UriKind.Relative), Ct)).ShouldContain("BEGIN:VEVENT");
        var foreign = await BauakteAsync("Fremd");
        await ExpectAsync(await sub.GetAsync(new Uri($"/api/v1/portal/sites/{foreign}/appointments.ics", UriKind.Relative), Ct), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Office_SeesActiveShares_ExpiringSoon_AndPreview()
    {
        await EnableModuleAsync();
        var bauakte = await BauakteAsync("EFH Vorschau");
        await OfficeFileAsync(bauakte, Pdf("p"), "document", "Plan.pdf", "plan");
        var hidden = await OfficeFileAsync(bauakte, Pdf("k"), "document", "Kalkulation.pdf", "office");
        var (firm, _, _) = await SubcontractorAsync("Vorschau KG", "vorschau@example.org");
        var soon = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        var share = await ShareAsync(firm, bauakte, new { validUntil = soon });
        var active = (await _admin.GetFromJsonAsync<List<SubcontractorShareResponse>>("/api/v1/subcontractors/shares/active", TestJson.Options, Ct))!;
        active.Single(s => s.Id == share.Id).EndsInDays.ShouldNotBeNull().ShouldBeInRange(2, 4);
        var preview = (await _admin.GetFromJsonAsync<PortalSiteDetail>($"/api/v1/subcontractors/shares/{share.Id}/preview", TestJson.Options, Ct))!;
        preview.Plans.Select(p => p.Name).ShouldBe(["Plan.pdf"]);
        (await _admin.GetStringAsync(new Uri($"/api/v1/subcontractors/shares/{share.Id}/preview", UriKind.Relative), Ct)).ShouldNotContain(hidden.ToString());
        using var site = await _factory.CreateClientAsAsync("baustelle2", StandardRoles.SiteWorkerId);
        await ExpectAsync(await site.GetAsync(new Uri($"/api/v1/subcontractors/shares/{share.Id}/preview", UriKind.Relative), Ct), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Emails_OnShare_NewDocuments_AndReply_CanBeSwitchedOff()
    {
        await EnableModuleAsync();
        await using var smtp = await MailAsync();
        var bauakte = await BauakteAsync("EFH Mail");
        var (firm, userId, _) = await SubcontractorAsync("Mail GmbH", "mail@example.org");
        var share = await ShareAsync(firm, bauakte);
        (await MailsAsync(MailTemplateKeys.SubcontractorShared)).Single().To.ShouldBe("mail@example.org");
        // Pushnachricht für die App (Postfach des Zugangs), mit Link auf die Baustelle im Portal.
        using (var scope = _factory.Services.CreateScope())
        {
            var push = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<EstrichOne.Api.Modules.Notifications.Notification>()
                .AsNoTracking().Where(n => n.UserId == userId).ToListAsync(Ct);
            push.Single().Title.ShouldBe("Neue Baustelle freigegeben");
            push.Single().Link.ShouldBe($"/portal/baustellen/{bauakte}");
        }

        _factory.Clock.Advance(TimeSpan.FromMinutes(5));
        await OfficeFileAsync(bauakte, Pdf("neu"), "document", "Neuer Plan.pdf", "plan");
        var job = _factory.Services.GetRequiredService<PortalDigestJob>();
        (await job.RunOnceAsync(Ct)).ShouldBe(1);
        (await MailsAsync(MailTemplateKeys.SubcontractorDocuments)).Single().Body.ShouldContain("Neuer Plan.pdf");
        (await job.RunOnceAsync(Ct)).ShouldBe(0, "Bereits gemeldet.");

        (await _admin.PostAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}/messages", new { text = "Vertraulicher Inhalt" }, Ct)).EnsureSuccessStatusCode();
        var reply = (await MailsAsync(MailTemplateKeys.SubcontractorReply)).Single();
        reply.Body.ShouldNotContain("Vertraulicher Inhalt");
        reply.Body.ShouldContain($"/portal/baustellen/{bauakte}");

        (await _admin.PutAsJsonAsync($"/api/v1/subcontractors/{firm}", new { name = "Mail GmbH", notifyByEmail = false }, Ct)).EnsureSuccessStatusCode();
        (await _admin.PostAsJsonAsync($"/api/v1/subcontractors/shares/{share.Id}/messages", new { text = "Noch eine" }, Ct)).EnsureSuccessStatusCode();
        (await MailsAsync(MailTemplateKeys.SubcontractorReply)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task PasswordForgotten_SendsOneTimeLink_OnlyForPortalAccounts()
    {
        await EnableModuleAsync();
        await using var smtp = await MailAsync();
        var (_, userId, _) = await SubcontractorAsync("Reset GmbH", "reset@example.org");
        await _factory.CreateUserAsync("buero.reset", roleIds: StandardRoles.OfficeId);
        using var anonymous = _factory.CreateClient();

        // Unbekannt und Mitarbeiter: gleiche Antwort, keine E-Mail.
        foreach (var login in new[] { "unbekannt@example.org", "buero.reset@example.org" })
        {
            await ExpectAsync(await anonymous.PostAsJsonAsync("/api/v1/portal/password-reset/request", new { login }, Ct), HttpStatusCode.Accepted);
        }

        (await MailsAsync(MailTemplateKeys.SubcontractorPasswordReset)).ShouldBeEmpty();
        await ExpectAsync(await anonymous.PostAsJsonAsync("/api/v1/portal/password-reset/request", new { login = "RESET@example.org" }, Ct), HttpStatusCode.Accepted);
        var body = (await MailsAsync(MailTemplateKeys.SubcontractorPasswordReset)).Single().Body;
        var token = System.Text.RegularExpressions.Regex.Match(body, "reset=([A-Za-z0-9_-]+)").Groups[1].Value;
        token.Length.ShouldBeGreaterThan(30);

        await ExpectAsync(await anonymous.PostAsJsonAsync("/api/v1/portal/password-reset/confirm", new { token, newPassword = "kurz" }, Ct), HttpStatusCode.BadRequest);
        await ExpectAsync(await anonymous.PostAsJsonAsync("/api/v1/portal/password-reset/confirm", new { token = "falsch", newPassword = "Fliese-Neu-2026-xy!" }, Ct),
            HttpStatusCode.BadRequest, "RESET_LINK_INVALID");
        await ExpectAsync(await anonymous.PostAsJsonAsync("/api/v1/portal/password-reset/confirm", new { token, newPassword = "Kachel-Neu-2026-xy!" }, Ct),
            HttpStatusCode.NoContent);
        (await anonymous.LoginOkAsync("reset@example.org", "Kachel-Neu-2026-xy!")).User.Id.ShouldBe(userId);
        await ExpectAsync(await anonymous.PostAsJsonAsync("/api/v1/portal/password-reset/confirm", new { token, newPassword = "Kachel-Noch-2026-xy!" }, Ct),
            HttpStatusCode.BadRequest, "RESET_LINK_INVALID");
    }
}
