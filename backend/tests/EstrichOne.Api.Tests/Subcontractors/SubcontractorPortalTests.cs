using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Identity;
using EstrichOne.Api.Modules.Subcontractors;
using EstrichOne.Api.Tests.Support;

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
}
