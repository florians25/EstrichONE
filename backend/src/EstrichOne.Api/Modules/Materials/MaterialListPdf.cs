using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using MigraDoc.DocumentObjectModel;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Materialliste einer Bauakte (alle angeforderten Positionen mit Menge, Einheit, Stand, Quelle Lager oder Bestellung, Liefertermin) bzw.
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
            : "Diese Liste enthält alle für das Bauvorhaben angeforderten Materialien mit ihrem aktuellen Stand und der Quelle (Lager oder Bestellung).")
            .Format.SpaceAfter = Unit.FromMillimeter(5);

        var table = akte is null
            ? PdfFormLetter.AddPositions(section, ("Pos.", 9, ParagraphAlignment.Left), ("Bauakte", 30, ParagraphAlignment.Left),
                ("Bezeichnung", 52, ParagraphAlignment.Left), ("Menge", 17, ParagraphAlignment.Right), ("Einheit", 13, ParagraphAlignment.Left),
                ("Benötigt bis", 20, ParagraphAlignment.Left), ("Stand", 24, ParagraphAlignment.Left))
            : PdfFormLetter.AddPositions(section, ("Pos.", 9, ParagraphAlignment.Left), ("Bezeichnung", 55, ParagraphAlignment.Left),
                ("Menge", 17, ParagraphAlignment.Right), ("Einheit", 13, ParagraphAlignment.Left), ("Stand", 25, ParagraphAlignment.Left),
                ("Quelle", 28, ParagraphAlignment.Left), ("Termin", 18, ParagraphAlignment.Left));
        var position = 0;
        foreach (var view in lines)
        {
            var l = view.Line;
            position++;
            var r = table.AddRow();
            r.Borders.Bottom.Width = 0.4;
            r.Borders.Bottom.Color = PdfReport.Line;
            r.Cells[0].AddParagraph(position.ToString(PdfReport.German));
            var name = new List<string?> { l.Description, l.ArticleNumber is null ? null : $"Art.-Nr. {l.ArticleNumber}", l.Notes };
            if (akte is null)
            {
                r.Cells[1].AddParagraph($"{view.BauakteNumber} {view.BauakteTitle}".Trim());
                AddName(r.Cells[2], name);
                r.Cells[3].AddParagraph(OrderEndpoints.Quantity(l.Quantity));
                r.Cells[4].AddParagraph(l.Unit);
                r.Cells[5].AddParagraph(view.NeededBy is { } n ? PdfReport.Date(n) : "");
                r.Cells[6].AddParagraph(l.StatusText);
            }
            else
            {
                AddName(r.Cells[1], name);
                r.Cells[2].AddParagraph(OrderEndpoints.Quantity(l.Quantity));
                r.Cells[3].AddParagraph(l.Unit);
                r.Cells[4].AddParagraph(l.StatusText);
                r.Cells[5].AddParagraph(l.OrderNumber is { } number ? $"Bestellung {number}, {l.SupplierName}"
                    : l.Status == MaterialRequestStatus.FromStock ? "Lager" : "");
                r.Cells[6].AddParagraph(l.DeliveryDate is { } d ? PdfReport.Date(d) : view.NeededBy is { } n ? $"bis {PdfReport.Date(n)}" : "");
            }
        }

        if (lines.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = akte is null ? 6 : 6;
            empty.Cells[0].AddParagraph("Keine Positionen.");
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromMillimeter(5);
        PdfFormLetter.AddNotice(section, "Hinweis", akte is null
            ? ["Bitte die bereitgestellten Positionen in EstrichONE als „Aus Lager bereitgestellt“ vermerken."]
            : ["Fehlt Material oder ändert sich der Bedarf, bitte in der Bauakte eine neue Materialanforderung erfassen.",
                "Stand je Position: Angefordert, Aus Lager bereitgestellt, Bestellt, Geliefert, Erledigt oder Abgelehnt."]);
        return (PdfReport.Render(document), Sanitize(fileName) + ".pdf");
    }

    private static void AddName(MigraDoc.DocumentObjectModel.Tables.Cell cell, IEnumerable<string?> parts)
    {
        var first = true;
        foreach (var part in parts.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            var paragraph = cell.AddParagraph(part!);
            if (first)
            {
                paragraph.Format.Font.Bold = true;
                first = false;
            }
            else
            {
                paragraph.Format.Font.Size = 8;
                paragraph.Format.Font.Color = PdfReport.Muted;
            }
        }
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
