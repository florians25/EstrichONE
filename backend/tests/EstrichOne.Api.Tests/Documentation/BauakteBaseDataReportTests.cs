using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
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

    private static readonly string[] ChosenKeyFields = ["priority", "objectType"];

    /// <summary>Schriftgrößen des ERP-Formularstils in Punkt.</summary>
    private static readonly double[] FormSizes = [6.5, 8.0, 9.0, 9.5, 10.0, 11.0, 12.0, 13.0, 14.0];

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
        var (id, customerNumber, today) = await SeedFullAsync();
        var bauakte = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;
        var pdf = await ReportAsync(_admin, id);
        var text = Text(pdf, "bauakte-basisdaten-voll");
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        // Steckbrief und direkt darunter die Kennwerte auf Seite 1, die Dokumentation beginnt auf einer neuen Seite.
        var first = string.Join(' ', document.GetPage(1).GetWords().Select(w => w.Text));
        first.ShouldContain("Steckbrief");
        first.ShouldContain("Kennwerte");

        // Reihenfolge wie im Anlageprotokoll: Steckbrief, Kennwerte, direkt darunter Baustellenbedingungen, Flächen, Termine, Baustelle, Kunde und Beteiligte, übrige Angaben, Bemerkungen.
        string[] order =
        [
            "Steckbrief Projektart", "Kennwerte Estrich Estrichart", "Zusatzangaben", "Baustellenbedingungen", "Flächen nach Geschoss", "Termine und Prüfungen",
            "Kunde Kundennummer",
            "Beteiligte und Kontakte", "Bemerkungen Hinweise und Zugang", "Lexware Office", "Erfassung Zuletzt geändert", "Dokumentation der Bauakte",
        ];
        for (var i = 1; i < order.Length; i++)
        {
            text.IndexOf(order[i], StringComparison.Ordinal).ShouldBeGreaterThan(text.IndexOf(order[i - 1], StringComparison.Ordinal),
                $"„{order[i]}“ sollte nach „{order[i - 1]}“ stehen");
        }
        first.ShouldContain("Polier Schmid");
        first.ShouldNotContain("Dokumentation");
        document.GetPage(document.NumberOfPages).GetWords().Select(w => w.Text).ShouldContain("Dokumentation");

        var day = (int offset) => today.AddDays(offset).ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string[] expected =
        [
            // Belegkopf im Formularstil: Erstellung, Dokumenttitel, Seite x von y, Datum, darunter das Bauvorhaben groß über die volle Breite
            // (Nummer und Bezeichnung) mit „Angelegt am … von …“, rechts daneben der Strichcode mit der Nummer als Klartext
            $"Erstellt am {day(0)}", "Umfang vollständig",
            $"Bauakte Seite 1 von {document.NumberOfPages} Datum {day(0)} Bauvorhaben {bauakte.Number} MFH Am Sonnenhang Angelegt am {day(0)} von Max Huber {bauakte.Number} Steckbrief",
            // Steckbrief (zweispaltig: Bezeichnung, Wert)
            // Steckbrief: Organisatorisches, zuerst die Wichtigsten Angaben außer Estrich (Vorgabe: Projektart und Wunschtermin)
            $"Steckbrief Projektart nicht erfasst Wunschtermin nicht erfasst Status {BauaktePhases.Name(bauakte.Phase)}", "Baustelle Sonnenhang 7 84036 Kumhausen",
            "Kunde Bauträger Beispiel GmbH", "Ansprechpartner vor Ort Polier Schmid Tel. 0171 444", "Zuständig",
            $"Ausführung {day(2)} bis {day(9)}", $"Nächster Einsatz", day(3), "07:30 Uhr Estrich einbringen EG Kolonne Süd",
            // Angaben zum Bauvorhaben im Steckbrief (Team ohne die zuständige Person), kein eigener Block
            "Offene Punkte 1 Mangel, 1 Aufgabe Bauabschnitte Haus 2 Objektart Mehrfamilienhaus Geschosse EG, OG, DG Priorität Hoch Kennwerte",
            // Bemerkungen: Hinweise, Beschreibung, mehrzeilige Felder
            "Bemerkungen Hinweise und Zugang Zufahrt über Feldweg, Schlüssel beim Nachbarn. Beschreibung Drei Wohneinheiten, Estrich in allen Geschossen. "
                + "Lieferhinweis Anlieferung nur vormittags",
            // Baustelle
            "E-Mail vor Ort polier@example.org", "Koordinaten 48,53726, 12,15184", "Wasser vor Ort ja", "Strom vor Ort nein",
            // Kunde
            $"Kundennummer {customerNumber}", "Anschrift Hauptstraße 1 84028 Landshut", "Telefon 0871 111 (Festnetz) 0170 222 (Bauleitung)",
            "E-Mail info@bautraeger.example rechnung@bautraeger.example (Rechnungen)", "Rechnungsanschrift Buchhaltung Postfach 12 84001 Landshut",
            "Lieferanschrift Lager Nord Industriestraße 9 84030 Ergolding",
            "Ansprechpartner beim Kunden Name Funktion Telefon E-Mail Petra Muster Einkauf 0871 333 einkauf@bautraeger.example",
            // Beteiligte als Tabelle
            "Beteiligte und Kontakte Rolle Name und Anschrift Telefon E-Mail", "Bauleiter (Hauptkontakt) Bauleiter Groß 0160 666 (Mobil)",
            "Architekt Architekturbüro Linde Linde Planung Ringstraße 3, 84034 Landshut nur dienstags erreichbar 0871 555 (Büro) linde@example.org",
            // Flächen nach Geschoss mit Summenzeile; ohne Spalte Estrich, solange alle Geschosse denselben haben
            "Flächen nach Geschoss Geschoss Räume Fläche davon Heizestrich", "EG 1 40,00 m² 40,00 m²", "KG 1 25,50 m²",
            "Summe 2 65,50 m² 40,00 m²", "Stand der Räume 2 geplant",
            // Termine und Prüfungen (CM-Messung steht als Belegreife in den Kennwerten)
            "Termine und Prüfungen", "Einsätze 2 insgesamt 1 erledigt, 1 geplant", "Erstbegehung durchgeführt",
            // Kennwerte: zuerst alle Angaben zum Estrich (Art und Klasse, Dicke, Konstruktion und Dämmung, Heizung, Flächen, Belegreife)
            "Kennwerte Estrich Estrichart Zementestrich (CT) Ausgleich Bodenplatte EPS-Estrich WLG 075 Festigkeitsklasse C25-F4 Estrich der Räume CT-C25-F4",
            "Nenndicke 65 mm", "Estrichdicke der Räume 50 bis 65 mm", "Konstruktion Schwimmend", "Dämmung EPS (Polystyrol)", "Dämmdicke 40 mm",
            "Dämmdicke der Räume 20 bis 40 mm", "Fußbodenheizung ja", "Art der Fußbodenheizung Warmwasser-", "Gesamtfläche 412,5 m²",
            "Fläche der Räume 65,50 m² in 2 Räumen", "Heizestrich 40,00 m²", "Belegreife (CM-Messung) belegreif, 0,4 CM-%",
            // danach die eigenen Gruppen des Formulars
            "Zusatzangaben Kranstellplatz vor Haus 2", "Silozufahrt frei ja", "Weitere Angaben altfeld aus Altbestand",
            // Lexware Office (Nummern und Datum)
            "Lexware Office Kontakt in Lexware Bauträger Beispiel GmbH, Kundennummer 10042", "Beleg Nummer Belegdatum", "Angebot AN-1001 01.11.2026",
            "Auftragsbestätigung AB-2002 02.11.2026", "Rechnung RE-3003 03.11.2026",
            // Erfassung
            "Erfassung Zuletzt geändert", "Inhalt 0 Tagesberichte 2 Prüfungen 2 Aufgaben und Mängel 0 Fotos",
            // Dokumentation: Tabellen mit Kopf und Summenzeile
            "Dokumentation der Bauakte Räume und Flächen Raum Geschoss Fläche Estrich Dicke Dämmung Heizung Status",
            "Wohnen EG 40,00 m² CT-C25-F4 65 mm 40 mm ja geplant", "Summe (2 Räume) 65,50 m²", "Bautagebuch Keine Einträge.",
            "Prüfpunkt Ergebnis Bemerkung Untergrund tragfähig, eben und sauber in Ordnung",
            "CM-Messungen (Belegreife) Datum Messort Estrich Messwert Grenzwert Ergebnis", "Wohnen EG Calciumsulfat (CA) 65 mm 0,4 CM-% 0,5 CM-% belegreif",
            "Aufgaben und Mängel Art Bezeichnung Fällig Zuständig Status", "Mangel Randstreifen fehlt offen",
            "Summe 1 Mangel, 1 Aufgabe, davon 2 offen",
        ];
        foreach (var value in expected)
        {
            text.ShouldContain(value, customMessage: $"„{value}“ fehlt im Bauakte-PDF");
        }

        // Jede Seite mit Kopf (Titel, Nummer, Seite x von y)
        for (var n = 1; n <= document.NumberOfPages; n++)
        {
            PageText(document.GetPage(n)).ShouldContain($"Seite {n} von {document.NumberOfPages}");
        }

        // ERP-Formularstil: durchgehend die Formularschrift Liberation Sans in den Größen der Formulare (Fußzeile 6,5 pt, Bezeichnungen 8 pt,
        // Text 9 pt, Spaltenköpfe 9,5 pt, Kopf und Titelleisten 10 pt, Firmenname ohne Logo 11 pt, Überschrift 12 pt, Bauvorhaben 13 pt, Belegtitel 14 pt).
        var sizes = document.GetPages().SelectMany(p => p.Letters).Select(l => Math.Round(l.PointSize, 1)).Distinct().Order().ToList();
        sizes.ShouldBeSubsetOf(FormSizes, string.Join(", ", sizes));
        document.GetPages().SelectMany(p => p.Letters).ShouldAllBe(l => (l.FontName ?? string.Empty).Contains("Liberation Sans", StringComparison.Ordinal));
        // Keine Gedankenstriche als Platzhalter
        text.ShouldNotContain("\u2013");

        // Alle Angaben zum Estrich genau einmal in den Basisdaten und nur im Block „Kennwerte“ (Abschnitt „Estrich“).
        var baseData = text[..text.IndexOf("Dokumentation der Bauakte", StringComparison.Ordinal)];
        var kennwerte = (From: baseData.IndexOf("Kennwerte Estrich", StringComparison.Ordinal), To: baseData.IndexOf("Zusatzangaben", StringComparison.Ordinal));
        kennwerte.From.ShouldBeGreaterThan(0);
        foreach (var screed in new[]
                 {
                     "Estrichart", "Zementestrich (CT)", "Ausgleich Bodenplatte", "EPS-Estrich WLG 075", "Festigkeitsklasse", "C25-F4 Estrich der Räume", "CT-C25-F4", "Nenndicke 65 mm", "50 bis 65 mm", "Estrichdicke",
                     "Konstruktion", "Schwimmend", "Dämmung", "EPS (Polystyrol)", "Dämmdicke 40 mm", "20 bis 40 mm", "Fußbodenheizung ja",
                     "Art der Fußbodenheizung", "Gesamtfläche", "412,5 m²", "in 2 Räumen", "Heizestrich 40,00 m²", "CM-Messung", "0,4 CM-%",
                 })
        {
            var hits = System.Text.RegularExpressions.Regex.Matches(baseData, System.Text.RegularExpressions.Regex.Escape(screed));
            hits.Count.ShouldBe(1, $"„{screed}“ sollte genau einmal in den Basisdaten stehen");
            hits[0].Index.ShouldBeInRange(kennwerte.From, kennwerte.To, $"„{screed}“ gehört in die Kennwerte");
        }

        baseData.ShouldNotContain("Flächen nach Geschoss Geschoss Estrich");

        // Keine Dopplungen: keine Bezeichnung und kein Wert zweimal in den Basisdaten; Nummer, Bezeichnung und Anlage nur im Kopf.
        PdfText.Duplicates(pdf, "Dokumentation der Bauakte").ShouldBeEmpty();
        baseData.ShouldNotContain("Bauvorhaben Team");
        System.Text.RegularExpressions.Regex.Count(baseData, "Angelegt").ShouldBe(1);

        // Keine Wiederholungen: Kernwerte nur einmal
        foreach (var once in new[] { "Polier Schmid", "Sonnenhang 7", "Kolonne Süd", "Bauträger Beispiel GmbH, Kundennummer", "Drei Wohneinheiten",
                     "Zementestrich (CT)", "Nenndicke", "Gesamtfläche", "Fußbodenheizung ja", "Ausführung" })
        {
            System.Text.RegularExpressions.Regex.Count(text, System.Text.RegularExpressions.Regex.Escape(once)).ShouldBe(1, once);
        }

        // Keine Beträge aus Lexware Office
        text.ShouldNotContain("3.570");
        text.ShouldNotContain("3.000,00");
        // Die bisherigen Inhalte folgen
        text.ShouldContain("Räume und Flächen");
        text.ShouldContain("Prüfungen");
        text.ShouldContain("CM-Messungen (Belegreife)");

        // Ohne Recht „Rechnungen sehen“ (Baustelle) kein Block Lexware Office, Einsatzplanung bleibt
        using var site = await _factory.CreateClientAsAsync("baustelle", TestRoles.FieldLeadId);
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

        // Eigene Auswahl der Wichtigsten Angaben: Priorität und Objektart stehen zuerst im Steckbrief, Estrichart wieder unter Kennwerte.
        (await _admin.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields", new { keyFields = ChosenKeyFields }, Ct)).EnsureSuccessStatusCode();
        var chosen = Text(await ReportAsync(_admin, id));
        chosen.ShouldContain("Steckbrief Priorität Hoch");
        System.Text.RegularExpressions.Regex.Count(chosen, "Objektart Mehrfamilienhaus").ShouldBe(1);
        chosen.IndexOf("Objektart", StringComparison.Ordinal).ShouldBeLessThan(chosen.IndexOf("Bemerkungen", StringComparison.Ordinal));
        chosen.ShouldContain("Kennwerte Estrich Estrichart Zementestrich (CT)");
        System.Text.RegularExpressions.Regex.Count(chosen, "Priorität").ShouldBe(1);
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
                     "Bauvorhaben", "Anfrage Garage Angelegt am", "Anfrage Garage", "Status", "Baustelle nicht erfasst", "Ansprechpartner vor Ort nicht erfasst",
                     "Kunde nicht erfasst", "Nächster Einsatz nicht eingeplant", "Offene Punkte nichts offen", "Zuständig",
                     "Erstbegehung erforderlich, noch offen", "Angelegt", "Inhalt", "Dokumentation der Bauakte",
                     // Bemerkungen stehen immer als eigener Block, auch leer
                     "Bemerkungen Keine Bemerkungen",
                     // Wichtigste Angaben ohne Wert: „nicht erfasst“, die zum Estrich in den Kennwerten
                     "Steckbrief Projektart nicht erfasst Wunschtermin nicht erfasst", "Kennwerte Estrich Estrichart nicht erfasst", "Nenndicke nicht erfasst",
                     "Gesamtfläche nicht erfasst", "Fußbodenheizung nicht erfasst",
                 })
        {
            text.ShouldContain(value, customMessage: $"„{value}“ fehlt im Bauakte-PDF");
        }

        // Leere Angaben entfallen
        foreach (var absent in new[] { "Koordinaten", "Telefon vor Ort", "Beschreibung", "Hinweise und Zugang", "Beteiligte und Kontakte", "Kolonne",
                     "Belegreif", "Flächen nach Geschoss", "Objektart", "Lexware Office", "Bauabschnitte" })
        {
            text.ShouldNotContain(absent, customMessage: $"„{absent}“ sollte bei leerer Bauakte fehlen");
        }

        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(2); // Steckbrief und Basisdaten auf Seite 1, ab Seite 2 die Dokumentation
    }

    /// <summary>
    /// Langer Bericht (viele Räume, Bautagebuch): Tabellen wiederholen ihren Kopf auf jeder Folgeseite, kein Abschnittskopf steht allein am
    /// Seitenende, jede Seite trägt Kopf und Fußzeile mit „Seite x von y“.
    /// </summary>
    [Fact]
    public async Task LongBauakte_RepeatsTableHeader_AndKeepsSectionHeadsWithContent()
    {
        var (id, _, today) = await SeedFullAsync(extraRooms: 70);
        foreach (var (offset, text) in new[]
                 {
                     (-6, "Untergrund geprüft, Randdämmstreifen in allen Räumen gestellt."),
                     (-5, "Dämmung EG verlegt, Heizungsrohre durch Heizungsbauer verlegt und abgedrückt."),
                     (-2, "Aufmaß mit Bauleitung abgestimmt. Restflächen DG folgen nach Trockenbau."),
                 })
        {
            (await _admin.PushAsync(SyncClient.Op("diary.create", Guid.CreateVersion7(), new
            {
                bauakteId = id, day = today.AddDays(offset).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), text,
                weather = "cloudy", temperatureCelsius = 8, workersPresent = 3,
            }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        }

        var pdf = await ReportAsync(_admin, id);
        _ = Text(pdf, "bauakte-lang");
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBeGreaterThan(3);
        var pages = document.GetPages().Select(PageText).ToList();
        for (var n = 0; n < pages.Count; n++)
        {
            pages[n].ShouldContain($"Seite {n + 1} von {pages.Count}");
            pages[n].ShouldContain("Bauakte");
        }

        // Räume über mehrere Seiten: jede Seite mit Raumzeilen beginnt mit dem Tabellenkopf.
        var roomPages = pages.Select((text, index) => (text, index)).Where(p => p.text.Contains("Zimmer", StringComparison.Ordinal)).ToList();
        roomPages.Count.ShouldBeGreaterThan(1);
        foreach (var (text, index) in roomPages)
        {
            text.ShouldContain("Raum Geschoss", customMessage: $"Tabellenkopf fehlt auf Seite {index + 1}");
        }

        // Summenzeile am Ende der Raumtabelle
        string.Join(' ', pages).ShouldContain("Summe");

        // Keine Titelleiste allein am Seitenende: unter jeder Titelleiste (fett, 10 pt) folgt auf derselben Seite Inhalt im normalen Schnitt.
        var heads = 0;
        foreach (var page in document.GetPages())
        {
            var headLines = page.Letters.Where(l => (l.FontName ?? string.Empty).Contains("Liberation Sans,Bold", StringComparison.Ordinal) && Math.Abs(l.PointSize - 10) < 0.2)
                .Select(l => Math.Round(l.StartBaseLine.Y)).Distinct().ToList();
            foreach (var y in headLines)
            {
                heads++;
                page.Letters.ShouldContain(l => (l.FontName ?? string.Empty).Contains("Liberation Sans", StringComparison.Ordinal)
                        && !(l.FontName ?? string.Empty).Contains("Bold", StringComparison.Ordinal) && Math.Abs(l.PointSize - 9) < 0.2 && l.StartBaseLine.Y < y - 4,
                    $"Titelleiste allein am Ende von Seite {page.Number}");
            }
        }

        heads.ShouldBeGreaterThan(5);
    }

    /// <summary>Bauakte mit allen Stammdaten (erfundene Beispieldaten); <paramref name="extraRooms"/> weitere Räume für lange Berichte.</summary>
    private async Task<(Guid Id, string CustomerNumber, DateOnly Today)> SeedFullAsync(int extraRooms = 0)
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
        // Tag nach Serverzeit (Europe/Berlin) wie im PDF-Kopf, damit Läufe kurz nach Mitternacht nicht scheitern.
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).DateTime);
        var id = Guid.CreateVersion7();
        using (var created = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
               {
                   id, title = "MFH Am Sonnenhang", street = "Sonnenhang 7", postalCode = "84036", city = "Kumhausen", latitude = 48.53726, longitude = 12.15184,
                   description = "Drei Wohneinheiten, Estrich in allen Geschossen.", customerId, siteNotes = "Zufahrt über Feldweg, Schlüssel beim Nachbarn.",
                   plannedStart = today.AddDays(2), plannedEnd = today.AddDays(9),
                   project = new
                   {
                       objectType = "mfh", totalArea = 412.5m, screedType = "ct", baseLeveling = "eps075", construction = "floating", nominalThicknessMm = 65, strengthClass = "C25-F4",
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
        var roomList = new List<(string, string, decimal, int, int, bool)> { ("Wohnen", "EG", 40m, 65, 40, true), ("Keller", "KG", 25.5m, 50, 20, false) };
        for (var n = 1; n <= extraRooms; n++)
        {
            roomList.Add(($"Wohnung {(n + 1) / 2} Zimmer {n}", n % 3 == 0 ? "DG" : n % 2 == 0 ? "OG" : "EG", 10m + n, 65, 40, true));
        }

        foreach (var (name, floor, area, thickness, insulation, heated) in roomList)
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

        // Offene Mängel und Aufgaben (Zahl im Steckbrief)
        (await _admin.PushAsync(SyncClient.Op("workitem.create", Guid.CreateVersion7(), new { bauakteId = id, kind = "defect", title = "Randstreifen fehlt" })))
            .Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        (await _admin.PushAsync(SyncClient.Op("workitem.create", Guid.CreateVersion7(), new { bauakteId = id, kind = "task", title = "Pumpe bestellen" })))
            .Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);

        // Lexware Office: verknüpfter Kontakt und zugeordnete Belege (in EstrichONE gespeichert)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            db.Add(new LexwareContactLink
            {
                ContactId = customerId, LexwareContactId = Guid.NewGuid().ToString(), LexwareName = "Bauträger Beispiel GmbH", LexwareNumber = "10042",
                Origin = LexwareLinkOrigin.Linked, LinkedAt = _factory.Clock.GetUtcNow(),
            });
            foreach (var (type, number, day) in new[] { ("quotation", "AN-1001", 1), ("orderconfirmation", "AB-2002", 2), ("invoice", "RE-3003", 3) })
            {
                db.Add(new LexwareVoucherLink
                {
                    Id = Guid.CreateVersion7(), BauakteId = id, LexwareId = Guid.NewGuid().ToString(), VoucherType = type, Number = number, Status = "open",
                    VoucherDate = new DateOnly(2026, 11, day),
                    GrossAmount = 3570m, NetAmount = 3000m, Currency = "EUR", LinkedAt = _factory.Clock.GetUtcNow(),
                });
            }

            await db.SaveChangesAsync(Ct);
        }

        return (id, customerNumber, today);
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
        var result = PdfText.Labels(text);
        if (sample is not null && Environment.GetEnvironmentVariable("ESTRICHONE_PDF_SAMPLES") is { Length: > 0 } folder)
        {
            File.WriteAllText(Path.Combine(folder, sample + ".txt"), result);
        }

        return result;
    }

    private static string PageText(UglyToad.PdfPig.Content.Page page) =>
        PdfText.Labels(UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page));

    private static async Task<byte[]> ReportAsync(HttpClient client, Guid bauakte)
    {
        using var response = await client.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/report.pdf", UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsByteArrayAsync(Ct);
    }
}
