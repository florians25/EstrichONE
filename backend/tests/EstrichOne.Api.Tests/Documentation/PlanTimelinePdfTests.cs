using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Wochenplan als Zeitstrahl mit erfundenen Daten ohne Datenbank: Kennzahlen (Pause nach Arbeitszeitgesetz, Lücke als Pause), Besetzung je
/// Stunde, je Tag eine Seite (A4 hoch) mit Kopf auf jeder Seite, Balken mit Beginn und Ende, Abwesenheit, Summen, Wochenübersicht und Formularschrift.
/// </summary>
public sealed class PlanTimelinePdfTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Industriestraße 4", "84028", "Landshut", "0871 12345",
        "buero@estrichbau-beispiel.example", "www.estrichbau-beispiel.example")
    {
        AccentColor = "#2B4C8C", BankName = "Beispielbank Landshut", Iban = "DE00 0000 0000 0000 0000 00",
    };

    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static TimelineBar Bar(int fromHour, int fromMinute, int toHour, int toMinute, string label, AssignmentKind kind = AssignmentKind.Screed) =>
        new(new TimeOnly(fromHour, fromMinute), new TimeOnly(toHour, toMinute), label, PlanBoardPdf.Kinds[kind].Code, Kind: kind);

    private static TimelinePlan Plan(int days, bool grouped = false, TimelineFormat format = TimelineFormat.A4Portrait)
    {
        var week = Enumerable.Range(0, 7).Select(Monday.AddDays).ToList();
        string[] sites = ["2026-014 EFH Muster, Zementestrich EG", "2026-021 MFH Lindenstraße, Fließestrich OG", "2026-033 Neubau Kita Sonnenschein, Heizestrich"];
        string[] names = ["Ahorn, Anton", "Birke, Bruno", "Eiche, Carla", "Esche, Dirk", "Fichte, Emil", "Linde, Franz", "Pappel, Gerd", "Ulme, Hanna", "Weide, Ida"];
        var people = new List<TimelinePerson>();
        for (var i = 0; i < names.Length; i++)
        {
            var entries = new Dictionary<DateOnly, TimelineDay>();
            var target = i % 3 == 2 ? null : new Dictionary<DateOnly, decimal>();
            foreach (var day in week.Take(5))
            {
                target?.Add(day, 8);
                var shift = (i + day.DayNumber) % 4;
                if (i == 2 && day == Monday)
                {
                    entries[day] = new TimelineDay([], "Urlaub");
                    target?.Remove(day);
                }
                else if (i == 5)
                {
                    // Geteilter Dienst: zwei Einsätze mit Lücke.
                    entries[day] = new TimelineDay([Bar(6, 30, 11, 0, sites[0]), Bar(12, 30, 16, 45, sites[1], AssignmentKind.Acceptance)]);
                }
                else if (i == 7 && day == Monday)
                {
                    // Überlappung: zweite Zeile.
                    entries[day] = new TimelineDay([Bar(7, 0, 15, 0, sites[2]), Bar(13, 0, 14, 0, "2026-040 Aufmaß Rathaus", AssignmentKind.Survey)]);
                }
                else if (i == 8)
                {
                    entries[day] = new TimelineDay([new TimelineBar(PlanTimelinePdf.AllDayFrom, PlanTimelinePdf.AllDayTo, sites[1], "EST", Estimated: true)]);
                }
                else if (shift != 3 || i < 2)
                {
                    entries[day] = new TimelineDay([Bar(6 + shift, shift * 15, 15 + shift, 30, sites[i % 3], i % 4 == 1 ? AssignmentKind.CmMeasurement : AssignmentKind.Screed)]);
                }
            }

            people.Add(new TimelinePerson(names[i], i < 4 ? "Kolonne Nord" : i < 7 ? "Kolonne Süd" : null, i < 4 ? 0 : i < 7 ? 1 : int.MaxValue, entries, target));
        }

        return new TimelinePlan([.. week.Take(days)], week, people, new Dictionary<DateOnly, string>(), 6, 20, grouped, SortByStart: false,
            "alle Mitarbeitenden", new DateTimeOffset(2026, 12, 11, 14, 5, 0, TimeSpan.Zero), "Max Beispiel", format);
    }

    [Fact]
    public void Figures_UseStatutoryBreak_OrTheGapBetweenAssignments()
    {
        var single = PlanTimelinePdf.Figures(new TimelineDay([Bar(7, 0, 16, 0, "A")]));
        single.Begin.ShouldBe(new TimeOnly(7, 0));
        single.End.ShouldBe(new TimeOnly(16, 0));
        single.PauseMinutes.ShouldBe(30);
        single.Minutes.ShouldBe(8 * 60 + 30);

        var longDay = PlanTimelinePdf.Figures(new TimelineDay([Bar(6, 0, 16, 0, "A")]));
        longDay.PauseMinutes.ShouldBe(45);

        var split = PlanTimelinePdf.Figures(new TimelineDay([Bar(6, 30, 11, 0, "A"), Bar(12, 30, 16, 45, "B")]));
        split.PauseMinutes.ShouldBe(90);
        split.Minutes.ShouldBe((4 * 60) + 30 + (4 * 60) + 15);

        var shortDay = PlanTimelinePdf.Figures(new TimelineDay([Bar(8, 0, 12, 0, "A")]));
        shortDay.PauseMinutes.ShouldBe(0);
        PlanTimelinePdf.Figures(TimelineDay.Empty).Begin.ShouldBeNull();
    }

    [Fact]
    public void Coverage_CountsPeoplePerHour()
    {
        var counts = PlanTimelinePdf.Coverage([new TimelineDay([Bar(7, 0, 9, 30, "A")]), new TimelineDay([Bar(9, 0, 10, 0, "B")]), TimelineDay.Empty], 6, 12);
        counts.ShouldBe([0, 1, 1, 2, 0, 0]);
    }

    [Fact]
    public void Day_IsOnePage_WithHeadBarsTotalsAndLegend()
    {
        var pdf = PlanTimelinePdf.Render(Plan(1), Company);
        var text = PdfText.Of(pdf, "r137-wochenplan-tag");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(1);
        document.GetPage(1).Height.ShouldBeGreaterThan(document.GetPage(1).Width);
        foreach (var expected in new[]
        {
            "Wochenplan", "11.12.2026", "Seite 1 von 1", "Betrieb:", "Estrichbau Beispiel GmbH", "KW Woche:", "Jahr:", "2026", "Bereich:",
            "alle Mitarbeitenden", "Erstellt von: Max Beispiel", "Mo 14.12.2026", "von", "bis", "Pa.", "Std.", "06", "19", "Besetzung", "Ahorn, Anton",
            "Urlaub", "Soll-Std./Tag:", "Plan-Std./Tag:", "Plan - Soll Std./Tag:", "Soll-Std./Woche:", "Plan-Std./Woche:", "Plan - Soll Std./Woche:",
            "Eingeplant:", "Abwesend:", "06:30", "16:45", "1:30", "EST", "ABN", "Hinweise:",
        })
        {
            text.ShouldContain(expected);
        }

        text.ShouldNotContain("00:00");
        text.ShouldNotContain("–");
        text.ShouldNotContain("·");
        var fonts = document.GetPages().SelectMany(p => p.Letters).Select(l => l.FontName ?? string.Empty).Distinct().ToList();
        fonts.ShouldAllBe(f => f.Contains("Liberation", StringComparison.Ordinal), string.Join(", ", fonts));
    }

    [Fact]
    public void Week_HasOnePagePerDay_SlimHeaderOnFollowPages_AndOverview()
    {
        var pdf = PlanTimelinePdf.Render(Plan(5, grouped: true), Company);
        PdfText.Of(pdf, "r137-wochenplan-woche");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(6);
        var pages = document.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))).ToList();
        pages[0].ShouldContain("Erstellt von");
        pages[0].ShouldContain("Mo 14.12.2026");
        pages[0].ShouldContain("Kolonne Nord");
        pages[0].ShouldContain("Ohne Kolonne");
        for (var i = 1; i < 5; i++)
        {
            pages[i].ShouldContain("Wochenplan");
            pages[i].ShouldContain($"Seite {i + 1} von 6");
            pages[i].ShouldContain(Monday.AddDays(i).ToString("ddd dd.MM.yyyy", PdfReport.German));
            pages[i].ShouldContain("Besetzung");
        }

        pages[5].ShouldContain("Wochenübersicht");
        pages[5].ShouldContain("Summe");
        pages[5].ShouldContain("Differenz");
    }

    [Fact]
    public void WeekA3_FitsOnePagePerDay()
    {
        var pdf = PlanTimelinePdf.Render(Plan(7, format: TimelineFormat.A3Landscape), Company);
        PdfText.Of(pdf, "r137-wochenplan-woche-a3");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(8);
        document.GetPage(1).Width.ShouldBeGreaterThan(1190);
        document.GetPage(6).Text.ShouldContain("Wochenende");
    }

    [Fact]
    public void WeekA4Landscape_IsOptional()
    {
        var pdf = PlanTimelinePdf.Render(Plan(5, format: TimelineFormat.A4Landscape), Company);
        PdfText.Of(pdf, "r137-wochenplan-woche-a4-quer");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(6);
        document.GetPage(1).Width.ShouldBeGreaterThan(document.GetPage(1).Height);
    }

    [Fact]
    public void Hours_AreWrittenAsHoursAndMinutes()
    {
        PlanTimelinePdf.Hours(510).ShouldBe("8:30");
        PlanTimelinePdf.Hours(45).ShouldBe("0:45");
        PlanTimelinePdf.Hours(-90).ShouldBe("-1:30");
    }
}
