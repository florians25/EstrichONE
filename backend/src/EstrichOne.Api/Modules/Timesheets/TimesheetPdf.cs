using System.Globalization;
using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>
/// PDF der Stundenzettel im Aufbau der Excel-Vorlage (Querformat) im ERP-Stil: Belegkopf mit Mitarbeiter und Monat, Seite 1 die Tage mit
/// Summenzeile, Seite 2 Lohnarten, Urlaub, Krankentage und Verpflegungsaufwand des Jahres, Stundenlohn und die Unterschriftsfelder. Sammel-PDF für den Steuerberater mit Übersicht vorneweg.
/// </summary>
internal static class TimesheetPdf
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Color Weekend = PdfReport.Shade;
    // Feiertage rot, Krank und Krank mit AU orange hinterlegt; die Tagesart in der Spalte Baustelle in derselben Farbe.
    private static readonly Color HolidayTint = Color.FromRgb(0xFB, 0xE3, 0xE3);
    private static readonly Color HolidayText = Color.FromRgb(0xB0, 0x1E, 0x1E);
    private static readonly Color SickTint = Color.FromRgb(0xFD, 0xEB, 0xD3);
    private static readonly Color SickText = Color.FromRgb(0xB3, 0x5A, 0x00);

    /// <summary>Spalten A bis M der Vorlage mit deren Überschriften; Baustelle (M bis O verbunden) als breites Feld für die Arbeitsbeschreibung.</summary>
    private static readonly (string Title, double Width, ParagraphAlignment Align)[] DayColumns =
    [
        ("Datum", 1.7, ParagraphAlignment.Left), ("Tag", 0.6, ParagraphAlignment.Left), ("Uhrzeit Anfang", 1.1, ParagraphAlignment.Center),
        ("Uhrzeit Ende", 1.1, ParagraphAlignment.Center), ("Pause", 1.0, ParagraphAlignment.Center), ("Arbeits-Dauer", 1.2, ParagraphAlignment.Right),
        ("Akkord", 1.9, ParagraphAlignment.Right), ("Anzahl Arbeiter", 1.2, ParagraphAlignment.Center), ("m²", 1.3, ParagraphAlignment.Right),
        ("Lohn", 1.9, ParagraphAlignment.Right), ("Zuschlag", 1.7, ParagraphAlignment.Right), ("Lohn gesamt", 2.0, ParagraphAlignment.Right),
        ("Baustelle", 10.0, ParagraphAlignment.Left),
    ];

    /// <summary>Platz der Spalte Baustelle in Punkt (10 cm abzüglich Abstand links 6 pt und rechts 1,5 pt), damit jeder Tag genau eine Zeile hoch bleibt.</summary>
    private const double SiteWidth = 10.0 / 2.54 * 72 - 6 - 1.5 - 1;

    /// <summary>Kästen der Jahresübersicht auf Seite 2 (Breiten in cm): Urlaub, Krankentage, Verpflegungsaufwand.</summary>
    private static readonly double[] VacationWidths = [3.4, 2.9, 2.5];
    private static readonly double[] SickWidths = [6.3, 2.0, 2.0];
    private static readonly double[] MealWidths = [2.3, 1.0, 2.3, 1.0];
    private const double BoxGap = 0.5;

    public static byte[] Single(PdfCompany company, TimesheetResponse sheet)
    {
        var (document, section) = PdfReport.Create($"Arbeitszeitnachweis {sheet.MonthTitle}", "Stundenzettel", company, landscape: true);
        AddSheet(section, company, sheet);
        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    public static byte[] Advisor(PdfCompany company, int year, int month, IReadOnlyList<TimesheetResponse> sheets, string? advisorName)
    {
        var monthTitle = TimesheetService.MonthTitle(year, month);
        var (document, section) = PdfReport.Create($"Lohnunterlagen {monthTitle}", "Stundenzettel für den Steuerberater", company, landscape: true);
        PdfReport.Head(section, $"Lohnunterlagen {monthTitle}",
        [
            ("Für", advisorName ?? "Steuerberater"), ("Mitarbeiter", sheets.Count.ToString(German)),
            ("Stand", sheets.Any(s => s.Status != TimesheetStatus.Closed) ? "Enthält Entwürfe" : "Alle abgeschlossen"),
            ("Erstellt am", PdfReport.DateTime(DateTimeOffset.UtcNow)),
        ]);
        section.AddParagraph("Übersicht", StyleNames.Heading2);
        var table = PdfReport.AddTable(section,
            ("Mitarbeiter", 3.8, ParagraphAlignment.Left), ("Pers.-Nr.", 1.6, ParagraphAlignment.Left), ("Status", 2.4, ParagraphAlignment.Left),
            ("Stunden", 1.6, ParagraphAlignment.Right), ("Akkord", 2.3, ParagraphAlignment.Right), ("Lohn/Gehalt", 2.4, ParagraphAlignment.Right),
            ("Abschlag", 2.2, ParagraphAlignment.Right), ("Urlaub Monat", 1.6, ParagraphAlignment.Right), ("Resturlaub", 1.7, ParagraphAlignment.Right),
            ("Krank Monat", 1.6, ParagraphAlignment.Right), ("Krank Jahr", 1.6, ParagraphAlignment.Right), ("Verpfl. Monat", 1.7, ParagraphAlignment.Right),
            ("Verpfl. Jahr", 2.2, ParagraphAlignment.Right));
        table.Format.Font.Size = 7.5;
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
        // Summenzeile nie allein auf der Folgeseite: mit der letzten Mitarbeiterzeile zusammenhalten.
        table.Rows[table.Rows.Count - 2].KeepWith = 1;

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

        foreach (var s in sheets)
        {
            section.AddPageBreak();
            AddSheet(section, company, s);
        }

        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    /// <summary>
    /// Stundenzettel eines Mitarbeiters auf zwei Seiten wie die Excel-Vorlage: Seite 1 alle Tage mit Summenzeile (je Tag eine Zeile, die Tabelle
    /// hält zusammen); Seite 2 Lohnarten, Urlaub, Krankentage und Verpflegungsaufwand des Jahres, Stundenlohn und die Unterschriftsfelder.
    /// </summary>
    private static void AddSheet(Section section, PdfCompany company, TimesheetResponse s)
    {
        PdfReport.Head(section, $"Arbeitszeitnachweis {s.MonthTitle}",
        [
            ("Mitarbeiter", s.EmployeeName), ("Personalnummer", s.PersonnelNumber),
            ("Stundenlohn", Money(s.HourlyRateEffective)), ("Zuschlag je Stunde", Money(s.SupplementEffective)),
            ("Status", s.Status == TimesheetStatus.Closed ? $"Abgeschlossen {PdfReport.Date(s.ClosedAt is { } c ? DateOnly.FromDateTime(c.LocalDateTime) : null)}" : $"Entwurf: {s.StatusText}"),
        ]);

        var table = PdfReport.AddTable(section, DayColumns);
        table.Format.Font.Size = 7;
        table.TopPadding = Unit.FromPoint(0.8);
        table.BottomPadding = Unit.FromPoint(0.8);
        table.LeftPadding = Unit.FromPoint(1.5);
        table.RightPadding = Unit.FromPoint(1.5);
        table.Format.LineSpacingRule = LineSpacingRule.Single;
        table.KeepTogether = true;
        table.Columns[DayColumns.Length - 1].LeftPadding = Unit.FromPoint(6);
        table.Rows[0].Format.Font.Size = 7;
        table.Rows[0].TopPadding = Unit.FromPoint(2);
        table.Rows[0].BottomPadding = Unit.FromPoint(2);
        foreach (var day in s.Days)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Center;
            FillDay(row, day);
        }

        var total = table.AddRow();
        total.Format.Font.Bold = true;
        total.Borders.Top.Width = 0.75;
        total.Borders.Top.Color = PdfReport.Text;
        total.Cells[0].AddParagraph("Summe");
        total.Cells[0].MergeRight = 4;
        total.Cells[5].AddParagraph(Duration(s.Totals.Minutes));
        total.Cells[6].AddParagraph(Money(s.Totals.Piece));
        total.Cells[8].AddParagraph(Number(s.Totals.Area));
        total.Cells[9].AddParagraph(Money(s.Totals.Wage));
        total.Cells[10].AddParagraph(Money(s.Totals.Supplement));
        total.Cells[11].AddParagraph(Money(s.Totals.Total));
        total.Cells[12].AddParagraph($"{s.Totals.AwayDays} Tage auswärts");
        total.TopPadding = Unit.FromPoint(2);
        total.BottomPadding = Unit.FromPoint(2);

        // Seite 2: Lohnarten (Zeilen 40 bis 48 der Vorlage).
        section.AddPageBreak();
        section.AddParagraph("Lohnarten", StyleNames.Heading2);
        var wages = PdfReport.AddTable(section,
            ("Lohnart", 5.2, ParagraphAlignment.Left), ("Einheit", 2.2, ParagraphAlignment.Left), ("Menge", 2.6, ParagraphAlignment.Right),
            ("Faktor", 2.6, ParagraphAlignment.Right), ("Betrag", 3.0, ParagraphAlignment.Right), ("", 0.8, ParagraphAlignment.Left),
            ("Zeitlohn Std", 2.4, ParagraphAlignment.Right), ("Bez. Std", 2.4, ParagraphAlignment.Right), ("Stundenlohn", 2.6, ParagraphAlignment.Right),
            ("Zuschlag je Stunde", 2.9, ParagraphAlignment.Right));
        wages.Format.Font.Size = 8;
        wages.TopPadding = Unit.FromPoint(1.2);
        wages.BottomPadding = Unit.FromPoint(1.2);
        wages.KeepTogether = true;
        for (var i = 0; i < s.Wages.Lines.Count; i++)
        {
            var line = s.Wages.Lines[i];
            var first = i == 0;
            var row = PdfReport.AddRow(wages, line.Name, line.Unit,
                line.Quantity is { } q ? (line.QuantityIsMoney ? Money(q) : Number(q)) : "", Money(line.Factor), Money(line.Amount), "",
                first ? Number(s.Wages.TimeWageHours) : "", first ? Number(s.Wages.PaidHours) : "",
                first ? Money(s.HourlyRateEffective) : "", first ? Money(s.SupplementEffective) : "");
            row.Cells[5].Borders.Bottom.Visible = false;
        }

        var gross = wages.AddRow();
        gross.Format.Font.Bold = true;
        gross.Borders.Top.Width = 0.75;
        gross.Borders.Top.Color = PdfReport.Text;
        gross.Cells[0].AddParagraph("Abschlag");
        gross.Cells[2].AddParagraph(Money(s.Wages.Advance));
        gross.Cells[3].AddParagraph("Lohn / Gehalt");
        gross.Cells[4].AddParagraph(Money(s.Wages.Gross));
        gross.Cells[5].Borders.Top.Visible = false;

        // Jahresübersicht: Urlaub, Krankentage (mit AU) und Verpflegungsaufwand nebeneinander.
        var y = s.YearSummary;
        section.AddParagraph($"Jahresübersicht {y.Year}", StyleNames.Heading2);
        AddYearBoxes(section, [VacationRows(y), SickRows(y), MealRows(y)], [VacationWidths, SickWidths, MealWidths]);

        if (!string.IsNullOrWhiteSpace(s.Header.Notes))
        {
            var notes = section.AddParagraph($"Bemerkungen: {s.Header.Notes}");
            notes.Format.SpaceBefore = Unit.FromPoint(8);
        }

        PdfReport.AddSignatures(section, 1.6,
            new PdfSignature("Mitarbeiter", "Datum, Unterschrift Mitarbeiter"),
            new PdfSignature($"Für {company.Name}", "Datum, Unterschrift Arbeitgeber", Stamp: true));
    }

    private static void FillDay(Row row, TimesheetDayView d)
    {
        var holiday = d.HolidayName is not null || d.Kind == TimesheetDayKind.Holiday;
        var sick = d.Kind is TimesheetDayKind.Sick or TimesheetDayKind.SickCertified;
        var shade = holiday ? HolidayTint : sick ? SickTint : d.Weekend ? Weekend : Colors.Transparent;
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
        var siteText = row.Cells[12].AddParagraph(PdfReport.Ellipsis(site, SiteWidth, PdfReport.Font, 7));
        if (holiday || sick) siteText.Format.Font.Color = holiday ? HolidayText : SickText;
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

    private sealed record SideRow(IReadOnlyList<SideCell> Cells, bool Title = false, bool Bold = false, bool Muted = false);

    private const ParagraphAlignment R = ParagraphAlignment.Right;

    /// <summary>Urlaub des Jahres (P8 bis R25): Urlaubsanspruch, Anspruch Vorjahr, Gesamtanspruch, Zeiträume mit Anzahl Tage und Resturlaub.</summary>
    private static List<SideRow> VacationRows(TimesheetYearSummary y)
    {
        var rows = new List<SideRow>
        {
            new([new($"Urlaub {y.Year}", 2)], Title: true),
            new([new("Urlaubsanspruch"), new("Anspruch Vorjahr", Align: R), new("Gesamtanspruch", Align: R)], Muted: true),
            new([new(Days(y.Entitlement)), new(Days(y.CarryOver), Align: R), new(Days(y.TotalEntitlement), Align: R)], Bold: true),
            new([new("Datum"), new("Anzahl Tage", Align: R), new("Resturlaub", Align: R)], Muted: true),
        };
        rows.AddRange(y.Vacation.Count == 0
            ? [new SideRow([new("Kein Urlaub genommen", 2)], Muted: true)]
            : y.Vacation.Select(p => new SideRow([new(p.Text), new(Days(p.Days), Align: R), new(Days(p.Running), Align: R)])));
        rows.Add(new SideRow([new("Genommen, Rest"), new(Days(y.VacationTaken), Align: R), new(Days(y.VacationRemaining), Align: R)], Bold: true));
        return rows;
    }

    /// <summary>Krankentage des Jahres (P26 bis R39), Krank und Krank mit AU gemeinsam; Zeiträume mit AU tragen das im Text.</summary>
    private static List<SideRow> SickRows(TimesheetYearSummary y)
    {
        var rows = new List<SideRow>
        {
            new([new($"Krankentage {y.Year}", 2)], Title: true),
            new([new("Datum"), new("Anzahl Tage", Align: R), new("Insgesamt", Align: R)], Muted: true),
        };
        rows.AddRange(y.Sick.Count == 0
            ? [new SideRow([new("Keine Krankentage", 2)], Muted: true)]
            : y.Sick.Select(p => new SideRow([new(p.Text), new(Days(p.Days), Align: R), new(Days(p.Running), Align: R)])));
        rows.Add(new SideRow([new("Krankentage gesamt, davon mit AU"), new(Days(y.SickTotal), Align: R), new(Days(y.SickCertifiedTotal), Align: R)], Bold: true));
        return rows;
    }

    /// <summary>Verpflegungsaufwand des Jahres (T8 bis W20): Tage mit mehr als 8 Stunden Abwesenheit vom Wohnort je Monat.</summary>
    private static List<SideRow> MealRows(TimesheetYearSummary y)
    {
        var rows = new List<SideRow>
        {
            new([new($"Verpflegungsaufwand {y.Year}", 3)], Title: true),
            new([new("Anzahl der Tage, an denen der", 3)], Muted: true),
            new([new("Mitarbeiter mehr als 8 Stunden", 3)], Muted: true),
            new([new("von seinem Wohnort abwesend war", 3)], Muted: true),
        };
        for (var m = 0; m < 6; m++)
        {
            rows.Add(new SideRow([new(MonthName(m + 1)), new(y.MealDays[m].ToString(German), Align: R), new(MonthName(m + 7)),
                new(y.MealDays[m + 6].ToString(German), Align: R)]));
        }

        rows.Add(new SideRow([new("Gesamt-Anzahl", 2), new(y.MealTotal.ToString(German), Align: R)], Bold: true));
        return rows;
    }

    /// <summary>Kästen nebeneinander in einer Tabelle (je Kasten eigene Spalten, dazwischen ein Abstand), Zeilen von oben gefüllt.</summary>
    private static void AddYearBoxes(Section section, IReadOnlyList<List<SideRow>> boxes, IReadOnlyList<double[]> widths)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Format.Font.Size = 7;
        table.Format.LineSpacingRule = LineSpacingRule.Single;
        table.TopPadding = Unit.FromPoint(1);
        table.BottomPadding = Unit.FromPoint(1);
        table.LeftPadding = Unit.FromPoint(2);
        table.RightPadding = Unit.FromPoint(2);
        table.KeepTogether = true;
        var first = new List<int>();
        for (var b = 0; b < boxes.Count; b++)
        {
            if (b > 0)
            {
                table.AddColumn(Unit.FromCentimeter(BoxGap));
            }

            first.Add(table.Columns.Count);
            foreach (var w in widths[b])
            {
                table.AddColumn(Unit.FromCentimeter(w));
            }
        }

        var count = boxes.Max(b => b.Count);
        for (var r = 0; r < count; r++)
        {
            var row = table.AddRow();
            for (var b = 0; b < boxes.Count; b++)
            {
                if (r < boxes[b].Count)
                {
                    FillSide(row, first[b], widths[b].Length, boxes[b][r]);
                }
            }
        }
    }

    private static void FillSide(Row row, int first, int width, SideRow side)
    {
        var column = first;
        foreach (var cell in side.Cells)
        {
            var target = row.Cells[column];
            var paragraph = target.AddParagraph(cell.Text);
            paragraph.Format.Alignment = cell.Align;
            target.MergeRight = cell.Merge;
            if (side.Title)
            {
                target.Shading.Color = PdfReport.Shade;
                paragraph.Format.Font.Bold = true;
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

        for (var c = first; c < first + width; c++)
        {
            row.Cells[c].Borders.Bottom.Width = 0.3;
            row.Cells[c].Borders.Bottom.Color = PdfReport.Line;
        }
    }

    private static string MonthName(int month) => new DateOnly(2000, month, 1).ToString("MMMM", German);

    public static string Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("N2", German) + " €";

    public static string Number(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("N2", German);

    public static string Hours(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("N2", German);

    public static string Days(decimal value) => value.ToString("0.##", German);

    /// <summary>Dauer wie im Excel-Format [h]:mm.</summary>
    public static string Duration(int minutes) => $"{minutes / 60}:{minutes % 60:00}";
}
