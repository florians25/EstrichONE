using System.Globalization;

namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>
/// Excel-Export im Aufbau der Vorlage „Arbeitszeitnachweis“ (ein Blatt je Mitarbeiter) mit den Formeln der Vorlage:
/// Arbeitsdauer =MOD(Ende-Anfang-Pause;1), Lohn =Dauer*24*$M$6, Zuschlag =Dauer*24*$M$7, Lohn gesamt =J+K, Gesamtanspruch,
/// Resturlaub, Krankentage insgesamt, Verpflegungstage gesamt, Lohnarten und Lohn/Gehalt =SUMME(Beträge).
/// </summary>
internal static class TimesheetExcel
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string Yellow = "FFFFFF99";
    private const string WeekendFill = "FFFFE699";
    private const string HolidayFill = "FFF8CBAD";
    private const string Money = "#,##0.00\\ \"€\"";
    private const string Time = "[h]:mm";

    // Spalten der Vorlage.
    private const int A = 1, B = 2, C = 3, D = 4, E = 5, F = 6, G = 7, H = 8, I = 9, J = 10, K = 11, L = 12, M = 13, N = 14, P = 16, Q = 17, R = 18, T = 20, U = 21,
        V = 22, W = 23, X = 24;

    private const int FirstDayRow = 9;
    private const int LastDayRow = 39;
    private const int SumRow = 40;

    public static byte[] Build(IReadOnlyList<TimesheetResponse> sheets)
    {
        var writer = new XlsxWriter();
        foreach (var s in sheets)
        {
            Sheet(writer.AddSheet(s.EmployeeName), s);
        }

        return writer.Save();
    }

    private static XlsxStyle Cell(string? format = null, string? fill = null, bool bold = false, string? align = null) =>
        new(format, bold, 10, fill, Border: true, Align: align);

    private static void Sheet(XlsxSheet sheet, TimesheetResponse s)
    {
        foreach (var (column, width) in new[]
        {
            (A, 11.3), (B, 5.0), (C, 7.0), (D, 7.0), (E, 6.3), (F, 8.0), (G, 11.0), (H, 7.5), (I, 9.0), (J, 11.5), (K, 10.0), (L, 12.0), (M, 18.0), (N, 14.0),
            (15, 2.0), (P, 18.0), (Q, 12.0), (R, 12.0), (19, 2.0), (T, 11.0), (U, 6.0), (V, 11.0), (W, 6.0), (X, 4.0),
        })
        {
            sheet.Width(column, width);
        }

        var firstDay = new DateOnly(s.Year, s.Month, 1);
        sheet.Text(1, A, "Arbeitszeitnachweis", new XlsxStyle(Bold: true, FontSize: 14));
        sheet.Merge("A1:E2");
        sheet.Number(1, F, Serial(firstDay), new XlsxStyle("[$-407]mmmm\\ yyyy", Bold: true, FontSize: 14, Align: "right"));
        sheet.Merge("F1:N2");
        sheet.Text(4, A, s.EmployeeName, new XlsxStyle(Bold: true, FontSize: 12));
        sheet.Merge("A4:E4");
        sheet.Text(5, A, s.PersonnelNumber is null ? null : $"Personalnummer {s.PersonnelNumber}");
        sheet.Merge("A5:D5");
        sheet.Text(5, L, s.Status == TimesheetStatus.Closed ? "Abgeschlossen" : $"Entwurf: {s.StatusText}", new XlsxStyle(Color: "FF5B6773"));
        sheet.Merge("L5:N5");
        sheet.Text(6, L, "Stundenlohn", Cell(bold: true));
        sheet.Number(6, M, s.HourlyRateEffective, Cell(Money, Yellow, true));
        sheet.Merge("M6:N6");
        sheet.Text(7, L, "Zuschlag je Std.", Cell(bold: true));
        sheet.Number(7, M, s.SupplementEffective, Cell(Money));
        sheet.Merge("M7:N7");

        var header = new XlsxStyle(Bold: true, Fill: Yellow, Border: true, Align: "center", Wrap: true);
        string[] titles = ["Datum", "Tag", "Uhrzeit Anfang", "Uhrzeit Ende", "Pause", "Arbeits-Dauer", "Akkord", "Anzahl Arbeiter", "m²", "Lohn", "Zuschlag",
            "Lohn gesamt", "Baustelle"];
        for (var i = 0; i < titles.Length; i++)
        {
            sheet.Text(8, A + i, titles[i], header);
        }

        sheet.Text(8, N, null, header);
        sheet.Merge("M8:N8");
        sheet.Height(8, 40);

        for (var index = 0; index < s.Days.Count && index <= LastDayRow - FirstDayRow; index++)
        {
            var d = s.Days[index];
            var row = FirstDayRow + index;
            var fill = d.HolidayName is not null ? HolidayFill : d.Weekend ? WeekendFill : null;
            if (index == 0)
            {
                sheet.Formula(row, A, "F1", Serial(d.Date), Cell("dd/mm/yyyy", fill));
            }
            else
            {
                sheet.Formula(row, A, $"A{row - 1}+1", Serial(d.Date), Cell("dd/mm/yyyy", fill));
            }

            sheet.Formula(row, B, $"A{row}", Serial(d.Date), Cell("[$-407]ddd", fill));
            sheet.Number(row, C, d.Start is { } start ? Fraction(start.Hour * 60 + start.Minute) : null, Cell(Time, fill, align: "center"));
            sheet.Number(row, D, d.End is { } end ? Fraction(end.Hour * 60 + end.Minute) : null, Cell(Time, fill, align: "center"));
            sheet.Number(row, E, d.BreakMinutes is { } pause ? Fraction(pause) : null, Cell(Time, fill, align: "center"));
            sheet.Formula(row, F, $"IF(OR(C{row}=\"\",D{row}=\"\"),0,MOD(D{row}-C{row}-E{row},1))", Fraction(d.Minutes), Cell(Time, fill, align: "center"));
            sheet.Number(row, G, d.PieceAmount, Cell(Money, fill));
            sheet.Number(row, H, d.Workers, Cell("0", fill, align: "center"));
            sheet.Number(row, I, d.Area, Cell("0.00", fill));
            sheet.Formula(row, J, $"F{row}*24*$M$6", d.Wage, Cell(Money, fill));
            sheet.Formula(row, K, $"F{row}*24*$M$7", d.Supplement, Cell(Money, fill));
            sheet.Formula(row, L, $"J{row}+K{row}", d.Total, Cell(Money, fill));
            var site = string.Join(", ", new[] { TimesheetPdf.KindText(d), d.Site, d.Note, d.Away ? "auswärts" : null }.Where(t => !string.IsNullOrWhiteSpace(t)));
            sheet.Text(row, M, site, Cell(fill: fill));
            sheet.Text(row, N, null, Cell(fill: fill));
            sheet.Merge($"M{row}:N{row}");
        }

        var sum = Cell(bold: true, fill: Yellow);
        sheet.Text(SumRow, A, "Summe", sum);
        sheet.Merge($"A{SumRow}:E{SumRow}");
        sheet.Formula(SumRow, F, $"SUM(F{FirstDayRow}:F{LastDayRow})", Fraction(s.Totals.Minutes), Cell(Time, Yellow, true, "center"));
        sheet.Formula(SumRow, G, $"SUM(G{FirstDayRow}:G{LastDayRow})", s.Totals.Piece, Cell(Money, Yellow, true));
        sheet.Formula(SumRow, I, $"SUM(I{FirstDayRow}:I{LastDayRow})", s.Totals.Area, Cell("0.00", Yellow, true));
        sheet.Formula(SumRow, J, $"SUM(J{FirstDayRow}:J{LastDayRow})", s.Totals.Wage, Cell(Money, Yellow, true));
        sheet.Formula(SumRow, K, $"SUM(K{FirstDayRow}:K{LastDayRow})", s.Totals.Supplement, Cell(Money, Yellow, true));
        sheet.Formula(SumRow, L, $"SUM(L{FirstDayRow}:L{LastDayRow})", s.Totals.Total, Cell(Money, Yellow, true));

        Wages(sheet, s);
        Year(sheet, s);
    }

    private static void Wages(XlsxSheet sheet, TimesheetResponse s)
    {
        var top = SumRow + 2;
        var header = new XlsxStyle(Bold: true, Fill: Yellow, Border: true, Align: "center");
        (int Column, string Title, string Merge)[] heads =
        [
            (A, "Lohnart", $"A{top}:C{top}"), (D, "Einheit", $"D{top}:E{top}"), (F, "Menge", $"F{top}:G{top}"), (I, "Faktor", $"I{top}:J{top}"),
            (K, "Betrag", $"K{top}:L{top}"), (M, "Zeitlohn Std", string.Empty), (N, "Bez.Std", string.Empty),
        ];
        foreach (var (column, title, merge) in heads)
        {
            sheet.Text(top, column, title, header);
            if (merge.Length > 0)
            {
                sheet.Merge(merge);
            }
        }

        var bold = Cell(bold: true);
        var first = top + 1;
        var row = first;
        var hourRows = new List<int>();
        foreach (var line in s.Wages.Lines)
        {
            sheet.Text(row, A, line.Name, bold);
            sheet.Merge($"A{row}:C{row}");
            sheet.Text(row, D, line.Unit, bold);
            sheet.Merge($"D{row}:E{row}");
            sheet.Merge($"F{row}:G{row}");
            sheet.Merge($"I{row}:J{row}");
            sheet.Merge($"K{row}:L{row}");
            switch (line.Key)
            {
                case "piecework":
                    sheet.Formula(row, F, $"SUM(G{FirstDayRow}:G{LastDayRow})", line.Quantity ?? 0, Cell(Money, Yellow, true));
                    sheet.Number(row, I, 0, Cell(Money, bold: true));
                    sheet.Formula(row, K, $"SUM(G{FirstDayRow}:G{LastDayRow})", line.Amount, Cell(Money, Yellow, true));
                    break;
                case "christmas":
                    sheet.Text(row, F, null, Cell(fill: Yellow));
                    sheet.Number(row, I, 0, Cell(Money, bold: true));
                    sheet.Number(row, K, line.Amount, Cell(Money, Yellow, true));
                    break;
                default:
                    sheet.Number(row, F, line.Quantity, Cell("0.00", Yellow, true));
                    if (line.Key is "vacation" or "holiday" or "sickPay" or "otherPaid")
                    {
                        sheet.Formula(row, I, "$M$6", line.Factor, Cell(Money, bold: true));
                    }
                    else
                    {
                        sheet.Number(row, I, line.Factor, Cell(Money, bold: true));
                    }

                    sheet.Formula(row, K, $"F{row}*I{row}", line.Amount, Cell(Money, Yellow, true));
                    if (line.Unit == "Stunden")
                    {
                        hourRows.Add(row);
                    }

                    break;
            }

            if (row == first)
            {
                sheet.Formula(row, M, $"F{SumRow}*24", s.Wages.TimeWageHours, Cell("0.00", bold: true));
            }

            row++;
        }

        // Bezahlte Stunden: Zeitlohn plus alle Lohnarten in Stunden (außer Akkord).
        sheet.Formula(first, N, string.Join("+", new[] { $"M{first}" }.Concat(hourRows.Select(r => $"F{r}"))), s.Wages.PaidHours, Cell("0.00", bold: true));
        var last = row - 1;
        var total = Cell(Money, "FFFFFF00", true);
        sheet.Text(row, A, "Abschlag", Cell(bold: true, fill: "FFFFFF00"));
        sheet.Merge($"A{row}:E{row}");
        sheet.Number(row, F, s.Wages.Advance, total);
        sheet.Merge($"F{row}:G{row}");
        sheet.Text(row, I, "Lohn / Gehalt", Cell(bold: true, fill: "FFFFFF00", align: "center"));
        sheet.Merge($"I{row}:L{row}");
        sheet.Formula(row, M, $"SUM(K{first}:L{last})", s.Wages.Gross, total);
        sheet.Merge($"M{row}:N{row}");
        if (!string.IsNullOrWhiteSpace(s.Header.Notes))
        {
            sheet.Text(row + 2, A, $"Bemerkungen: {s.Header.Notes}");
        }

        sheet.Text(row + 5, B, "Unterschrift Mitarbeiter", new XlsxStyle(Color: "FF5B6773"));
    }

    private static void Year(XlsxSheet sheet, TimesheetResponse s)
    {
        var y = s.YearSummary;
        var title = new XlsxStyle(Bold: true, FontSize: 11, Fill: Yellow, Border: true, Align: "center");
        var head = Cell(bold: true, align: "center");
        sheet.Text(8, P, $"Urlaub {y.Year}", title);
        sheet.Text(8, Q, null, title);
        sheet.Text(8, R, null, title);
        sheet.Merge("P8:R8");
        sheet.Text(9, P, "Urlaubanspruch", head);
        sheet.Text(9, Q, "Anspruch Vorjahr", head);
        sheet.Text(9, R, "Gesamtanspruch", head);
        sheet.Number(10, P, y.Entitlement, Cell("0.##", align: "center"));
        sheet.Number(10, Q, y.CarryOver, Cell("0.##", align: "center"));
        sheet.Formula(10, R, "P10+Q10", y.TotalEntitlement, Cell("0.##", bold: true, align: "center"));
        sheet.Text(12, P, "Datum", head);
        sheet.Text(12, Q, "Anzahl Tage", head);
        sheet.Text(12, R, "Resturlaub", head);
        var row = 13;
        var previous = "R10";
        foreach (var period in y.Vacation)
        {
            sheet.Text(row, P, period.Text, Cell());
            sheet.Number(row, Q, period.Days, Cell("0.##", align: "center"));
            sheet.Formula(row, R, $"{previous}-Q{row}", period.Running, Cell("0.##", align: "center"));
            previous = $"R{row}";
            row++;
        }

        var sick = Math.Max(26, row + 1);
        sheet.Text(sick, P, $"Krankentage {y.Year}", title);
        sheet.Text(sick, Q, null, title);
        sheet.Text(sick, R, null, title);
        sheet.Merge($"P{sick}:R{sick}");
        sheet.Text(sick + 1, P, "Datum", head);
        sheet.Text(sick + 1, Q, "Anzahl Tage", head);
        sheet.Text(sick + 1, R, "Insgesamt", head);
        row = sick + 2;
        previous = string.Empty;
        foreach (var period in y.Sick)
        {
            sheet.Text(row, P, period.Text, Cell());
            sheet.Number(row, Q, period.Days, Cell("0.##", align: "center"));
            sheet.Formula(row, R, previous.Length == 0 ? $"Q{row}" : $"{previous}+Q{row}", period.Running, Cell("0.##", align: "center"));
            previous = $"R{row}";
            row++;
        }

        sheet.Text(8, T, $"Verpflegungsaufwand {y.Year}", title);
        foreach (var column in new[] { U, V, W, X })
        {
            sheet.Text(8, column, null, title);
        }

        sheet.Merge("T8:X8");
        sheet.Text(9, T, "Anzahl der Tage an denen der AN mehr als 8 Stunden");
        sheet.Merge("T9:X9");
        sheet.Text(10, T, "von seinem Wohnort abwesend war");
        sheet.Merge("T10:X10");
        var german = CultureInfo.GetCultureInfo("de-DE");
        for (var m = 0; m < 6; m++)
        {
            sheet.Text(12 + m, T, new DateOnly(2000, m + 1, 1).ToString("MMMM", german), Cell());
            sheet.Number(12 + m, U, y.MealDays[m], Cell("0", bold: true, align: "center"));
            sheet.Text(12 + m, V, new DateOnly(2000, m + 7, 1).ToString("MMMM", german), Cell());
            sheet.Number(12 + m, W, y.MealDays[m + 6], Cell("0", bold: true, align: "center"));
        }

        sheet.Text(20, T, "Gesamt-Anzahl", Cell(bold: true));
        sheet.Text(20, U, null, Cell());
        sheet.Merge("T20:U20");
        sheet.Formula(20, V, "U12+U13+U14+U15+U16+U17+W12+W13+W14+W15+W16+W17", y.MealTotal, Cell("0", bold: true, align: "center"));
        sheet.Text(20, W, null, Cell());
        sheet.Merge("V20:W20");
    }

    /// <summary>Excel-Datumswert (Tage seit 30.12.1899).</summary>
    private static decimal Serial(DateOnly date) => date.DayNumber - new DateOnly(1899, 12, 30).DayNumber;

    /// <summary>Uhrzeit bzw. Dauer als Bruchteil eines Tages (wie Excel).</summary>
    private static decimal Fraction(int minutes) => Math.Round(minutes / 1440m, 12);
}
