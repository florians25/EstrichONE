using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Einsatz der Tageseinteilung: Bauvorhaben, Adresse, Zeit, eingeteilte Personen und was gemacht wird.</summary>
/// <param name="Work">Art und Tätigkeit, optional mit kurzem Hinweis aus den Notizen des Einsatzes.</param>
/// <param name="Group">Kolonne bzw. „Ohne Kolonne“ oder „Interne Bereiche“: Zwischentitel, unter dem der Einsatz steht.</param>
internal sealed record DaySheetRow(string? Number, string Site, string? Address, TimeOnly? Start, TimeOnly? End, IReadOnlyList<DaySheetPerson> People, string Work,
    string Group);

/// <summary>Eingeteilte Person; <paramref name="Crew"/> nur, wenn ihre Stammkolonne nicht die Kolonne des Einsatzes ist.</summary>
internal sealed record DaySheetPerson(string Name, string? Crew = null);

/// <summary>Inhalt der Tageseinteilung; die Zeilen stehen in der Reihenfolge der Kolonnen, je Kolonne nach Beginn.</summary>
internal sealed record DaySheet(DateOnly Day, string? Holiday, IReadOnlyList<DaySheetRow> Rows, DateTimeOffset PrintedAt, string? CreatedBy);

/// <summary>
/// Tageseinteilung im ERP-Formularstil (A4 hoch): Belegkopf mit Tag, danach je Kolonne ein grauer Zwischentitel und darunter ihre Einsätze
/// nach Beginn (Zeit, Bauvorhaben, Adresse, Personen, was gemacht wird), durch Linien getrennt. Personen stehen untereinander als
/// „M. Nachname“, die Adresse mit Straße und Ort in je einer Zeile.
/// </summary>
internal static class DayPlanPdf
{
    private static readonly PdfErp.Column[] Columns =
    [
        new("Zeit", 2.1), new("Bauvorhaben", 4.7), new("Adresse", 4.6), new("Personen", 3.7), new("Was wird gemacht", 3.5),
    ];

    public static byte[] Render(DaySheet plan, PdfCompany company)
    {
        var date = plan.Day.ToString("dddd, dd.MM.yyyy", German);
        var (document, section) = PdfErp.Create($"Tageseinteilung {date}", "Planung", company);
        var people = plan.Rows.SelectMany(r => r.People).Select(p => p.Name).Distinct(StringComparer.CurrentCulture).Count();
        PdfErp.Head(section, company, "Tageseinteilung",
            [new("Erstellt am", PdfReport.DateTime(plan.PrintedAt)), new("Erstellt von", plan.CreatedBy), new("Einsätze", plan.Rows.Count.ToString(German)),
                new("Personen", people.ToString(German))],
            [new("Tag", date, Highlight: true), .. plan.Holiday is { } holiday ? [new PdfErp.Meta("Feiertag", holiday)] : Array.Empty<PdfErp.Meta>()]);

        var table = PdfErp.Box(section, null, Columns);
        var brief = PersonName.Shortener(plan.Rows.SelectMany(r => r.People).Select(p => p.Name));
        // Gut lesbar auf der Baustelle: Zeilen eine Stufe größer als die übrigen Formulare.
        table.Format.Font.Size = 10;
        string? group = null;
        foreach (var row in plan.Rows)
        {
            var first = row.Group != group;
            if (first)
            {
                group = row.Group;
                GroupBar(table, group, plan.Rows.Where(r => r.Group == group).SelectMany(r => r.People).Select(p => p.Name).Distinct(StringComparer.CurrentCulture).Count());
            }

            var line = PdfErp.Line(table, null, null, Lines(row.Address), null, row.Work);
            line.Shading.Color = Colors.White;
            line.TopPadding = Unit.FromPoint(4);
            line.BottomPadding = Unit.FromPoint(5);
            if (!first)
            {
                line.Borders.Top.Width = 0.5;
                line.Borders.Top.Color = PdfErp.Grid;
            }

            line.Cells[0].AddParagraph(Time(row.Start, row.End)).Format.Font.Bold = true;
            line.Cells[1].AddParagraph(Breakable(row.Site, Columns[1].Width)).Format.Font.Bold = true;
            if (!string.IsNullOrWhiteSpace(row.Number))
            {
                line.Cells[1].AddParagraph(row.Number);
            }

            if (row.People.Count == 0)
            {
                line.Cells[3].AddParagraph("nicht besetzt");
            }

            foreach (var person in row.People)
            {
                line.Cells[3].AddParagraph(Breakable(brief(person.Name), Columns[3].Width));
                if (person.Crew is not null)
                {
                    var crew = line.Cells[3].AddParagraph(Breakable($"aus {person.Crew}", Columns[3].Width));
                    crew.Format.Font.Size = 8;
                    crew.Format.LeftIndent = Unit.FromPoint(8);
                }
            }
        }

        if (plan.Rows.Count == 0)
        {
            PdfErp.Note(table, "Für diesen Tag sind keine Einsätze geplant.");
        }

        PdfErp.Close(section, table);
        return PdfReport.Render(document);
    }

    /// <summary>Zwischentitel je Kolonne mit Zahl der Personen; bleibt mit dem ersten Einsatz zusammen.</summary>
    private static void GroupBar(MigraDoc.DocumentObjectModel.Tables.Table table, string title, int people)
    {
        var bar = PdfErp.Note(table, title);
        bar.Shading.Color = PdfErp.Zebra;
        bar.TopPadding = Unit.FromPoint(4);
        bar.BottomPadding = Unit.FromPoint(4);
        bar.Borders.Top.Width = PdfErp.Frame;
        bar.Borders.Top.Color = PdfErp.Ink;
        bar.KeepWith = 1;
        var text = (Paragraph)bar.Cells[0].Elements[0]!;
        text.Format.Font.Size = 11;
        text.Format.Font.Bold = true;
        text.Format.TabStops.AddTabStop(Unit.FromCentimeter(Columns.Sum(c => c.Width) - 0.25), TabAlignment.Right);
        text.AddTab();
        var count = text.AddFormattedText(people switch { 0 => string.Empty, 1 => "1 Person", _ => $"{people} Personen" });
        count.Font.Size = 9;
        count.Font.Bold = false;
    }

    /// <summary>Zeit des Einsatzes: „07:00 bis 16:00“, „ab 07:00“ oder „ganztags“.</summary>
    internal static string Time(TimeOnly? start, TimeOnly? end) => (start, end) switch
    {
        ({ } s, { } e) => $"{s:HH:mm} bis {e:HH:mm}",
        ({ } s, null) => $"ab {s:HH:mm}",
        _ => "ganztags",
    };

    /// <summary>Adresse zeilenweise (Straße, Ort); Postleitzahl und Ort sowie Straße und Hausnummer bleiben zusammen.</summary>
    private static string? Lines(string? address) =>
        address is null ? null : string.Join('\n', address.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Together));

    private static string Together(string line)
    {
        var first = line.IndexOf(' ', StringComparison.Ordinal);
        var last = line.LastIndexOf(' ');
        return first < 0 ? line
            : line[..first].All(char.IsDigit) ? $"{line[..first]}\u00A0{line[(first + 1)..]}"
            : char.IsDigit(line[last + 1]) ? $"{line[..last]}\u00A0{line[(last + 1)..]}" : line;
    }
}
