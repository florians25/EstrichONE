using System.Globalization;
using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using PdfSharp.Drawing;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Balken im Zeitstrahl: Einsatz (Bauvorhaben und Tätigkeit) oder interner Bereich (z. B. VERW).</summary>
/// <param name="Estimated">Uhrzeit nicht (vollständig) geplant: ganztags 07:00 bis 15:30, ohne Ende bis 16:00; Rahmen durchgezogen, keine Kursivschrift.</param>
/// <param name="Code">Kennung der Art (z. B. EST) bzw. Kürzel des Bereichs, erscheint in der Mitte des Balkens, wenn keine Bezeichnung vorliegt.</param>
/// <param name="Internal">Interner Bereich ohne Baustelle: Kürzel fett, Kästchen hell getönt.</param>
internal sealed record TimelineBar(TimeOnly From, TimeOnly To, string Label, string? Code, bool Estimated = false, AssignmentKind Kind = AssignmentKind.Screed,
    bool Internal = false);

/// <summary>
/// Tag einer Person: Einsätze und optional eine Abwesenheit (Bezeichnung der Art wie „Urlaub“, halber Tag). <paramref name="AbsenceCode"/>
/// wird im Druck nicht mehr verwendet.
/// </summary>
internal sealed record TimelineDay(IReadOnlyList<TimelineBar> Bars, string? Absence = null, bool HalfAbsence = false, string? AbsenceCode = null)
{
    public static readonly TimelineDay Empty = new([]);
}

/// <summary>Zeile des Wochenplans: Person („Nachname,Vorname“) mit Kolonne (Gruppe), Tagen und Sollstunden je Tag (ohne Arbeitszeitmodell leer).</summary>
internal sealed record TimelinePerson(string Name, string? Group, int GroupOrder, IReadOnlyDictionary<DateOnly, TimelineDay> Days,
    IReadOnlyDictionary<DateOnly, decimal>? Target = null)
{
    public TimelineDay On(DateOnly day) => Days.GetValueOrDefault(day) ?? TimelineDay.Empty;
}

/// <summary>Papierformat des Wochenplans: A4 hoch (Standard), A4 quer oder A3 quer.</summary>
internal enum TimelineFormat
{
    A4Portrait,
    A4Landscape,
    A3Landscape,
}

/// <summary>Inhalt des Wochenplans (Zeitstrahl).</summary>
/// <param name="Days">Gedruckte Tage, je Tag eine Seite (bei vielen Personen mehrere).</param>
/// <param name="Week">Tage der Kalenderwoche(n) für die Wochensummen (enthält <paramref name="Days"/>).</param>
/// <param name="SortByStart">Je Tag nach Beginn sortieren (sonst nach Namen).</param>
/// <param name="Scope">Bereich im Kopf, z. B. „Gesamtbetrieb“ oder der Name einer Kolonne.</param>
/// <param name="Company">Betrieb in der Angabenzeile (Kurzname aus den Einstellungen).</param>
/// <param name="ShowAbsenceReason">
/// Art der Abwesenheit im grauen Balken zeigen („Abwesend (Krank)“). Standard false: nur „Abwesend“; nur für Berechtigte auf true setzen.
/// </param>
internal sealed record TimelinePlan(
    IReadOnlyList<DateOnly> Days, IReadOnlyList<DateOnly> Week, IReadOnlyList<TimelinePerson> People, IReadOnlyDictionary<DateOnly, string> Holidays,
    int FromHour, int ToHour, bool Grouped, bool SortByStart, string Scope, DateTimeOffset PrintedAt, string? CreatedBy,
    TimelineFormat Format = TimelineFormat.A4Portrait, string? Company = null, bool ShowAbsenceReason = false);

/// <summary>Kennzahlen einer Person an einem Tag (Beginn, Ende, Pause, Stunden).</summary>
internal readonly record struct TimelineFigures(TimeOnly? Begin, TimeOnly? End, int PauseMinutes, int Minutes, bool Estimated);

/// <summary>
/// Wochenplan als Zeitstrahl im Aufbau klassischer Personaleinsatzpläne: nur Schwarz auf Weiß, ohne Logo, Briefkopf und Fußzeile, dünne
/// Linien, Formularschrift Liberation Sans, Zeilen 4,6 mm mit Linie (gut 50 Personen je Seite). Kopf auf jeder Seite wie in der Papiervorlage:
/// Druckdatum und Uhrzeit links, „Seite 001 von 006“ rechts (dreistellig über das ganze Dokument, wie der Titel etwas vom rechten Rand
/// eingerückt), Titel „Wochenplan“ fett, darunter linksbündig Betrieb, KW, Jahr und Bereich auf einer durchgehenden Linie. Je Tag eine Seite
/// (bei vielen Personen Folgeseiten mit wiederholtem Tabellenkopf): Tabellenkopf ohne senkrechte Linien mit Wochentag und Datum, von, bis,
/// Pa., Std. und den Stunden (Standard 06 bis 22 Uhr) mittig über den Stundenlinien. Jede Person eine Zeile, auch ohne Einsatz
/// (00:00 00:00 0:00 0:00), von und bis in einem gemeinsamen Feld. Das Stundenraster beginnt eine halbe Stunde vor der ersten Stunde, die
/// letzte Stundenlinie ist die rechte Tabellenkante. Jeder Einsatz ist ein gerahmtes Kästchen mit Beginn links, Bauvorhaben in der Mitte und
/// Ende rechts; Lücken zwischen Einsätzen bleiben leer, Abwesenheiten als hellgrauer Balken über das ganze Raster mit
/// „Abwesend“ (die Art nur mit <see cref="TimelinePlan.ShowAbsenceReason"/>). Unter der letzten Zeile die Summen des Tages, nach dem letzten gedruckten Tag einer Woche zusätzlich die der
/// Woche (Soll nur mit Arbeitszeitmodell). Pause und Stunden in den Spalten Pa. und Std. rechnet
/// <see cref="BreakRules"/> nach § 4 Arbeitszeitgesetz.
/// </summary>
internal static class PlanTimelinePdf
{
    /// <summary>Ganztägiger Einsatz ohne Uhrzeit (8 Stunden mit 30 Minuten Pause wie im Cockpit).</summary>
    public static readonly TimeOnly AllDayFrom = new(7, 0);
    public static readonly TimeOnly AllDayTo = new(15, 30);

    /// <summary>Ende eines Einsatzes mit Beginn, aber ohne Ende (wie im Cockpit).</summary>
    public static readonly TimeOnly OpenEnd = new(16, 0);

    /// <summary>Standardbereich des Stundenrasters.</summary>
    public const int DefaultFromHour = 6;
    public const int DefaultToHour = 22;

    private const string Font = PdfErp.Font;
    private const int Slots = 4;

    /// <summary>Viertelstunden vor der ersten Stundenlinie (eine halbe Stunde); die letzte Stundenlinie ist die rechte Tabellenkante.</summary>
    private const int Lead = 2;

    // Maße nach Vorlage (in cm bzw. pt): Ränder 7 mm, Druckdatum und Seitenzahl 12 pt mit Grundlinie 13 mm unter der Blattkante, Titel 18 pt
    // fett auf 25 mm, Angabenzeile 9 pt auf 30 mm mit Linie darunter, Tabellenkopf 5,3 mm, Zeilen 4,4 mm zuzüglich Linie, Schrift 7,5 pt, Kästchen 6 pt.
    private const double Edge = 0.7;
    private const double Bottom = 0.8;
    private const double PrintBaseline = 1.3;
    private const double TitleBaseline = 2.5;
    private const double InfoBaseline = 3.0;
    private const double Top = 3.12;
    private const double PageInset = 1.9;
    private const double PrintSize = 12;
    private const double TitleSize = 18;
    private const double InfoSize = 9;
    private const double Size = 7.5;
    private const double HeadSize = 7;
    private const double BarSize = 6;
    private const double HeadHeight = 0.53;
    private const double RowHeight = 0.44;
    private const double TotalHeight = 0.57;
    private const double Strong = 0.75;
    private const double Rule = 0.6;
    private const double HourRule = 0.4;
    private const double BarRule = 0.6;
    private static readonly Color Ink = Colors.Black;

    /// <summary>Hellgrau der Abwesenheit wie in der Plantafel.</summary>
    private static readonly Color AbsenceShade = Color.FromRgb(0xEC, 0xEC, 0xEC);

    /// <summary>Sehr helles Grau für interne Bereiche (z. B. VERW), vom Weiß der Baustellen und vom Grau der Abwesenheit unterscheidbar.</summary>
    private static readonly Color InternalShade = Color.FromRgb(0xF5, 0xF5, 0xF5);

    public static byte[] Render(TimelinePlan plan, PdfCompany company)
    {
        var first = plan.Days[0];
        var last = plan.Days[^1];
        var week = ISOWeek.GetWeekOfYear(first.ToDateTime(TimeOnly.MinValue));
        var year = ISOWeek.GetYear(first.ToDateTime(TimeOnly.MinValue));
        var period = plan.Days.Count == 1 ? first.ToString("dddd, dd.MM.yyyy", German) : $"{first:dd.MM.} bis {last:dd.MM.yyyy}";
        var (document, section) = PdfReport.Create($"Wochenplan KW {week}, {period}", "Planung", company,
            landscape: plan.Format != TimelineFormat.A4Portrait, a3: plan.Format == TimelineFormat.A3Landscape);
        PdfErp.Styles(document);
        document.Styles[StyleNames.Normal]!.Font.Color = Ink;
        var setup = section.PageSetup;
        setup.LeftMargin = Unit.FromCentimeter(Edge);
        setup.RightMargin = Unit.FromCentimeter(Edge);
        setup.HeaderDistance = Unit.FromCentimeter(Edge);
        setup.TopMargin = Unit.FromCentimeter(Top);
        setup.BottomMargin = Unit.FromCentimeter(Bottom);
        setup.FooterDistance = Unit.FromCentimeter(0.4);
        var usable = Usable(section);
        Clear(section);

        for (var i = 0; i < plan.Days.Count; i++)
        {
            if (i > 0)
            {
                section.AddPageBreak();
            }

            // Wochensummen nach dem letzten gedruckten Tag einer Kalenderwoche.
            var weekEnds = i == plan.Days.Count - 1 || WeekOf(plan.Days[i + 1]) != WeekOf(plan.Days[i]);
            Day(section, plan, plan.Days[i], usable, weekEnds);
        }

        var printed = PdfReport.DateTime(plan.PrintedAt).Replace(",", string.Empty, StringComparison.Ordinal);
        var info = new[] { $"Betrieb: {plan.Company ?? company.Name}", $"KW Woche: {week} / Jahr: {year}", plan.Scope };
        var (fixedWidths, slot) = Widths(plan, usable);
        var origin = Edge + fixedWidths.Sum() + (Lead * slot);
        var hourMarks = Enumerable.Range(0, plan.ToHour - plan.FromHour + 1)
            .Select(h => (origin + (h * Slots * slot), $"{plan.FromHour + h:00}")).ToList();
        return PdfReport.Render(document, pdf => Head(pdf, printed, info, hourMarks));
    }

    private static int WeekOf(DateOnly day) => ISOWeek.GetWeekOfYear(day.ToDateTime(TimeOnly.MinValue));

    /// <summary>
    /// Kopf jeder Seite, auf die fertigen Seiten gezeichnet, weil die dreistelligen Seitenzahlen erst nach dem Satz bekannt sind: Druckdatum
    /// links und „Seite 001 von 006“ rechts, darunter der Titel „Wochenplan“ fett, mittig über dem Bereich bis zur Seitenzahl, darunter
    /// linksbündig Betrieb, KW, Jahr und Bereich mit einer durchgehenden Linie, auf der der Tabellenkopf beginnt, und im Tabellenkopf die
    /// Stundenzahlen mittig über den Rasterlinien (auf jeder Seite an derselben Stelle, weil der Tabellenkopf oben wiederholt wird).
    /// </summary>
    private static void Head(PdfSharp.Pdf.PdfDocument pdf, string printed, string[] info, List<(double X, string Text)> hourMarks)
    {
        var hourFont = new XFont(Font, HeadSize, XFontStyleEx.Bold);
        var printFont = new XFont(Font, PrintSize, XFontStyleEx.Regular);
        var titleFont = new XFont(Font, TitleSize, XFontStyleEx.Bold);
        var infoFont = new XFont(Font, InfoSize, XFontStyleEx.Regular);
        var pen = new XPen(XColors.Black, Strong);
        static double Cm(double cm) => XUnit.FromCentimeter(cm).Point;
        var total = pdf.PageCount;
        for (var i = 0; i < total; i++)
        {
            var page = pdf.Pages[i];
            using var gfx = XGraphics.FromPdfPage(page);
            var left = Cm(Edge);
            var right = page.Width.Point - left;
            var inset = right - Cm(PageInset);
            gfx.DrawString(printed, printFont, XBrushes.Black, new XPoint(left + Cm(0.2), Cm(PrintBaseline)), XStringFormats.BaseLineLeft);
            gfx.DrawString($"Seite {i + 1:000} von {total:000}", printFont, XBrushes.Black, new XPoint(inset, Cm(PrintBaseline)), XStringFormats.BaseLineRight);
            gfx.DrawString("Wochenplan", titleFont, XBrushes.Black, new XPoint((left + inset) / 2, Cm(TitleBaseline)), XStringFormats.BaseLineCenter);

            var x = left;
            for (var t = 0; t < info.Length; t++)
            {
                if (string.IsNullOrWhiteSpace(info[t]))
                {
                    continue;
                }

                gfx.DrawString(info[t], infoFont, XBrushes.Black, new XPoint(x, Cm(InfoBaseline)), XStringFormats.BaseLineLeft);
                // Wie in der Vorlage: deutlicher Abstand nach dem Betrieb, ein Leerzeichen vor dem Bereich.
                x += gfx.MeasureString(info[t], infoFont).Width + (t == 0 ? Cm(0.6) : gfx.MeasureString(" ", infoFont).Width);
            }

            gfx.DrawLine(pen, left, Cm(Top), right, Cm(Top));

            // Stundenzahlen auf der Grundlinie des Tabellenkopfs, jeweils genau mittig über ihrer Rasterlinie.
            var hourBaseline = Cm(Top + HeadHeight) - 3.4;
            foreach (var (mark, hour) in hourMarks)
            {
                gfx.DrawString(hour, hourFont, XBrushes.Black, new XPoint(Cm(mark), hourBaseline), XStringFormats.BaseLineCenter);
            }
        }
    }

    /// <summary>Kopf- und Fußzeilen von MigraDoc leeren; der Kopf wird in <see cref="Head"/> gezeichnet.</summary>
    private static void Clear(Section section)
    {
        section.PageSetup.DifferentFirstPageHeaderFooter = false;
        foreach (var header in new[] { section.Headers.FirstPage, section.Headers.Primary, section.Footers.FirstPage, section.Footers.Primary })
        {
            header.Elements.Clear();
        }

        section.Headers.Primary.AddParagraph();
        section.Footers.Primary.AddParagraph();
    }

    /// <summary>Beginn, Ende, Pause und Stunden einer Person an einem Tag nach <see cref="BreakRules"/> (ohne Einsätze leer).</summary>
    public static TimelineFigures Figures(TimelineDay day)
    {
        if (BreakRules.Calculate([.. day.Bars.Select(b => (b.From, b.To))]) is not { } result)
        {
            return new(null, null, 0, 0, false);
        }

        return new(result.Begin, result.End, result.BreakMinutes, result.WorkMinutes, day.Bars.Any(b => b.Estimated));
    }

    private static int Minutes(TimeOnly time) => (time.Hour * 60) + time.Minute;

    /// <summary>Dauer in Stunden und Minuten (h:mm), z. B. 8:30.</summary>
    public static string Hours(int minutes) => $"{(minutes < 0 ? "-" : string.Empty)}{Math.Abs(minutes) / 60}:{Math.Abs(minutes) % 60:00}";

    private static int Minutes(decimal hours) => (int)Math.Round(hours * 60);

    private static string Clock(TimeOnly? time) => time?.ToString("HH:mm", German) ?? "00:00";

    /// <summary>Uhrzeit im Kästchen wie in der Vorlage ohne führende Null (7:00, 13:30).</summary>
    private static string Short(TimeOnly time) => time.ToString("H:mm", German);

    /// <summary>
    /// Spaltenbreiten in cm: Name, von, bis, Pa., Std., danach Viertelstunden (eine halbe Stunde Vorlauf und das Stundenraster bis zur
    /// letzten Stunde als rechte Kante). Hochformat in den Verhältnissen der Vorlage.
    /// </summary>
    private static (double[] Fixed, double Slot) Widths(TimelinePlan plan, double usable)
    {
        double[] fixedWidths = plan.Format switch
        {
            TimelineFormat.A3Landscape => [5.0, 1.2, 1.2, 1.1, 1.1],
            TimelineFormat.A4Landscape => [3.8, 1.0, 1.0, 0.95, 0.95],
            _ => [3.1, 0.94, 0.94, 0.94, 0.94],
        };
        var hours = plan.ToHour - plan.FromHour;
        return (fixedWidths, (usable - fixedWidths.Sum()) / ((hours * Slots) + Lead));
    }

    /// <summary>Spalte der Viertelstunde <paramref name="slot"/> (0 = erste Stunde des Rasters).</summary>
    private static int Column(int first, int slot) => first + Lead + slot;

    private static Row AddRow(Table table, double height)
    {
        var row = table.AddRow();
        row.Height = Unit.FromCentimeter(height);
        row.HeightRule = RowHeightRule.Exactly;
        row.VerticalAlignment = VerticalAlignment.Center;
        return row;
    }

    private static void Day(Section section, TimelinePlan plan, DateOnly day, double usable, bool weekEnds)
    {
        var (fixedWidths, slot) = Widths(plan, usable);
        var hours = plan.ToHour - plan.FromHour;
        var first = fixedWidths.Length;
        var total = hours * Slots;
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.TopPadding = 0;
        table.BottomPadding = 0;
        table.LeftPadding = Unit.FromPoint(1.5);
        table.RightPadding = Unit.FromPoint(1.5);
        table.Format.Font.Name = Font;
        table.Format.Font.Size = Size;
        table.Format.Font.Color = Ink;
        table.Format.SpaceAfter = 0;
        foreach (var w in fixedWidths)
        {
            table.AddColumn(Unit.FromCentimeter(w));
        }

        table.Columns[0].LeftPadding = Unit.FromCentimeter(0.2);
        for (var s = 0; s < total + Lead; s++)
        {
            var column = table.AddColumn(Unit.FromCentimeter(slot));
            column.LeftPadding = 0;
            column.RightPadding = 0;
        }

        for (var c = 1; c < first; c++)
        {
            table.Columns[c].Format.Alignment = ParagraphAlignment.Center;
        }

        // Tabellenkopf (auf Folgeseiten wiederholt) ohne senkrechte Linien, Schrift unten: Wochentag und Datum, von, bis, Pa., Std.; die
        // Stunden zeichnet Head genau mittig über die Stundenlinien. Darunter eine kräftige Linie.
        var head = AddRow(table, HeadHeight);
        head.HeadingFormat = true;
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.BottomPadding = Unit.FromPoint(1.6);
        head.Format.Font.Size = HeadSize;
        head.Format.Font.Bold = true;
        head.Borders.Bottom.Width = Strong;
        head.Borders.Bottom.Color = Ink;
        head.Cells[0].AddParagraph(day.ToString("ddd dd.MM.yyyy", German));
        string[] titles = ["von", "bis", "Pa.", "Std."];
        for (var c = 0; c < titles.Length; c++)
        {
            head.Cells[c + 1].AddParagraph(titles[c]);
        }


        var holiday = plan.Holidays.GetValueOrDefault(day);
        if (holiday is not null)
        {
            var row = AddRow(table, RowHeight);
            Grid(row, first, 0);
            row.Cells[0].MergeRight = table.Columns.Count - 1;
            row.Cells[0].AddParagraph("Feiertag: " + holiday).Format.Font.Bold = true;
        }

        var people = Ordered(plan, day);
        string? group = null;
        var firstGroup = true;
        foreach (var person in people)
        {
            if (plan.Grouped && (firstGroup || person.Group != group))
            {
                firstGroup = false;
                group = person.Group;
                var g = AddRow(table, RowHeight);
                Grid(g, first, 0);
                g.Cells[0].MergeRight = table.Columns.Count - 1;
                var text = g.Cells[0].AddParagraph(group ?? "Ohne Kolonne");
                text.Format.Font.Bold = true;
                text.Format.Alignment = ParagraphAlignment.Left;
                g.KeepWith = 1;
            }

            PersonRows(table, plan, person, day, first, hours, slot);
        }

        if (people.Count == 0)
        {
            var row = AddRow(table, RowHeight);
            Grid(row, first, 0);
            row.Cells[0].MergeRight = table.Columns.Count - 1;
            row.Cells[0].AddParagraph("Keine Mitarbeitenden für diese Auswahl.");
        }

        Totals(section, plan, day, people, usable, weekEnds);
    }

    /// <summary>
    /// Raster einer Zeile wie in der Vorlage: Linie unten über die ganze Breite, links kein Rahmen, kräftige Linien zwischen Name, von und bis
    /// (gemeinsames Feld), Pa., Std. und dem Raster, dünne Linien je Stunde von der ersten bis zur letzten Stunde (rechte Kante).
    /// </summary>
    private static void Grid(Row row, int first, int hours)
    {
        row.Borders.Bottom.Width = Rule;
        row.Borders.Bottom.Color = Ink;
        if (hours == 0)
        {
            return;
        }

        foreach (var c in new[] { 1, 3, 4, first })
        {
            row.Cells[c].Borders.Left.Width = Strong;
            row.Cells[c].Borders.Left.Color = Ink;
        }

        for (var h = 0; h < hours; h++)
        {
            var border = row.Cells[Column(first, h * Slots)].Borders.Left;
            border.Width = HourRule;
            border.Color = Ink;
        }

        var edge = row.Cells[row.Table!.Columns.Count - 1].Borders.Right;
        edge.Width = HourRule;
        edge.Color = Ink;
    }

    /// <summary>Personen in der Reihenfolge des Tages: nach Kolonne gruppiert (optional), darin nach Beginn oder Namen.</summary>
    private static List<TimelinePerson> Ordered(TimelinePlan plan, DateOnly day)
    {
        IEnumerable<TimelinePerson> list = plan.People;
        var ordered = plan.Grouped
            ? list.OrderBy(p => p.GroupOrder).ThenBy(p => p.Group ?? string.Empty, StringComparer.CurrentCulture)
            : list.OrderBy(_ => 0);
        ordered = plan.SortByStart
            ? ordered.ThenBy(p => Figures(p.On(day)).Begin ?? TimeOnly.MaxValue).ThenBy(p => p.Name, StringComparer.CurrentCulture)
            : ordered.ThenBy(p => p.Name, StringComparer.CurrentCulture);
        return [.. ordered];
    }

    /// <summary>Balken auf Zeilen verteilen: überlappende Einsätze kommen in die nächste Zeile.</summary>
    private static List<List<TimelineBar>> Lanes(IReadOnlyList<TimelineBar> bars)
    {
        var lanes = new List<List<TimelineBar>>();
        foreach (var bar in bars.OrderBy(b => b.From).ThenBy(b => b.To))
        {
            var lane = lanes.FirstOrDefault(l => l[^1].To <= bar.From);
            if (lane is null)
            {
                lanes.Add([bar]);
            }
            else
            {
                lane.Add(bar);
            }
        }

        return lanes;
    }

    private static void PersonRows(Table table, TimelinePlan plan, TimelinePerson person, DateOnly day, int first, int hours, double slot)
    {
        var entry = person.On(day);
        var figures = Figures(entry);
        var lanes = Lanes(entry.Bars);
        var count = Math.Max(1, lanes.Count) + (entry.Absence is not null && entry.Bars.Count > 0 ? 1 : 0);
        var rows = new List<Row>();
        for (var r = 0; r < count; r++)
        {
            var row = AddRow(table, RowHeight);
            Grid(row, first, hours);
            rows.Add(row);
        }

        rows[0].KeepWith = count - 1;
        var name = rows[0].Cells[0];
        name.MergeDown = count - 1;
        name.AddParagraph(Ellipsis(Compact(person.Name), Unit.FromCentimeter(table.Columns[0].Width.Centimeter).Point - 9, Font, Size, bold: true)).Format.Font.Bold = true;
        string[] values = [Clock(figures.Begin), Clock(figures.End), Hours(figures.PauseMinutes), Hours(figures.Minutes)];
        for (var c = 0; c < values.Length; c++)
        {
            var cell = rows[0].Cells[c + 1];
            cell.MergeDown = count - 1;
            var p = cell.AddParagraph(values[c]);
            p.Format.Font.Italic = false;
        }

        for (var l = 0; l < lanes.Count; l++)
        {
            Lane(rows[l], plan, lanes[l], first, slot);
        }

        if (entry.Absence is { } absence)
        {
            // Abwesenheit als hellgrauer Balken über das ganze Raster wie die Abwesenheit in der Plantafel, mittig „Abwesend“ bzw. mit Art.
            var row = rows[entry.Bars.Count > 0 ? count - 1 : 0];
            var total = hours * Slots;
            Box(row.Cells[Column(first, 0)], total, slot, null, AbsenceText(absence, entry.HalfAbsence, false), null, false, AbsenceShade);
        }
    }

    /// <summary>„Abwesend“, mit <paramref name="showReason"/> „Abwesend (Urlaub)“; halber Tag als Zusatz.</summary>
    internal static string AbsenceText(string absence, bool half, bool showReason)
    {
        var kind = showReason ? absence.Trim() : string.Empty;
        var parts = new List<string>();
        if (kind.Length > 0 && !kind.Equals("abwesend", StringComparison.OrdinalIgnoreCase))
        {
            parts.Add(kind);
        }

        if (half)
        {
            parts.Add("halber Tag");
        }

        return parts.Count == 0 ? "Abwesend" : $"Abwesend ({string.Join(", ", parts)})";
    }

    /// <summary>„Nachname, Vorname“ wie in der Vorlage ohne Leerzeichen nach dem Komma.</summary>
    internal static string Compact(string name) => name.Replace(", ", ",", StringComparison.Ordinal);

    /// <summary>Kästchen einer Zeile: die Einsätze, Lücken bleiben leer (die Pause steht in der Spalte Pa.).</summary>
    private static void Lane(Row row, TimelinePlan plan, List<TimelineBar> bars, int first, double slot)
    {
        var total = (plan.ToHour - plan.FromHour) * Slots;
        var used = 0;
        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var from = Math.Max(used, SlotOf(plan, bar.From, false));
            var to = SlotOf(plan, bar.To, true);
            if (from >= total)
            {
                break;
            }

            if (to <= from)
            {
                to = from + 1;
            }

            var center = string.IsNullOrWhiteSpace(bar.Label) ? bar.Code : bar.Label;
            Box(row.Cells[Column(first, from)], to - from, slot, Short(bar.From), center, Short(bar.To), bar.Estimated,
                bar.Internal ? InternalShade : null, bar.Internal && bar.Code is { } code && center?.StartsWith(code, StringComparison.Ordinal) == true ? code.Length : 0);
            used = to;
        }
    }

    /// <summary>Viertelstunde im Raster (abgeschnitten an Beginn und Ende des Zeitstrahls).</summary>
    private static int SlotOf(TimelinePlan plan, TimeOnly time, bool end)
    {
        var offset = Minutes(time) - (plan.FromHour * 60);
        var slot = end ? (int)Math.Ceiling(offset / 15.0) : (int)Math.Floor(offset / 15.0);
        return Math.Clamp(slot, 0, (plan.ToHour - plan.FromHour) * Slots);
    }

    /// <summary>
    /// Gerahmtes Kästchen über <paramref name="span"/> Viertelstunden, fast zeilenhoch wie in der Vorlage, weiß mit schwarzem Rahmen: Beginn
    /// links, Bezeichnung mittig (gekürzt), Ende rechts; Rahmen immer durchgezogen, keine Kursivschrift (auch bei geschätzter Uhrzeit).
    /// <paramref name="boldPrefix"/>: so viele Zeichen am Anfang der Bezeichnung fett (Kürzel eines internen Bereichs).
    /// </summary>
    private static void Box(Cell cell, int span, double slot, string? left, string? center, string? right, bool estimated, Color? shade = null, int boldPrefix = 0)
    {
        cell.MergeRight = span - 1;
        const double inset = 0.6;
        var width = Unit.FromCentimeter(slot * span).Point - (2 * inset) - 2;
        var p = cell.AddParagraph();
        p.Format.Font.Size = BarSize;
        p.Format.SpaceAfter = 0;
        p.Format.LineSpacingRule = LineSpacingRule.Exactly;
        p.Format.LineSpacing = Unit.FromPoint(BarSize + 1.4);
        p.Format.Alignment = ParagraphAlignment.Left;
        p.Format.LeftIndent = Unit.FromPoint(inset + 1);
        p.Format.RightIndent = Unit.FromPoint(inset + 1);
        p.Format.Borders.Width = BarRule;
        p.Format.Borders.Color = Ink;
        p.Format.Borders.Style = BorderStyle.Single;
        p.Format.Borders.DistanceFromLeft = Unit.FromPoint(1);
        p.Format.Borders.DistanceFromRight = Unit.FromPoint(1);
        p.Format.Borders.DistanceFromTop = Unit.FromPoint(1.3);
        p.Format.Borders.DistanceFromBottom = Unit.FromPoint(0.6);
        if (shade is { } fill)
        {
            p.Format.Shading.Color = fill;
        }

        if (left is null && right is null)
        {
            p.Format.Alignment = ParagraphAlignment.Center;
            Center(p, Ellipsis(center, width, Font, BarSize), boldPrefix);
            return;
        }

        var side = Math.Max(Measure(left ?? string.Empty, Font, BarSize), Measure(right ?? string.Empty, Font, BarSize));
        if (width < (2 * side) + 4)
        {
            // Zu schmal für Beginn und Ende: nur der Beginn.
            p.AddText(Ellipsis(left, width, Font, BarSize));
            return;
        }

        p.AddText(left ?? string.Empty);
        p.Format.TabStops.AddTabStop(Unit.FromPoint(width / 2), TabAlignment.Center);
        p.Format.TabStops.AddTabStop(Unit.FromPoint(width), TabAlignment.Right);
        p.AddTab();
        var room = width - (2 * side) - 8;
        if (center is not null && room > 8)
        {
            Center(p, Ellipsis(center, room, Font, BarSize), boldPrefix);
        }

        p.AddTab();
        p.AddText(right ?? string.Empty);
    }

    /// <summary>Bezeichnung im Kästchen, die ersten <paramref name="boldPrefix"/> Zeichen fett (Kürzel des internen Bereichs).</summary>
    private static void Center(Paragraph p, string text, int boldPrefix)
    {
        if (boldPrefix <= 0 || boldPrefix >= text.Length)
        {
            p.AddFormattedText(text).Bold = boldPrefix > 0;
            return;
        }

        p.AddFormattedText(text[..boldPrefix]).Bold = true;
        p.AddText(text[boldPrefix..]);
    }

    /// <summary>
    /// Summen unter der letzten Zeile wie in der Vorlage: eine Zeile für den Tag mit Soll, Plan und Plan minus Soll, klein und fett, mit Linie
    /// darunter; nach dem letzten gedruckten Tag einer Woche dieselbe Zeile für die Woche. Ohne Arbeitszeitmodell entfallen Soll und Differenz.
    /// </summary>
    private static void Totals(Section section, TimelinePlan plan, DateOnly day, List<TimelinePerson> people, double usable, bool weekEnds)
    {
        var withTarget = people.Any(p => p.Target is not null);
        var dayPlan = people.Sum(p => Figures(p.On(day)).Minutes);
        var dayWeek = WeekOf(day);
        var weekDays = plan.Week.Where(d => WeekOf(d) == dayWeek).ToList();
        var weekPlan = people.Sum(p => weekDays.Sum(d => Figures(p.On(d)).Minutes));

        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromCentimeter(0.2);
        table.RightPadding = Unit.FromPoint(2);
        table.TopPadding = 0;
        table.BottomPadding = Unit.FromPoint(2);
        table.Format.Font.Name = Font;
        table.Format.Font.Size = Size;
        table.Format.Font.Bold = true;
        table.Format.Font.Color = Ink;
        table.Format.SpaceAfter = 0;
        foreach (var w in new[] { 0.265, 0.265, 0.47 })
        {
            table.AddColumn(Unit.FromCentimeter(usable * w));
        }

        void Line(params string[] values)
        {
            var row = AddRow(table, TotalHeight);
            row.VerticalAlignment = VerticalAlignment.Bottom;
            row.Borders.Bottom.Width = Strong;
            row.Borders.Bottom.Color = Ink;
            for (var i = 0; i < values.Length; i++)
            {
                row.Cells[i].AddParagraph(values[i]);
            }
        }

        if (withTarget)
        {
            var daySoll = Minutes(people.Sum(p => p.Target?.GetValueOrDefault(day) ?? 0));
            Line($"Soll-Std./Tag:{Hours(daySoll)}", $"Plan-Std./Tag:{Hours(dayPlan)}", $"Plan - Soll Std./Tag:{Hours(dayPlan - daySoll)}");
            if (weekEnds)
            {
                var weekSoll = Minutes(people.Sum(p => weekDays.Sum(d => p.Target?.GetValueOrDefault(d) ?? 0)));
                Line($"Soll-Std./Woche:{Hours(weekSoll)}", $"Plan-Std./Woche:{Hours(weekPlan)}", $"Plan - Soll Std./Woche:{Hours(weekPlan - weekSoll)}");
            }
        }
        else
        {
            Line(string.Empty, $"Plan-Std./Tag:{Hours(dayPlan)}", string.Empty);
            if (weekEnds)
            {
                Line(string.Empty, $"Plan-Std./Woche:{Hours(weekPlan)}", string.Empty);
            }
        }

        table.Rows[0].KeepWith = table.Rows.Count - 1;
    }
}
