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
/// Kommissionierliste der Disposition, im Briefstil der Bestellung (Logo links oben, Informationsblock, Positionstabelle, Firmenstempel).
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
        // Spalten des Materialbedarfs: Material, Artikelnummer, Menge mit Einheit, Stand (mit Quelle und Liefertermin), Benötigt bis, Bemerkung.
        var table = akte is null
            ? PdfFormLetter.AddPositions(section, ("Pos.", 10, ParagraphAlignment.Left), ("Bauakte", 28, ParagraphAlignment.Left),
                ("Material", 37, ParagraphAlignment.Left), ("Artikelnummer", 19, ParagraphAlignment.Left), ("Menge", 21, ParagraphAlignment.Right),
                ("Benötigt bis", 21, ParagraphAlignment.Left), ("Stand", 29, ParagraphAlignment.Left))
            : PdfFormLetter.AddPositions(section, ("Pos.", 10, ParagraphAlignment.Left), ("Material", 37, ParagraphAlignment.Left),
                ("Artikelnummer", 19, ParagraphAlignment.Left), ("Menge", 21, ParagraphAlignment.Right), ("Stand", 26, ParagraphAlignment.Left),
                ("Benötigt bis", 21, ParagraphAlignment.Left), ("Bemerkung", 31, ParagraphAlignment.Left));
        var position = 0;
        foreach (var view in lines)
        {
            var l = view.Line;
            position++;
            var neededBy = view.NeededBy is { } n ? PdfReport.Date(n) : "";
            var source = l.OrderNumber is { } number
                ? $"Bestellung {number}{(l.SupplierName is null ? "" : $", {l.SupplierName}")}{(l.DeliveryDate is { } d ? $", Lieferung {PdfReport.Date(d)}" : "")}"
                : l.Status == MaterialRequestStatus.FromStock ? "Lager" : null;
            var quantity = $"{OrderEndpoints.Quantity(l.Quantity)} {l.Unit}".TrimEnd();
            var r = akte is null
                ? PdfReport.AddRow(table, PdfReport.Position(position), $"{view.BauakteNumber} {view.BauakteTitle}".Trim(), null, l.ArticleNumber ?? "",
                    quantity, neededBy, null)
                : PdfReport.AddRow(table, PdfReport.Position(position), null, l.ArticleNumber ?? "", quantity, null, neededBy, l.Notes ?? "");
            var material = r.Cells[akte is null ? 2 : 1];
            material.Elements.Clear();
            material.AddParagraph(PdfReport.Breakable(l.Description, table.Columns[akte is null ? 2 : 1].Width.Centimeter)).Format.Font.Bold = true;
            if (akte is null && !string.IsNullOrWhiteSpace(l.Notes))
            {
                PdfReport.Secondary(material, l.Notes);
            }

            var state = r.Cells[akte is null ? 6 : 4];
            state.Elements.Clear();
            state.AddParagraph(l.StatusText);
            if (source is not null)
            {
                PdfReport.Secondary(state, source);
            }
        }

        if (lines.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = table.Columns.Count - 1;
            empty.Cells[0].AddParagraph("Keine Positionen.");
        }

        PdfReport.AddStamp(section, company);
        return (PdfReport.Render(document), Sanitize(fileName) + ".pdf");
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
