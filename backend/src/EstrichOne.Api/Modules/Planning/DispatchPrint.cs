using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>„Wer fährt wohin“ als PDF im ERP-Formularstil (Querformat), nach Kolonnen: Kolonne, Baustelle mit Adresse und Baustellenbedingungen, Beginn, Ansprechpartner, Fahrzeug und Tätigkeit.</summary>
internal static class DispatchPrint
{
    public static async Task<Results<FileContentHttpResult, ProblemHttpResult>> CreateAsync(
        string day, DispatchService service, IPdfBranding branding, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!DispatchEndpoints.TryDay(day, clock, out var date))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Ungültiger Tag",
                extensions: new Dictionary<string, object?> { ["code"] = "INVALID_DAY" });
        }

        var board = await service.BoardAsync(date, cancellationToken);
        var company = await branding.GetAsync(cancellationToken);
        var dayText = date.ToString("dddd, dd.MM.yyyy", German);
        var now = clock.GetUtcNow();
        var (document, section) = PdfErp.Create($"Wer fährt wohin: {dayText}", "Planung", company, landscape: true, printedAt: now);
        PdfErp.Head(section, company, "Wer fährt wohin",
            [new("Erstellt am", PdfReport.DateTime(now)), new("Baustellen", board.Sites.Count.ToString(German)),
                new("Kolonnen", board.Crews.Count(c => c.SiteIds.Count > 0).ToString(German))],
            [new("Tag", dayText, Highlight: true)]);

        var brief = PersonName.Shortener(board.People.Select(p => p.Name));

        // Gegliedert nach Kolonnen: Kolonne, Baustelle mit Adresse, Beginn, Ansprechpartner, Fahrzeug, Tätigkeit.
        var table = PdfErp.Box(section, null, new PdfErp.Column("Kolonne", 4.6), new PdfErp.Column("Beginn", 1.6),
            new PdfErp.Column("Baustelle", 8.1), new PdfErp.Column("Ansprechpartner vor Ort", 4.4),
            new PdfErp.Column("Fahrzeug", 3.6), new PdfErp.Column("Tätigkeit", 5.0));
        if (board.Sites.Count == 0)
        {
            PdfErp.Note(table, "Für diesen Tag sind keine Baustellen eingeplant.");
        }
        else
        {
            var sites = board.Sites.ToDictionary(s => s.BauakteId);
            foreach (var crew in board.Crews.Where(c => c.SiteIds.Count > 0))
            {
                foreach (var site in crew.SiteIds.Select(id => sites[id]))
                {
                    var job = site.Crews.First(c => c.Id == crew.Id);
                    var who = string.Join("\n", new[] { crew.Name, crew.LeaderName is null ? null : $"Leitung: {brief(crew.LeaderName)}",
                        crew.AbsentMembers.Count > 0 ? "Fehlt: " + string.Join(", ", crew.AbsentMembers.Select(a => $"{brief(a.Name)} ({Neutral(a.Note)})")) : null }
                        .Where(v => v is not null));
                    var vehicles = site.Crews.Count == 1 && site.Vehicles.Count > 0 ? site.Vehicles.Select(v => v.Name) : crew.Vehicles.Select(v => v.Name);
                    var row = PdfErp.Line(table, who, job.StartTime is { } start ? $"{start:HH\\:mm}" : null, SiteText(site), Contact(site),
                        string.Join("\n", vehicles), job.Activity);
                    row.Cells[0].Format.Font.Bold = true;
                    AddConditions(row.Cells[2], site.Conditions);
                    if (crew.SiteIds.Count > 1)
                    {
                        Warn(row, "Kolonne an dem Tag mehrfach eingeplant.");
                    }
                }
            }

            // Einsätze ohne Kolonne (einzeln eingeplante Mitarbeiter).
            foreach (var site in board.Sites.Where(s => s.Jobs.Any(j => j.CrewId is null)))
            {
                var jobs = site.Jobs.Where(j => j.CrewId is null).ToList();
                var crewMembers = board.People.Where(p => p.CrewId is not null && site.Crews.Any(c => c.Id == p.CrewId)).Select(p => p.Id).ToHashSet();
                var people = site.People.Where(p => !crewMembers.Contains(p.Id)).Select(p => brief(p.Name)).ToList();
                var single = PdfErp.Line(table, people.Count > 0 ? "Ohne Kolonne:\n" + string.Join("\n", people) : "Ohne Kolonne",
                    jobs.Min(j => j.StartTime) is { } start ? $"{start:HH\\:mm}" : null, SiteText(site), Contact(site),
                    site.Crews.Count == 0 && site.Vehicles.Count > 0 ? string.Join("\n", site.Vehicles.Select(v => v.Name)) : null,
                    string.Join("\n", jobs.Select(j => $"{Time(j)} {j.Activity}".Trim())));
                AddConditions(single.Cells[2], site.Conditions);
            }
        }

        PdfErp.Close(section, table);

        var lists = new List<PdfErp.Meta>();
        void AddList(string heading, List<string> names)
        {
            if (names.Count > 0)
            {
                lists.Add(new(heading, string.Join(", ", names)));
            }
        }

        AddList("Kolonnen ohne Einsatz", board.Crews.Where(c => c.SiteIds.Count == 0).Select(c => c.Name).ToList());
        var free = board.People.Where(p => p.SiteIds.Count == 0 && p.Note is null).Select(p => brief(p.Name)).ToList();
        var away = board.People.Where(p => p.SiteIds.Count == 0 && p.Note is not null).Select(p => $"{brief(p.Name)} ({Neutral(p.Note)})").ToList();
        var idle = board.Vehicles.Where(v => v.SiteIds.Count == 0).Select(v => v.Name).ToList();
        AddList("Noch nicht eingeteilt", free);
        AddList("Abwesend oder Termine", away);
        AddList("Freie Fahrzeuge und Geräte", idle);
        if (lists.Count > 0)
        {
            PdfErp.Fields(section, "Ohne Einsatz", lists, columns: 1);
        }

        return TypedResults.File(PdfReport.Render(document), "application/pdf", $"Wer fährt wohin {date:yyyy-MM-dd}.pdf");
    }

    private static string SiteText(DispatchSite site) =>
        string.Join("\n", new[] { $"{site.Number} {site.Title}".Trim(), site.Address }.Where(v => !string.IsNullOrWhiteSpace(v)));

    private static string Contact(DispatchSite site) =>
        string.Join("\n", new[] { site.SiteContactName, site.SiteContactPhone }.Where(v => !string.IsNullOrWhiteSpace(v)));

    /// <summary>Baustellenbedingungen klein unter der Baustelle: Zugang und Sattelzug für die Anlieferung, Wasser und Strom für die Kolonne.</summary>
    internal static void AddConditions(Cell cell, IReadOnlyList<Bauakten.Exports.SiteCondition>? conditions)
    {
        if (conditions is not { Count: > 0 })
        {
            return;
        }

        var paragraph = cell.AddParagraph(string.Join("\n", Bauakten.Exports.SiteConditions.Inline(conditions)));
        paragraph.Format.Font.Size = 7;
        paragraph.Format.SpaceBefore = Unit.FromPoint(2);
    }

    private static void Warn(Row row, string text)
    {
        var warning = row.Cells[5].AddParagraph("Hinweis: " + text);
        warning.Format.Font.Bold = true;
        warning.Format.Font.Size = 7;
    }

    private static string Time(DispatchJob job) =>
        job.StartTime is { } s ? $"{s:HH\\:mm}{(job.EndTime is { } e ? $" bis {e:HH\\:mm}" : string.Empty)}" : string.Empty;

    /// <summary>Druckpläne nennen keinen Abwesenheitsgrund: Termine bleiben, alles andere heißt „abwesend“.</summary>
    internal static string Neutral(string? note) =>
        note is { } n && n.StartsWith("Termin", StringComparison.Ordinal) ? n : "abwesend";
}
