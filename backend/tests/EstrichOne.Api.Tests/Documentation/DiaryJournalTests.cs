using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetVips;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Bautagebuch nach VOB/B-Praxis: Wetter, Personal mit Stunden, Geräte, Leistungen, Materialeingang, Behinderungen, eigene Felder aus dem
/// Formular „Bautagebuch“ (Stammdaten), Unterschrift; Bericht und Behinderungsprotokoll als PDF.
/// </summary>
public sealed class DiaryJournalTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static SyncOperationResult Single(PushResponse response) => response.Results.ShouldHaveSingleItem();

    private static async Task<Guid> CreateBauakteAsync(HttpClient client)
    {
        var id = Guid.CreateVersion7();
        (await client.PostAsJsonAsync("/api/v1/bauakten", new { id, title = "EFH Sonnenhang, Heizestrich", city = "Landshut", street = "Am Sonnenhang 4", postalCode = "84028" }, Ct))
            .EnsureSuccessStatusCode();
        return id;
    }

    private static readonly double[] Ink = [20.0, 40.0, 120.0];
    private static readonly string[] Equipment = ["Estrichpumpe P 715", "Sprinter M-EO 220", "Estrichpumpe P 715"];
    private static readonly string[] ValueKeys = ["estrichTemperatur", "raumluftfeuchte", "fensterEingebaut"];

    private static string SignaturePng()
    {
        using var image = (Image.Black(320, 90, bands: 3) + new[] { 255.0, 255.0, 255.0 }).Cast(Enums.BandFormat.Uchar);
        using var signed = image.Mutate(m =>
        {
            for (var x = 20; x < 300; x += 2)
            {
                var y = 45 + (int)(18 * Math.Sin(x / 14.0));
                m.DrawRect(Ink, x, y, 3, 3, fill: true);
            }
        });
        return Convert.ToBase64String(signed.PngsaveBuffer());
    }

    [Fact]
    public async Task Diary_KeepsJournal_CustomValuesAndSignature_AndPrintsReport()
    {
        using var site = await _factory.CreateClientAsAsync("baustelle", TestRoles.FieldLeadId);
        var bauakte = await CreateBauakteAsync(site);
        var entry = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var created = Single(await site.PushAsync(SyncClient.Op("diary.create", entry, new
        {
            bauakteId = bauakte, day = "2026-12-08", text = "Heizestrich im EG eingebracht, Randdämmstreifen im Bad nachgesetzt.",
            weather = "cloudy", temperatureCelsius = 3, temperatureNoonCelsius = 7, precipitation = "light", wind = "strong",
            startTime = "07:00:00", endTime = "15:30:00", crew = "Kolonne Nord",
            staff = new object[]
            {
                new { userId, name = "Max Huber", hours = 8, role = "Vorarbeiter" },
                new { name = "Tobias Brandl", hours = 7.5, role = "Estrichleger" },
                new { name = "  ", hours = 3 },
            },
            equipment = Equipment,
            work = new object[]
            {
                new { room = "Wohnen EG", areaSquareMeters = 42.5, screedType = "CT-C25-F4", thicknessMm = 65 },
                new { room = "Bad EG", areaSquareMeters = 8.25, screedType = "CT-C25-F4", thicknessMm = 65, note = "Gefälle zum Ablauf" },
            },
            deliveries = new object[] { new { material = "Zement CEM II 32,5", quantity = 2.5, unit = "t", supplier = "Baustoff Brandl", deliveryNote = "LS 44817" } },
            hindrances = "Fenster im OG noch offen, Zugluft im Treppenhaus.", hindranceNotice = true,
            concerns = "Randdämmstreifen im Bad zu niedrig gesetzt (Vorgewerk).",
            instructions = "Bauherr ordnet zusätzlichen Gefälleestrich im Bad an.", visitors = "Architektin Frau Lenz, 10:30 Uhr",
            values = new { estrichTemperatur = 12.5, raumluftfeuchte = 68, fensterEingebaut = false, leer = "" },
            signature = new { png = SignaturePng(), name = "Max Huber" },
        })));
        created.Status.ShouldBe(SyncOperationStatus.Applied, created.Message);

        var item = (await site.GetFromJsonAsync<List<DiaryEntryDto>>($"/api/v1/bauakten/{bauakte}/diary", TestJson.Options, Ct))!.ShouldHaveSingleItem();
        item.Staff!.Count.ShouldBe(2);
        item.Staff[1].Hours.ShouldBe(7.5m);
        item.Equipment!.Count.ShouldBe(2);
        item.Work!.Sum(w => w.AreaSquareMeters).ShouldBe(50.75m);
        item.Precipitation.ShouldBe(DiaryPrecipitation.Light);
        item.HindranceNotice.ShouldBeTrue();
        item.HasSignature.ShouldBeTrue();
        item.SignedByName.ShouldBe("Max Huber");
        item.Values!.Keys.ShouldBe(ValueKeys, ignoreOrder: true);

        // Unterschrift als Bild für die Detailansicht der Apps; ohne Unterschrift bzw. fremde Bauakte: nicht gefunden.
        using (var signature = await site.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/diary/{entry}/signature.png", UriKind.Relative), Ct))
        {
            signature.StatusCode.ShouldBe(HttpStatusCode.OK);
            signature.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
            (await signature.Content.ReadAsByteArrayAsync(Ct)).Take(4).ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47 });
        }

        var other = await CreateBauakteAsync(site);
        (await site.GetAsync(new Uri($"/api/v1/bauakten/{other}/diary/{entry}/signature.png", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Teiländerung: nur Personal und eigene Werte, der Rest bleibt.
        Single(await site.PushAsync(SyncClient.Op("diary.update", entry, new
        {
            changes = new { staff = new[] { new { name = "Max Huber", hours = 9 } }, values = new { raumluftfeuchte = 65 } }, @base = new { },
        }))).Status.ShouldBe(SyncOperationStatus.Applied);
        item = (await site.GetFromJsonAsync<List<DiaryEntryDto>>($"/api/v1/bauakten/{bauakte}/diary", TestJson.Options, Ct))!.Single();
        item.Staff!.ShouldHaveSingleItem().Hours.ShouldBe(9m);
        item.Work!.Count.ShouldBe(2);
        item.Values!.Keys.ShouldBe(["raumluftfeuchte"]);
        item.HasSignature.ShouldBeTrue();

        using var report = await site.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/diary/report.pdf?from=2026-12-08&to=2026-12-08&store=true", UriKind.Relative), Ct);
        report.StatusCode.ShouldBe(HttpStatusCode.OK);
        var reportPdf = await report.Content.ReadAsByteArrayAsync(Ct);
        var text = PdfText.Of(reportPdf, "bautagebuch-tag");
        // ERP-Formularstil wie das Bauakte-PDF: durchgehend die Formularschrift Liberation Sans.
        using (var layout = UglyToad.PdfPig.PdfDocument.Open(reportPdf))
        {
            layout.GetPages().SelectMany(p => p.Letters).ShouldAllBe(l => (l.FontName ?? string.Empty).Contains("Liberation Sans", StringComparison.Ordinal));
        }

        text.ShouldContain("Bautagebuch");
        text.ShouldContain("Personal vor Ort");
        text.ShouldContain("Ausgeführte Leistungen");
        text.ShouldContain("50,75");
        text.ShouldContain("Raumluftfeuchte");
        text.ShouldContain("Behinderungsanzeige");
        text.ShouldContain("Bauleiter");
        // Wetter geringe Priorität: kompakt in einer Zeile nach dem Tagesbericht.
        text.ShouldContain("Wetter: bewölkt, morgens 3 °C, mittags 7 °C, leichter Niederschlag, starker Wind");
        text.IndexOf("Wetter: bewölkt", StringComparison.Ordinal).ShouldBeGreaterThan(text.IndexOf("Heizestrich im EG", StringComparison.Ordinal));
        // Materialeingang ebenso: kompakt vor dem Wetter, keine eigene Tabelle mehr.
        text.ShouldContain("Materialeingang: 2,50 t Zement CEM II 32,5, Baustoff Brandl, Lieferschein LS 44817");
        text.IndexOf("Materialeingang:", StringComparison.Ordinal).ShouldBeLessThan(text.IndexOf("Wetter: bewölkt", StringComparison.Ordinal));
        text.ShouldNotContain("Materialeingang und Lieferscheine");
        var files = await site.GetStringAsync($"/api/v1/bauakten/{bauakte}/files", Ct);
        files.ShouldContain("Bautagebuch");

        using var only = await site.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/diary/report.pdf?parts=staff,work", UriKind.Relative), Ct);
        var onlyText = PdfText.Of(await only.Content.ReadAsByteArrayAsync(Ct), "bautagebuch-nur-personal-leistungen");
        onlyText.ShouldContain("Personal vor Ort");
        onlyText.ShouldNotContain("LS 44817");
        onlyText.ShouldNotContain("Zugluft");
        onlyText.ShouldNotContain("bewölkt");

        using var hindrances = await site.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/diary/report.pdf?kind=behinderungen", UriKind.Relative), Ct);
        var hindranceText = PdfText.Of(await hindrances.Content.ReadAsByteArrayAsync(Ct), "behinderungsprotokoll");
        hindranceText.ShouldContain("Behinderungsprotokoll");
        hindranceText.ShouldContain("Zugluft");
        hindranceText.ShouldContain("zur Kenntnis genommen");
    }

    [Fact]
    public async Task Diary_WithoutAnyContent_IsRejected_ButStaffAloneIsEnough()
    {
        using var site = await _factory.CreateClientAsAsync("baustelle", TestRoles.FieldLeadId);
        var bauakte = await CreateBauakteAsync(site);
        var empty = Single(await site.PushAsync(SyncClient.Op("diary.create", Guid.CreateVersion7(), new { bauakteId = bauakte, day = "2026-12-09", text = " " })));
        empty.Status.ShouldBe(SyncOperationStatus.Rejected);
        Single(await site.PushAsync(SyncClient.Op("diary.create", Guid.CreateVersion7(), new
        {
            bauakteId = bauakte, day = "2026-12-09", staff = new[] { new { name = "Max Huber", hours = 8 } },
        }))).Status.ShouldBe(SyncOperationStatus.Applied);
        var tooMany = Single(await site.PushAsync(SyncClient.Op("diary.create", Guid.CreateVersion7(), new
        {
            bauakteId = bauakte, day = "2026-12-09", staff = new[] { new { name = "Max Huber", hours = 30 } },
        })));
        tooMany.Status.ShouldBe(SyncOperationStatus.Rejected);
    }

    [Fact]
    public async Task DiaryForm_InStammdaten_HidesSections_AndKeepsCustomFieldsWithObjectTypes()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct);
        var fields = schema!.Groups.SelectMany(g => g.Fields).ToList();
        fields.ShouldContain(f => f.Key == "staff" && f.Type == "section" && f.Builtin);
        fields.ShouldContain(f => f.Key == "estrichTemperatur" && f.Unit == "°C");

        var groups = schema.Groups.Select(g => g with
        {
            Fields = [.. g.Fields.Select(f => f.Key == "visitors" ? f with { Inactive = true, Type = "text", Label = "Gäste" } : f)],
        }).Append(new FormSchemaGroup("halle", "Halle",
        [
            new FormSchemaField("hallentor", "Hallentor geschlossen", "boolean", ObjectTypes: ["halle"]),
            new FormSchemaField("einbauzeit", "Einbau ab", "time"),
            new FormSchemaField("nachweis", "Foto Messung", "photo", Required: true),
        ])).ToList();
        using var saved = await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch", new { groups }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = (await saved.Content.ReadFromJsonAsync<FormSchemaResponse>(TestJson.Options, Ct))!.Groups.SelectMany(g => g.Fields).ToList();
        var visitors = body.Single(f => f.Key == "visitors");
        visitors.Inactive.ShouldBeTrue();
        visitors.Type.ShouldBe("section"); // Standardabschnitt bleibt Abschnitt
        visitors.Label.ShouldBe("Gäste");
        body.Single(f => f.Key == "hallentor").ObjectTypes.ShouldBe(["halle"]);
        body.Single(f => f.Key == "nachweis").Type.ShouldBe("photo");

        // „photo“ und „time“ gibt es nur im Bautagebuch.
        var bauakte = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct);
        using var wrong = await admin.PutAsJsonAsync("/api/v1/forms/bauakte", new
        {
            groups = bauakte!.Groups.Append(new FormSchemaGroup("x", "X", [new FormSchemaField("bild", "Bild", "photo")])).ToList(),
        }, Ct);
        wrong.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task DiaryForm_PutsDeliveriesAndWeatherLast_AndMovesThemOnlyForUnchangedOrder()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct);
        schema!.Groups[0].Key.ShouldBe(DiaryFormFields.QuickGroup);
        schema.Groups[1].Fields.Select(f => f.Key).ShouldBe(["worktime"]);
        schema.Groups.Single(g => g.Key == "einsatz").Fields.Select(f => f.Key).ShouldBe(["staff", "equipment", "work"]);
        schema.Groups.TakeLast(2).Select(g => (g.Key, g.Fields.Single().Key)).ShouldBe([("material", "deliveries"), ("wetter", "weather")]);

        // Frühere Vorgabe: Wetter oben (hier ausgeblendet und umbenannt), Materialeingang in Personal und Leistung. Beides wandert samt Einstellungen ans Ende.
        var groups = schema.Groups.Where(g => g.Key is not ("wetter" or "material" or DiaryFormFields.QuickGroup)).Select(g => g.Key switch
        {
            "tag" => g with { Label = "Tag und Wetter", Fields = [DiaryFormFields.Builtin["weather"] with { Label = "Witterung", Inactive = true }, .. g.Fields] },
            "einsatz" => g with { Fields = [.. g.Fields, DiaryFormFields.Builtin["deliveries"] with { Label = "Lieferscheine" }] },
            _ => g,
        }).ToList();
        var old = JsonSerializer.Serialize(groups, FormSchemaEndpoints.Json);
        var moved = DiaryFormFields.MoveMinorSectionsLast(old);
        moved.ShouldNotBeNull();
        var result = JsonSerializer.Deserialize<List<FormSchemaGroup>>(moved, FormSchemaEndpoints.Json)!;
        result[0].Label.ShouldBe("Arbeitstag");
        result[0].Fields.Select(f => f.Key).ShouldBe(["worktime"]);
        result.Single(g => g.Key == "einsatz").Fields.Select(f => f.Key).ShouldBe(["staff", "equipment", "work"]);
        result[^2].Fields.ShouldHaveSingleItem().Label.ShouldBe("Lieferscheine");
        var weather = result[^1].Fields.ShouldHaveSingleItem();
        (weather.Key, weather.Label, weather.Inactive).ShouldBe(("weather", "Witterung", true));
        DiaryFormFields.MoveMinorSectionsLast(moved).ShouldBeNull(); // idempotent

        // Eigene Reihenfolgen (Arbeitszeit vor Wetter, Materialeingang vor Personal) bleiben unberührt.
        var custom = groups.Select(g => g.Key is "tag" or "einsatz" ? g with { Fields = [.. g.Fields.Reverse()] } : g).ToList();
        DiaryFormFields.MoveMinorSectionsLast(JsonSerializer.Serialize(custom, FormSchemaEndpoints.Json)).ShouldBeNull();

        // Datenanpassung beim Start: gespeicherte frühere Vorgabe wird umgestellt, die Version steigt für den Abgleich der Apps.
        long version;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var stored = await db.Set<FormSchema>().SingleAsync(f => f.Key == FormSchemaKeys.Bautagebuch, Ct);
            stored.Change(old);
            await db.SaveChangesAsync(Ct);
            version = stored.Version;
            await new FormSchemaSeed(db).InitializeAsync(Ct);
        }

        var after = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct);
        after!.Groups[^1].Fields.ShouldHaveSingleItem().Label.ShouldBe("Witterung");
        after.Groups[^2].Fields.ShouldHaveSingleItem().Label.ShouldBe("Lieferscheine");
        after.Version.ShouldBeGreaterThan(version);
    }

    private static readonly string[] QuickDefaults = ["besenrein", "behinderung"];
    private static readonly string[] FourQuestions = ["besenrein", "behinderung", "fensterEingebaut", "raumluftfeuchte"];
    private static readonly string[] SectionQuestion = ["weather"];
    private static readonly string[] ChosenQuestions = ["fensterEingebaut", "besenrein"];

    [Fact]
    public async Task QuickReport_KeepsThreeTexts_AnswersAndMedia_AndPrintsThemFirst()
    {
        using var site = await _factory.CreateClientAsAsync("baustelle", TestRoles.FieldLeadId);
        var bauakte = await CreateBauakteAsync(site);
        var questions = await site.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct);
        questions!.KeyFields.ShouldBe(QuickDefaults);
        questions.Groups.SelectMany(g => g.Fields).Single(f => f.Key == "behinderungText").ShowIf.ShouldBe("behinderung");

        var entry = Guid.CreateVersion7();
        var created = Single(await site.PushAsync(SyncClient.Op("diary.create", entry, new
        {
            bauakteId = bauakte, day = "2026-12-10", text = "Heizestrich im OG eingebracht, 65 mm.",
            openTasks = "Bad OG: Randstreifen kürzen, Fenster schließen.", remarks = "Bauherr war vor Ort.",
            values = new { besenrein = true, behinderung = true, behinderungText = "Zufahrt bis 9 Uhr gesperrt" },
        })));
        created.Status.ShouldBe(SyncOperationStatus.Applied, created.Message);
        var item = (await site.GetFromJsonAsync<List<DiaryEntryDto>>($"/api/v1/bauakten/{bauakte}/diary", TestJson.Options, Ct))!.ShouldHaveSingleItem();
        item.OpenTasks.ShouldBe("Bad OG: Randstreifen kürzen, Fenster schließen.");
        item.Remarks.ShouldBe("Bauherr war vor Ort.");

        // Nur „noch zu tun“ ändern: der Rest bleibt; leer entfernt den Text.
        Single(await site.PushAsync(SyncClient.Op("diary.update", entry, new { changes = new { openTasks = "Nur noch Bad OG." }, @base = new { } })))
            .Status.ShouldBe(SyncOperationStatus.Applied);
        item = (await site.GetFromJsonAsync<List<DiaryEntryDto>>($"/api/v1/bauakten/{bauakte}/diary", TestJson.Options, Ct))!.Single();
        (item.OpenTasks, item.Remarks, item.Text).ShouldBe(("Nur noch Bad OG.", "Bauherr war vor Ort.", "Heizestrich im OG eingebracht, 65 mm."));

        // „Noch zu tun“ allein genügt für einen Eintrag.
        Single(await site.PushAsync(SyncClient.Op("diary.create", Guid.CreateVersion7(), new { bauakteId = bauakte, day = "2026-12-11", openTasks = "Abnahme vorbereiten." })))
            .Status.ShouldBe(SyncOperationStatus.Applied);

        using var report = await site.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/diary/report.pdf?from=2026-12-10&to=2026-12-10", UriKind.Relative), Ct);
        report.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = PdfText.Of(await report.Content.ReadAsByteArrayAsync(Ct), "bautagebuch-schnellbericht");
        text.ShouldContain("Was wurde gemacht?");
        text.ShouldContain("Was ist noch zu tun?");
        text.ShouldContain("Nur noch Bad OG.");
        text.ShouldContain("Sonstige Anmerkungen");
        text.ShouldContain("Kurzfragen");
        text.ShouldContain("Baustelle besenrein hinterlassen?");
        text.ShouldContain("ja: Zufahrt bis 9 Uhr gesperrt");
        text.ShouldNotContain("Baustellenwerte");
        text.IndexOf("Was ist noch zu tun?", StringComparison.Ordinal).ShouldBeGreaterThan(text.IndexOf("Was wurde gemacht?", StringComparison.Ordinal));
        text.IndexOf("Kurzfragen", StringComparison.Ordinal).ShouldBeGreaterThan(text.IndexOf("Sonstige Anmerkungen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task QuickQuestions_AtMostThree_OnlyCompactCustomFields_AndSeededOncePerTenant()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var settings = await admin.GetFromJsonAsync<BauakteKeyFieldsResponse>("/api/v1/forms/bautagebuch/key-fields", TestJson.Options, Ct);
        settings!.MaxCount.ShouldBe(3);
        settings.KeyFields.ShouldBe(QuickDefaults);
        settings.Available.Select(a => a.Key).ShouldContain("fensterEingebaut");
        settings.Available.Select(a => a.Key).ShouldNotContain("behinderungText"); // Nachfrage, keine eigene Frage
        settings.Available.Select(a => a.Key).ShouldNotContain("staff");

        using var tooMany = await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/key-fields",
            new { keyFields = FourQuestions }, Ct);
        tooMany.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var section = await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/key-fields", new { keyFields = SectionQuestion }, Ct);
        section.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var saved = await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/key-fields", new { keyFields = ChosenQuestions }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await saved.Content.ReadFromJsonAsync<BauakteKeyFieldsResponse>(TestJson.Options, Ct))!.KeyFields.ShouldBe(["fensterEingebaut", "besenrein"]);
        (await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct))!.KeyFields.ShouldBe(["fensterEingebaut", "besenrein"]);

        // Mandant mit früherem Formular ohne Kurzfragen: Vorgabe wird einmalig angelegt und gewählt; eine eigene Auswahl bleibt danach unberührt.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var stored = await db.Set<FormSchema>().SingleAsync(f => f.Key == FormSchemaKeys.Bautagebuch, Ct);
            var old = DiaryFormFields.Default().Where(g => g.Key != DiaryFormFields.QuickGroup).ToList();
            stored.Change(JsonSerializer.Serialize(old, FormSchemaEndpoints.Json));
            stored.ChangeKeyFields(null);
            await db.SaveChangesAsync(Ct);
            await new FormSchemaSeed(db).InitializeAsync(Ct);
        }

        var seeded = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct);
        seeded!.Groups[0].Fields.Select(f => f.Key).ShouldBe(["besenrein", "behinderung", "behinderungText"]);
        seeded.KeyFields.ShouldBe(QuickDefaults);
        (await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/key-fields", new { keyFields = Array.Empty<string>() }, Ct)).EnsureSuccessStatusCode();
        using (var scope = _factory.Services.CreateScope())
        {
            await new FormSchemaSeed(scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>()).InitializeAsync(Ct);
        }

        (await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct))!.KeyFields.ShouldBeEmpty();
    }
}
