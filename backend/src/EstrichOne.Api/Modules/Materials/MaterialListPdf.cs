using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Materialliste einer Bauakte als Formular (<see cref="MaterialListForm"/>: Kopffelder, Materialtabelle mit Ankreuzspalten „Bestellt“ und
/// „Geliefert“, leere Zeilen zum Ergänzen, Hinweise und Unterschriften); ohne Zeilen ein leeres Formular mit den Angaben der Bauakte. Ohne Bauakte
/// die Kommissionierliste der Disposition im selben Formularstil (<see cref="PickingListForm"/>: Block je Bauakte, Zusammenstellung je Material).
/// </summary>
internal sealed class MaterialListPdf(EstrichOneDbContext db, IPdfBranding branding, IBauakteReportSource bauakten, ICurrentUser currentUser,
    TimeProvider clock, IBauakteSiteConditions siteConditions, IWarehouses warehouses)
{
    /// <summary>Was für Anlieferung und Kommissionierung zählt (Sattelzug, Zugang, Mischplatz, Restsand), eine Zeile je Angabe.</summary>
    private static string? Delivery(BauakteSiteConditions? conditions) =>
        conditions?.Lines.Where(l => SiteConditions.DeliveryKeys.Contains(l.Key)).ToList() is { Count: > 0 } lines
            ? string.Join("\n", SiteConditions.Inline(lines)) : null;

    public async Task<(byte[] Pdf, string FileName)> RenderAsync(Guid? bauakteId, IReadOnlyList<MaterialRequestLineView> lines,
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

        var picking = await PickingAsync(company, user?.DisplayName, today, lines, cancellationToken);
        return (PickingListForm.Render(picking), Sanitize($"Kommissionierliste {today}") + ".pdf");
    }

    /// <summary>
    /// Inhalt der Kommissionierliste: je Bauakte (in der Reihenfolge der Disposition) ein Block mit Bauvorhaben-Nr., Bezeichnung, Ort, den Notizen
    /// der Anforderungen und den Bedingungen für die Anlieferung (Sattelzug, Zugang, Mischplatz, Restsand: wichtig für Fahrzeug und Beladung); Positionen mit Artikelnummer, Lagerplatz und Warengruppe aus dem Materialstamm. Termin der Liste ist der früheste Liefer- bzw.
    /// Benötigt-Termin; Bauvorhaben mit anderem Termin zeigen ihren eigenen. Lager aus den Einstellungen (wie Firmensitz oder eigene Anschrift).
    /// </summary>
    private async Task<PickingSheet> PickingAsync(PdfCompany company, string? createdBy, string today, IReadOnlyList<MaterialRequestLineView> lines,
        CancellationToken cancellationToken)
    {
        var materials = await MaterialsAsync(lines, cancellationToken);
        var ids = lines.Select(v => v.BauakteId).Distinct().ToList();
        var sites = await db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id))
            .Select(b => new { b.Id, b.Number, b.Title, b.City })
            .ToDictionaryAsync(b => b.Id, cancellationToken);
        var conditions = await siteConditions.GetAsync(ids, cancellationToken);
        var dated = lines.GroupBy(v => v.BauakteId).ToDictionary(g => g.Key,
            g => g.Select(v => v.Line.DeliveryDate ?? v.NeededBy).OfType<DateOnly>().Order().Cast<DateOnly?>().FirstOrDefault());
        DateOnly? first = dated.Values.OfType<DateOnly>().Order().Cast<DateOnly?>().FirstOrDefault();
        var blocks = lines.GroupBy(v => v.BauakteId).Select(group =>
        {
            var site = sites.GetValueOrDefault(group.Key);
            var items = group.Select(view =>
            {
                var l = view.Line;
                var material = l.MaterialId is { } id ? materials.GetValueOrDefault(id) : default;
                var article = string.IsNullOrWhiteSpace(l.ArticleNumber) ? material.ArticleNumber : l.ArticleNumber.Trim();
                // Nur, was beim Zusammensuchen hilft: Lagerhinweis der Disposition und Bemerkung der Anforderung.
                var note = string.Join(", ", new[] { l.DecisionNote?.Trim(), l.Notes?.Trim() }.Where(v => !string.IsNullOrEmpty(v)));

                // Gleiches Material: gleiche Artikelnummer, sonst gleicher Stammsatz, sonst gleiche Bezeichnung.
                var key = !string.IsNullOrWhiteSpace(article) ? "A:" + article.ToUpperInvariant()
                    : l.MaterialId is { } m ? "M:" + m : l.CatalogItemId is { } c ? "C:" + c : "D:" + l.Description.Trim().ToUpperInvariant();
                return new PickingItem(key, l.Description, note.Length == 0 ? null : note, article, l.Quantity, l.Unit, material.StorageLocation,
                    material.Category is { } category ? (int)category : int.MaxValue);
            }).ToList();
            var number = site?.Number ?? group.First().BauakteNumber;
            var title = site?.Title ?? group.First().BauakteTitle ?? string.Empty;
            var notes = group.Select(v => v.RequestNotes?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
            var date = dated.GetValueOrDefault(group.Key);
            return new PickingBlock(number, title, string.IsNullOrWhiteSpace(site?.City) ? null : site.City.Trim(),
                date is { } day && day != first ? PdfReport.Date(day) : null, notes.Count == 0 ? null : string.Join(", ", notes), items,
                Delivery(conditions.GetValueOrDefault(group.Key)));
        }).ToList();

        var warehouse = await warehouses.GetAsync(cancellationToken);
        return new PickingSheet(company, first is { } termin ? PdfReport.Date(termin) : null, warehouse.Label,
            $"Erstellt am {today}{(string.IsNullOrWhiteSpace(createdBy) ? "" : $" von {createdBy}")}", blocks);
    }

    /// <summary>Artikelnummer, Nummer und Lieferant der verknüpften Materialstammsätze.</summary>
    private async Task<Dictionary<Guid, (string? ArticleNumber, Guid? SupplierId, string? StorageLocation, MaterialCategory? Category)>> MaterialsAsync(
        IReadOnlyList<MaterialRequestLineView> lines, CancellationToken cancellationToken)
    {
        var ids = lines.Select(v => v.Line.MaterialId).OfType<Guid>().Distinct().ToList();
        return (await db.Set<Material>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(m => ids.Contains(m.Id))
                .Select(m => new { m.Id, m.ArticleNumber, m.Number, m.SupplierId, m.StorageLocation, m.Category }).ToListAsync(cancellationToken))
            .ToDictionary(m => m.Id, m => (string.IsNullOrWhiteSpace(m.ArticleNumber) ? m.Number : m.ArticleNumber, m.SupplierId, m.StorageLocation,
                (MaterialCategory?)m.Category));
    }

    /// <summary>
    /// Inhalt der Materialliste einer Bauakte: Kopffelder aus Firma, Bauakte und Benutzer, Positionen mit Artikelnummer und Lieferant aus dem
    /// Materialstamm (sofern die Zeile keine eigene Angabe bzw. keine Bestellung hat), Liefertermin, Baustellenanschrift, Ansprechpartner vor Ort
    /// und Hinweise (Notizen der Anforderungen, Hinweise und Zugang der Baustelle).
    /// </summary>
    private async Task<MaterialListSheet> SheetAsync(BauakteReportInfo akte, PdfCompany company, string? createdBy, string today,
        IReadOnlyList<MaterialRequestLineView> lines, CancellationToken cancellationToken)
    {
        var materials = await MaterialsAsync(lines, cancellationToken);
        var supplierIds = materials.Values.Select(m => m.SupplierId).OfType<Guid>().Distinct().ToList();
        var suppliers = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(s => supplierIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);

        // Liefertermin: frühester Termin der noch offenen Zeilen (Liefertermin der Bestellung, sonst „Benötigt bis“).
        DateOnly? delivery = lines.Where(v => v.Line.Status is MaterialRequestStatus.Requested or MaterialRequestStatus.Ordered)
            .Select(v => v.Line.DeliveryDate ?? v.NeededBy).OfType<DateOnly>().Order().Cast<DateOnly?>().FirstOrDefault();
        var items = lines.Select(view =>
        {
            var l = view.Line;
            var material = l.MaterialId is { } id ? materials.GetValueOrDefault(id) : default;
            var supplier = l.SupplierName ?? l.OrderedFrom
                ?? (l.Status == MaterialRequestStatus.FromStock ? "Lager" : null)
                ?? (material.SupplierId is { } s ? suppliers.GetValueOrDefault(s) : null);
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
                string.IsNullOrWhiteSpace(l.ArticleNumber) ? material.ArticleNumber : l.ArticleNumber,
                OrderEndpoints.Quantity(l.Quantity), l.Unit, supplier,
                Ordered: l.Status is MaterialRequestStatus.Ordered or MaterialRequestStatus.Delivered || (l.Status == MaterialRequestStatus.Done && l.OrderNumber is not null),
                Delivered: l.Status is MaterialRequestStatus.Delivered or MaterialRequestStatus.Done);
        }).ToList();

        var address = string.Join(", ", new[] { akte.Street, $"{akte.PostalCode} {akte.City}".Trim() }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var project = string.Join("\n", new[] { $"{akte.Number} {akte.Title}".Trim(), address }.Where(v => v.Length > 0));
        var contact = string.Join("\n", new[] { akte.SiteContactName, akte.SiteContactPhone }.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()));
        var notes = lines.Select(v => v.RequestNotes?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Distinct()
            .Append(akte.SiteNotes?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Cast<string>().ToList();
        var conditions = await siteConditions.GetAsync([akte.Id], cancellationToken);
        return new MaterialListSheet(company, project, null, null, today, createdBy, items, delivery is { } day ? PdfReport.Date(day) : null,
            address.Length == 0 ? null : address, contact.Length == 0 ? null : contact, notes.Count == 0 ? null : string.Join("\n", notes),
            Delivery(conditions.GetValueOrDefault(akte.Id)), akte.Number);
    }

    private static string Sanitize(string name)
    {
        var cleaned = new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? ' ' : c).ToArray());
        cleaned = string.Join(' ', cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return cleaned.Length > 120 ? cleaned[..120].TrimEnd() : cleaned;
    }
}
