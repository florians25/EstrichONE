using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using MigraDoc.DocumentObjectModel;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Materialliste einer Bauakte (alle Zeilen des Materialbedarfs mit Material, Artikelnummer, Menge, Einheit, Stand samt Quelle Lager oder
/// Bestellung, Benötigt bis und Bemerkung) bzw.
/// Kommissionierliste der Disposition, im Briefstil der Bestellung (Logo rechts oben, Informationsblock, Positionstabelle, Hinweis).
/// </summary>
internal sealed class MaterialListPdf(EstrichOneDbContext db, IPdfBranding branding, IBauakteReportSource bauakten, ICurrentUser currentUser,
    OrderService orders, TimeProvider clock)
{
    public async Task<(byte[] Pdf, string FileName)> RenderAsync(Guid? bauakteId, IReadOnlyList<MaterialRequestLineView> lines, string? status,
        CancellationToken cancellationToken)
    {
        var company = await branding.GetAsync(cancellationToken);
        var user = await db.Set<User>().AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => new { u.DisplayName, u.Phone }).SingleOrDefaultAsync(cancellationToken);
        var akte = bauakteId is { } b ? await bauakten.GetAsync(b, cancellationToken) : null;
        var today = PdfLetter.Today(clock);
        string title;
        string fileName;
        IReadOnlyList<string> recipient;
        if (akte is not null)
        {
            title = "Materialliste";
            fileName = $"Materialliste {akte.Number} {akte.Title}".Trim();
            recipient = ["Bauvorhaben", $"{akte.Number} {akte.Title}".Trim(), akte.Street ?? "", $"{akte.PostalCode} {akte.City}".Trim()];
        }
        else
        {
            title = "Kommissionierliste";
            fileName = $"Kommissionierliste {today}";
            var warehouse = await orders.WarehouseAsync((await orders.SourceAsync(cancellationToken)).Settings, cancellationToken);
            recipient = [warehouse.Name, warehouse.Street ?? "", $"{warehouse.PostalCode} {warehouse.City}".Trim()];
        }

        var bauakteCount = lines.Select(l => l.BauakteId).Distinct().Count();
        var (document, section) = PdfFormLetter.Create(title, title, company, recipient, null,
        [
            ("Stand", today), ("Bauakte", akte?.Number), ("Bauakten", akte is null ? bauakteCount.ToString(PdfReport.German) : null),
            ("Positionen", lines.Count.ToString(PdfReport.German)), ("Erstellt von", user?.DisplayName), ("Durchwahl", user?.Phone ?? company.Phone),
        ],
        akte is null ? $"Kommissionierliste vom {today}{StatusText(status)}" : $"Materialliste Bauvorhaben {akte.Number} {akte.Title}".Trim());
        section.AddParagraph(akte is null
            ? "Diese Liste enthält die ausgewählten angeforderten Positionen aller Bauakten, sortiert nach dem Bedarfstermin."
            : "Der Materialbedarf des Bauvorhabens mit dem aktuellen Stand je Zeile und der Quelle (Lager oder Bestellung).")
            .Format.SpaceAfter = Unit.FromMillimeter(5);

        // Spalten des Materialbedarfs: Material, Artikelnummer, Menge, Einheit, Stand (mit Quelle und Liefertermin), Benötigt bis, Bemerkung.
        var table = akte is null
            ? PdfFormLetter.AddPositions(section, ("Pos.", 8, ParagraphAlignment.Left), ("Bauakte", 27, ParagraphAlignment.Left),
                ("Material", 43, ParagraphAlignment.Left), ("Artikelnummer", 20, ParagraphAlignment.Left), ("Menge", 13, ParagraphAlignment.Right),
                ("Einheit", 12, ParagraphAlignment.Left), ("Benötigt bis", 19, ParagraphAlignment.Left), ("Stand", 23, ParagraphAlignment.Left))
            : PdfFormLetter.AddPositions(section, ("Pos.", 8, ParagraphAlignment.Left), ("Material", 41, ParagraphAlignment.Left),
                ("Artikelnummer", 20, ParagraphAlignment.Left), ("Menge", 13, ParagraphAlignment.Right), ("Einheit", 12, ParagraphAlignment.Left),
                ("Stand", 27, ParagraphAlignment.Left), ("Benötigt bis", 19, ParagraphAlignment.Left), ("Bemerkung", 25, ParagraphAlignment.Left));
        var position = 0;
        foreach (var view in lines)
        {
            var l = view.Line;
            position++;
            var neededBy = view.NeededBy is { } n ? PdfReport.Date(n) : "";
            var source = l.OrderNumber is { } number
                ? $"Bestellung {number}{(l.SupplierName is null ? "" : $", {l.SupplierName}")}{(l.DeliveryDate is { } d ? $", Lieferung {PdfReport.Date(d)}" : "")}"
                : l.Status == MaterialRequestStatus.FromStock ? "Lager" : null;
            var r = akte is null
                ? PdfReport.AddRow(table, position.ToString(PdfReport.German), $"{view.BauakteNumber} {view.BauakteTitle}".Trim(), null, l.ArticleNumber ?? "",
                    OrderEndpoints.Quantity(l.Quantity), l.Unit, neededBy, null)
                : PdfReport.AddRow(table, position.ToString(PdfReport.German), null, l.ArticleNumber ?? "", OrderEndpoints.Quantity(l.Quantity), l.Unit, null,
                    neededBy, l.Notes ?? "");
            var material = r.Cells[akte is null ? 2 : 1];
            material.Elements.Clear();
            material.AddParagraph(PdfReport.Breakable(l.Description, table.Columns[akte is null ? 2 : 1].Width.Centimeter)).Format.Font.Bold = true;
            if (akte is null && !string.IsNullOrWhiteSpace(l.Notes))
            {
                Secondary(material, l.Notes);
            }

            var state = r.Cells[akte is null ? 7 : 5];
            state.Elements.Clear();
            state.AddParagraph(l.StatusText);
            if (source is not null)
            {
                Secondary(state, source);
            }
        }

        if (lines.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = table.Columns.Count - 1;
            empty.Cells[0].AddParagraph("Keine Positionen.");
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromMillimeter(5);
        PdfFormLetter.AddNotice(section, "Hinweis", akte is null
            ? ["Bitte die bereitgestellten Positionen in EstrichONE als „Aus Lager bereitgestellt“ vermerken."]
            : ["Fehlt Material oder ändert sich der Bedarf, bitte den Materialbedarf in der Bauakte ergänzen.",
                "Stand je Position: Angefordert, Aus Lager bereitgestellt, Bestellt, Geliefert, Erledigt oder Abgelehnt."]);
        return (PdfReport.Render(document), Sanitize(fileName) + ".pdf");
    }

    private static void Secondary(MigraDoc.DocumentObjectModel.Tables.Cell cell, string text)
    {
        var paragraph = cell.AddParagraph(text);
        paragraph.Format.Font.Size = 8;
        paragraph.Format.Font.Color = PdfReport.Muted;
    }

    private static string StatusText(string? status) =>
        Enum.TryParse<MaterialRequestStatus>(status, true, out var s) ? $" ({MaterialRequest.Labels.Of(s)})" : string.Empty;

    private static string Sanitize(string name)
    {
        var cleaned = new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? ' ' : c).ToArray());
        cleaned = string.Join(' ', cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return cleaned.Length > 120 ? cleaned[..120].TrimEnd() : cleaned;
    }
}
