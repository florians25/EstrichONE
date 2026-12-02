using System.Globalization;
using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>
/// PDF der Stundenzettel im Aufbau der Excel-Vorlage (Querformat): links die Tage, rechts Urlaub, Krankentage und
/// Verpflegungsaufwand des Jahres, darunter die Lohnarten. Sammel-PDF für den Steuerberater mit Übersicht vorneweg.
/// </summary>
internal static class TimesheetPdf
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Color Weekend = Color.FromRgb(0xF1, 0xF3, 0xF5);
    private static readonly Color HolidayTint = Color.FromRgb(0xFD, 0xEC, 0xEA);
    private static readonly Color HighlightTint = Color.FromRgb(0xFF, 0xF8, 0xE1);

    private static readonly (string Title, double Width, ParagraphAlignment Align)[] DayColumns =
    [
        ("Datum", 1.55, ParagraphAlignment.Left), ("Tag", 0.65, ParagraphAlignment.Left), ("Anfang", 1.0, ParagraphAlignment.Center),
        ("Ende", 1.0, ParagraphAlignment.Center), ("Pause", 0.95, ParagraphAlignment.Center), ("Dauer", 1.0, ParagraphAlignment.Right),
        ("Akkord", 1.55, ParagraphAlignment.Right), ("Arb.", 0.7, ParagraphAlignment.Center), ("m²", 1.15, ParagraphAlignment.Right),
        ("Lohn", 1.6, ParagraphAlignment.Right), ("Zuschlag", 1.3, ParagraphAlignment.Right), ("Lohn gesamt", 1.75, ParagraphAlignment.Right),
        ("Baustelle", 4.1, ParagraphAlignment.Left),
    ];

    private const double Gap = 0.3;
    private static readonly double[] SideWidths = [2.45, 1.65, 2.45, 1.65];

    public static byte[] Single(PdfCompany company, TimesheetResponse sheet)
    {
        var (document, section) = PdfReport.Create($"Arbeitszeitnachweis {sheet.MonthTitle}", "Stundenzettel", company, landscape: true);
        AddSheet(section, company, sheet);
        return PdfReport.Render(document);
    }

    public static byte[] Advisor(PdfCompany company, int year, int month, IReadOnlyList<TimesheetResponse> sheets, string? advisorName)
    {
        var monthTitle = TimesheetService.MonthTitle(year, month);
        var (document, section) = PdfReport.Create($"Lohnunterlagen {monthTitle}", "Stundenzettel für den Steuerberater", company, landscape: true);
        section.AddParagraph($"Lohnunterlagen {monthTitle}", StyleNames.Heading1);
        PdfReport.AddFacts(section, 26.7,
            ("Betrieb", company.Name), ("Für", advisorName ?? "Steuerberater"), ("Mitarbeiter", sheets.Count.ToString(German)),
            ("Erstellt am", PdfReport.DateTime(DateTimeOffset.UtcNow)),
            ("Hinweis", sheets.Any(s => s.Status != TimesheetStatus.Closed)
                ? "Enthält noch nicht abgeschlossene Stundenzettel (gekennzeichnet als Entwurf)."
                : "Alle Stundenzettel sind abgeschlossen."));
        section.AddParagraph("Übersicht", StyleNames.Heading2);
        var table = PdfReport.AddTable(section,
            ("Mitarbeiter", 4.4, ParagraphAlignment.Left), ("Pers.-Nr.", 1.6, ParagraphAlignment.Left), ("Status", 2.6, ParagraphAlignment.Left),
            ("Stunden", 1.6, ParagraphAlignment.Right), ("Akkord", 2.0, ParagraphAlignment.Right), ("Lohn/Gehalt", 2.2, ParagraphAlignment.Right),
            ("Abschlag", 1.9, ParagraphAlignment.Right), ("Urlaub Monat", 1.6, ParagraphAlignment.Right), ("Resturlaub", 1.7, ParagraphAlignment.Right),
            ("Krank Monat", 1.6, ParagraphAlignment.Right), ("Krank Jahr", 1.6, ParagraphAlignment.Right), ("Verpfl. Monat", 1.7, ParagraphAlignment.Right),
            ("Verpfl. Jahr", 2.2, ParagraphAlignment.Right));
        table.Format.Font.Size = 8;
        foreach (var s in sheets)
        {
            PdfReport.AddRow(table, s.EmployeeName, s.PersonnelNumber ?? "", s.Status == TimesheetStatus.Closed ? s.StatusText : $"Entwurf ({s.StatusText})",
                Hours(s.Totals.Hours), Money(s.Totals.Piece), Money(s.Wages.Gross), Money(s.Wages.Advance), Days(s.Totals.VacationDays),
                Days(s.YearSummary.VacationRemaining), Days(s.Totals.SickDays), Days(s.YearSummary.SickTotal), s.Totals.AwayDays.ToString(German),
                s.YearSummary.MealTotal.ToString(German));
        }

        var sum = PdfReport.AddRow(table, "Summe", "", "", Hours(sheets.Sum(s => s.Totals.Hours)), Money(sheets.Sum(s => s.Totals.Piece)),
            Money(sheets.Sum(s => s.Wages.Gross)), Money(sheets.Sum(s => s.Wages.Advance)), Days(sheets.Sum(s => s.Totals.VacationDays)), "",
            Days(sheets.Sum(s => s.Totals.SickDays)), "", sheets.Sum(s => s.Totals.AwayDays).ToString(German), "");
        sum.Format.Font.Bold = true;
        sum.Shading.Color = PdfReport.Shade;

        section.AddParagraph("Lohnarten je Mitarbeiter", StyleNames.Heading2);
        var keys = sheets.SelectMany(s => s.Wages.Lines).Select(l => (l.Key, l.Name)).Distinct().ToList();
        var width = (26.7 - 4.4 - 2.2) / Math.Max(keys.Count, 1);
        var wageTable = PdfReport.AddTable(section, [("Mitarbeiter", 4.4, ParagraphAlignment.Left),
            .. keys.Select(k => (k.Name, width, ParagraphAlignment.Right)), ("Lohn/Gehalt", 2.2, ParagraphAlignment.Right)]);
        wageTable.Format.Font.Size = 7.5;
        foreach (var s in sheets)
        {
            PdfReport.AddRow(wageTable, [s.EmployeeName, .. keys.Select(k => s.Wages.Lines.FirstOrDefault(l => l.Key == k.Key) is { } line
                ? (line.Unit == "Stunden" && line.Key != "piecework" ? $"{Hours(line.Quantity ?? 0)} h\n{Money(line.Amount)}" : Money(line.Amount)) : ""),
                Money(s.Wages.Gross)]);
        }

        var note = section.AddParagraph("Je Mitarbeiter folgt der vollständige Stundenzettel mit allen Tagen, Jahresurlaub (Anspruch, Vorjahr, genommen, Rest), "
            + "Krankentagen im laufenden Jahr, Verpflegungsaufwand und Lohnarten.");
        note.Style = "Muted";
        note.Format.SpaceBefore = Unit.FromPoint(6);

        foreach (var s in sheets)
        {
            section.AddPageBreak();
            AddSheet(section, company, s);
        }

        return PdfReport.Render(document);
    }

    private static void AddSheet(Section section, PdfCompany company, TimesheetResponse s)
    {
        var accent = PdfReport.Accent(company);
        var head = section.AddTable();
        head.Borders.Width = 0;
        foreach (var w in new[] { 8.2, 5.0, 3.4, 3.4, 3.3, 3.4 })
        {
            head.AddColumn(Unit.FromCentimeter(w));
        }

        var labels = head.AddRow();
        labels.Format.Font.Size = 7.5;
        labels.Format.Font.Color = PdfReport.Muted;
        var values = head.AddRow();
        values.Format.Font.Size = 10;
        values.Format.Font.Bold = true;
        var title = labels.Cells[0].AddParagraph();
        title.AddFormattedText("Arbeitszeitnachweis", new Font { Size = 13, Bold = true, Color = accent });
        labels.Cells[0].MergeDown = 1;
        labels.Cells[0].VerticalAlignment = VerticalAlignment.Center;
        labels.Cells[0].AddParagraph(s.MonthTitle).Format.Font.Size = 11;
        (string Label, string Value)[] facts =
        [
            ("Mitarbeiter", s.EmployeeName), ("Personalnummer", s.PersonnelNumber ?? "–"), ("Stundenlohn", Money(s.HourlyRateEffective)),
            ("Zuschlag je Stunde", Money(s.SupplementEffective)),
            ("Status", s.Status == TimesheetStatus.Closed ? $"Abgeschlossen {PdfReport.Date(s.ClosedAt is { } c ? DateOnly.FromDateTime(c.LocalDateTime) : null)}" : $"Entwurf: {s.StatusText}"),
        ];
        for (var i = 0; i < facts.Length; i++)
        {
            labels.Cells[i + 1].AddParagraph(facts[i].Label);
            values.Cells[i + 1].AddParagraph(facts[i].Value);
        }

        values.BottomPadding = Unit.FromPoint(5);
        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(2);

        var side = SideRows(s);
        var columns = DayColumns.Concat([("", Gap, ParagraphAlignment.Left)])
            .Concat(SideWidths.Select(w => ("", w, ParagraphAlignment.Left))).ToArray();
        var table = PdfReport.AddTable(section, columns);
        table.Format.Font.Size = 7;
        table.TopPadding = Unit.FromPoint(0.8);
        table.BottomPadding = Unit.FromPoint(0.8);
        table.LeftPadding = Unit.FromPoint(2);
        table.RightPadding = Unit.FromPoint(2);
        var header = table.Rows[0];
        header.Format.Font.Size = 7;
        header.Shading.Color = Colors.Transparent;
        for (var i = 0; i < DayColumns.Length; i++)
        {
            header.Cells[i].Shading.Color = PdfReport.Shade;
        }

        var firstSide = DayColumns.Length + 1;
        var rowCount = Math.Max(s.Days.Count, side.Count);
        for (var r = 0; r < rowCount; r++)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Center;
            if (r < s.Days.Count)
            {
                FillDay(row, s.Days[r]);
            }

            if (r < side.Count)
            {
                FillSide(row, firstSide, side[r], accent);
            }
        }

        var total = table.AddRow();
        total.Format.Font.Bold = true;
        for (var i = 0; i < DayColumns.Length; i++)
        {
            total.Cells[i].Shading.Color = PdfReport.Shade;
            total.Cells[i].Borders.Top.Width = 0.75;
            total.Cells[i].Borders.Top.Color = PdfReport.Line;
        }

        total.Cells[0].AddParagraph("Summe");
        total.Cells[0].MergeRight = 4;
        total.Cells[5].AddParagraph(Duration(s.Totals.Minutes));
        total.Cells[6].AddParagraph(Money(s.Totals.Piece));
        total.Cells[8].AddParagraph(Number(s.Totals.Area));
        total.Cells[9].AddParagraph(Money(s.Totals.Wage));
        total.Cells[10].AddParagraph(Money(s.Totals.Supplement));
        total.Cells[11].AddParagraph(Money(s.Totals.Total));
        total.Cells[12].AddParagraph($"{s.Totals.AwayDays} Tage auswärts");

        // Lohnarten (Zeilen 40 bis 48 der Vorlage).
        var heading = section.AddParagraph("Lohnarten", StyleNames.Heading2);
        heading.Format.SpaceBefore = Unit.FromPoint(8);
        var wages = PdfReport.AddTable(section,
            ("Lohnart", 6.0, ParagraphAlignment.Left), ("Einheit", 2.4, ParagraphAlignment.Left), ("Menge", 2.6, ParagraphAlignment.Right),
            ("Faktor", 2.6, ParagraphAlignment.Right), ("Betrag", 3.0, ParagraphAlignment.Right), ("", 0.6, ParagraphAlignment.Left),
            ("Zeitlohn Std", 2.6, ParagraphAlignment.Right), ("Bez. Std", 2.6, ParagraphAlignment.Right));
        wages.Format.Font.Size = 8;
        wages.Rows[0].Cells[5].Shading.Color = Colors.Transparent;
        for (var i = 0; i < s.Wages.Lines.Count; i++)
        {
            var line = s.Wages.Lines[i];
            var row = PdfReport.AddRow(wages, line.Name, line.Unit,
                line.Quantity is { } q ? (line.QuantityIsMoney ? Money(q) : Number(q)) : "", Money(line.Factor), Money(line.Amount), "",
                i == 0 ? Number(s.Wages.TimeWageHours) : "", i == 0 ? Number(s.Wages.PaidHours) : "");
            row.Cells[5].Borders.Bottom.Visible = false;
        }

        var gross = wages.AddRow();
        gross.Format.Font.Bold = true;
        gross.Shading.Color = HighlightTint;
        gross.Cells[0].AddParagraph("Abschlag");
        gross.Cells[2].AddParagraph(Money(s.Wages.Advance));
        gross.Cells[3].AddParagraph("Lohn / Gehalt");
        gross.Cells[4].AddParagraph(Money(s.Wages.Gross));
        gross.Cells[5].Shading.Color = Colors.Transparent;
        gross.KeepWith = 0;

        if (!string.IsNullOrWhiteSpace(s.Header.Notes))
        {
            var notes = section.AddParagraph($"Bemerkungen: {s.Header.Notes}");
            notes.Format.SpaceBefore = Unit.FromPoint(6);
        }

        var rule = section.AddParagraph(
            "Arbeitsdauer = Ende minus Anfang minus Pause; Lohn = Dauer × Stundenlohn; Lohn gesamt = Lohn + Zuschlag. Lohn/Gehalt = Summe der Beträge der Lohnarten; "
            + "der Abschlag ist ausgewiesen, nicht abgezogen. Zeitlohn Std = Summe der Arbeitsdauer, Bez. Std = Zeitlohn Std plus bezahlte Abwesenheitsstunden.");
        rule.Style = "Muted";
        rule.Format.Font.Size = 7;
        rule.Format.SpaceBefore = Unit.FromPoint(6);

        var signature = section.AddTable();
        signature.Borders.Width = 0;
        signature.AddColumn(Unit.FromCentimeter(8));
        signature.AddColumn(Unit.FromCentimeter(2));
        signature.AddColumn(Unit.FromCentimeter(8));
        var space = signature.AddRow();
        space.Height = Unit.FromCentimeter(1.2);
        var line1 = signature.AddRow();
        line1.Cells[0].Borders.Top.Width = 0.5;
        line1.Cells[2].Borders.Top.Width = 0.5;
        line1.Cells[0].AddParagraph("Datum, Unterschrift Mitarbeiter").Style = "Muted";
        line1.Cells[2].AddParagraph("Datum, Unterschrift Arbeitgeber").Style = "Muted";
    }

    private static void FillDay(Row row, TimesheetDayView d)
    {
        var shade = d.HolidayName is not null ? HolidayTint : d.Weekend ? Weekend : Colors.Transparent;
        for (var i = 0; i < DayColumns.Length; i++)
        {
            row.Cells[i].Shading.Color = shade;
            row.Cells[i].Borders.Bottom.Width = 0.3;
            row.Cells[i].Borders.Bottom.Color = PdfReport.Line;
        }

        var worked = d.Minutes > 0;
        row.Cells[0].AddParagraph(d.Date.ToString("dd.MM.yyyy", German));
        row.Cells[1].AddParagraph(d.Weekday);
        row.Cells[2].AddParagraph(d.Start?.ToString("HH:mm", German) ?? "");
        row.Cells[3].AddParagraph(d.End?.ToString("HH:mm", German) ?? "");
        row.Cells[4].AddParagraph(d.BreakMinutes is > 0 ? Duration(d.BreakMinutes.Value) : "");
        row.Cells[5].AddParagraph(worked ? Duration(d.Minutes) : "");
        row.Cells[6].AddParagraph(d.PieceAmount is { } piece ? Money(piece) : "");
        row.Cells[7].AddParagraph(d.Workers?.ToString(German) ?? "");
        row.Cells[8].AddParagraph(d.Area is { } area ? Number(area) : "");
        row.Cells[9].AddParagraph(worked ? Money(d.Wage) : "");
        row.Cells[10].AddParagraph(worked && d.Supplement != 0 ? Money(d.Supplement) : "");
        row.Cells[11].AddParagraph(worked ? Money(d.Total) : "");
        var site = string.Join(", ", new[] { KindText(d), d.Site, d.Note }.Where(t => !string.IsNullOrWhiteSpace(t)));
        row.Cells[12].AddParagraph(Shorten(site, 34));
    }

    public static string? KindText(TimesheetDayView d)
    {
        var half = d.KindFraction < 1 ? " (halber Tag)" : string.Empty;
        return d.Kind switch
        {
            TimesheetDayKind.Vacation => "Urlaub" + half,
            TimesheetDayKind.Sick => "Krank" + half,
            TimesheetDayKind.SickCertified => "Krank mit AU" + half,
            TimesheetDayKind.Holiday => d.HolidayName is { } name ? $"Feiertag: {name}" : "Feiertag",
            TimesheetDayKind.Unpaid => "Unbezahlter Urlaub" + half,
            TimesheetDayKind.BadWeather => "Schlechtwetter" + half,
            TimesheetDayKind.OtherPaid => "Bezahlte Abwesenheit" + half,
            _ => d.HolidayName is { } h ? h : null,
        };
    }

    private sealed record SideCell(string Text, int Merge = 0, ParagraphAlignment Align = ParagraphAlignment.Left);

    private sealed record SideRow(IReadOnlyList<SideCell> Cells, bool Title = false, bool Bold = false, bool Muted = false, bool Blank = false);

    private static List<SideRow> SideRows(TimesheetResponse s)
    {
        var y = s.YearSummary;
        const ParagraphAlignment R = ParagraphAlignment.Right;
        var rows = new List<SideRow>
        {
            new([new($"Urlaub {y.Year}", 3)], Title: true),
            new([new("Anspruch"), new(Days(y.Entitlement), Align: R), new("Vorjahr"), new(Days(y.CarryOver), Align: R)]),
            new([new("Gesamtanspruch", 2), new(Days(y.TotalEntitlement), Align: R)], Bold: true),
            new([new("Zeitraum", 1), new("Tage", Align: R), new("Resturlaub", Align: R)], Muted: true),
        };
        rows.AddRange(y.Vacation.Count == 0
            ? [new SideRow([new("Kein Urlaub genommen", 3)], Muted: true)]
            : y.Vacation.Select(p => new SideRow([new(p.Text, 1), new(Days(p.Days), Align: R), new(Days(p.Running), Align: R)])));
        rows.Add(new SideRow([new("Genommen, Rest", 1), new(Days(y.VacationTaken), Align: R), new(Days(y.VacationRemaining), Align: R)], Bold: true));
        rows.Add(new SideRow([], Blank: true));
        rows.Add(new SideRow([new($"Krankentage {y.Year}", 3)], Title: true));
        rows.Add(new SideRow([new("Zeitraum", 1), new("Tage", Align: R), new("Insgesamt", Align: R)], Muted: true));
        rows.AddRange(y.Sick.Count == 0
            ? [new SideRow([new("Keine Krankentage", 3)], Muted: true)]
            : y.Sick.Select(p => new SideRow([new(p.Text, 1), new(Days(p.Days), Align: R), new(Days(p.Running), Align: R)])));
        rows.Add(new SideRow([], Blank: true));
        rows.Add(new SideRow([new($"Verpflegungsaufwand {y.Year}", 3)], Title: true));
        rows.Add(new SideRow([new("Tage mit mehr als 8 Stunden Abwesenheit vom Wohnort", 3)], Muted: true));
        for (var m = 0; m < 6; m++)
        {
            rows.Add(new SideRow([new(MonthName(m + 1)), new(y.MealDays[m].ToString(German), Align: R), new(MonthName(m + 7)),
                new(y.MealDays[m + 6].ToString(German), Align: R)]));
        }

        rows.Add(new SideRow([new("Gesamt-Anzahl", 2), new(y.MealTotal.ToString(German), Align: R)], Bold: true));
        return rows;
    }

    private static void FillSide(Row row, int first, SideRow side, Color accent)
    {
        if (side.Blank)
        {
            return;
        }

        var column = first;
        foreach (var cell in side.Cells)
        {
            var target = row.Cells[column];
            var paragraph = target.AddParagraph(cell.Text);
            paragraph.Format.Alignment = cell.Align;
            target.MergeRight = cell.Merge;
            target.Borders.Bottom.Width = 0.3;
            target.Borders.Bottom.Color = PdfReport.Line;
            if (side.Title)
            {
                target.Shading.Color = PdfReport.Shade;
                paragraph.Format.Font.Bold = true;
                paragraph.Format.Font.Color = accent;
            }

            if (side.Bold)
            {
                paragraph.Format.Font.Bold = true;
            }

            if (side.Muted)
            {
                paragraph.Format.Font.Color = PdfReport.Muted;
            }

            column += cell.Merge + 1;
        }

        // Rest der Zeile ohne Linie lassen, damit die Kästen sauber wirken.
        for (var c = column; c < first + SideWidths.Length; c++)
        {
            row.Cells[c].Borders.Bottom.Width = 0.3;
            row.Cells[c].Borders.Bottom.Color = PdfReport.Line;
        }
    }

    private static string MonthName(int month) => new DateOnly(2000, month, 1).ToString("MMMM", German);

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    public static string Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("N2", German) + " €";

    public static string Number(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("N2", German);

    public static string Hours(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("N2", German);

    public static string Days(decimal value) => value.ToString("0.##", German);

    /// <summary>Dauer wie im Excel-Format [h]:mm.</summary>
    public static string Duration(int minutes) => $"{minutes / 60}:{minutes % 60:00}";
}
