using System.Globalization;
using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Balken im Zeitstrahl: Einsatz (Bauvorhaben und Tätigkeit) oder Abwesenheit.</summary>
/// <param name="Estimated">Uhrzeit nicht (vollständig) geplant: ganztags 07:00 bis 15:30, ohne Ende bis 16:00; Rahmen gestrichelt.</param>
/// <param name="Code">Kennung der Art in der Mitte des Balkens (z. B. EST), Abwesenheiten ohne.</param>
internal sealed record TimelineBar(TimeOnly From, TimeOnly To, string Label, string? Code, bool Estimated = false, AssignmentKind Kind = AssignmentKind.Screed);

/// <summary>Tag einer Person: Einsätze und optional eine Abwesenheit (Bezeichnung, halber Tag).</summary>
internal sealed record TimelineDay(IReadOnlyList<TimelineBar> Bars, string? Absence = null, bool HalfAbsence = false)
{
    public static readonly TimelineDay Empty = new([]);
}

/// <summary>Zeile des Wochenplans: Person mit Kolonne (Gruppe), Tagen und Sollstunden je Tag (ohne Arbeitszeitmodell leer).</summary>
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
/// <param name="Days">Gedruckte Tage, je Tag eine Seite.</param>
/// <param name="Week">Tage der Kalenderwoche(n) für die Wochensummen (enthält <paramref name="Days"/>).</param>
/// <param name="SortByStart">Je Tag nach Beginn sortieren (sonst nach Namen).</param>
/// <param name="Scope">Bereich im Kopf, z. B. „alle Mitarbeitenden“ oder der Name einer Kolonne.</param>
internal sealed record TimelinePlan(
    IReadOnlyList<DateOnly> Days, IReadOnlyList<DateOnly> Week, IReadOnlyList<TimelinePerson> People, IReadOnlyDictionary<DateOnly, string> Holidays,
    int FromHour, int ToHour, bool Grouped, bool SortByStart, string Scope, DateTimeOffset PrintedAt, string? CreatedBy,
    TimelineFormat Format = TimelineFormat.A4Portrait);

/// <summary>Kennzahlen einer Person an einem Tag (Beginn, Ende, Pause, Stunden).</summary>
internal readonly record struct TimelineFigures(TimeOnly? Begin, TimeOnly? End, int PauseMinutes, int Minutes, bool Estimated);

/// <summary>
/// Wochenplan als Zeitstrahl im Aufbau klassischer Personaleinsatzpläne (Formularschrift Liberation Sans, Ränder 12 mm; A4 hoch, wahlweise A4
/// oder A3 quer). Kopf auf jeder Seite: Druckdatum links, „Seite x von y“ rechts, Titel „Wochenplan“ zentriert und fett (Firmenlogo nur auf
/// Seite 1), darunter Betrieb, KW, Jahr und Bereich mit Linie. Je Tag eine Seite: Zeilen sind die Mitarbeitenden (optional nach Kolonne
/// gruppiert), Spalten von, bis, Pause, Stunden und ein Stundenraster (Standard 06 bis 20 Uhr). Jeder Einsatz ist ein gerahmter Balken mit
/// Beginn links, Kennung in der Mitte und Ende rechts; mehrere Einsätze stehen nebeneinander, überlappende in einer weiteren Zeile.
/// Abwesenheiten als grauer Balken mit gepunktetem Rahmen. Über den Personen die Besetzung (gerahmte Abschnitte mit der Zahl der Personen),
/// unter der Tabelle die Summen des Tages und der Woche (Soll nur mit Arbeitszeitmodell); bei mehreren Tagen am Ende die Wochenübersicht.
/// Pause nach Arbeitszeitgesetz (über 6 Stunden 30 Minuten, über 9 Stunden 45 Minuten) oder die Lücke zwischen den Einsätzen, wenn sie länger ist.
/// </summary>
internal static class PlanTimelinePdf
{
    /// <summary>Ganztägiger Einsatz ohne Uhrzeit (8 Stunden mit 30 Minuten Pause wie im Cockpit).</summary>
    public static readonly TimeOnly AllDayFrom = new(7, 0);
    public static readonly TimeOnly AllDayTo = new(15, 30);

    /// <summary>Ende eines Einsatzes mit Beginn, aber ohne Ende (wie im Cockpit).</summary>
    public static readonly TimeOnly OpenEnd = new(16, 0);

    private const string Font = PdfErp.Font;
    private const int Slots = 4;
    private const double Size = 8;
    private const double BarSize = 6.5;
    private const double RowHeight = 0.5;
    private static readonly Color Ink = PdfErp.Ink;
    private static readonly Color AbsenceFill = Color.FromRgb(0xD0, 0xD0, 0xD0);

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
        PdfErp.Margins(section);
        section.PageSetup.HeaderDistance = Unit.FromCentimeter(PdfErp.Margin);
        section.PageSetup.TopMargin = Unit.FromCentimeter(3.4);
        var usable = Usable(section);
        Header(section, company, plan, week, year, usable);
        PdfErp.Footer(section, company, usable);

        for (var i = 0; i < plan.Days.Count; i++)
        {
            if (i > 0)
            {
                section.AddPageBreak();
            }

            Day(section, plan, plan.Days[i], usable);
        }

        if (plan.Days.Count > 1)
        {
            section.AddPageBreak();
            Overview(section, plan, usable);
        }

        Legend(section);
        return PdfReport.Render(document);
    }

    /// <summary>
    /// Kopf jeder Seite: Druckdatum und Uhrzeit links, „Seite x von y“ rechts, Titel zentriert fett, auf Seite 1 links das Firmenlogo (ohne Logo
    /// der Firmenname), darunter die Zeile mit Betrieb, KW, Jahr und Bereich mit Linie.
    /// </summary>
    private static void Header(Section section, PdfCompany company, TimelinePlan plan, int week, int year, double usable)
    {
        section.PageSetup.DifferentFirstPageHeaderFooter = true;
        section.Headers.FirstPage.Elements.Clear();
        section.Headers.Primary.Elements.Clear();
        var third = usable / 3;
        foreach (var (header, logo) in new[] { (section.Headers.FirstPage, true), (section.Headers.Primary, false) })
        {
            var table = header.AddTable();
            table.Borders.Visible = false;
            table.LeftPadding = 0;
            table.RightPadding = 0;
            table.Format.Font.Name = Font;
            table.Format.Font.Size = PdfErp.Body;
            table.AddColumn(Unit.FromCentimeter(third));
            table.AddColumn(Unit.FromCentimeter(third));
            table.AddColumn(Unit.FromCentimeter(third));
            var top = table.AddRow();
            top.Cells[0].AddParagraph(PdfReport.DateTime(plan.PrintedAt).Replace(",", string.Empty, StringComparison.Ordinal));
            var pages = top.Cells[2].AddParagraph();
            pages.Format.Alignment = ParagraphAlignment.Right;
            PdfErp.AddPages(pages);

            var title = table.AddRow();
            title.Height = Unit.FromCentimeter(1.0);
            title.HeightRule = RowHeightRule.AtLeast;
            title.VerticalAlignment = VerticalAlignment.Center;
            if (logo)
            {
                var brand = title.Cells[0].AddParagraph();
                if (company.Logo is { } image)
                {
                    PdfImages.Add(brand, image, Math.Min(4.5, third - 0.2), 0.8);
                }
                else
                {
                    brand.AddFormattedText(Ellipsis(company.Name, Unit.FromCentimeter(third).Point - 4, Font, 10, bold: true), TextFormat.Bold);
                }
            }

            var heading = title.Cells[1].AddParagraph("Wochenplan");
            heading.Format.Alignment = ParagraphAlignment.Center;
            heading.Format.Font.Size = PdfErp.Title;
            heading.Format.Font.Bold = true;

            var line = table.AddRow();
            line.TopPadding = Unit.FromPoint(1);
            line.BottomPadding = Unit.FromPoint(2);
            line.Borders.Bottom.Width = PdfErp.Frame;
            line.Borders.Bottom.Color = Ink;
            line.Cells[0].MergeRight = 2;
            var text = line.Cells[0].AddParagraph();
            text.Format.TabStops.AddTabStop(Unit.FromCentimeter(third), TabAlignment.Left);
            text.Format.TabStops.AddTabStop(Unit.FromCentimeter(usable), TabAlignment.Right);
            text.AddText("Betrieb: ");
            text.AddFormattedText(Ellipsis(company.Name, Unit.FromCentimeter(third).Point - 40, Font, PdfErp.Body, bold: true), TextFormat.Bold);
            text.AddTab();
            text.AddText("KW Woche: ");
            text.AddFormattedText(week.ToString(German), TextFormat.Bold);
            text.AddText(" / Jahr: ");
            text.AddFormattedText(year.ToString(German), TextFormat.Bold);
            text.AddText("    Bereich: ");
            text.AddFormattedText(plan.Scope, TextFormat.Bold);
            if (plan.CreatedBy is { Length: > 0 } by)
            {
                text.AddTab();
                text.AddText("Erstellt von: " + by);
            }
        }
    }

    /// <summary>Beginn, Ende, Pause und Stunden einer Person an einem Tag (ohne Einsätze leer).</summary>
    public static TimelineFigures Figures(TimelineDay day)
    {
        if (day.Bars.Count == 0)
        {
            return new(null, null, 0, 0, false);
        }

        var begin = day.Bars.Min(b => b.From);
        var end = day.Bars.Max(b => b.To);
        // Vereinigung der Einsätze: Lücken dazwischen zählen als Pause.
        var covered = 0;
        var cursor = TimeOnly.MinValue;
        foreach (var bar in day.Bars.OrderBy(b => b.From))
        {
            var from = bar.From > cursor ? bar.From : cursor;
            if (bar.To > from)
            {
                covered += (int)(bar.To - from).TotalMinutes;
                cursor = bar.To;
            }
        }

        var span = (int)(end - begin).TotalMinutes;
        var required = covered > 9 * 60 ? 45 : covered > 6 * 60 ? 30 : 0;
        var pause = Math.Max(span - covered, required);
        return new(begin, end, pause, Math.Max(0, span - pause), day.Bars.Any(b => b.Estimated));
    }

    /// <summary>Personen je Stunde (Einsatz berührt die Stunde).</summary>
    public static int[] Coverage(IEnumerable<TimelineDay> days, int fromHour, int toHour) => Counts(days, fromHour, toHour, 1);

    /// <summary>Personen je Abschnitt (<paramref name="perHour"/> Abschnitte je Stunde).</summary>
    private static int[] Counts(IEnumerable<TimelineDay> days, int fromHour, int toHour, int perHour)
    {
        var step = 60 / perHour;
        var counts = new int[(toHour - fromHour) * perHour];
        foreach (var day in days)
        {
            for (var s = 0; s < counts.Length; s++)
            {
                var start = (fromHour * 60) + (s * step);
                var stop = start + step;
                if (day.Bars.Any(b => Minutes(b.From) < stop && start < Minutes(b.To)))
                {
                    counts[s]++;
                }
            }
        }

        return counts;
    }

    private static int Minutes(TimeOnly time) => (time.Hour * 60) + time.Minute;

    /// <summary>Dauer in Stunden und Minuten (h:mm), z. B. 8:30.</summary>
    public static string Hours(int minutes) => $"{(minutes < 0 ? "-" : string.Empty)}{Math.Abs(minutes) / 60}:{Math.Abs(minutes) % 60:00}";

    private static int Minutes(decimal hours) => (int)Math.Round(hours * 60);

    private static string Clock(TimeOnly? time) => time?.ToString("HH:mm", German) ?? string.Empty;

    /// <summary>Spaltenbreiten in cm: Name, von, bis, Pause, Std., danach je Stunde vier Viertelstunden.</summary>
    private static (double[] Fixed, double Slot) Widths(TimelinePlan plan, double usable)
    {
        double[] fixedWidths = plan.Format switch
        {
            TimelineFormat.A3Landscape => [5.2, 1.3, 1.3, 1.1, 1.3],
            TimelineFormat.A4Landscape => [4.2, 1.1, 1.1, 1.0, 1.1],
            _ => [3.6, 1.0, 1.0, 0.85, 1.0],
        };
        var hours = plan.ToHour - plan.FromHour;
        return (fixedWidths, (usable - fixedWidths.Sum()) / (hours * Slots));
    }

    private static void Day(Section section, TimelinePlan plan, DateOnly day, double usable)
    {
        var (fixedWidths, slot) = Widths(plan, usable);
        var hours = plan.ToHour - plan.FromHour;
        var first = fixedWidths.Length;
        var columns = first + (hours * Slots);
        var table = section.AddTable();
        table.Tag = PdfErp.Tag;
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.TopPadding = Unit.FromPoint(0.8);
        table.BottomPadding = Unit.FromPoint(0.8);
        table.LeftPadding = Unit.FromPoint(2.5);
        table.RightPadding = Unit.FromPoint(2.5);
        table.Format.Font.Name = Font;
        table.Format.Font.Size = Size;
        table.Format.SpaceAfter = 0;
        foreach (var w in fixedWidths)
        {
            table.AddColumn(Unit.FromCentimeter(w));
        }

        for (var s = 0; s < hours * Slots; s++)
        {
            var column = table.AddColumn(Unit.FromCentimeter(slot));
            column.LeftPadding = 0;
            column.RightPadding = 0;
        }

        for (var c = 1; c < first; c++)
        {
            table.Columns[c].Format.Alignment = ParagraphAlignment.Center;
        }

        // Spaltenkopf: Tag in der Namensspalte, von, bis, Pause, Std. und die Stunden über den Rasterlinien.
        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Format.Font.Bold = true;
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.TopPadding = Unit.FromPoint(2);
        head.BottomPadding = Unit.FromPoint(1.5);
        Grid(head, first, hours, top: true);
        var holiday = plan.Holidays.GetValueOrDefault(day);
        head.Cells[0].AddParagraph(day.ToString("ddd dd.MM.yyyy", German));
        string[] titles = ["von", "bis", "Pa.", "Std."];
        for (var c = 0; c < titles.Length; c++)
        {
            head.Cells[c + 1].AddParagraph(titles[c]);
        }

        for (var h = 0; h < hours; h++)
        {
            var cell = head.Cells[first + (h * Slots)];
            cell.MergeRight = Slots - 1;
            var p = cell.AddParagraph($"{plan.FromHour + h:00}");
            p.Format.Alignment = ParagraphAlignment.Left;
            p.Format.LeftIndent = Unit.FromPoint(1.5);
        }

        // Besetzung: gerahmte Abschnitte gleicher Personenzahl (je Stunde), Zahl in der Mitte.
        var people = Ordered(plan, day);
        var staffing = table.AddRow();
        staffing.HeadingFormat = true;
        staffing.Height = Unit.FromCentimeter(RowHeight);
        staffing.HeightRule = RowHeightRule.Exactly;
        staffing.VerticalAlignment = VerticalAlignment.Center;
        Grid(staffing, first, hours);
        staffing.Cells[0].MergeRight = first - 1;
        var label = staffing.Cells[0].AddParagraph(holiday is null ? "Besetzung" : $"Besetzung ({holiday})");
        label.Format.Font.Bold = true;
        label.Format.Alignment = ParagraphAlignment.Left;
        var counts = Counts(people.Select(p => p.On(day)), plan.FromHour, plan.ToHour, 1);
        for (var s = 0; s < counts.Length;)
        {
            var end = s;
            while (end + 1 < counts.Length && counts[end + 1] == counts[s])
            {
                end++;
            }

            if (counts[s] > 0)
            {
                Box(staffing.Cells[first + (s * Slots)], (end - s + 1) * Slots, slot, null, counts[s].ToString(German), null, false, false);
            }

            s = end + 1;
        }

        string? group = null;
        var firstGroup = true;
        foreach (var person in people)
        {
            if (plan.Grouped && (firstGroup || person.Group != group))
            {
                firstGroup = false;
                group = person.Group;
                var g = table.AddRow();
                g.Shading.Color = PdfErp.Bar;
                g.TopPadding = Unit.FromPoint(1.3);
                g.BottomPadding = Unit.FromPoint(1.1);
                Grid(g, first, 0);
                g.Cells[0].MergeRight = columns - 1;
                var text = g.Cells[0].AddParagraph(group ?? "Ohne Kolonne");
                text.Format.Font.Bold = true;
                text.Format.Alignment = ParagraphAlignment.Left;
                g.KeepWith = 1;
            }

            PersonRows(table, plan, person, day, first, hours, slot, holiday is not null);
        }

        if (people.Count == 0)
        {
            PdfErp.Note(table, "Keine Mitarbeitenden für diese Auswahl.");
        }

        Totals(section, plan, day, people, usable);
    }

    /// <summary>Raster einer Zeile: Rahmen außen, senkrechte Linien zwischen den festen Spalten, Stundenlinien, Linie unten.</summary>
    private static void Grid(Row row, int first, int hours, bool top = false)
    {
        PdfErp.FrameRow(row, row.Table!.Columns.Count, top);
        row.Borders.Bottom.Width = PdfErp.Frame;
        row.Borders.Bottom.Color = Ink;
        if (hours == 0)
        {
            return;
        }

        for (var c = 1; c < first; c++)
        {
            row.Cells[c].Borders.Left.Width = PdfErp.Frame;
            row.Cells[c].Borders.Left.Color = Ink;
        }

        for (var h = 0; h < hours; h++)
        {
            var border = row.Cells[first + (h * Slots)].Borders.Left;
            border.Width = h == 0 ? PdfErp.Frame : PdfErp.Hair;
            border.Color = Ink;
        }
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

    private static void PersonRows(Table table, TimelinePlan plan, TimelinePerson person, DateOnly day, int first, int hours, double slot, bool holiday)
    {
        var entry = person.On(day);
        var figures = Figures(entry);
        var lanes = Lanes(entry.Bars);
        var count = Math.Max(1, lanes.Count) + (entry.Absence is not null && entry.Bars.Count > 0 ? 1 : 0);
        var rows = new List<Row>();
        for (var r = 0; r < count; r++)
        {
            var row = table.AddRow();
            row.Height = Unit.FromCentimeter(RowHeight);
            row.HeightRule = RowHeightRule.Exactly;
            row.VerticalAlignment = VerticalAlignment.Center;
            Grid(row, first, hours);
            rows.Add(row);
        }

        rows[0].KeepWith = count - 1;
        var name = rows[0].Cells[0];
        name.MergeDown = count - 1;
        name.AddParagraph(Ellipsis(person.Name, Unit.FromCentimeter(table.Columns[0].Width.Centimeter).Point - 6, Font, Size));
        if (figures.Begin is not null)
        {
            string[] values = [Clock(figures.Begin), Clock(figures.End), Hours(figures.PauseMinutes), Hours(figures.Minutes)];
            for (var c = 0; c < values.Length; c++)
            {
                var cell = rows[0].Cells[c + 1];
                cell.MergeDown = count - 1;
                var p = cell.AddParagraph(values[c]);
                p.Format.Font.Italic = figures.Estimated && c < 2;
            }
        }

        for (var l = 0; l < lanes.Count; l++)
        {
            foreach (var bar in lanes[l])
            {
                Bar(rows[l], plan, bar, first, slot);
            }
        }

        if (entry.Absence is { } absence)
        {
            var row = rows[entry.Bars.Count > 0 ? count - 1 : 0];
            var text = entry.HalfAbsence ? $"½ Tag {absence}" : absence;
            Box(row.Cells[first], hours * Slots, slot, null, char.ToUpper(text[0], German) + text[1..], null, false, true);
        }
        else if (entry.Bars.Count == 0)
        {
            var cell = rows[0].Cells[first];
            cell.MergeRight = (hours * Slots) - 1;
            var p = cell.AddParagraph(holiday ? "Feiertag" : day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "Wochenende" : "frei");
            p.Format.Font.Italic = true;
            p.Format.Font.Size = 7;
            p.Format.Font.Color = PdfReport.Muted;
            p.Format.Alignment = ParagraphAlignment.Left;
            p.Format.LeftIndent = Unit.FromPoint(4);
        }
    }

    /// <summary>Viertelstunde im Raster (abgeschnitten an Beginn und Ende des Zeitstrahls).</summary>
    private static int SlotOf(TimelinePlan plan, TimeOnly time, bool end)
    {
        var offset = Minutes(time) - (plan.FromHour * 60);
        var slot = end ? (int)Math.Ceiling(offset / 15.0) : (int)Math.Floor(offset / 15.0);
        return Math.Clamp(slot, 0, (plan.ToHour - plan.FromHour) * Slots);
    }

    /// <summary>Gerahmter Balken über die Viertelstunden des Einsatzes: Beginn links, Kennung in der Mitte, Ende rechts.</summary>
    private static void Bar(Row row, TimelinePlan plan, TimelineBar bar, int first, double slot)
    {
        var total = (plan.ToHour - plan.FromHour) * Slots;
        var from = SlotOf(plan, bar.From, false);
        var to = SlotOf(plan, bar.To, true);
        if (to <= from)
        {
            from = Math.Min(from, total - 1);
            to = from + 1;
        }

        var center = string.IsNullOrWhiteSpace(bar.Code) ? bar.Label : $"{bar.Code} {bar.Label}";
        Box(row.Cells[first + from], to - from, slot, Clock(bar.From), center, Clock(bar.To), bar.Estimated, false);
    }

    /// <summary>
    /// Gerahmtes Kästchen über <paramref name="span"/> Viertelstunden innerhalb der Zeile: Text links, in der Mitte und rechts; gestrichelt bei
    /// geschätzter Uhrzeit, grau mit gepunktetem Rahmen für Abwesenheiten.
    /// </summary>
    private static void Box(Cell cell, int span, double slot, string? left, string? center, string? right, bool estimated, bool absence)
    {
        cell.MergeRight = span - 1;
        const double inset = 1.5;
        var width = Unit.FromCentimeter(slot * span).Point - (2 * inset) - 3;
        var p = cell.AddParagraph();
        p.Format.Font.Size = BarSize;
        p.Format.SpaceAfter = 0;
        p.Format.Alignment = ParagraphAlignment.Left;
        p.Format.LeftIndent = Unit.FromPoint(inset + 1.5);
        p.Format.RightIndent = Unit.FromPoint(inset + 1.5);
        p.Format.Borders.Width = PdfErp.Frame;
        p.Format.Borders.Color = absence ? PdfReport.Muted : Ink;
        p.Format.Borders.Style = absence ? BorderStyle.Dot : estimated ? BorderStyle.DashSmallGap : BorderStyle.Single;
        p.Format.Borders.DistanceFromLeft = Unit.FromPoint(1.5);
        p.Format.Borders.DistanceFromRight = Unit.FromPoint(1.5);
        p.Format.Borders.DistanceFromTop = Unit.FromPoint(1);
        p.Format.Borders.DistanceFromBottom = Unit.FromPoint(0.3);
        p.Format.Shading.Color = absence ? AbsenceFill : Colors.White;

        if (left is null && right is null)
        {
            p.Format.Alignment = ParagraphAlignment.Center;
            var text = p.AddFormattedText(Ellipsis(center, width, Font, BarSize, bold: absence));
            text.Bold = absence;
            return;
        }

        var side = Math.Max(Measure(left ?? string.Empty, Font, BarSize), Measure(right ?? string.Empty, Font, BarSize));
        if (width < (2 * side) + 4)
        {
            // Zu schmal für Beginn und Ende: nur der Beginn.
            p.AddFormattedText(Ellipsis(left, width, Font, BarSize)).Italic = estimated;
            return;
        }

        p.AddFormattedText(left ?? string.Empty).Italic = estimated;
        p.Format.TabStops.AddTabStop(Unit.FromPoint(width / 2), TabAlignment.Center);
        p.Format.TabStops.AddTabStop(Unit.FromPoint(width), TabAlignment.Right);
        p.AddTab();
        var room = width - (2 * side) - 10;
        if (center is not null && room > 8)
        {
            p.AddText(Ellipsis(center, room, Font, BarSize));
        }

        p.AddTab();
        p.AddFormattedText(right ?? string.Empty).Italic = estimated;
    }

    /// <summary>
    /// Summen unter dem Tag: je eine Zeile für den Tag und die Woche mit Soll, Plan und Plan minus Soll (Soll nur mit Arbeitszeitmodell), dazu
    /// die Zahl der eingeplanten und abwesenden Personen; jede Zeile mit Linie darunter.
    /// </summary>
    private static void Totals(Section section, TimelinePlan plan, DateOnly day, List<TimelinePerson> people, double usable)
    {
        var withTarget = people.Any(p => p.Target is not null);
        var dayPlan = people.Sum(p => Figures(p.On(day)).Minutes);
        var dayWeek = ISOWeek.GetWeekOfYear(day.ToDateTime(TimeOnly.MinValue));
        var weekDays = plan.Week.Where(d => ISOWeek.GetWeekOfYear(d.ToDateTime(TimeOnly.MinValue)) == dayWeek).ToList();
        var weekPlan = people.Sum(p => weekDays.Sum(d => Figures(p.On(d)).Minutes));
        var planned = people.Count(p => p.On(day).Bars.Count > 0);
        var absent = people.Count(p => p.On(day).Absence is not null);

        PdfErp.Space(section, 4);
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = 0;
        table.RightPadding = Unit.FromPoint(2);
        table.TopPadding = Unit.FromPoint(3);
        table.BottomPadding = Unit.FromPoint(1.5);
        table.Format.Font.Name = Font;
        table.Format.Font.Size = PdfErp.Body;
        table.Format.Font.Bold = true;
        foreach (var w in new[] { 0.24, 0.24, 0.28, 0.24 })
        {
            table.AddColumn(Unit.FromCentimeter(usable * w));
        }

        void Line(params string[] values)
        {
            var row = table.AddRow();
            row.Borders.Bottom.Width = PdfErp.Frame;
            row.Borders.Bottom.Color = Ink;
            for (var i = 0; i < values.Length; i++)
            {
                row.Cells[i].AddParagraph(values[i]);
            }

            row.Cells[values.Length - 1].Format.Alignment = ParagraphAlignment.Right;
            row.Cells[values.Length - 1].Format.Font.Bold = false;
        }

        if (withTarget)
        {
            var daySoll = Minutes(people.Sum(p => p.Target?.GetValueOrDefault(day) ?? 0));
            var weekSoll = Minutes(people.Sum(p => weekDays.Sum(d => p.Target?.GetValueOrDefault(d) ?? 0)));
            Line($"Soll-Std./Tag: {Hours(daySoll)}", $"Plan-Std./Tag: {Hours(dayPlan)}", $"Plan - Soll Std./Tag: {Signed(dayPlan - daySoll)}",
                $"Eingeplant: {planned}  Abwesend: {absent}");
            Line($"Soll-Std./Woche: {Hours(weekSoll)}", $"Plan-Std./Woche: {Hours(weekPlan)}", $"Plan - Soll Std./Woche: {Signed(weekPlan - weekSoll)}",
                $"KW {dayWeek}");
        }
        else
        {
            Line($"Plan-Std./Tag: {Hours(dayPlan)}", $"Plan-Std./Woche: {Hours(weekPlan)}", $"KW {dayWeek}", $"Eingeplant: {planned}  Abwesend: {absent}");
        }

        table.Rows[0].KeepWith = table.Rows.Count - 1;
        PdfErp.Space(section, 6);
    }

    /// <summary>Wochenübersicht im Formularstil: Plan-Stunden je Person und Tag, Woche, Soll und Differenz, Summenzeile.</summary>
    private static void Overview(Section section, TimelinePlan plan, double usable)
    {
        var withTarget = plan.People.Any(p => p.Target is not null);
        var rest = withTarget ? 3 * 1.6 : 1.6;
        var nameWidth = Math.Min(4.5, usable - rest - (plan.Days.Count * 1.4));
        var dayWidth = (usable - nameWidth - rest) / plan.Days.Count;
        var columns = new List<PdfErp.Column> { new("Mitarbeiter", nameWidth) };
        columns.AddRange(plan.Days.Select(d => new PdfErp.Column(d.ToString("ddd dd.MM.", German), dayWidth, ParagraphAlignment.Right)));
        columns.Add(new PdfErp.Column("Plan", 1.6, ParagraphAlignment.Right));
        if (withTarget)
        {
            columns.Add(new PdfErp.Column("Soll", 1.6, ParagraphAlignment.Right));
            columns.Add(new PdfErp.Column("Differenz", 1.6, ParagraphAlignment.Right));
        }

        var table = PdfErp.Box(section, $"Wochenübersicht {plan.Days[0]:dd.MM.} bis {plan.Days[^1]:dd.MM.yyyy} (Std.)", [.. columns]);
        var totals = new int[plan.Days.Count];
        int planSum = 0, sollSum = 0;
        var ordered = plan.Grouped
            ? plan.People.OrderBy(p => p.GroupOrder).ThenBy(p => p.Group ?? string.Empty, StringComparer.CurrentCulture)
            : plan.People.OrderBy(_ => 0);
        foreach (var person in ordered.ThenBy(p => p.Name, StringComparer.CurrentCulture))
        {
            var values = new List<string?> { person.Name };
            var personPlan = 0;
            for (var i = 0; i < plan.Days.Count; i++)
            {
                var entry = person.On(plan.Days[i]);
                var minutes = Figures(entry).Minutes;
                totals[i] += minutes;
                personPlan += minutes;
                values.Add(minutes > 0 ? Hours(minutes) : entry.Absence is { } a ? Short(a) : string.Empty);
            }

            planSum += personPlan;
            values.Add(Hours(personPlan));
            if (withTarget)
            {
                int? soll = person.Target is null ? null : Minutes(plan.Days.Sum(d => person.Target.GetValueOrDefault(d)));
                sollSum += soll ?? 0;
                values.Add(soll is { } s ? Hours(s) : string.Empty);
                values.Add(soll is { } t ? Signed(personPlan - t) : string.Empty);
            }

            PdfErp.Line(table, [.. values]);
        }

        var sum = new List<string?> { "Summe" };
        sum.AddRange(totals.Select(Hours));
        sum.Add(Hours(planSum));
        if (withTarget)
        {
            sum.Add(Hours(sollSum));
            sum.Add(Signed(planSum - sollSum));
        }

        PdfErp.Total(table, [.. sum]);
        PdfErp.Close(section, table);
    }

    private static string Signed(int minutes) => (minutes > 0 ? "+" : string.Empty) + Hours(minutes);

    /// <summary>Abwesenheit kurz für die Wochenübersicht.</summary>
    private static string Short(string absence) => absence.Length <= 10 ? absence : absence[..9] + "…";

    private static void Legend(Section section)
    {
        var p = section.AddParagraph();
        p.Format.Font.Name = Font;
        p.Format.Font.Size = 6.5;
        p.Format.Font.Color = PdfReport.Muted;
        p.Format.SpaceBefore = Unit.FromPoint(2);
        p.AddFormattedText("Hinweise: ", TextFormat.Bold);
        p.AddText("Balken je Einsatz mit Beginn links, Art und Bauvorhaben in der Mitte und Ende rechts (EST Estrich, ABN Abnahme, CM CM-Messung). "
            + "Gestrichelt und kursiv: Uhrzeit nicht geplant (ganztags 07:00 bis 15:30, ohne Ende bis 16:00). Grau mit gepunktetem Rahmen: abwesend. "
            + "Pa.: Pause nach Arbeitszeitgesetz (über 6 Stunden 30 Minuten, über 9 Stunden 45 Minuten) bzw. die Lücke zwischen den Einsätzen. "
            + "Besetzung: Personen mit Einsatz im jeweiligen Abschnitt. Zeiten in Stunden und Minuten.");
    }
}
