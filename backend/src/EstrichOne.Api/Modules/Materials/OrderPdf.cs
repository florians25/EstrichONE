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
/// Bestellung an den Lieferanten als Geschäftsformular nach DIN 5008 (Form B): Logo rechts oben, Informationsblock mit Bestell-Nr.,
/// Datum, Ihr Zeichen, Ansprechpartner, Durchwahl und Versand, Lieferangaben, Positionstabelle und Hinweiskasten.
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
            string.Join("    ", new[] { supplier.Phone is null ? null : $"Tel. {supplier.Phone}", supplier.Email is null ? null : $"E-Mail {supplier.Email}" }
                .Where(v => v is not null)),
            [
                ("Bestell-Nr. / Datum", $"{order.Number} / {date}"), ("Ihr Zeichen", order.SupplierReference), ("Unsere Kundennummer", supplier.CustomerNumber),
                ("Ansprechpartner", creator?.DisplayName), ("Durchwahl", creator?.Phone ?? company.Phone), ("E-Mail", creator?.Email ?? company.Email),
                ("Versand", order.ShippingMethod),
            ],
            $"Bestellung {order.Number}{(project is null ? "" : $" / Bauvorhaben {project}")}");
        section.AddParagraph(supplier.ContactName is null ? "Sehr geehrte Damen und Herren," : $"Guten Tag {supplier.ContactName},").Format.SpaceAfter = Unit.FromMillimeter(3);
        section.AddParagraph("hiermit bestellen wir verbindlich die nachstehend aufgeführten Positionen. Bitte liefern Sie zum genannten Termin an die "
            + "angegebene Lieferadresse.").Format.SpaceAfter = Unit.FromMillimeter(5);

        // Lieferangaben als ruhiger Kasten über den Positionen.
        var delivery = section.AddTable();
        delivery.Borders.Width = 0;
        delivery.Shading.Color = PdfReport.Shade;
        delivery.Rows.LeftIndent = 0;
        delivery.TopPadding = Unit.FromPoint(4);
        delivery.BottomPadding = Unit.FromPoint(4);
        delivery.LeftPadding = Unit.FromPoint(6);
        delivery.AddColumn(Unit.FromMillimeter(82));
        delivery.AddColumn(Unit.FromMillimeter(83));
        var row = delivery.AddRow();
        var where = row.Cells[0];
        Caption(where, $"Lieferadresse ({MaterialOrder.Labels.Of(order.DeliveryTarget)})");
        var target = order.DeliveryTarget == DeliveryTarget.Site && akte is not null ? $"Baustelle {akte.Title}" : null;
        foreach (var line in new[] { target, order.DeliveryStreet, $"{order.DeliveryPostalCode} {order.DeliveryCity}".Trim() }.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            where.AddParagraph(line!);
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
        Caption(when, "Liefertermin");
        when.AddParagraph(order.DeliveryDate is { } day
            ? $"{day.ToString("dddd, dd.MM.yyyy", PdfReport.German)}{(string.IsNullOrWhiteSpace(order.DeliveryTime) ? "" : $", {order.DeliveryTime}")}"
            : "nach Absprache").Format.Font.Bold = true;
        if (project is not null)
        {
            Caption(when, "Bauvorhaben").Format.SpaceBefore = Unit.FromPoint(4);
            when.AddParagraph(project);
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromMillimeter(4);

        var priced = order.Lines.Any(l => l.UnitPrice is not null);
        var columns = priced
            ? new (string, double, ParagraphAlignment)[]
            {
                ("Pos.", 10, ParagraphAlignment.Left), ("Bezeichnung", 63, ParagraphAlignment.Left), ("Artikelnummer", 27, ParagraphAlignment.Left),
                ("Menge", 18, ParagraphAlignment.Right), ("Einheit", 14, ParagraphAlignment.Left), ("Einzelpreis", 17, ParagraphAlignment.Right),
                ("Gesamt", 16, ParagraphAlignment.Right),
            }
            : [
                ("Pos.", 10, ParagraphAlignment.Left), ("Bezeichnung", 85, ParagraphAlignment.Left), ("Artikelnummer", 34, ParagraphAlignment.Left),
                ("Menge", 21, ParagraphAlignment.Right), ("Einheit", 15, ParagraphAlignment.Left),
            ];
        var table = PdfFormLetter.AddPositions(section, columns);
        decimal total = 0;
        foreach (var line in order.Lines.OrderBy(l => l.Position))
        {
            var r = table.AddRow();
            r.Borders.Bottom.Width = 0.4;
            r.Borders.Bottom.Color = PdfReport.Line;
            r.Cells[0].AddParagraph(line.Position.ToString(PdfReport.German));
            r.Cells[1].AddParagraph(PdfReport.Breakable(line.Description, table.Columns[1].Width.Centimeter)).Format.Font.Bold = true;
            r.Cells[2].AddParagraph(PdfReport.Breakable(line.ArticleNumber ?? (line.MaterialId is { } m ? articleNumbers.GetValueOrDefault(m) : null) ?? "",
                table.Columns[2].Width.Centimeter));
            r.Cells[3].AddParagraph(PdfReport.Number(line.Quantity, line.Quantity % 1 == 0 ? 0 : 2));
            r.Cells[4].AddParagraph(line.Unit);
            if (priced)
            {
                var sum = line.UnitPrice is { } price ? Math.Round(price * line.Quantity, 2) : (decimal?)null;
                total += sum ?? 0;
                r.Cells[5].AddParagraph(line.UnitPrice is { } u ? $"{PdfReport.Number(u)} €" : "");
                r.Cells[6].AddParagraph(sum is { } t ? $"{PdfReport.Number(t)} €" : "");
            }
        }

        if (priced)
        {
            var sumRow = table.AddRow();
            sumRow.Format.Font.Bold = true;
            sumRow.Cells[1].MergeRight = 4;
            sumRow.Cells[1].AddParagraph(order.Lines.All(l => l.UnitPrice is not null) ? "Summe netto" : "Summe netto der Positionen mit Preis");
            sumRow.Cells[6].AddParagraph($"{PdfReport.Number(total)} €");
            sumRow.Borders.Top.Width = 0.75;
            sumRow.Borders.Top.Color = PdfFormLetter.Text;
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromMillimeter(5);
        PdfFormLetter.AddNotice(section, "Wichtiger Hinweis",
        [
            order.Notes ?? "",
            $"Bitte geben Sie auf Lieferschein und Rechnung unsere Bestell-Nr. {order.Number}{(akte is null ? "" : $" und das Bauvorhaben {akte.Number}")} an.",
            "Bitte bestätigen Sie uns die Bestellung und den Liefertermin. Abweichungen bei Menge, Artikel oder Termin stimmen Sie bitte vorab mit uns ab.",
        ]);
        section.AddParagraph("Mit freundlichen Grüßen").Format.SpaceBefore = Unit.FromMillimeter(8);
        section.AddParagraph(company.Name).Format.SpaceBefore = Unit.FromMillimeter(4);
        if (creator is not null)
        {
            section.AddParagraph(creator.DisplayName);
        }

        return PdfReport.Render(document);
    }

    private static Paragraph Caption(MigraDoc.DocumentObjectModel.Tables.Cell cell, string text)
    {
        var caption = cell.AddParagraph(text);
        caption.Format.Font.Size = 7;
        caption.Format.Font.Bold = true;
        caption.Format.Font.Color = PdfReport.Muted;
        caption.Format.SpaceAfter = Unit.FromPoint(1);
        return caption;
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
