using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Plantafel (gemeinsames Raster aller Planungsausdrucke) mit erfundenen Daten ohne Datenbank: Kürzungsregel, eindeutige Personenkürzel,
/// volle Zellen mit „+n weitere“, mehrseitige Tafel mit Rasterkopf auf jeder Seite im ERP-Formularstil ohne Logo, keine Überlagerung und kein Wort über
/// einer Spaltenlinie.
/// </summary>
public sealed class PlanBoardPdfTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Industriestraße 4", "84028", "Landshut", "0871 12345",
        "buero@estrichbau-beispiel.example", "www.estrichbau-beispiel.example")
    {
        AccentColor = "#2B4C8C", BankName = "Beispielbank Landshut", Iban = "DE00 0000 0000 0000 0000 00",
    };

    private static readonly DateOnly Monday = new(2026, 12, 21);

    private static readonly string[] Codes = ["AA", "BB", "CE", "DE", "EF", "FL", "GP", "HU", "IW"];

    private static PlanBoardCard Card(DateOnly day, int i, string? site = null, AssignmentKind kind = AssignmentKind.Screed) => new(
        day, new TimeOnly(7 + (i % 8), 0), null, $"2026-{100 + i:000}", site ?? $"Bauvorhaben Beispiel {i}", "Musterstadt", kind, "Zementestrich EG einbringen",
        Codes[..(2 + (i % 7))], ["Anton Ahorn", "Bruno Birke"], i % 2 == 0 ? ["Mischpumpe 1"] : [],
        null, i % 5 == 0 ? ["Anton Ahorn ist an diesem Tag mehrfach eingeplant."] : [], "Zufahrt über den Hof.", "Musterweg 1, 12345 Musterstadt",
        Conditions: i % 2 == 0 ? Conditions : null);

    private static readonly SiteCondition[] Conditions =
    [
        new("buildingAccess", "Zugang zum Gebäude", "Schlüssel beim Nachbarn"), new("delivery", "Anlieferung", "kein Sattelzug, Zufahrt nur bis 7,5 t"),
        new("water", "Wasser vor Ort", "ja, Außenhahn Garage"), new("power", "Strom vor Ort", SiteConditions.NotRecorded),
    ];

    private static PlanBoard Board(IReadOnlyList<PlanBoardLane> lanes, bool a3 = false, int days = 5) => new(
        "Plantafel KW 52", "21.12. bis 25.12.2026", "Kolonne", [.. Enumerable.Range(0, days).Select(Monday.AddDays)], lanes,
        new Dictionary<DateOnly, string> { [new DateOnly(2026, 12, 24)] = "Heiligabend (halber Arbeitstag)", [new DateOnly(2026, 12, 25)] = "1. Weihnachtstag" },
        [new PlanBoardAbsence(Monday, Monday.AddDays(4), "C. Eiche", "U"), new PlanBoardAbsence(Monday.AddDays(1), Monday.AddDays(1), "N. Tanne", "A")],
        [("AA", "Anton Ahorn"), ("BB", "Bruno Birke")], [("Zeilen", "Kolonnen")], new DateTimeOffset(2026, 12, 18, 14, 5, 0, TimeSpan.Zero), a3);

    [Fact]
    public void Ellipsis_ShortensOnlyWhatDoesNotFit()
    {
        PdfReport.Ellipsis("EFH Muster", 100).ShouldBe("EFH Muster");
        var text = "Neubau Wohnanlage Beispielpark Haus B mit Tiefgarage";
        var shortened = PdfReport.Ellipsis(text, 90);
        shortened.ShouldEndWith("…");
        PdfReport.Measure(shortened, PdfReport.Mono, 7).ShouldBeLessThanOrEqualTo(90);
        text.ShouldStartWith(shortened.TrimEnd('…'));
        PdfReport.Ellipsis("Zeile\nmit Umbruch", 500).ShouldBe("Zeile mit Umbruch");
        PdfReport.Ellipsis(null, 50).ShouldBe(string.Empty);
    }

    [Fact]
    public void Codes_AreUniqueAndShort()
    {
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.CreateVersion7()).ToList();
        var codes = PlanBoardPdf.Codes([(ids[0], "Anna Ahorn"), (ids[1], "Anton Ahorn"), (ids[2], "Bruno Birke"), (ids[3], "Anton Ahorn")]);
        codes[ids[0]].ShouldBe("AA");
        codes[ids[1]].ShouldNotBe("AA");
        codes[ids[2]].ShouldBe("BB");
        codes.Values.Distinct().Count().ShouldBe(4);
        PlanBoardPdf.LastFirst("Anton Ahorn").ShouldBe("Ahorn, Anton");
        PlanBoardPdf.Short("Carla Eiche").ShouldBe("C. Eiche");
    }

    /// <summary>Mehr Karten, als in eine Zeile passen: die Zelle zeigt „+n weitere“ statt die Zeile abzuschneiden.</summary>
    [Fact]
    public void FullCell_ShowsMoreHint_AndStaysInsideTheGrid()
    {
        var lanes = new List<PlanBoardLane>
        {
            new("Kolonne 1 Nord mit sehr langem Namen für die Zeile", [.. Enumerable.Range(0, 30).Select(i => Card(Monday, i))], new Dictionary<DateOnly, string>()),
            new("Kolonne 2", [Card(Monday.AddDays(1), 1, "Neubau Wohnanlage Beispielpark Haus B mit Tiefgarage und Außenanlagen")], new Dictionary<DateOnly, string>()),
        };
        var pdf = PlanBoardPdf.Render(Board(lanes), Company);
        var text = PdfText.Of(pdf, "r117-plantafel-volle-zelle");
        text.ShouldContain("weitere");
        text.ShouldContain("…");
        text.ShouldContain("Heiligabend");
        text.ShouldContain("kein Sattelzug, Wasser ja");
        text.ShouldContain("Legende");
        text.ShouldContain("Stand");
        PlanBoardAssert.Grid(pdf, "r117-plantafel-volle-zelle", "Kolonne", ["Mo", "21.12."]);
    }

    /// <summary>Plantafel mit einem Tag (breite Spalte, z. B. Arbeitsplan eines Tages): Baustellenbedingungen ausgeschrieben, nicht erfasster Strom bleibt sichtbar.</summary>
    [Fact]
    public void DayBoard_ShowsSiteConditionsInFull()
    {
        var lanes = new List<PlanBoardLane> { new("Kolonne 1", [Card(Monday, 0), Card(Monday, 1)], new Dictionary<DateOnly, string>()) };
        var pdf = PlanBoardPdf.Render(Board(lanes, days: 1) with { AllDays = true }, Company);
        var text = PdfText.Of(pdf, "r117-plantafel-tag-bedingungen");
        foreach (var expected in new[] { "Zugang zum Gebäude: Schlüssel beim Nachbarn", "Anlieferung: kein Sattelzug, Zufahrt nur bis 7,5 t",
            "Wasser vor Ort: ja, Außenhahn Garage", "Strom vor Ort: nicht erfasst", "Anton Ahorn, Bruno Birke" })
        {
            text.ShouldContain(expected);
        }

        PlanBoardAssert.Grid(pdf, "r117-plantafel-tag-bedingungen", "Kolonne", ["Mo", "21.12."]);
    }

    /// <summary>Viele Kolonnen über mehrere Seiten (A4 und A3): Rasterkopf und laufende Kopfzeile mit Stand auf jeder Seite, kein Logo.</summary>
    [Fact]
    public void ManyLanes_RepeatHeaderOnEveryPage()
    {
        var lanes = Enumerable.Range(1, 14).Select(l => new PlanBoardLane($"Kolonne {l}",
            [.. Enumerable.Range(0, 5).SelectMany(d => Enumerable.Range(0, 1 + ((l + d) % 3)).Select(i => Card(Monday.AddDays(d), (l * 7) + i,
                kind: (AssignmentKind)((l + i) % 10))))],
            new Dictionary<DateOnly, string>())).ToList();
        foreach (var a3 in new[] { false, true })
        {
            var sample = a3 ? "r117-plantafel-viele-kolonnen-a3" : "r117-plantafel-viele-kolonnen";
            var pdf = PlanBoardPdf.Render(Board(lanes, a3), Company with { Logo = PdfImages.PrepareLogo(Png())! });
            PdfText.Of(pdf, sample);
            using var document = PdfDocument.Open(pdf);
            document.NumberOfPages.ShouldBeGreaterThan(1, sample);
            var pages = document.GetPages().ToList();
            // ERP-Formularstil: Belegkopf mit Firmenname statt Logo und Zeitraum, Formularschrift auf allen Seiten.
            pages[0].GetImages().ShouldBeEmpty(sample);
            var first = string.Join(' ', pages[0].GetWords().Select(w => w.Text));
            first.ShouldContain("Estrichbau Beispiel GmbH");
            first.ShouldContain("Zeitraum:");
            pages.SelectMany(p => p.Letters).Select(l => l.FontName ?? string.Empty).Distinct()
                .ShouldAllBe(f => f.Contains("Liberation", StringComparison.Ordinal), sample);
            foreach (var page in pages.Skip(1))
            {
                page.GetImages().ShouldBeEmpty();
                string.Join(' ', page.GetWords().Select(w => w.Text)).ShouldContain("Stand 18.12.2026", customMessage: $"{sample}, Seite {page.Number}");
            }

            PlanBoardAssert.Grid(pdf, sample, "Kolonne", ["Mo", "Fr", "25.12."]);
        }
    }

    /// <summary>Einfarbiges Logo 300 × 100 als PNG.</summary>
    private static byte[] Png()
    {
        using var image = (NetVips.Image.Black(300, 100, bands: 3) + new[] { 11.0, 45.0, 91.0 }).Cast(NetVips.Enums.BandFormat.Uchar);
        using var srgb = image.Copy(interpretation: NetVips.Enums.Interpretation.Srgb);
        return srgb.PngsaveBuffer();
    }
}
