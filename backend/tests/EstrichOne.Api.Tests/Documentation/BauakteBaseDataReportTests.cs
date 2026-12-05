using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Lexware;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Sync;
using EstrichOne.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Kundenwunsch „In der Bauakte-PDF müssen alle Basisdaten stehen“: Block „Basisdaten“ direkt nach dem Kopf mit allen Stammdaten, die der
/// Benutzer sehen darf. Geprüft per Textauslesung (PdfPig); mit ESTRICHONE_PDF_SAMPLES werden die Berichte zur Sichtprüfung abgelegt.
/// </summary>
public sealed class BauakteBaseDataReportTests(PostgresFixture postgres) : IAsyncLifetime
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

    [Fact]
    public async Task FullBauakte_ShowsEveryBaseDataField_OnTheFirstPage()
    {
        (await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["lexware"] = true } }, Ct)).EnsureSuccessStatusCode();

        // Eigene Felder im Formular „Basisdaten“
        var schema = (await _admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct))!;
        var groups = schema.Groups.Append(new FormSchemaGroup("zusatz", "Zusatzangaben",
        [
            new FormSchemaField("kranstellplatz", "Kranstellplatz", "text"),
            new FormSchemaField("silozufahrt", "Silozufahrt frei", "boolean"),
            new FormSchemaField("lieferhinweis", "Lieferhinweis", "textarea"),
        ])).ToList();
        (await _admin.PutAsJsonAsync("/api/v1/forms/bauakte", new { groups }, Ct)).EnsureSuccessStatusCode();

        // Kunde mit Nummern, Adressen und Ansprechpartner
        var customerId = Guid.CreateVersion7();
        using (var customer = await _admin.PostAsJsonAsync("/api/v1/contacts", new
               {
                   id = customerId, kind = "company", name = "Bauträger Beispiel GmbH", street = "Hauptstraße 1", postalCode = "84028", city = "Landshut",
                   phone = "0871 111", email = "info@bautraeger.example",
                   phones = new[] { new { kind = "landline", number = "0871 111", label = (string?)null }, new { kind = "mobile", number = "0170 222", label = (string?)"Bauleitung" } },
                   emails = new[] { new { address = "info@bautraeger.example", label = (string?)null }, new { address = "rechnung@bautraeger.example", label = (string?)"Rechnungen" } },
                   billingAddress = new { name = "Buchhaltung", street = "Postfach 12", postalCode = "84001", city = "Landshut" },
                   deliveryAddress = new { name = "Lager Nord", street = "Industriestraße 9", postalCode = "84030", city = "Ergolding" },
               }, TestJson.Options, Ct))
        {
            customer.StatusCode.ShouldBe(HttpStatusCode.Created, await customer.Content.ReadAsStringAsync(Ct));
        }

        (await _admin.PutAsJsonAsync($"/api/v1/contacts/{customerId}/persons/{Guid.CreateVersion7()}",
            new { name = "Petra Muster", function = "Einkauf", phone = "0871 333", email = "einkauf@bautraeger.example" }, Ct)).EnsureSuccessStatusCode();
        var contact = await _admin.GetFromJsonAsync<System.Text.Json.Nodes.JsonObject>($"/api/v1/contacts/{customerId}", Ct);
        var customerNumber = contact!["customerNumber"]!.GetValue<string>();

        // Bauakte mit allen Feldern
        var today = DateOnly.FromDateTime(_factory.Clock.GetUtcNow().UtcDateTime);
        var id = Guid.CreateVersion7();
        using (var created = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
               {
                   id, title = "MFH Am Sonnenhang", street = "Sonnenhang 7", postalCode = "84036", city = "Kumhausen", latitude = 48.53726, longitude = 12.15184,
                   description = "Drei Wohneinheiten, Estrich in allen Geschossen.", customerId, siteNotes = "Zufahrt über Feldweg, Schlüssel beim Nachbarn.",
                   plannedStart = today.AddDays(2), plannedEnd = today.AddDays(9),
                   project = new
                   {
                       objectType = "mfh", totalArea = 412.5m, screedType = "ct", construction = "floating", nominalThicknessMm = 65, strengthClass = "C25-F4",
                       underfloorHeating = true, heatingType = "water", insulation = "eps", insulationThicknessMm = 40, floors = "EG, OG, DG", priority = "high",
                       waterOnSite = true, powerOnSite = false,
                       custom = new { kranstellplatz = "vor Haus 2", silozufahrt = true, lieferhinweis = "Anlieferung nur vormittags", altfeld = "aus Altbestand" },
                   },
               }, TestJson.Options, Ct))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        }

        var bauakte = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;
        using (var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{id}")
               {
                   Content = JsonContent.Create(new
                   {
                       title = bauakte.Title, status = bauakte.Status.ToString(), street = bauakte.Street, postalCode = bauakte.PostalCode, city = bauakte.City,
                       latitude = bauakte.Latitude, longitude = bauakte.Longitude, description = bauakte.Description, customerId,
                       responsibleUserId = bauakte.ResponsibleUserId, plannedStart = bauakte.PlannedStart, plannedEnd = bauakte.PlannedEnd,
                       siteContactName = "Polier Schmid", siteContactPhone = "0171 444", siteContactEmail = "polier@example.org", siteNotes = bauakte.SiteNotes,
                       project = bauakte.Project,
                   }),
               })
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{bauakte.Version}\""));
            using var updated = await _admin.SendAsync(request, Ct);
            updated.StatusCode.ShouldBe(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync(Ct));
        }

        // Bauabschnitt, Räume, Beteiligte
        var house = Guid.CreateVersion7();
        (await _admin.PutAsJsonAsync($"/api/v1/bauakten/{id}/sections/{house}", new { id = house, name = "Haus 2" }, Ct)).EnsureSuccessStatusCode();
        var types = (await _admin.GetFromJsonAsync<List<ScreedTypeResponse>>("/api/v1/screed-types", TestJson.Options, Ct))!;
        var cement = types.First(t => t.Binder == ScreedBinder.Cement);
        foreach (var (name, floor, area, thickness, insulation, heated) in new[] { ("Wohnen", "EG", 40m, 65, 40, true), ("Keller", "KG", 25.5m, 50, 20, false) })
        {
            var room = Guid.CreateVersion7();
            (await _admin.PutAsJsonAsync($"/api/v1/bauakten/{id}/rooms/{room}", new
            {
                id = room, sectionId = house, name, floor, areaSquareMeters = area, screedTypeId = cement.Id, thicknessMillimeters = thickness,
                insulationMillimeters = insulation, underfloorHeating = heated, status = "planned",
            }, Ct)).EnsureSuccessStatusCode();
        }

        (await _admin.PutAsJsonAsync($"/api/v1/bauakten/{id}/parties/{Guid.CreateVersion7()}", new
        {
            role = "architect", name = "Architekturbüro Linde", company = "Linde Planung", phone = "0871 555", email = "linde@example.org",
            street = "Ringstraße 3", postalCode = "84034", city = "Landshut", note = "nur dienstags erreichbar",
        }, TestJson.Options, Ct)).EnsureSuccessStatusCode();
        (await _admin.PutAsJsonAsync($"/api/v1/bauakten/{id}/parties/{Guid.CreateVersion7()}", new
        {
            role = "siteManager", name = "Bauleiter Groß", mobile = "0160 666", isPrimary = true,
        }, TestJson.Options, Ct)).EnsureSuccessStatusCode();

        // Einsatzplanung mit Kolonne
        var crewId = Guid.CreateVersion7();
        (await _admin.PutAsJsonAsync($"/api/v1/planning/crews/{crewId}", new { name = "Kolonne Süd", memberUserIds = Array.Empty<Guid>() }, Ct)).EnsureSuccessStatusCode();
        foreach (var (day, activity) in new[] { (today.AddDays(-2), "Aufmaß"), (today.AddDays(3), "Estrich einbringen EG") })
        {
            using var saved = await _admin.PutAsJsonAsync($"/api/v1/planning/assignments/{Guid.CreateVersion7()}",
                new { bauakteId = id, day = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), startTime = "07:30:00", activity, crewId }, Ct);
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        }

        // Prüfungen: Erstbegehung und CM-Messung (belegreif)
        (await _admin.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
        {
            bauakteId = id, kind = "initialInspection", checks = new Dictionary<string, string> { ["substrate"] = "ok" },
        }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        (await _admin.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
        {
            bauakteId = id, kind = "cmMeasurement", location = "Wohnen EG", binder = "calciumSulfate", heated = false, thicknessMm = 65, measuredCmPercent = 0.4,
        }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);

        // Lexware Office: verknüpfter Kontakt und zugeordnete Belege (in EstrichONE gespeichert)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            db.Add(new LexwareContactLink
            {
                ContactId = customerId, LexwareContactId = Guid.NewGuid().ToString(), LexwareName = "Bauträger Beispiel GmbH", LexwareNumber = "10042",
                Origin = LexwareLinkOrigin.Linked, LinkedAt = _factory.Clock.GetUtcNow(),
            });
            foreach (var (type, number) in new[] { ("quotation", "AN-1001"), ("orderconfirmation", "AB-2002"), ("invoice", "RE-3003") })
            {
                db.Add(new LexwareVoucherLink
                {
                    Id = Guid.CreateVersion7(), BauakteId = id, LexwareId = Guid.NewGuid().ToString(), VoucherType = type, Number = number, Status = "open",
                    GrossAmount = 3570m, NetAmount = 3000m, Currency = "EUR", LinkedAt = _factory.Clock.GetUtcNow(),
                });
            }

            await db.SaveChangesAsync(Ct);
        }

        bauakte = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;
        var pdf = await ReportAsync(_admin, id);
        var text = Text(pdf, "bauakte-basisdaten-voll");
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var first = string.Join(' ', document.GetPage(1).GetWords().Select(w => w.Text));
        first.ShouldContain("Basisdaten");

        string[] expected =
        [
            // Bauvorhaben
            "Bauvorhaben", "Bezeichnung MFH Am Sonnenhang", "Aktennummer", bauakte.Number!, "Status", "Zuständig", "Team", "Bauabschnitte", "Haus 2",
            "Beschreibung", "Drei Wohneinheiten, Estrich in allen Geschossen.",
            // Baustelle
            "Anschrift", "Sonnenhang 7, 84036 Kumhausen", "Koordinaten", "48,53726, 12,15184", "Ansprechpartner vor Ort", "Polier Schmid",
            "Telefon vor Ort", "0171 444", "E-Mail vor Ort", "polier@example.org", "Hinweise und Zugang", "Zufahrt über Feldweg, Schlüssel beim Nachbarn.",
            // Kunde
            "Kunde", "Bauträger Beispiel GmbH", "Kundennummer", customerNumber, "Hauptstraße 1, 84028 Landshut", "0871 111 (Festnetz)", "0170 222 (Bauleitung)",
            "info@bautraeger.example", "rechnung@bautraeger.example (Rechnungen)", "Rechnungsanschrift", "Buchhaltung, Postfach 12, 84001 Landshut",
            "Lieferanschrift", "Lager Nord, Industriestraße 9, 84030 Ergolding", "Ansprechpartner beim Kunden",
            "Petra Muster, Einkauf, 0871 333, einkauf@bautraeger.example",
            // Beteiligte
            "Beteiligte und Kontakte", "Architekt", "Architekturbüro Linde, Linde Planung", "Ringstraße 3, 84034 Landshut", "0871 555", "linde@example.org",
            "nur dienstags erreichbar", "Bauleiter (Hauptkontakt)", "Bauleiter Groß", "0160 666",
            // Termine
            "Termine", "Ausführung ab", today.AddDays(2).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture), "Ausführung bis", today.AddDays(9).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture),
            "Nächster Einsatz", today.AddDays(3).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture), "07:30 Uhr, Estrich einbringen EG", "Kolonne", "Kolonne Süd",
            "Einsätze", "2 insgesamt, 1 erledigt, 1 geplant", "Erstbegehung", "durchgeführt am", "Belegreif", "CM-Messung 0,4 CM-%",
            // Räume in Summe
            "Räume und Flächen (Summe)", "Fläche der Räume 65,50 m² in 2 Räumen", "Geschosse (Räume) EG, KG", "Estrichart je Fläche",
            "Estrichdicke (Räume) 50 bis 65 mm", "Dämmdicke (Räume) 20 bis 40 mm", "Heizestrich (Räume) 40,00 m² in 1 Raum", "Stand der Räume 2 geplant",
            // Kennwerte laut Formular
            "Objektart", "Mehrfamilienhaus", "Gesamtfläche", "412,5 m²", "Priorität", "Hoch", "EG, OG, DG", "Zementestrich (CT)", "Konstruktion", "Schwimmend",
            "Nenndicke", "65 mm", "Festigkeitsklasse", "C25-F4", "Fußbodenheizung", "Art der Heizung", "Warmwasser-Fußbodenheizung", "EPS (Polystyrol)",
            "Dämmdicke", "40 mm", "Wasser vor Ort", "Strom vor Ort",
            // Eigene Felder
            "Zusatzangaben", "Kranstellplatz", "vor Haus 2", "Silozufahrt frei", "Lieferhinweis", "Anlieferung nur vormittags", "Weitere Angaben", "altfeld",
            "aus Altbestand",
            // Lexware Office (nur Nummern)
            "Lexware Office", "Kontakt in Lexware", "Kundennummer 10042", "Angebote", "AN-1001", "Auftragsbestätigungen", "AB-2002", "Rechnungen", "RE-3003",
            // Erfassung
            "Erfassung", "Angelegt", "Zuletzt geändert", "Inhalt des Berichts",
        ];
        foreach (var value in expected)
        {
            text.ShouldContain(value, customMessage: $"„{value}“ fehlt im Bauakte-PDF");
        }

        // Keine Beträge aus Lexware Office
        text.ShouldNotContain("3.570");
        text.ShouldNotContain("3.000,00");
        // Die bisherigen Inhalte folgen
        text.ShouldContain("Räume und Flächen");
        text.ShouldContain("Prüfungen");
        text.ShouldContain("CM-Messungen (Belegreife)");

        // Ohne Recht „Rechnungen sehen“ (Baustelle) kein Block Lexware Office, Einsatzplanung bleibt
        using var site = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
        var siteText = Text(await ReportAsync(site, id));
        siteText.ShouldNotContain("Lexware Office");
        siteText.ShouldNotContain("AN-1001");
        siteText.ShouldContain("Kolonne Süd");

        // Modul Lexware aus: auch für die Chefin nicht
        (await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["lexware"] = false, ["planning"] = false, ["machines"] = false, ["fuel"] = false } }, Ct))
            .EnsureSuccessStatusCode();
        var off = Text(await ReportAsync(_admin, id));
        off.ShouldNotContain("Lexware Office");
        off.ShouldNotContain("Kolonne Süd");
        off.ShouldContain("Polier Schmid");
    }

    [Fact]
    public async Task AlmostEmptyBauakte_ShowsOnlyWhatMatters_AndMarksImportantGaps()
    {
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id, title = "Anfrage Garage" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var pdf = await ReportAsync(_admin, id);
        var text = Text(pdf, "bauakte-basisdaten-leer");
        foreach (var value in new[]
                 {
                     "Basisdaten", "Anfrage Garage", "Aktennummer", "Status", "Anschrift nicht erfasst", "Ansprechpartner vor Ort nicht erfasst",
                     "Kunde nicht erfasst", "Nächster Einsatz nicht eingeplant", "Erstbegehung erforderlich, noch nicht durchgeführt", "Angelegt", "Inhalt des Berichts",
                 })
        {
            text.ShouldContain(value, customMessage: $"„{value}“ fehlt im Bauakte-PDF");
        }

        // Leere Angaben entfallen
        foreach (var absent in new[] { "Koordinaten", "Telefon vor Ort", "Beschreibung", "Hinweise und Zugang", "Beteiligte und Kontakte", "Kolonne",
                     "Belegreif", "Räume und Flächen (Summe)", "Objektart", "Lexware Office", "Bauabschnitte" })
        {
            text.ShouldNotContain(absent, customMessage: $"„{absent}“ sollte bei leerer Bauakte fehlen");
        }

        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(2); // Basisdaten auf Seite 1, danach die bisherigen Inhalte
    }

    /// <summary>
    /// Text in Reihenfolge des Inhalts (Bezeichnung, dann Wert, Zelle für Zelle), Leerraum zusammengefasst: So steht im zweispaltigen Block
    /// jeder Wert direkt hinter seiner Bezeichnung.
    /// </summary>
    private static string Text(byte[] pdf, string? sample = null)
    {
        _ = PdfText.Of(pdf, sample);
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var text = string.Join(' ', document.GetPages().Select(p => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(p)));
        return System.Text.RegularExpressions.Regex.Replace(text.Replace("\u00AD", string.Empty, StringComparison.Ordinal), @"\s+", " ");
    }

    private static async Task<byte[]> ReportAsync(HttpClient client, Guid bauakte)
    {
        using var response = await client.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/report.pdf", UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsByteArrayAsync(Ct);
    }
}
