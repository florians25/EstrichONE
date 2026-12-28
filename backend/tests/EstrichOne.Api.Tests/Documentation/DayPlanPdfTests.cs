using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Tageseinteilung als Formular mit erfundenen Daten: nach Kolonnen gegliedert, fünf Spalten (Zeit, Bauvorhaben, Adresse, Personen, was
/// gemacht wird), eine Zeile je Einsatz, Personen als „M. Nachname“ untereinander, keine Baustellenbedingungen, Formularschrift.
/// </summary>
public sealed class DayPlanPdfTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Industriestraße 4", "84028", "Landshut", "0871 12345",
        "buero@estrichbau-beispiel.example", "www.estrichbau-beispiel.example");

    [Fact]
    public void Day_IsGroupedByCrew_OneRowPerAssignment()
    {
        var rows = new List<DaySheetRow>
        {
            new("2026-014", "EFH Muster", "Ahornweg 3, 84028 Landshut", new TimeOnly(7, 0), new TimeOnly(16, 0),
                [new("Anton Ahorn"), new("Bruno Birke"), new("Carla Eiche", "Kolonne 2")], "Estrich: Zementestrich EG einbringen", "Kolonne 1"),
            new("2026-018", "Anbau Musterhof mit Werkstatt und Büro", "Straße am alten Mühlbach 128a, 84034 Landshut", new TimeOnly(13, 0), null,
                [new("Anton Ahorn")], "Dämmung: Dämmung verlegen", "Kolonne 1"),
            new("2026-021", "MFH Lindenstraße", "Lindenstraße 12, 84030 Ergolding", new TimeOnly(9, 30), null, [new("Dirk Esche")],
                "Abnahme: Abnahme OG\nHinweis: Bauleitung vor Ort", "Kolonne 2"),
            new(null, "Lagerarbeiten", null, null, null, [], "Sonstiges: Lager aufräumen", "Ohne Kolonne"),
            new("VERW", "Verwaltung", null, new TimeOnly(8, 0), new TimeOnly(12, 0), [new("Eva Fichte")], string.Empty, "Interne Bereiche"),
        };
        var pdf = DayPlanPdf.Render(new DaySheet(new DateOnly(2026, 12, 15), null, rows, new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero), "Max Beispiel"),
            Company);
        var text = PdfText.Of(pdf, "r190-tageseinteilung").Replace('\u00A0', ' ');
        foreach (var expected in new[]
        {
            "Tageseinteilung", "Dienstag, 15.12.2026", "Bauvorhaben", "Adresse", "Zeit", "Personen", "Was wird gemacht", "2026-014", "EFH Muster",
            "Ahornweg 3", "84028 Landshut", "07:00 bis", "ab 09:30", "ganztags", "B. Birke", "nicht besetzt", "Zementestrich",
            "Hinweis: Bauleitung vor Ort", "Kolonne 1", "3 Personen", "aus Kolonne 2", "Ohne Kolonne", "Interne Bereiche",
        })
        {
            text.ShouldContain(expected);
        }

        text.IndexOf("Kolonne 1", StringComparison.Ordinal).ShouldBeLessThan(text.IndexOf("Ohne Kolonne", StringComparison.Ordinal));
        text.ShouldNotContain("0 Personen");
        text.ShouldNotContain("Wasser");
        text.ShouldNotContain("Sattelzug");
        text.ShouldNotContain("–");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(1);
        var fonts = document.GetPages().SelectMany(p => p.Letters).Select(l => l.FontName ?? string.Empty).Distinct().ToList();
        fonts.ShouldAllBe(f => f.Contains("Liberation", StringComparison.Ordinal), string.Join(", ", fonts));
    }

    [Fact]
    public void EmptyDay_SaysSo()
    {
        var pdf = DayPlanPdf.Render(new DaySheet(new DateOnly(2026, 12, 19), null, [], DateTimeOffset.UnixEpoch, null), Company);
        PdfText.Of(pdf).ShouldContain("keine Einsätze geplant");
    }
}
