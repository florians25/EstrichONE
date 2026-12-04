using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using MigraDoc.DocumentObjectModel;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Bestellung an den Lieferanten als Geschäftsformular nach DIN 5008 (Form B) im ERP-Stil: Logo links oben, Informationsblock mit Bestell-Nr.,
/// Datum, Ihr Zeichen, Ansprechpartner, Durchwahl und Versand, Lieferangaben, Positionstabelle (Pos. 10, 20 …) und kurzer Schlusstext.
/// </summary>
internal sealed class OrderPdf(EstrichOneDbContext db, IPdfBranding branding, IBauakteReportSource bauakten, IGeneratedDocuments generated,
    TimeProvider clock)
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static string FileName(MaterialOrder order) => $"Bestellung {order.Number}.pdf";

    public async Task<byte[]> RenderAsync(MaterialOrder order, CancellationToken cancellationToken)
    {
        var company = await branding.GetAsync(cancellationToken);
        var supplier = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).SingleAsync(s => s.Id == order.SupplierId, cancellationToken);
        var creator = await db.Set<User>().AsNoTracking().Where(u => u.Id == order.CreatedByUserId).Select(u => new { u.DisplayName, u.Phone, u.Email })
            .SingleOrDefaultAsync(cancellationToken);
        var akte = order.BauakteId is { } b ? await bauakten.GetAsync(b, cancellationToken) : null;
        var materialIds = order.Lines.Select(l => l.MaterialId).OfType<Guid>().Distinct().ToList();
        var articleNumbers = await db.Set<Material>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(m => materialIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.ArticleNumber, cancellationToken);
        var date = (order.OrderedAt is { } ordered ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ordered, Berlin).DateTime) : (DateOnly?)null) is { } d
            ? PdfReport.Date(d)
            : PdfLetter.Today(clock);
        var project = akte is null ? null : $"{akte.Number} {akte.Title}".Trim();

        var (document, section) = PdfFormLetter.Create($"Bestellung {order.Number}", "Bestellung",
            company,
            [supplier.Name, supplier.ContactName is null ? "" : $"z. Hd. {supplier.ContactName}", supplier.Street ?? "", $"{supplier.PostalCode} {supplier.City}".Trim()],
            string.Join("\n", new[] { supplier.Phone is null ? null : $"Tel. {supplier.Phone}", supplier.Email is null ? null : $"E-Mail {supplier.Email}" }
                .Where(v => v is not null)),
            [
                ("Bestell-Nr. / Datum", $"{order.Number} / {date}"), ("Ihr Zeichen", order.SupplierReference), ("Unsere Kundennummer", supplier.CustomerNumber),
                ("Ansprechpartner", creator?.DisplayName), ("Durchwahl", creator?.Phone ?? company.Phone), ("E-Mail", creator?.Email ?? company.Email),
                ("Versand", order.ShippingMethod),
            ],
            $"Bestellung {order.Number}{(project is null ? "" : $" / Bauvorhaben {project}")}");
        PdfFormLetter.AddOpening(section, supplier.ContactName is null ? "Sehr geehrte Damen und Herren," : $"Guten Tag {supplier.ContactName},",
            "hiermit bestellen wir die nachstehend aufgeführten Positionen.");

        // Lieferangaben: Bezeichnung klein serifenlos, Werte in Schreibmaschinenschrift.
        var delivery = section.AddTable();
        delivery.Borders.Width = 0;
        delivery.Rows.LeftIndent = 0;
        delivery.LeftPadding = 0;
        delivery.AddColumn(Unit.FromMillimeter(85));
        delivery.AddColumn(Unit.FromMillimeter(80));
        var row = delivery.AddRow();
        var where = row.Cells[0];
        PdfReport.Caption(where, $"Lieferadresse ({MaterialOrder.Labels.Of(order.DeliveryTarget)})");
        var target = order.DeliveryTarget == DeliveryTarget.Site && akte is not null ? $"Baustelle {akte.Title}" : null;
        foreach (var line in new[] { target, order.DeliveryStreet, $"{order.DeliveryPostalCode} {order.DeliveryCity}".Trim() }.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            where.AddParagraph(line!).Format.SpaceAfter = 0;
        }

        if (string.IsNullOrWhiteSpace(order.DeliveryStreet) && string.IsNullOrWhiteSpace(order.DeliveryCity))
        {
            where.AddParagraph("wird telefonisch mitgeteilt");
        }

        if (order.SiteContact is { } siteContact)
        {
            where.AddParagraph($"Ansprechpartner vor Ort: {siteContact}").Format.SpaceBefore = Unit.FromPoint(2);
        }

        var when = row.Cells[1];
        PdfReport.Caption(when, "Liefertermin");
        when.AddParagraph(order.DeliveryDate is { } day
            ? $"{day.ToString("dddd, dd.MM.yyyy", PdfReport.German)}{(string.IsNullOrWhiteSpace(order.DeliveryTime) ? "" : $", {order.DeliveryTime}")}"
            : "nach Absprache").Format.Font.Bold = true;
        if (project is not null)
        {
            PdfReport.Caption(when, "Bauvorhaben").Format.SpaceBefore = Unit.FromPoint(4);
            when.AddParagraph(project);
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromMillimeter(4);

        var priced = order.Lines.Any(l => l.UnitPrice is not null);
        var columns = priced
            ? new (string, double, ParagraphAlignment)[]
            {
                ("Pos.", 11, ParagraphAlignment.Left), ("Bezeichnung", 70, ParagraphAlignment.Left), ("Artikelnummer", 26, ParagraphAlignment.Left),
                ("Menge", 22, ParagraphAlignment.Right), ("Einzelpreis", 18, ParagraphAlignment.Right), ("Gesamt", 18, ParagraphAlignment.Right),
            }
            : [
                ("Pos.", 11, ParagraphAlignment.Left), ("Bezeichnung", 94, ParagraphAlignment.Left), ("Artikelnummer", 34, ParagraphAlignment.Left),
                ("Menge", 26, ParagraphAlignment.Right),
            ];
        var table = PdfFormLetter.AddPositions(section, columns);
        decimal total = 0;
        var index = 0;
        foreach (var line in order.Lines.OrderBy(l => l.Position))
        {
            var r = PdfReport.AddRow(table, PdfReport.Position(++index), null,
                line.ArticleNumber ?? (line.MaterialId is { } m ? articleNumbers.GetValueOrDefault(m) : null) ?? "", PdfReport.Quantity(line.Quantity, line.Unit));
            r.Cells[1].Elements.Clear();
            r.Cells[1].AddParagraph(PdfReport.Breakable(line.Description, table.Columns[1].Width.Centimeter)).Format.Font.Bold = true;
            if (priced)
            {
                var sum = line.UnitPrice is { } price ? Math.Round(price * line.Quantity, 2) : (decimal?)null;
                total += sum ?? 0;
                r.Cells[4].AddParagraph(line.UnitPrice is { } u ? $"{PdfReport.Number(u)} €" : "");
                r.Cells[5].AddParagraph(sum is { } t ? $"{PdfReport.Number(t)} €" : "");
            }
        }

        if (priced)
        {
            var sumRow = table.AddRow();
            sumRow.Format.Font.Bold = true;
            sumRow.Cells[1].MergeRight = 3;
            sumRow.Cells[1].AddParagraph(order.Lines.All(l => l.UnitPrice is not null) ? "Summe netto" : "Summe netto der Positionen mit Preis");
            sumRow.Cells[5].AddParagraph($"{PdfReport.Number(total)} €");
        }

        var closing = section.AddParagraph();
        closing.Format.SpaceBefore = Unit.FromMillimeter(6);
        if (!string.IsNullOrWhiteSpace(order.Notes))
        {
            closing.AddText(order.Notes.Trim());
            closing.AddLineBreak();
        }

        closing.AddText($"Bitte geben Sie auf Lieferschein und Rechnung unsere Bestell-Nr. {order.Number}{(akte is null ? "" : $" und das Bauvorhaben {akte.Number}")} an.");
        closing.AddLineBreak();
        closing.AddText("Bitte bestätigen Sie die Bestellung und den Liefertermin.");
        PdfReport.AddClosing(section, company, creator?.DisplayName);
        return PdfReport.Render(document);
    }

    /// <summary>Bestellschein in der Bauakte ablegen (Büro / Bestellungen; erneute Ausgabe = neue Fassung).</summary>
    public async Task StoreAsync(MaterialOrder order, byte[] pdf, Guid userId, CancellationToken cancellationToken)
    {
        if (order.BauakteId is not { } bauakteId)
        {
            return;
        }

        await generated.StoreAsync(bauakteId, userId, FileName(order), pdf, "office", "Bestellungen", $"Bestellung bei Lieferant ({MaterialOrder.Labels.Of(order.Status)})", cancellationToken);
    }
}

internal static class OrderPdfEndpoints
{
    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/material-orders/{id:guid}/pdf", PdfAsync).WithTags("Material").WithName("MaterialOrderPdf")
            .WithSummary("Bestellung als PDF (DIN 5008). preview=true: nur ansehen (z. B. vor dem Bestellen), sonst mit Bezug zur Bauakte dort unter Büro, Bestellungen abgelegt")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.MaterialsRead).RequireModule(AppModules.Orders);

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> PdfAsync(
        Guid id, EstrichOneDbContext db, IBauakteAccess access, OrderPdf pdf, ICurrentUser currentUser, IUserPermissions permissions,
        HttpContext http, CancellationToken cancellationToken, [Microsoft.AspNetCore.Mvc.FromQuery] bool preview = false)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var order = await db.Set<MaterialOrder>().AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null || (order.BauakteId is { } b ? !await access.CanReadAsync(b, cancellationToken) : !(rights.Read || rights.Manage)))
        {
            return Problems.NotFound("ORDER_NOT_FOUND");
        }

        var bytes = await pdf.RenderAsync(order, cancellationToken);
        if (!preview && order.Status != OrderStatus.Draft)
        {
            await pdf.StoreAsync(order, bytes, currentUser.UserId, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        var supplier = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(s => s.Id == order.SupplierId).Select(s => s.Name)
            .SingleAsync(cancellationToken);
        var name = OrderMail.FileName(order, supplier);
        if (preview)
        {
            // Vorschau im Browser (Rahmen bzw. PDF-Ansicht der App) statt Herunterladen.
            // Anzeige im Rahmen derselben Herkunft (PDF-Vorschau im Web).
            http.Items[EstrichOne.Api.Infrastructure.Http.SecurityHeadersMiddleware.AllowSameOriginFramingKey] = true;
            http.Response.Headers.CacheControl = "private, no-store";
            var disposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline");
            disposition.SetHttpFileName(name);
            http.Response.Headers.ContentDisposition = disposition.ToString();
            return TypedResults.File(bytes, "application/pdf");
        }

        return TypedResults.File(bytes, "application/pdf", name);
    }
}
