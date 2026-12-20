using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Wochenplan als Zeitstrahl mit erfundenen Daten ohne Datenbank: Kennzahlen (Pause nach Arbeitszeitgesetz, Lücke als Pause),
/// je Tag eine Seite (A4 hoch, schwarz auf weiß, ohne Besetzung) mit Kopf und dreistelliger Seitenzahl auf jeder Seite, alle Personen auch ohne Einsatz,
/// Kästchen mit Beginn und Ende, Pause als Kästchen, Abwesenheit als Kurzzeichen, Summen und Formularschrift.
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

        return new TimelinePlan([.. week.Take(days)], week, people, new Dictionary<DateOnly, string>(), 6, 22, grouped, SortByStart: false,
            "Gesamtbetrieb", new DateTimeOffset(2026, 12, 11, 14, 5, 0, TimeSpan.Zero), "Max Beispiel", format);
    }

    /// <summary>Großer Betrieb mit erfundenen Namen: 25 Mitarbeitende, davon einige ohne Einsatz, einer im Urlaub, einer krank, einer mit geteiltem Dienst.</summary>
    private static TimelinePlan Crowd(int count = 25, int days = 1)
    {
        var week = Enumerable.Range(0, 7).Select(Monday.AddDays).ToList();
        string[] last = ["Ahorn", "Birke", "Eiche", "Esche", "Fichte", "Linde", "Pappel", "Ulme", "Weide", "Erle", "Buche", "Kiefer", "Tanne", "Lärche", "Eibe",
            "Hasel", "Holunder", "Kastanie", "Robinie", "Platane", "Wacholder", "Zeder", "Zypresse", "Mehlbeere", "Elsbeere", "Vogelbeere", "Espe", "Douglasie", "Hainbuche", "Walnuss",
            "Kirsche", "Apfel", "Birne", "Pflaume", "Quitte", "Mispel", "Schlehe", "Weißdorn", "Faulbaum", "Liguster", "Flieder", "Ginster", "Heide", "Moos", "Farn"];
        string[] first = ["Anton", "Bruno", "Carla", "Dirk", "Emil", "Franz", "Gerd", "Hanna", "Ida", "Jonas", "Klara", "Lena", "Moritz", "Nina", "Otto"];
        string[] sites = ["2026-014 EFH Muster", "2026-021 MFH Lindenstraße", "2026-033 Kita Sonnenschein", "2026-040 Rathaus", "2026-052 Halle Nord"];
        var people = new List<TimelinePerson>();
        for (var i = 0; i < count; i++)
        {
            var entries = new Dictionary<DateOnly, TimelineDay>();
            var target = i % 5 == 4 ? null : new Dictionary<DateOnly, decimal>();
            foreach (var day in week.Take(6))
            {
                target?.Add(day, 8);
                var shift = (i + day.DayNumber) % 5;
                if (i == 3)
                {
                    entries[day] = new TimelineDay([], "Urlaub");
                    target?.Remove(day);
                }
                else if (i == 6)
                {
                    entries[day] = new TimelineDay([], "Krank");
                    target?.Remove(day);
                }
                else if (i == 9)
                {
                    entries[day] = new TimelineDay([Bar(6, 30, 11, 0, sites[0]), Bar(12, 30, 16, 45, sites[1], AssignmentKind.Acceptance)]);
                }
                else if (shift != 4 && i % 4 != 2)
                {
                    entries[day] = new TimelineDay([Bar(6 + shift, shift * 15, 14 + shift, 30, sites[i % sites.Length], i % 7 == 1 ? AssignmentKind.CmMeasurement : AssignmentKind.Screed)]);
                }
            }

            people.Add(new TimelinePerson($"{last[i % last.Length]}, {first[i % first.Length]}", null, int.MaxValue, entries, target));
        }

        return new TimelinePlan([.. week.Take(days)], week, people, new Dictionary<DateOnly, string>(), 6, 22, false, SortByStart: false,
            "Gesamtbetrieb", new DateTimeOffset(2026, 12, 11, 14, 5, 0, TimeSpan.Zero), "Max Beispiel");
    }

    [Fact]
    public void Crowd_ListsEveryEmployee_IncludingUnassigned_OnOnePage()
    {
        var plan = Crowd();
        var pdf = PlanTimelinePdf.Render(plan, Company);
        var text = PdfText.Of(pdf, "wochenplan-25");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(1);
        text.ShouldContain("Seite 001 von 001");
        foreach (var person in plan.People)
        {
            text.ShouldContain(PlanTimelinePdf.Compact(person.Name).Split(',')[0]);
        }

        // Ohne Einsatz: Nullzeile wie in der Vorlage; Abwesenheiten als Kurzzeichen; Lücke zwischen zwei Einsätzen als Pause.
        text.ShouldContain("00:00 00:00 0:00 0:00");
        text.ShouldContain("Abwesend");
        text.ShouldNotContain("Krank");
        text.ShouldNotContain("Urlaub");
        // Gedruckte Pläne hängen aus: auch mit dem Recht, Gründe zu sehen, steht dort nur „Abwesend“.
        PdfText.Of(PlanTimelinePdf.Render(plan with { ShowAbsenceReason = true }, Company)).ShouldNotContain("Krank");
        text.ShouldNotContain("PAUSE");
        text.ShouldNotContain("Besetzung");
    }

    [Fact]
    public void ManyEmployees_ContinueOnNextPage_WithRepeatedHeader()
    {
        var pdf = PlanTimelinePdf.Render(Crowd(70), Company);
        PdfText.Of(pdf, "wochenplan-70");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(2);
        var pages = document.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))).ToList();
        for (var i = 0; i < 2; i++)
        {
            pages[i].ShouldContain("Wochenplan");
            pages[i].ShouldContain($"Seite 00{i + 1} von 002");
            pages[i].ShouldContain("Mo 14.12.2026");
            pages[i].ShouldContain("von bis Pa. Std.");
        }

        pages[0].ShouldNotContain("Plan-Std./Tag");
        pages[1].ShouldContain("Plan-Std./Tag");
    }

    [Fact]
    public void Footer_SumsTargetAndPlanHours_ForDayAndWeek()
    {
        var week = Enumerable.Range(0, 7).Select(Monday.AddDays).ToList();
        Dictionary<DateOnly, decimal> Target() => week.Take(5).ToDictionary(d => d, _ => 8m);
        var people = new List<TimelinePerson>
        {
            new("Ahorn, Anton", null, 0, new Dictionary<DateOnly, TimelineDay> { [Monday] = new([Bar(7, 0, 15, 30, "2026-014 EFH Muster")]),
                [Monday.AddDays(1)] = new([Bar(7, 0, 15, 30, "2026-014 EFH Muster")]) }, Target()),
            new("Birke, Bruno", null, 0, new Dictionary<DateOnly, TimelineDay>(), Target()),
            new("Eiche, Carla", null, 0, new Dictionary<DateOnly, TimelineDay> { [Monday] = new([Bar(8, 0, 12, 0, "2026-021 MFH Lindenstraße")]) }, Target()),
        };
        var plan = new TimelinePlan([Monday], week, people, new Dictionary<DateOnly, string>(), 6, 22, false, false, "Gesamtbetrieb",
            new DateTimeOffset(2026, 12, 11, 14, 5, 0, TimeSpan.Zero), null);
        var text = PdfText.Of(PlanTimelinePdf.Render(plan, Company));
        // Tag: 8:00 (Pause 0:30) und 4:00 geplant, Soll 3 x 8:00. Woche: zusätzlich 8:00 am Dienstag, Soll 15 x 8:00.
        text.ShouldContain("Soll-Std./Tag:24:00");
        text.ShouldContain("Plan-Std./Tag:12:00");
        text.ShouldContain("Plan - Soll Std./Tag:-12:00");
        text.ShouldContain("Soll-Std./Woche:120:00");
        text.ShouldContain("Plan-Std./Woche:20:00");
        text.ShouldContain("Plan - Soll Std./Woche:-100:00");
        text.ShouldContain("Ahorn,Anton 07:00 15:30 0:30 8:00");
        text.ShouldContain("Birke,Bruno 00:00 00:00 0:00 0:00");
    }

    [Fact]
    public void Footer_WithoutTargets_LeavesSollOut()
    {
        var week = Enumerable.Range(0, 7).Select(Monday.AddDays).ToList();
        var people = new List<TimelinePerson>
        {
            new("Ahorn, Anton", null, 0, new Dictionary<DateOnly, TimelineDay> { [Monday] = new([Bar(7, 0, 15, 30, "2026-014 EFH Muster")]) }),
        };
        var plan = new TimelinePlan([Monday], week, people, new Dictionary<DateOnly, string>(), 6, 22, false, false, "Gesamtbetrieb",
            new DateTimeOffset(2026, 12, 11, 14, 5, 0, TimeSpan.Zero), null);
        var text = PdfText.Of(PlanTimelinePdf.Render(plan, Company));
        text.ShouldContain("Plan-Std./Tag:8:00");
        text.ShouldContain("Plan-Std./Woche:8:00");
        text.ShouldNotContain("Soll");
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
    public void Day_IsOnePage_WithHeadBarsTotalsAndLegend()
    {
        var pdf = PlanTimelinePdf.Render(Plan(1), Company);
        var text = PdfText.Of(pdf, "r137-wochenplan-tag");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(1);
        document.GetPage(1).Height.ShouldBeGreaterThan(document.GetPage(1).Width);
        foreach (var expected in new[]
        {
            "Wochenplan", "11.12.2026 15:05", "Seite 001 von 001", "Betrieb:", "Estrichbau Beispiel GmbH", "KW Woche: 51 / Jahr: 2026",
            "Gesamtbetrieb", "Mo 14.12.2026", "von", "bis", "Pa.", "Std.", "06", "19", "22", "Ahorn,Anton",
            "Abwesend", "00:00", "Soll-Std./Tag:", "Plan-Std./Tag:", "Plan - Soll Std./Tag:", "Soll-Std./Woche:", "Plan-Std./Woche:", "Plan - Soll Std./Woche:",
            "06:30", "16:45", "1:30", "EFH Muster",
        })
        {
            text.ShouldContain(expected);
        }

        text.ShouldNotContain("Besetzung");
        text.ShouldNotContain("PAUSE");
        text.ShouldNotContain("Hinweise");
        text.ShouldNotContain("Erstellt von");
        text.ShouldNotContain("–");
        text.ShouldNotContain("·");
        var fonts = document.GetPages().SelectMany(p => p.Letters).Select(l => l.FontName ?? string.Empty).Distinct().ToList();
        fonts.ShouldAllBe(f => f.Contains("Liberation", StringComparison.Ordinal), string.Join(", ", fonts));
    }

    [Fact]
    public void Week_HasOnePagePerDay_WithHeaderOnEveryPage()
    {
        var pdf = PlanTimelinePdf.Render(Plan(5, grouped: true), Company);
        PdfText.Of(pdf, "r137-wochenplan-woche");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(5);
        var pages = document.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))).ToList();
        pages[0].ShouldContain("Seite 001 von 005");
        pages[0].ShouldContain("Mo 14.12.2026");
        pages[0].ShouldContain("Kolonne Nord");
        pages[0].ShouldContain("Ohne Kolonne");
        for (var i = 1; i < 5; i++)
        {
            pages[i].ShouldContain("Wochenplan");
            pages[i].ShouldContain($"Seite 00{i + 1} von 005");
            pages[i].ShouldContain(Monday.AddDays(i).ToString("dd.MM.yyyy", PdfReport.German));
            pages[i].ShouldContain("Plan-Std./Tag");
        }

        // Wochensummen nur nach dem letzten gedruckten Tag der Woche.
        pages.Take(4).ShouldAllBe(p => !p.Contains("Plan-Std./Woche"));
        pages[4].ShouldContain("Plan-Std./Woche");
    }

    [Fact]
    public void Week_WithFortyOneEmployees_HasOnePagePerDay_AndWeekTotalsOnTheLastPage()
    {
        var pdf = PlanTimelinePdf.Render(Crowd(41, days: 6), Company);
        PdfText.Of(pdf, "wochenplan-41-woche");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(6);
        var pages = document.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))).ToList();
        for (var i = 0; i < 6; i++)
        {
            pages[i].ShouldContain($"Seite 00{i + 1} von 006");
            pages[i].ShouldContain("KW Woche: 51 / Jahr: 2026");
            pages[i].ShouldContain("Soll-Std./Tag:");
            pages[i].ShouldContain("Plan - Soll Std./Tag:");
        }

        pages.Take(5).ShouldAllBe(p => !p.Contains("Soll-Std./Woche"));
        pages[5].ShouldContain("Sa 19.12.2026");
        pages[5].ShouldContain("Soll-Std./Woche:");
        pages[5].ShouldContain("Plan - Soll Std./Woche:");
    }

    [Fact]
    public void WeekA3_FitsOnePagePerDay()
    {
        var pdf = PlanTimelinePdf.Render(Plan(7, format: TimelineFormat.A3Landscape), Company);
        PdfText.Of(pdf, "r137-wochenplan-woche-a3");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(7);
        document.GetPage(1).Width.ShouldBeGreaterThan(1190);
        string.Join(' ', document.GetPage(7).GetWords().Select(w => w.Text)).ShouldContain("So 20.12.2026");
    }

    [Fact]
    public void WeekA4Landscape_IsOptional()
    {
        var pdf = PlanTimelinePdf.Render(Plan(5, format: TimelineFormat.A4Landscape), Company);
        PdfText.Of(pdf, "r137-wochenplan-woche-a4-quer");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(5);
        document.GetPage(1).Width.ShouldBeGreaterThan(document.GetPage(1).Height);
    }

    [Fact]
    public void AbsenceText_NamesTheKind_OnlyWhenAllowed()
    {
        PlanTimelinePdf.AbsenceText("Krank", false, showReason: false).ShouldBe("Abwesend");
        PlanTimelinePdf.AbsenceText("Krank", true, showReason: false).ShouldBe("Abwesend (halber Tag)");
        PlanTimelinePdf.AbsenceText("Urlaub", false, showReason: true).ShouldBe("Abwesend (Urlaub)");
        PlanTimelinePdf.AbsenceText("abwesend", false, showReason: true).ShouldBe("Abwesend");
        PlanTimelinePdf.AbsenceText("Schulung", true, showReason: true).ShouldBe("Abwesend (Schulung, halber Tag)");
    }

    [Fact]
    public void Hours_AreWrittenAsHoursAndMinutes()
    {
        PlanTimelinePdf.Hours(510).ShouldBe("8:30");
        PlanTimelinePdf.Hours(45).ShouldBe("0:45");
        PlanTimelinePdf.Hours(-90).ShouldBe("-1:30");
    }
}
