using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Einsatz der Tageseinteilung: Bauvorhaben, Adresse, Zeit, eingeteilte Personen und was gemacht wird.</summary>
/// <param name="Work">Art und Tätigkeit, optional mit kurzem Hinweis aus den Notizen des Einsatzes.</param>
internal sealed record DaySheetRow(string? Number, string Site, string? Address, TimeOnly? Start, TimeOnly? End, IReadOnlyList<string> People, string Work);

/// <summary>Inhalt der Tageseinteilung.</summary>
internal sealed record DaySheet(DateOnly Day, string? Holiday, IReadOnlyList<DaySheetRow> Rows, DateTimeOffset PrintedAt, string? CreatedBy);

/// <summary>
/// Tageseinteilung im ERP-Formularstil (A4 hoch): Belegkopf mit Tag, danach eine Tabelle mit genau fünf Spalten (Bauvorhaben, Adresse, Zeit,
/// eingeteilte Personen, was gemacht wird), eine Zeile je Einsatz, nach Beginn sortiert. Personen stehen untereinander, lange Angaben brechen um.
/// </summary>
internal static class DayPlanPdf
{
    private static readonly PdfErp.Column[] Columns =
    [
        new("Bauvorhaben", 4.2), new("Adresse", 4.0), new("Zeit", 2.9), new("Personen", 3.4), new("Was wird gemacht", 4.1),
    ];

    public static byte[] Render(DaySheet plan, PdfCompany company)
    {
        var date = plan.Day.ToString("dddd, dd.MM.yyyy", German);
        var (document, section) = PdfErp.Create($"Tageseinteilung {date}", "Planung", company);
        var people = plan.Rows.SelectMany(r => r.People).Distinct(StringComparer.CurrentCulture).Count();
        PdfErp.Head(section, company, "Tageseinteilung",
            [new("Erstellt am", PdfReport.DateTime(plan.PrintedAt)), new("Erstellt von", plan.CreatedBy), new("Einsätze", plan.Rows.Count.ToString(German)),
                new("Personen", people.ToString(German))],
            [new("Tag", date, Highlight: true), .. plan.Holiday is { } holiday ? [new PdfErp.Meta("Feiertag", holiday)] : Array.Empty<PdfErp.Meta>()]);

        var table = PdfErp.Box(section, null, Columns);
        var brief = PersonName.Shortener(plan.Rows.SelectMany(r => r.People));
        // Gut lesbar auf der Baustelle: Zeilen eine Stufe größer als die übrigen Formulare.
        table.Format.Font.Size = 10;
        foreach (var row in plan.Rows)
        {
            var line = PdfErp.Line(table, null, Lines(row.Address), Time(row.Start, row.End),
                row.People.Count == 0 ? "nicht besetzt" : string.Join('\n', row.People.Select(brief)), row.Work);
            var site = line.Cells[0].AddParagraph();
            if (!string.IsNullOrWhiteSpace(row.Number))
            {
                site.AddFormattedText(row.Number, TextFormat.Bold);
                site.AddLineBreak();
            }

            site.AddText(Breakable(row.Site, Columns[0].Width));
        }

        if (plan.Rows.Count == 0)
        {
            PdfErp.Note(table, "Für diesen Tag sind keine Einsätze geplant.");
        }

        PdfErp.Close(section, table);
        return PdfReport.Render(document);
    }

    /// <summary>Zeit des Einsatzes: „07:00 bis 16:00“, „ab 07:00“ oder „ganztags“.</summary>
    internal static string Time(TimeOnly? start, TimeOnly? end) => (start, end) switch
    {
        ({ } s, { } e) => $"{s:HH:mm} bis {e:HH:mm}",
        ({ } s, null) => $"ab {s:HH:mm}",
        _ => "ganztags",
    };

    /// <summary>Adresse zeilenweise (Straße, Ort).</summary>
    private static string? Lines(string? address) =>
        address is null ? null : string.Join('\n', address.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
