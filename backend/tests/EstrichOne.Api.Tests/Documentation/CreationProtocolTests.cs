using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.Extensions.DependencyInjection;
using NetVips;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Anlageprotokoll: Nach dem Anlegen einer Bauakte (Web, Apps, auch offline über den Sync) legt der Server kurz danach ein PDF mit den
/// erfassten Angaben unter Protokolle / Anlage ab. Fotos zum Mischplatz aus der Anlage fließen ein, auch wenn sie erst später vollständig
/// ankommen (neue Fassung). Abschaltbar über „Anlageprotokoll nach dem Anlegen erzeugen“ (Vorgabe an).
/// </summary>
public sealed class CreationProtocolTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private int _logins;

    /// <summary>Nach längerer Zeit (Zugangstoken laufen nach zehn Minuten ab) neu anmelden.</summary>
    private async Task SignInAgainAsync()
    {
        _admin.Dispose();
        _admin = await _factory.CreateClientAsAsync($"chefin{++_logins}", StandardRoles.AdministratorId);
    }

    private CreationProtocolJob Job => _factory.Services.GetRequiredService<CreationProtocolJob>();

    private static object Project(Guid[]? photos = null) => new
    {
        floors = "KG, EG", desiredDate = "2027-04-12", buildingAccess = "Schlüssel beim Bauherrn", mixingSite = "Einfahrt rechts neben der Garage",
        mixingSitePhotoIds = photos, semiTrailerAccess = true, waterOnSite = true, waterOnSiteLocation = "Außenhahn", powerOnSite = true,
        residualSand = "container", totalArea = 142.5m,
    };

    private async Task<BauakteDetail> CreateAsync(string title, object? project = null)
    {
        using var response = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
        {
            id = Guid.CreateVersion7(), title, street = "Am Anger 7", postalCode = "84028", city = "Landshut", project = project ?? Project(),
        }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
    }

    private async Task<List<FileResponse>> ProtocolsAsync(Guid bauakte) =>
        [.. (await _admin.GetFromJsonAsync<List<FileResponse>>($"/api/v1/bauakten/{bauakte}/files", TestJson.Options, Ct))!
            .Where(f => f.OriginalName.StartsWith("Anlageprotokoll", StringComparison.Ordinal))];

    private async Task<byte[]> DownloadAsync(Guid file) =>
        await _admin.GetByteArrayAsync(new Uri($"/api/v1/files/{file}/content", UriKind.Relative), Ct);

    /// <summary>Wartezeit nach dem Anlegen abwarten und den Hintergrunddienst einmal laufen lassen.</summary>
    private async Task<int> AfterAsync(TimeSpan wait)
    {
        _factory.Clock.Advance(wait);
        return await Job.RunOnceAsync(Ct);
    }

    private async Task<Guid> AnnouncePhotoAsync(Guid bauakte, byte[] jpeg)
    {
        var id = Guid.CreateVersion7();
        using var announce = await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id, bauakteId = bauakte, kind = "photo", originalName = "mischplatz.jpg", contentType = "image/jpeg", sizeBytes = (long)jpeg.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(jpeg)), capturedAt = DateTimeOffset.UtcNow, caption = "Mischplatz",
        }, Ct);
        announce.StatusCode.ShouldBe(HttpStatusCode.Created);
        return id;
    }

    private async Task UploadAsync(Guid file, byte[] jpeg)
    {
        using var body = new ByteArrayContent(jpeg);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        (await _admin.PutAsync(new Uri($"/api/v1/files/{file}/content", UriKind.Relative), body, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static byte[] Jpeg(double shade)
    {
        using var image = (Image.Black(800, 600, bands: 3) + new[] { shade, 110.0, 90.0 }).Cast(Enums.BandFormat.Uchar);
        return image.JpegsaveBuffer(q: 80);
    }

    private async Task SetProjectAsync(Guid bauakte, object project)
    {
        var current = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{bauakte}", TestJson.Options, Ct))!;
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{bauakte}")
        {
            Content = JsonContent.Create(new
            {
                title = current.Title, status = current.Status.ToString(), street = current.Street, postalCode = current.PostalCode, city = current.City,
                customerId = current.CustomerId, description = current.Description, siteNotes = current.SiteNotes, project,
            }),
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{current.Version}\""));
        using var put = await _admin.SendAsync(request, Ct);
        put.StatusCode.ShouldBe(HttpStatusCode.OK, await put.Content.ReadAsStringAsync(Ct));
    }

    private static string Text(byte[] pdf) => PdfText.Flow(pdf);

    private static int Images(byte[] pdf)
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return document.GetPages().Sum(p => p.GetImages().Count());
    }

    [Fact]
    public async Task Creation_StoresAnlageprotokoll_UnderProtokolleAnlage_WithTheCapturedData()
    {
        var created = await CreateAsync("EFH Beispiel, Neubau mit Garage");
        // Erst nach der kurzen Wartezeit (Fotos zum Mischplatz der Anlage abwarten).
        (await Job.RunOnceAsync(Ct)).ShouldBe(0);
        (await ProtocolsAsync(created.Id)).ShouldBeEmpty();

        (await AfterAsync(CreationProtocolJob.Delay + TimeSpan.FromSeconds(1))).ShouldBe(1);
        var protocol = (await ProtocolsAsync(created.Id)).ShouldHaveSingleItem();
        var day = TimeZoneInfo.ConvertTime(created.CreatedAt, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        protocol.OriginalName.ShouldBe($"Anlageprotokoll {created.Number} {day}.pdf");
        protocol.Category.ShouldBe("protocol");
        protocol.Folder.ShouldBe("Anlage");
        protocol.Caption.ShouldBe("Anlageprotokoll");

        var pdf = await DownloadAsync(protocol.Id);
        PdfText.Of(pdf, "anlageprotokoll");
        var text = Text(pdf);
        foreach (var value in new[]
                 {
                     "Anlageprotokoll", created.Number!, "EFH Beispiel, Neubau mit Garage", "Angelegt als", "Am Anger 7", "84028 Landshut",
                     "Baustellenbedingungen", "Mischplatz Einfahrt rechts neben der Garage", "Zugang zum Gebäude Schlüssel beim Bauherrn",
                     "Wunschtermin 12.04.2027", "Restsand Container", "Angelegt",
                 })
        {
            text.ShouldContain(value, customMessage: $"„{value}“ fehlt im Anlageprotokoll");
        }

        // Keine Angaben, die erst später entstehen.
        text.ShouldNotContain("Offene Punkte");
        text.ShouldNotContain("Lexware Office");

        // Ein weiterer Durchlauf erzeugt nichts Neues.
        (await AfterAsync(TimeSpan.FromMinutes(5))).ShouldBe(0);
        (await ProtocolsAsync(created.Id)).Count.ShouldBe(1);
    }

    /// <summary>
    /// Reihenfolge, wie ein Estrichleger das Protokoll liest: Steckbrief, Kennwerte, direkt darunter Baustellenbedingungen, Termine, Kunde und Beteiligte,
    /// übrige Basisdaten, Bemerkungen, zuletzt die Fotos zum Mischplatz. Leere Abschnitte entfallen.
    /// </summary>
    [Fact]
    public async Task Anlageprotokoll_FollowsTheReadingOrder_KennwerteRightUnderTheSteckbrief()
    {
        var customerId = Guid.CreateVersion7();
        using (var customer = await _admin.PostAsJsonAsync("/api/v1/contacts", new
               {
                   id = customerId, kind = "company", name = "Musterbau Beispiel GmbH", street = "Hauptstraße 1", postalCode = "84028", city = "Landshut",
                   phone = "0871 111", email = "info@musterbau.example",
               }, TestJson.Options, Ct))
        {
            customer.StatusCode.ShouldBe(HttpStatusCode.Created, await customer.Content.ReadAsStringAsync(Ct));
        }

        var id = Guid.CreateVersion7();
        var project = new
        {
            objectType = "efh", floors = "EG, OG", totalArea = 168.5m, desiredDate = "2027-04-12", priority = "high",
            screedType = "ct", construction = "floating", nominalThicknessMm = 65, strengthClass = "C25-F4", underfloorHeating = true, heatingType = "water",
            insulation = "eps", insulationThicknessMm = 40,
            buildingAccess = "Schlüssel beim Bauherrn", mixingSite = "Einfahrt rechts neben der Garage", semiTrailerAccess = true, waterOnSite = true,
            waterOnSiteLocation = "Außenhahn", powerOnSite = true, powerOnSiteLocation = "Baustromverteiler", residualSand = "container",
        };
        using (var created = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
               {
                   id, title = "EFH Beispiel, Neubau mit Garage", street = "Am Anger 7", postalCode = "84028", city = "Landshut", customerId,
                   description = "Einfamilienhaus mit Einliegerwohnung.", siteNotes = "Zufahrt über die Nebenstraße.", project,
               }, TestJson.Options, Ct))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        }

        (await _admin.PutAsJsonAsync($"/api/v1/bauakten/{id}/parties/{Guid.CreateVersion7()}", new
        {
            role = "architect", name = "Architekturbüro Beispiel", phone = "0871 555", email = "planung@example.org",
        }, TestJson.Options, Ct)).EnsureSuccessStatusCode();
        var jpeg = Jpeg(120);
        var photo = await AnnouncePhotoAsync(id, jpeg);
        await UploadAsync(photo, jpeg);
        await SetProjectAsync(id, new
        {
            project.objectType, project.floors, project.totalArea, project.desiredDate, project.priority, project.screedType, project.construction,
            project.nominalThicknessMm, project.strengthClass, project.underfloorHeating, project.heatingType, project.insulation, project.insulationThicknessMm,
            project.buildingAccess, project.mixingSite, project.semiTrailerAccess, project.waterOnSite, project.waterOnSiteLocation, project.powerOnSite,
            project.powerOnSiteLocation, project.residualSand, mixingSitePhotoIds = new[] { photo },
        });

        (await AfterAsync(CreationProtocolJob.Delay + TimeSpan.FromSeconds(1))).ShouldBe(1);
        var pdf = await DownloadAsync((await ProtocolsAsync(id)).ShouldHaveSingleItem().Id);
        PdfText.Of(pdf, "anlageprotokoll-voll");
        var text = Text(pdf);

        // Reihenfolge der Abschnitte
        string[] order =
        [
            "Steckbrief Angelegt als", "Kennwerte Estrich Estrichart Zementestrich (CT)", "Baustellenbedingungen", "Termine Wunschtermin 12.04.2027",
            "Kunde Kundennummer", "Beteiligte und Kontakte", "Bemerkungen", "Fotos zum Mischplatz",
        ];
        var at = order.Select(o => text.IndexOf(o, StringComparison.Ordinal)).ToList();
        for (var i = 0; i < order.Length; i++)
        {
            at[i].ShouldBeGreaterThanOrEqualTo(0, $"„{order[i]}“ fehlt im Anlageprotokoll");
            if (i > 0)
            {
                at[i].ShouldBeGreaterThan(at[i - 1], $"„{order[i]}“ sollte nach „{order[i - 1]}“ stehen");
            }
        }

        foreach (var value in new[]
                 {
                     "Kunde Musterbau Beispiel GmbH", "Angelegt", "Nenndicke 65 mm", "Gesamtfläche 168,5 m²", "Fußbodenheizung ja",
                     "Estrichart Zementestrich (CT) Festigkeitsklasse C25-F4 Nenndicke 65 mm Konstruktion Schwimmend",
                     "Dämmdicke 40 mm Fußbodenheizung ja", "Gesamtfläche 168,5 m² Baustellenbedingungen", "Zuständig nicht zugewiesen Team Max Huber Objektart Einfamilienhaus Geschosse EG, OG Priorität Hoch Kennwerte",
                     "Dämmung EPS (Polystyrol)", "Mischplatz Einfahrt rechts neben der Garage", "Hinweise und Zugang Zufahrt über die Nebenstraße.",
                     "Beschreibung Einfamilienhaus mit Einliegerwohnung.",
                 })
        {
            text.ShouldContain(value, customMessage: $"„{value}“ fehlt im Anlageprotokoll");
        }

        // Keine Dopplungen: Angaben zum Bauvorhaben im Steckbrief, die Anlage nur im Kopf.
        PdfText.Duplicates(pdf).ShouldBeEmpty();
        text.ShouldNotContain("Bauvorhaben Team");
        text.ShouldNotContain("Protokoll erstellt");
        text.ShouldNotContain("Ausgleich Bodenplatte", customMessage: "Ohne Eintrag entfällt der Ausgleich, er ist die Ausnahme.");
        System.Text.RegularExpressions.Regex.Count(text, "Angelegt am").ShouldBe(1);

        // Angaben zum Estrich nur einmal, im Abschnitt „Estrich“ der Kennwerte.
        foreach (var once in new[] { "Zementestrich (CT)", "Festigkeitsklasse", "Nenndicke", "Schwimmend", "Dämmdicke", "Fußbodenheizung ja", "Gesamtfläche" })
        {
            System.Text.RegularExpressions.Regex.Count(text, System.Text.RegularExpressions.Regex.Escape(once)).ShouldBe(1, once);
        }

        // Kennwerte stehen auf Seite 1 direkt unter dem Steckbrief; die Fotos bilden den Schluss.
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        string.Join(' ', document.GetPage(1).GetWords().Select(w => w.Text)).ShouldContain("Kennwerte");
        text.LastIndexOf("Fotos zum Mischplatz", StringComparison.Ordinal).ShouldBeGreaterThan(text.IndexOf("Bemerkungen", StringComparison.Ordinal));
        text.ShouldNotContain("Erfassung");
        Images(pdf).ShouldBeGreaterThan(0);

        // ERP-Formularstil wie das Bauakte-PDF: Belegkopf mit Titel und Seitenzahl, darunter Nummer und Bezeichnung groß mit
        // „Angelegt am … von …“, durchgehend Liberation Sans.
        text.ShouldContain("Anlageprotokoll Seite 1 von");
        text.ShouldContain("EFH Beispiel, Neubau mit Garage Angelegt am ");
        // Rechts in der Bauvorhaben-Zeile der Strichcode mit der Bauvorhaben-Nr. (Klartext darunter).
        text.ShouldMatch(@" von Max Huber (\S+ )?Angaben, die bei der Anlage der Bauakte erfasst wurden\.");
        document.GetPages().SelectMany(p => p.Letters).ShouldAllBe(l => (l.FontName ?? string.Empty).Contains("Liberation Sans", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SettingOff_NoAnlageprotokoll()
    {
        var settings = (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        settings["settings"]!["bauakte"]!["creationProtocol"]!.GetValue<bool>().ShouldBeTrue("Vorgabe: an");
        await SaveCreationProtocolAsync(false);
        try
        {
            var created = await CreateAsync("Garage ohne Protokoll");
            (await AfterAsync(CreationProtocolJob.Delay + TimeSpan.FromSeconds(1))).ShouldBe(0);
            (await ProtocolsAsync(created.Id)).ShouldBeEmpty();
        }
        finally
        {
            await SaveCreationProtocolAsync(true);
        }

        // Nach dem Anlegen ausgeschaltet: Die vorgemerkte Erzeugung entfällt.
        var later = await CreateAsync("Halle, Ausschalten nach dem Anlegen");
        await SaveCreationProtocolAsync(false);
        try
        {
            (await AfterAsync(CreationProtocolJob.Delay + TimeSpan.FromSeconds(1))).ShouldBe(0);
            (await ProtocolsAsync(later.Id)).ShouldBeEmpty();
        }
        finally
        {
            await SaveCreationProtocolAsync(true);
        }
    }

    private async Task SaveCreationProtocolAsync(bool on)
    {
        var current = (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        var settings = current["settings"]!.AsObject();
        settings["bauakte"]!["creationProtocol"] = on;
        using var saved = await _admin.PutAsJsonAsync("/api/v1/settings",
            new JsonObject { ["settings"] = settings.DeepClone(), ["version"] = current["version"]!.DeepClone() }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task MixingSitePhotos_UploadedRightAfterCreation_AreInTheFirstVersion()
    {
        var created = await CreateAsync("EFH Mischplatz sofort");
        var jpeg = Jpeg(120);
        var photo = await AnnouncePhotoAsync(created.Id, jpeg);
        await UploadAsync(photo, jpeg);
        await SetProjectAsync(created.Id, Project([photo]));

        (await AfterAsync(CreationProtocolJob.Delay + TimeSpan.FromSeconds(1))).ShouldBe(1);
        var pdf = await DownloadAsync((await ProtocolsAsync(created.Id)).ShouldHaveSingleItem().Id);
        PdfText.Of(pdf, "anlageprotokoll-mischplatz");
        Text(pdf).ShouldContain("Fotos zum Mischplatz");
        Images(pdf).ShouldBeGreaterThan(0);

        // Nichts nachgereicht: keine neue Fassung.
        (await AfterAsync(TimeSpan.FromMinutes(2))).ShouldBe(0);
        (await AfterAsync(TimeSpan.FromMinutes(2))).ShouldBe(0);
        (await ProtocolsAsync(created.Id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task OfflineCreation_PhotosArriveLater_NewVersionWithThePhotos()
    {
        using var site = await _factory.CreateClientAsAsync("baustelle", TestRoles.FieldLeadId);
        var id = Guid.CreateVersion7();
        var jpeg = Jpeg(140);
        var photo = Guid.CreateVersion7();
        // Offline angelegt: Anlage, Ankündigung des Fotos und Vermerk im Mischplatz kommen gemeinsam, der Inhalt des Fotos erst später.
        var results = await site.PushAsync(
            SyncClient.Op("bauakte.create", id, new { title = "Offline angelegt, Doppelhaushälfte", street = "Feldweg 2", postalCode = "84028", city = "Landshut", project = Project() }),
            SyncClient.Op("file.announce", photo, new
            {
                bauakteId = id, kind = "photo", originalName = "mischplatz.jpg", contentType = "image/jpeg", sizeBytes = (long)jpeg.Length,
                sha256 = Convert.ToHexStringLower(SHA256.HashData(jpeg)), capturedAt = DateTimeOffset.UtcNow, caption = "Mischplatz",
            }));
        results.Results.ShouldAllBe(r => r.Status == SyncOperationStatus.Applied, string.Join("; ", results.Results.Select(r => $"{r.Code} {r.Message}")));
        await SetProjectAsync(id, Project([photo]));

        (await AfterAsync(CreationProtocolJob.Delay + TimeSpan.FromSeconds(1))).ShouldBe(1);
        var first = (await ProtocolsAsync(id)).ShouldHaveSingleItem();
        Images(await DownloadAsync(first.Id)).ShouldBe(0, "Foto noch nicht übertragen");

        // Das Foto kommt deutlich später an: neue Fassung derselben Datei (kurze Wartezeit für weitere Fotos).
        _factory.Clock.Advance(TimeSpan.FromMinutes(50));
        await SignInAgainAsync();
        using var device = _factory.CreateClient().WithToken((await _factory.CreateClient().LoginOkAsync("baustelle")).AccessToken);
        using (var body = new ByteArrayContent(jpeg))
        {
            body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            (await device.PutAsync(new Uri($"/api/v1/files/{photo}/content", UriKind.Relative), body, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await Job.RunOnceAsync(Ct)).ShouldBe(0);
        (await AfterAsync(CreationProtocolJob.PhotoDelay + TimeSpan.FromSeconds(1))).ShouldBe(1);
        var versions = await ProtocolsAsync(id);
        versions.Count.ShouldBe(2);
        var latest = versions.Single(v => v.PreviousVersionId == first.Id);
        latest.OriginalName.ShouldBe(first.OriginalName);
        var pdf = await DownloadAsync(latest.Id);
        PdfText.Of(pdf, "anlageprotokoll-nachgereicht");
        Text(pdf).ShouldContain("Fotos zum Mischplatz");
        Images(pdf).ShouldBeGreaterThan(0);

        // Danach keine weitere Fassung.
        (await AfterAsync(TimeSpan.FromMinutes(5))).ShouldBe(0);

        // Ein Foto, das erst Stunden nach der Anlage zum Mischplatz hinzukommt, gehört nicht zur Anlage: keine neue Fassung.
        _factory.Clock.Advance(TimeSpan.FromHours(2));
        await SignInAgainAsync();
        var late = Jpeg(60);
        var latePhoto = await AnnouncePhotoAsync(id, late);
        await UploadAsync(latePhoto, late);
        await SetProjectAsync(id, Project([photo, latePhoto]));
        (await AfterAsync(TimeSpan.FromMinutes(5))).ShouldBe(0);
        (await ProtocolsAsync(id)).Count.ShouldBe(2);
    }
}
