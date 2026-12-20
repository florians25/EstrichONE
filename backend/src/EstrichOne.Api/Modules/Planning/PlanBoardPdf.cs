using System.Globalization;
using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Einsatz als Karte der Plantafel (oder Vorbesetzung einer Kolonne ohne Einsatz, <see cref="Roster"/>).</summary>
/// <param name="Staff">Tagesbesetzung als Kürzel (Kolonnenansicht) bzw. leer (Mitarbeiteransicht).</param>
/// <param name="StaffNames">Tagesbesetzung ausgeschrieben (Tagesansicht).</param>
/// <param name="Crew">Kolonne (Mitarbeiteransicht).</param>
/// <param name="Hints">Hinweise wie Doppelbelegung oder Abwesenheit; in der Karte als „!“, in der Tagesansicht ausgeschrieben.</param>
/// <param name="AreaCode">Interner Bereich (z. B. VERW) statt Baustelle: Kürzel anstelle der Art, Balken in der Farbe des Bereichs.</param>
/// <param name="Conditions">Baustellenbedingungen der Bauakte; in der Tagesansicht ausgeschrieben, im Wochenraster kurz (Sattelzug, Wasser, Strom).</param>
internal sealed record PlanBoardCard(
    DateOnly Day, TimeOnly? Start, TimeOnly? End, string? Number, string Site, string? Place, AssignmentKind Kind, string? Activity,
    IReadOnlyList<string> Staff, IReadOnlyList<string> StaffNames, IReadOnlyList<string> Resources, string? Crew, IReadOnlyList<string> Hints,
    string? Notes = null, string? Address = null, bool Roster = false, IReadOnlyList<Bauakten.Exports.SiteCondition>? Conditions = null,
    string? AreaCode = null, string? AreaColor = null);

/// <summary>Zeile der Plantafel: Kolonne oder Mitarbeiter mit Karten und (Mitarbeiteransicht) Abwesenheiten je Tag.</summary>
internal sealed record PlanBoardLane(string Name, IReadOnlyList<PlanBoardCard> Cards, IReadOnlyDictionary<DateOnly, string> Absences);

/// <summary>Abwesenheit für die Fußzeile „Abwesend“ der Kolonnenansicht (Kurzname und Kürzel der Art).</summary>
internal sealed record PlanBoardAbsence(DateOnly From, DateOnly To, string Name, string Code);

/// <summary>Inhalt einer Plantafel: Zeitraum, Zeilen, Feiertage, Abwesenheiten und Personenkürzel.</summary>
/// <param name="Title">Titel im Kopf (kurz, z. B. „Plantafel KW 50“).</param>
/// <param name="Subject">Zeitraum unter dem Titel.</param>
/// <param name="LaneCaption">Kopf der ersten Spalte („Kolonne“ oder „Mitarbeiter“).</param>
/// <param name="Absences">Abwesenheiten als Fußzeile je Tag (nur Kolonnenansicht; in der Mitarbeiteransicht in der Zeile).</param>
/// <param name="People">Personenkürzel für die Legende (Kürzel, Name).</param>
/// <param name="Info">Angaben im Kopf (Bezeichnung, Wert).</param>
/// <param name="ShowAbsenceReasons">Legende mit allen Abwesenheitsarten; ohne Recht „Abwesenheitsgründe sehen“ nur „A abwesend“ (Datenschutz).</param>
internal sealed record PlanBoard(
    string Title, string Subject, string LaneCaption, IReadOnlyList<DateOnly> Days, IReadOnlyList<PlanBoardLane> Lanes,
    IReadOnlyDictionary<DateOnly, string> Holidays, IReadOnlyList<PlanBoardAbsence>? Absences, IReadOnlyList<(string Code, string Name)> People,
    IReadOnlyList<(string Label, string? Value)> Info, DateTimeOffset PrintedAt, bool A3 = false, bool AllDays = false, bool ShowAbsenceReasons = true);

/// <summary>
/// Plantafel als PDF: ein Raster für alle Planungsausdrucke (Kolonnenplan, Mitarbeiteransicht, Tageseinteilung, Arbeitsplan). Zeilen sind
/// Kolonnen oder Mitarbeiter, Spalten die Tage einer Kalenderwoche (Montag bis Freitag, Samstag und Sonntag nur mit Einträgen) mit Datum und
/// Feiertag. Jede Zelle enthält kompakte Karten (Bauvorhaben-Nr., Kurzname, Ort, Art und Tätigkeit, Uhrzeit, Tagesbesetzung als Kürzel);
/// einzeilige Angaben werden mit Auslassungszeichen gekürzt, nie abgeschnitten. Dünne Rasterlinien, jede zweite Zeile getönt, Rasterkopf
/// auf jeder Seite, Legende am Ende. Querformat A4 oder A3 im ERP-Formularstil (Belegkopf, Rasterkopf grau, Fußzeile mit den Firmendaten aus den
/// Einstellungen).
/// </summary>
internal static class PlanBoardPdf
{
    /// <summary>Kürzel, Bezeichnung und Farbe des Balkens je Art.</summary>
    internal static readonly IReadOnlyDictionary<AssignmentKind, (string Code, string Name, Color Color)> Kinds =
        new Dictionary<AssignmentKind, (string, string, Color)>
        {
            [AssignmentKind.Screed] = ("EST", "Estrich", Color.FromRgb(0x1F, 0x5F, 0xA8)),
            [AssignmentKind.InitialInspection] = ("EB", "Erstbegehung", Color.FromRgb(0x00, 0x83, 0x8F)),
            [AssignmentKind.SecondInspection] = ("ZB", "Zweitbegehung", Color.FromRgb(0x4F, 0xB3, 0xBF)),
            [AssignmentKind.CmMeasurement] = ("CM", "CM-Messung", Color.FromRgb(0xE0, 0x8A, 0x00)),
            [AssignmentKind.Acceptance] = ("ABN", "Abnahme", Color.FromRgb(0x2E, 0x7D, 0x32)),
            [AssignmentKind.Survey] = ("AUF", "Aufmaß", Color.FromRgb(0x6A, 0x1B, 0x9A)),
            [AssignmentKind.Check] = ("KON", "Kontrolle", Color.FromRgb(0x8D, 0x6E, 0x63)),
            [AssignmentKind.CustomerAppointment] = ("KT", "Kundentermin", Color.FromRgb(0xC2, 0x18, 0x5B)),
            [AssignmentKind.Delivery] = ("LF", "Lieferung", Color.FromRgb(0x5D, 0x40, 0x37)),
            [AssignmentKind.Other] = ("SON", "Sonstiges", Color.FromRgb(0x78, 0x90, 0x9C)),
        };

    /// <summary>Kürzel der Abwesenheitsarten (Krankheit erscheint in der Planung als „abwesend“).</summary>
    internal static readonly IReadOnlyDictionary<AbsenceKind, (string Code, string Name)> AbsenceCodes = new Dictionary<AbsenceKind, (string, string)>
    {
        [AbsenceKind.Vacation] = ("U", "Urlaub"), [AbsenceKind.Sick] = ("A", "abwesend"), [AbsenceKind.Other] = ("A", "abwesend"),
        [AbsenceKind.Training] = ("S", "Schulung"), [AbsenceKind.School] = ("B", "Berufsschule"), [AbsenceKind.SpecialLeave] = ("SU", "Sonderurlaub"),
    };

    private static readonly Color RosterColor = Color.FromRgb(0xB0, 0xB7, 0xBD);
    private static readonly Color Tint = PdfErp.Zebra;
    private static readonly Color HolidayShade = Color.FromRgb(0xD6, 0xD6, 0xD6);
    private static readonly Color AbsenceShade = Color.FromRgb(0xEC, 0xEC, 0xEC);
    private static readonly Color Alert = Color.FromRgb(0xAA, 0x08, 0x08);

    private const double CardSize = 7;
    private const double LineHeight = 8.2;
    private const double CellPadding = 2.5;
    private const double BarWidth = 2.5;
    private const double BarGap = 3;
    private const double LaneWidthCm = 3.3;

    /// <summary>Ab dieser Spaltenbreite (cm) wird die Karte breit gesetzt (Tageseinteilung): Angaben nebeneinander, Besetzung ausgeschrieben.</summary>
    private const double WideFrom = 14;

    public static byte[] Render(PlanBoard board, PdfCompany company)
    {
        var stand = PdfReport.DateTime(board.PrintedAt);
        // ERP-Formularstil; Folgeseiten: Titel, Zeitraum und Stand in der laufenden Kopfzeile.
        var (document, section) = PdfErp.Create($"{board.Title}, {board.Subject}, Stand {stand}", "Planung", company, landscape: true, a3: board.A3,
            printedAt: board.PrintedAt);
        PdfErp.Head(section, company, board.Title, [new("Stand", stand), .. board.Info.Select(i => new PdfErp.Meta(i.Label, i.Value))],
            [new("Zeitraum", board.Subject, Highlight: true)]);
        var usable = Usable(section);
        var (_, pageHeight) = PageSize(section);
        // Höchste Zeile in Punkt: Seite ohne Kopf, Fuß und Rasterkopf, mit Reserve. Mehr Karten werden als „+n weitere“ gezählt.
        var maxRow = Unit.FromCentimeter(pageHeight - section.PageSetup.TopMargin.Centimeter - section.PageSetup.BottomMargin.Centimeter).Point - 60;

        var codes = false;
        var weeks = board.Days.GroupBy(d => d.AddDays(-(((int)d.DayOfWeek + 6) % 7))).ToList();
        foreach (var week in weeks)
        {
            var days = week.Where(d => board.AllDays || d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) || Used(board, d)).ToList();
            if (days.Count == 0)
            {
                continue;
            }

            if (weeks.Count > 1)
            {
                var heading = section.AddParagraph($"KW {ISOWeek.GetWeekOfYear(week.Key.ToDateTime(TimeOnly.MinValue))}: "
                    + $"{days[0].ToString("dddd, dd.MM.", German)} bis {days[^1].ToString("dddd, dd.MM.yyyy", German)}", StyleNames.Heading2);
                heading.Format.SpaceBefore = Unit.FromPoint(week.Key == weeks[0].Key ? 2 : 10);
            }

            codes |= Grid(section, board, days, usable, maxRow);
        }

        Legend(section, board, usable, codes);
        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    /// <summary>Wochenende mit Einträgen (Einsatz, Vorbesetzung oder Abwesenheit einer Zeile).</summary>
    private static bool Used(PlanBoard board, DateOnly day) =>
        board.Lanes.Any(l => l.Cards.Any(c => c.Day == day && !c.Roster) || l.Absences.ContainsKey(day));

    /// <summary>Raster einer Woche; Ergebnis: schmale Karten mit Personenkürzeln (Legende der Kürzel nötig).</summary>
    private static bool Grid(Section section, PlanBoard board, List<DateOnly> days, double usable, double maxRow)
    {
        var dayWidth = (usable - LaneWidthCm) / days.Count;
        var wide = dayWidth >= WideFrom;
        var table = section.AddTable();
        table.Borders.Width = PdfErp.Hair;
        table.Borders.Color = PdfErp.Grid;
        table.Rows.LeftIndent = 0;
        table.TopPadding = Unit.FromPoint(CellPadding);
        table.BottomPadding = Unit.FromPoint(CellPadding);
        table.LeftPadding = Unit.FromPoint(CellPadding);
        table.RightPadding = Unit.FromPoint(CellPadding);
        table.Format.SpaceAfter = 0;
        table.Format.Font.Size = CardSize;
        table.AddColumn(Unit.FromCentimeter(LaneWidthCm));
        foreach (var _ in days)
        {
            table.AddColumn(Unit.FromCentimeter(dayWidth));
        }

        // Rasterkopf: Wochentag und Datum, Feiertag; wiederholt sich auf jeder Seite.
        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Format.Font.Name = PdfErp.Font;
        head.Format.Font.Size = 8;
        head.Format.Font.Bold = true;
        head.Shading.Color = PdfErp.Bar;
        head.Format.LineSpacingRule = LineSpacingRule.Single;
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.Borders.Top.Width = PdfErp.Frame;
        head.Borders.Top.Color = PdfErp.Ink;
        head.Borders.Bottom.Width = PdfErp.Frame;
        head.Borders.Bottom.Color = PdfErp.Ink;
        head.Cells[0].AddParagraph(board.LaneCaption);
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            var cell = head.Cells[i + 1];
            cell.AddParagraph($"{day.ToString("ddd", German)[..2]} {day:dd.MM.}");
            if (board.Holidays.TryGetValue(day, out var holiday))
            {
                var name = cell.AddParagraph(Ellipsis(holiday, Inner(dayWidth), PdfErp.Font, 6.5));
                name.Format.Font.Bold = false;
                name.Format.Font.Size = 6.5;
                cell.Shading.Color = HolidayShade;
            }
        }

        for (var l = 0; l < board.Lanes.Count; l++)
        {
            var lane = board.Lanes[l];
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            if (l % 2 == 1)
            {
                row.Shading.Color = Tint;
            }

            var name = row.Cells[0].AddParagraph(Breakable(lane.Name, LaneWidthCm));
            name.Format.Font.Name = PdfErp.Font;
            name.Format.Font.Size = 7.5;
            name.Format.Font.Bold = true;
            name.Format.LineSpacingRule = LineSpacingRule.Single;
            for (var i = 0; i < days.Count; i++)
            {
                var cell = row.Cells[i + 1];
                if (board.Holidays.ContainsKey(days[i]))
                {
                    cell.Shading.Color = HolidayShade;
                }

                var budget = maxRow;
                if (lane.Absences.TryGetValue(days[i], out var absence))
                {
                    cell.Shading.Color = AbsenceShade;
                    var p = cell.AddParagraph(Ellipsis(absence, Inner(dayWidth), PdfErp.Font, 7.5, bold: true));
                    p.Format.Font.Name = PdfErp.Font;
                    p.Format.Font.Size = 7.5;
                    p.Format.Font.Bold = true;
                    p.Format.SpaceAfter = Unit.FromPoint(2);
                    budget -= LineHeight + 2;
                }

                var cards = lane.Cards.Where(c => c.Day == days[i]).ToList();
                for (var c = 0; c < cards.Count; c++)
                {
                    var height = wide ? WideHeight(cards[c], dayWidth) : NarrowHeight(cards[c]);
                    // Letzte Zeile „+n weitere“ freihalten, wenn danach noch Karten kommen.
                    if (height + (c < cards.Count - 1 ? LineHeight + 2 : 0) > budget)
                    {
                        var more = cell.AddParagraph($"+{cards.Count - c} weitere");
                        more.Format.Font.Bold = true;
                        more.Format.Font.Color = PdfReport.Muted;
                        break;
                    }

                    budget -= height;
                    if (wide)
                    {
                        WideCard(cell, cards[c], dayWidth);
                    }
                    else
                    {
                        NarrowCard(cell, cards[c], dayWidth);
                    }
                }
            }
        }

        if (board.Absences is { } absences)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            row.Borders.Top.Width = 0.75;
            row.Borders.Top.Color = PdfErp.Ink;
            var label = row.Cells[0].AddParagraph("Abwesend");
            label.Format.Font.Name = PdfErp.Font;
            label.Format.Font.Size = 7.5;
            label.Format.Font.Bold = true;
            for (var i = 0; i < days.Count; i++)
            {
                var day = days[i];
                var away = absences.Where(a => a.From <= day && day <= a.To).OrderBy(a => a.Name, StringComparer.CurrentCulture).ToList();
                var lines = (int)((maxRow - LineHeight) / LineHeight);
                for (var k = 0; k < away.Count; k++)
                {
                    if (k == lines - 1 && away.Count > lines)
                    {
                        row.Cells[i + 1].AddParagraph($"+{away.Count - k} weitere").Format.Font.Color = PdfReport.Muted;
                        break;
                    }

                    var p = row.Cells[i + 1].AddParagraph();
                    p.Format.SpaceAfter = 0;
                    var code = $" {away[k].Code}";
                    p.AddText(Ellipsis(away[k].Name, Inner(dayWidth) - Measure(code, PdfErp.Font, CardSize, bold: true)));
                    p.AddFormattedText(code, TextFormat.Bold);
                }
            }
        }

        // Abstand nach dem Raster.
        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(4);
        return !wide;
    }

    /// <summary>Nutzbare Textbreite einer Tageszelle in Punkt (ohne Zellenabstand, Farbbalken und Reserve).</summary>
    private static double Inner(double widthCm) => Unit.FromCentimeter(widthCm).Point - (2 * CellPadding) - 2;

    private static double CardText(double widthCm) => Inner(widthCm) - BarWidth - BarGap - 3;

    /// <summary>Kürzel der Art bzw. des internen Bereichs.</summary>
    private static string KindCode(PlanBoardCard card) => card.AreaCode ?? Kinds[card.Kind].Code;

    private static Color BarColor(PlanBoardCard card) =>
        card.AreaCode is not null
            ? card.AreaColor is { Length: 7 } hex && hex[0] == '#' ? Color.FromRgb(Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16))
                : Kinds[AssignmentKind.Other].Color
            : Kinds[card.Kind].Color;

    private static string Time(PlanBoardCard card) =>
        card.Start is { } s ? card.End is { } e ? $"{s:HH\\:mm}-{e:HH\\:mm}" : $"{s:HH\\:mm}" : string.Empty;

    private static string Heading(PlanBoardCard card) =>
        card.Roster ? "VB Vorbesetzung" : string.Join(' ', new[] { Time(card), card.Number }.Where(v => !string.IsNullOrWhiteSpace(v)));

    /// <summary>Zeilen der schmalen Karte (Wochenraster); jede Zeile passt in die Breite.</summary>
    private static List<(string Text, bool Bold, bool Italic, bool Muted)> NarrowLines(PlanBoardCard card, double width)
    {
        var lines = new List<(string, bool, bool, bool)>();
        if (card.Roster)
        {
            lines.Add(("VB Vorbesetzung", true, false, true));
            if (card.Staff.Count > 0)
            {
                lines.Add((People(card.Staff, width), false, false, false));
            }

            if (card.Crew is not null)
            {
                lines.Add((Ellipsis(card.Crew, width), false, false, false));
            }

            if (card.Resources.Count > 0)
            {
                lines.Add((Ellipsis(string.Join(", ", card.Resources), width), false, true, true));
            }

            return lines;
        }

        var mark = card.Hints.Count > 0 ? " !" : string.Empty;
        var heading = Heading(card);
        lines.Add((Ellipsis(heading.Length == 0 ? "ganztags" : heading, width - Measure(mark, PdfErp.Font, CardSize, true), bold: true), true, false, false));
        lines.Add((Ellipsis(card.Site, width), false, false, false));
        if (!string.IsNullOrWhiteSpace(card.Place))
        {
            lines.Add((Ellipsis(card.Place, width), false, false, true));
        }

        // Mitarbeiteransicht: Art mit Kolonne statt Tätigkeit (kompakter), ohne Kolonne die Tätigkeit.
        var what = card.Crew is { } crew && card.Activity is not null && crew != "ohne Kolonne" ? crew : card.Activity;
        lines.Add((Ellipsis($"{KindCode(card)} {what}".Trim(), width), false, card.Crew is not null && what == card.Crew, false));

        if (card.Staff.Count > 0)
        {
            lines.Add((People(card.Staff, width), true, false, false));
        }

        if (card.Resources.Count > 0)
        {
            lines.Add((Ellipsis(string.Join(", ", card.Resources), width), false, true, true));
        }

        if (ShortConditions(card) is { Length: > 0 } site)
        {
            lines.Add((Ellipsis(site, width), false, true, true));
        }

        return lines;
    }

    /// <summary>
    /// Baustellenbedingungen kurz für das Wochenraster: Anlieferung (Sattelzug), Wasser und Strom mit „ja“ oder „nein“; nicht erfasste Angaben
    /// entfallen, ausgeschrieben stehen sie in der Tageseinteilung.
    /// </summary>
    internal static string ShortConditions(PlanBoardCard card)
    {
        if (card.Conditions is not { Count: > 0 } conditions)
        {
            return string.Empty;
        }

        static string First(string value) => value.Split(',', 2)[0].Trim();
        var parts = new List<string>();
        foreach (var c in conditions)
        {
            switch (c.Key)
            {
                case "delivery" when c.Value.Contains("Sattelzug", StringComparison.Ordinal):
                    parts.Add(First(c.Value));
                    break;
                case "water" when c.Value != Bauakten.Exports.SiteConditions.NotRecorded:
                    parts.Add($"Wasser {First(c.Value)}");
                    break;
                case "power" when c.Value != Bauakten.Exports.SiteConditions.NotRecorded:
                    parts.Add($"Strom {First(c.Value)}");
                    break;
            }
        }

        return string.Join(", ", parts);
    }

    /// <summary>Kürzel nebeneinander, bis die Zeile voll ist; der Rest als „+n“.</summary>
    private static string People(IReadOnlyList<string> codes, double width)
    {
        for (var shown = codes.Count; shown > 0; shown--)
        {
            var text = string.Join(' ', codes.Take(shown)) + (shown < codes.Count ? $" +{codes.Count - shown}" : string.Empty);
            if (Measure(text, PdfErp.Font, CardSize, bold: true) <= width)
            {
                return text;
            }
        }

        return Ellipsis($"+{codes.Count}", width, bold: true);
    }

    private static double NarrowHeight(PlanBoardCard card) => 9 + 4 + (NarrowLines(card, 1000).Count * LineHeight);

    /// <summary>Schmale Karte: Absatz mit Farbbalken links (Art) und feinem Rahmen, Zeilen ohne Umbruch.</summary>
    private static void NarrowCard(Cell cell, PlanBoardCard card, double widthCm)
    {
        var p = Card(cell, card);
        var lines = NarrowLines(card, CardText(widthCm));
        for (var i = 0; i < lines.Count; i++)
        {
            var (text, bold, italic, muted) = lines[i];
            if (i > 0)
            {
                p.AddLineBreak();
            }

            var run = p.AddFormattedText(text);
            run.Bold = bold;
            // Kein Kursivdruck in Druckplänen: frühere Kursivzeilen (Geräte, Bedingungen) erscheinen grau.
            run.Italic = false;
            _ = italic;
            if (muted)
            {
                run.Color = PdfReport.Muted;
            }

            if (i == 0 && card.Hints.Count > 0 && !card.Roster)
            {
                var alert = p.AddFormattedText(" !", TextFormat.Bold);
                alert.Color = Alert;
            }
        }
    }

    private static Paragraph Card(Cell cell, PlanBoardCard card)
    {
        var p = cell.AddParagraph();
        p.Format.Font.Size = CardSize;
        p.Format.LineSpacingRule = LineSpacingRule.Exactly;
        p.Format.LineSpacing = Unit.FromPoint(LineHeight);
        p.Format.SpaceAfter = Unit.FromPoint(4);
        p.Format.KeepTogether = true;
        p.Format.Shading.Color = Colors.White;
        p.Format.Borders.Width = 0.25;
        p.Format.Borders.Color = PdfErp.Grid;
        p.Format.Borders.Left.Width = BarWidth;
        p.Format.Borders.Left.Color = card.Roster ? RosterColor : BarColor(card);
        p.Format.Borders.DistanceFromLeft = Unit.FromPoint(BarGap);
        p.Format.Borders.DistanceFromRight = Unit.FromPoint(1);
        p.Format.Borders.DistanceFromTop = Unit.FromPoint(1.5);
        p.Format.Borders.DistanceFromBottom = Unit.FromPoint(1.5);
        // Balken und Rahmen innerhalb der Zelle (MigraDoc setzt Rahmen außerhalb des Einzugs).
        p.Format.LeftIndent = Unit.FromPoint(BarWidth + BarGap);
        p.Format.RightIndent = Unit.FromPoint(1.5);
        return p;
    }

    /// <summary>Spalten der breiten Karte in Punkt: Zeit, Bauvorhaben, Ort, Art und Tätigkeit, Besetzung (Rest).</summary>
    private static double[] WideColumns(double widthCm)
    {
        var total = CardText(widthCm);
        var time = 62.0;
        var site = total * 0.27;
        var place = total * 0.14;
        var kind = total * 0.22;
        return [time, site, place, kind, total - time - site - place - kind];
    }

    private static List<(string Label, string Text, bool Alert)> WideNotes(PlanBoardCard card)
    {
        var notes = new List<(string, string, bool)>();
        if (!string.IsNullOrWhiteSpace(card.Address))
        {
            notes.Add(("Adresse", card.Address, false));
        }

        if (card.Resources.Count > 0)
        {
            notes.Add(("Geräte", string.Join(", ", card.Resources), false));
        }

        foreach (var condition in card.Conditions ?? [])
        {
            notes.Add((condition.Label, condition.Value, false));
        }

        if (!string.IsNullOrWhiteSpace(card.Notes))
        {
            notes.Add(("Hinweis", card.Notes.ReplaceLineEndings(" "), false));
        }

        foreach (var hint in card.Hints)
        {
            notes.Add(("!", hint, true));
        }

        return notes;
    }

    private static double WideHeight(PlanBoardCard card, double widthCm)
    {
        var columns = WideColumns(widthCm);
        var staff = string.Join(", ", card.StaffNames);
        var staffLines = Math.Max(1, (int)Math.Ceiling(Measure(staff, PdfErp.Font, CardSize) / Math.Max(20, columns[4] - 4) * 1.15));
        var noteLines = WideNotes(card).Sum(n => Math.Max(1, (int)Math.Ceiling(Measure($"{n.Label}: {n.Text}", PdfErp.Font, CardSize) / columns.Sum() * 1.15)));
        return 9 + 4 + ((Math.Max(2, staffLines) + noteLines) * LineHeight);
    }

    /// <summary>
    /// Breite Karte (Tageseinteilung): erste Zeilen in Spalten (Zeit, Bauvorhaben und Ort, Art und Tätigkeit, Besetzung ausgeschrieben, darf
    /// umbrechen), darunter Adresse, Geräte, Hinweise und Konflikte.
    /// </summary>
    private static void WideCard(Cell cell, PlanBoardCard card, double widthCm)
    {
        var columns = WideColumns(widthCm);
        var p = Card(cell, card);
        p.Format.SpaceAfter = 0;
        p.Format.Borders.Bottom.Visible = false;
        var stops = new List<double>();
        var at = 0.0;
        foreach (var w in columns.Take(4))
        {
            at += w;
            stops.Add(at);
        }

        foreach (var stop in stops)
        {
            p.Format.TabStops.AddTabStop(Unit.FromPoint(stop));
        }

        var time = card.Roster ? "VB" : Time(card) is { Length: > 0 } t ? t : "ganztags";
        p.AddFormattedText(Ellipsis(time + (card.Hints.Count > 0 ? " !" : string.Empty), columns[0] - 4, bold: true), TextFormat.Bold);
        p.AddTab();
        p.AddFormattedText(Ellipsis(card.Roster ? "Vorbesetzung ohne Einsatz" : $"{card.Number} {card.Site}".Trim(), columns[1] - 6, bold: true), TextFormat.Bold);
        p.AddTab();
        p.AddText(Ellipsis(card.Place, columns[2] - 6));
        p.AddTab();
        p.AddText(Ellipsis(card.Roster ? string.Empty : $"{KindCode(card)} {card.Activity}".Trim(), columns[3] - 6));
        p.AddTab();
        // Besetzung ausgeschrieben, Zeilen am Komma so umbrochen, dass sie in die letzte Spalte passen.
        var staffWidth = columns[4] - 4;
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var name in card.StaffNames.Count > 0 ? card.StaffNames : card.Staff)
        {
            var next = current.Length == 0 ? name : $"{current}, {name}";
            if (current.Length > 0 && Measure(next + ",", PdfErp.Font, CardSize) > staffWidth)
            {
                lines.Add(current + ",");
                current = name;
            }
            else
            {
                current = next;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                p.AddLineBreak();
                for (var k = 0; k < 4; k++)
                {
                    p.AddTab();
                }
            }

            p.AddText(Ellipsis(lines[i], staffWidth));
        }

        var notes = WideNotes(card);
        var detail = cell.AddParagraph();
        detail.Format.Font.Size = CardSize;
        detail.Format.LineSpacingRule = LineSpacingRule.Exactly;
        detail.Format.LineSpacing = Unit.FromPoint(LineHeight);
        detail.Format.SpaceAfter = Unit.FromPoint(4);
        detail.Format.KeepTogether = true;
        detail.Format.Shading.Color = Colors.White;
        detail.Format.Borders.Width = 0.25;
        detail.Format.Borders.Color = PdfErp.Grid;
        detail.Format.Borders.Top.Visible = false;
        detail.Format.Borders.Left.Width = BarWidth;
        detail.Format.Borders.Left.Color = card.Roster ? RosterColor : BarColor(card);
        detail.Format.Borders.DistanceFromLeft = Unit.FromPoint(BarGap);
        detail.Format.Borders.DistanceFromRight = Unit.FromPoint(1);
        detail.Format.Borders.DistanceFromBottom = Unit.FromPoint(1.5);
        detail.Format.LeftIndent = Unit.FromPoint(BarWidth + BarGap);
        detail.Format.RightIndent = Unit.FromPoint(1.5);
        p.Format.KeepWithNext = true;
        if (notes.Count == 0)
        {
            detail.Format.LineSpacing = Unit.FromPoint(1);
            return;
        }

        for (var i = 0; i < notes.Count; i++)
        {
            if (i > 0)
            {
                detail.AddLineBreak();
            }

            var label = detail.AddFormattedText(notes[i].Label == "!" ? "! " : $"{notes[i].Label}: ", TextFormat.Bold);
            var text = detail.AddFormattedText(Breakable(notes[i].Text, columns.Sum() / 72 * 2.54));
            if (notes[i].Alert)
            {
                label.Color = Alert;
                text.Color = Alert;
            }
            else
            {
                text.Color = PdfReport.Muted;
            }
        }
    }

    /// <summary>Legende: Farben und Kürzel der Arten, Zeichen und Abwesenheiten, Personenkürzel.</summary>
    private static void Legend(Section section, PlanBoard board, double usable, bool codes)
    {
        var heading = section.AddParagraph("Legende");
        heading.Style = "Label";
        heading.Format.SpaceBefore = Unit.FromPoint(4);
        heading.Format.SpaceAfter = Unit.FromPoint(3);
        heading.Format.KeepWithNext = true;

        var kinds = Kinds.Where(k => k.Key != AssignmentKind.InitialInspection || board.Lanes.Any(l => l.Cards.Any(c => c.Kind == k.Key))).ToList();
        var perRow = Math.Max(1, (int)(usable / 3.4));
        var width = usable / perRow;
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = Unit.FromPoint(4);
        table.TopPadding = Unit.FromPoint(1);
        table.BottomPadding = Unit.FromPoint(1);
        table.Format.Font.Size = CardSize;
        table.Format.SpaceAfter = 0;
        for (var i = 0; i < perRow; i++)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var items = kinds.Select(k => (Code: k.Value.Code, Name: k.Value.Name, Color: k.Value.Color)).Append((Code: "VB", Name: "Vorbesetzung", Color: RosterColor)).ToList();
        // Legende als eine Tabelle, die zusammenbleibt (Arten, Zeichen und Kürzel nie auf zwei Seiten verteilt).
        Row? row = null;
        for (var i = 0; i < items.Count; i++)
        {
            if (i % perRow == 0)
            {
                row = table.AddRow();
            }

            var p = row!.Cells[i % perRow].AddParagraph();
            p.Format.Borders.Left.Width = BarWidth;
            p.Format.Borders.Left.Color = items[i].Color;
            p.Format.Borders.DistanceFromLeft = Unit.FromPoint(BarGap);
            p.Format.LeftIndent = Unit.FromPoint(BarWidth + BarGap);
            p.AddFormattedText(items[i].Code, TextFormat.Bold);
            var room = Unit.FromCentimeter(width).Point - 4 - BarWidth - BarGap - Measure(items[i].Code + " ", PdfErp.Font, CardSize, bold: true);
            p.AddText(" " + Ellipsis(items[i].Name, room));
        }

        Paragraph Wide()
        {
            var line = table.AddRow();
            line.TopPadding = Unit.FromPoint(3);
            line.Cells[0].MergeRight = perRow - 1;
            var paragraph = line.Cells[0].AddParagraph();
            paragraph.Format.Font.Color = PdfReport.Muted;
            return paragraph;
        }

        var signs = Wide();
        signs.AddFormattedText("Zeichen: ", TextFormat.Bold);
        signs.AddText("! Hinweis (Doppelbelegung, Abwesenheit, Termin oder noch niemand eingeteilt), +n weitere Einsätze bzw. Personen, "
            + "… gekürzt (vollständig in der Tageseinteilung), grau hinterlegt: Feiertag bzw. abwesend, letzte Zeile kursiv: Sattelzug, Wasser und Strom "
            + "der Baustelle (alle Baustellenbedingungen in der Tageseinteilung). ");
        signs.AddFormattedText("Abwesenheiten: ", TextFormat.Bold);
        // Druckpläne nennen nie den Abwesenheitsgrund (nur „A abwesend“).
        IEnumerable<(string Code, string Name)> absenceCodes = [AbsenceCodes[AbsenceKind.Other]];
        signs.AddText(string.Join(", ", absenceCodes.DistinctBy(a => a.Code).Select(a => $"{a.Code} {a.Name}")) + ", ½ halber Tag.");

        if (codes && board.People.Count > 0)
        {
            var people = Wide();
            people.AddFormattedText("Personen: ", TextFormat.Bold);
            people.AddText(string.Join(", ", board.People.Select(p => $"{p.Code} {p.Name}")));
        }

        for (var r = 0; r < table.Rows.Count; r++)
        {
            table.Rows[r].KeepWith = table.Rows.Count - 1 - r;
        }
    }

    /// <summary>
    /// Eindeutige Kürzel aus Vor- und Nachname (z. B. „AA“ für Anton Ahorn); bei Gleichstand weitere Buchstaben des Nachnamens, zuletzt eine Ziffer.
    /// </summary>
    internal static Dictionary<Guid, string> Codes(IEnumerable<(Guid Id, string Name)> people)
    {
        var result = new Dictionary<Guid, string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, name) in people.DistinctBy(p => p.Id).OrderBy(p => p.Name, StringComparer.CurrentCulture))
        {
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var first = parts.Length > 0 ? parts[0] : "?";
            var last = parts.Length > 1 ? parts[^1] : first.Length > 1 ? first[1..] : "?";
            string code;
            var take = 1;
            do
            {
                code = (char.ToUpperInvariant(first[0]) + last[..Math.Min(take, last.Length)]).ToUpperInvariant();
                code = code.Length > 1 ? code[..2] + code[2..].ToLowerInvariant() : code;
                take++;
            }
            while (used.Contains(code) && take <= last.Length);

            var number = 2;
            var unique = code;
            while (!used.Add(unique))
            {
                unique = $"{code}{number++}";
            }

            result[id] = unique;
        }

        return result;
    }

    /// <summary>Anzeigename als „Nachname, Vorname“ (Zeilen der Mitarbeiteransicht).</summary>
    internal static string LastFirst(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length < 2 ? name : $"{parts[^1]}, {string.Join(' ', parts[..^1])}";
    }

    /// <summary>Kurzname „A. Ahorn“ (Fußzeile Abwesend).</summary>
    internal static string Short(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length < 2 ? name : $"{parts[0][0]}. {parts[^1]}";
    }
}
