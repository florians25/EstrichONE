using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Tageseinteilung als Formular mit erfundenen Daten: genau fünf Spalten (Bauvorhaben, Adresse, Zeit, Personen, was gemacht wird), eine Zeile
/// je Einsatz, Personen untereinander, keine Baustellenbedingungen, Formularschrift.
/// </summary>
public sealed class DayPlanPdfTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Industriestraße 4", "84028", "Landshut", "0871 12345",
        "buero@estrichbau-beispiel.example", "www.estrichbau-beispiel.example");

    [Fact]
    public void Day_HasFiveColumns_OneRowPerAssignment()
    {
        var rows = new List<DaySheetRow>
        {
            new("2026-014", "EFH Muster", "Ahornweg 3, 84028 Landshut", new TimeOnly(7, 0), new TimeOnly(16, 0), ["Anton Ahorn", "Bruno Birke", "Carla Eiche"],
                "Estrich: Zementestrich EG einbringen"),
            new("2026-021", "MFH Lindenstraße", "Lindenstraße 12, 84030 Ergolding", new TimeOnly(9, 30), null, ["Dirk Esche"], "Abnahme: Abnahme OG\nHinweis: Bauleitung vor Ort"),
            new(null, "Lagerarbeiten", null, null, null, [], "Sonstiges: Lager aufräumen"),
        };
        var pdf = DayPlanPdf.Render(new DaySheet(new DateOnly(2026, 12, 15), null, rows, new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero), "Max Beispiel"),
            Company);
        var text = PdfText.Of(pdf, "r137-tageseinteilung");
        foreach (var expected in new[]
        {
            "Tageseinteilung", "Dienstag, 15.12.2026", "Bauvorhaben", "Adresse", "Zeit", "Personen", "Was wird gemacht", "2026-014", "EFH Muster",
            "Ahornweg 3", "84028 Landshut", "07:00 bis 16:00", "ab 09:30", "ganztags", "Bruno Birke", "nicht besetzt", "Zementestrich EG",
            "Hinweis: Bauleitung vor Ort",
        })
        {
            text.ShouldContain(expected);
        }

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
