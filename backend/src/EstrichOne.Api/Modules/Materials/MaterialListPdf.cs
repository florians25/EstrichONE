using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using MigraDoc.DocumentObjectModel;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Materialliste einer Bauakte als Formular (<see cref="MaterialListForm"/>: Kopffelder, Materialtabelle mit Ankreuzspalten „Bestellt“ und
/// „Geliefert“, leere Zeilen zum Ergänzen, Hinweise und Unterschriften); ohne Zeilen ein leeres Formular mit den Angaben der Bauakte. Ohne Bauakte
/// die Kommissionierliste der Disposition im Briefstil der Bestellung (Logo links oben, Informationsblock, Positionstabelle, Firmenstempel).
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
        if (akte is not null)
        {
            var sheet = await SheetAsync(akte, company, user?.DisplayName, today, lines, cancellationToken);
            return (MaterialListForm.Render(sheet), Sanitize($"Materialliste {akte.Number} {akte.Title}".Trim()) + ".pdf");
        }

        const string title = "Kommissionierliste";
        var fileName = $"Kommissionierliste {today}";
        var warehouse = await orders.WarehouseAsync((await orders.SourceAsync(cancellationToken)).Settings, cancellationToken);
        IReadOnlyList<string> recipient = [warehouse.Name, warehouse.Street ?? "", $"{warehouse.PostalCode} {warehouse.City}".Trim()];

        var bauakteCount = lines.Select(l => l.BauakteId).Distinct().Count();
        var (document, section) = PdfFormLetter.Create(title, title, company, recipient, null,
        [
            ("Stand", today), ("Bauakten", bauakteCount.ToString(PdfReport.German)),
            ("Positionen", lines.Count.ToString(PdfReport.German)), ("Erstellt von", user?.DisplayName), ("Durchwahl", user?.Phone ?? company.Phone),
        ],
        $"Kommissionierliste vom {today}{StatusText(status)}");
        var table = PdfFormLetter.AddPositions(section, ("Pos.", 10, ParagraphAlignment.Left), ("Bauakte", 28, ParagraphAlignment.Left),
            ("Material", 37, ParagraphAlignment.Left), ("Artikelnummer", 19, ParagraphAlignment.Left), ("Menge", 21, ParagraphAlignment.Right),
            ("Benötigt bis", 21, ParagraphAlignment.Left), ("Stand", 29, ParagraphAlignment.Left));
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
            var r = PdfReport.AddRow(table, PdfReport.Position(position), $"{view.BauakteNumber} {view.BauakteTitle}".Trim(), null, l.ArticleNumber ?? "",
                quantity, neededBy, null);
            var material = r.Cells[2];
            material.Elements.Clear();
            material.AddParagraph(PdfReport.Breakable(l.Description, table.Columns[2].Width.Centimeter)).Format.Font.Bold = true;
            if (!string.IsNullOrWhiteSpace(l.Notes))
            {
                PdfReport.Secondary(material, l.Notes);
            }

            var state = r.Cells[6];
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

    /// <summary>
    /// Inhalt der Materialliste einer Bauakte: Kopffelder aus Firma, Bauakte und Benutzer, Positionen mit Artikelnummer und Lieferant aus dem
    /// Materialstamm (sofern die Zeile keine eigene Angabe bzw. keine Bestellung hat), Liefertermin, Baustellenanschrift, Ansprechpartner vor Ort
    /// und Hinweise (Notizen der Anforderungen, Hinweise und Zugang der Baustelle).
    /// </summary>
    private async Task<MaterialListSheet> SheetAsync(BauakteReportInfo akte, PdfCompany company, string? createdBy, string today,
        IReadOnlyList<MaterialRequestLineView> lines, CancellationToken cancellationToken)
    {
        var materialIds = lines.Select(v => v.Line.MaterialId).OfType<Guid>().Distinct().ToList();
        var materials = await db.Set<Material>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(m => materialIds.Contains(m.Id))
            .Select(m => new { m.Id, m.ArticleNumber, m.Number, m.SupplierId }).ToDictionaryAsync(m => m.Id, cancellationToken);
        var supplierIds = materials.Values.Select(m => m.SupplierId).OfType<Guid>().Distinct().ToList();
        var suppliers = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(s => supplierIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);

        // Liefertermin: frühester Termin der noch offenen Zeilen (Liefertermin der Bestellung, sonst „Benötigt bis“).
        DateOnly? delivery = lines.Where(v => v.Line.Status is MaterialRequestStatus.Requested or MaterialRequestStatus.Ordered)
            .Select(v => v.Line.DeliveryDate ?? v.NeededBy).OfType<DateOnly>().Order().Cast<DateOnly?>().FirstOrDefault();
        var items = lines.Select(view =>
        {
            var l = view.Line;
            var material = l.MaterialId is { } id ? materials.GetValueOrDefault(id) : null;
            var supplier = l.SupplierName
                ?? (l.Status == MaterialRequestStatus.FromStock ? "Lager" : null)
                ?? (material?.SupplierId is { } s ? suppliers.GetValueOrDefault(s) : null);
            var detail = new List<string>();
            if (l.Status is MaterialRequestStatus.FromStock or MaterialRequestStatus.Done or MaterialRequestStatus.Rejected)
            {
                detail.Add(l.StatusText);
            }

            if (l.OrderNumber is { } number)
            {
                detail.Add($"Bestellung {number}{(l.DeliveryDate is { } d ? $", Lieferung {PdfReport.Date(d)}" : "")}");
            }

            if (view.NeededBy is { } needed && needed != delivery)
            {
                detail.Add($"benötigt bis {PdfReport.Date(needed)}");
            }

            if (!string.IsNullOrWhiteSpace(l.Notes))
            {
                detail.Add(l.Notes.Trim());
            }

            return new MaterialListItem(l.Description, detail.Count == 0 ? null : string.Join(", ", detail),
                string.IsNullOrWhiteSpace(l.ArticleNumber) ? material?.ArticleNumber ?? material?.Number : l.ArticleNumber,
                OrderEndpoints.Quantity(l.Quantity), l.Unit, supplier,
                Ordered: l.Status is MaterialRequestStatus.Ordered or MaterialRequestStatus.Delivered || (l.Status == MaterialRequestStatus.Done && l.OrderNumber is not null),
                Delivered: l.Status is MaterialRequestStatus.Delivered or MaterialRequestStatus.Done);
        }).ToList();

        var address = string.Join(", ", new[] { akte.Street, $"{akte.PostalCode} {akte.City}".Trim() }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var project = string.Join("\n", new[] { $"{akte.Number} {akte.Title}".Trim(), address }.Where(v => v.Length > 0));
        var contact = string.Join("\n", new[] { akte.SiteContactName, akte.SiteContactPhone }.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()));
        var notes = lines.Select(v => v.RequestNotes?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Distinct()
            .Append(akte.SiteNotes?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Cast<string>().ToList();
        return new MaterialListSheet(company, project, null, null, today, createdBy, items, delivery is { } day ? PdfReport.Date(day) : null,
            address.Length == 0 ? null : address, contact.Length == 0 ? null : contact, notes.Count == 0 ? null : string.Join("\n", notes));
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
