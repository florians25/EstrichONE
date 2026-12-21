using System.Globalization;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Bestellmail an den Lieferanten über das E-Mail-Konto der Installation (Einstellungen, E-Mail): Empfänger aus dem Lieferanten,
/// Betreff und Text aus der Vorlage „Bestellung an Lieferanten“, das Bestell-PDF immer als Anhang mit sprechendem Dateinamen.
/// </summary>
internal sealed class OrderMail(EstrichOneDbContext db, IMailService mail, ICurrentUser currentUser)
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public Task<bool> ConfiguredAsync(CancellationToken cancellationToken) => mail.IsConfiguredAsync(cancellationToken);

    /// <summary>„Bestellung B-2026-0001 Baustoff Huber KG.pdf“ (ohne Zeichen, die Dateisysteme nicht mögen).</summary>
    public static string FileName(MaterialOrder order, string supplierName)
    {
        var name = new StringBuilder();
        foreach (var c in $"Bestellung {order.Number} {supplierName}".Trim())
        {
            name.Append(Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? ' ' : c);
        }

        var text = string.Join(' ', name.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return (text.Length > 120 ? text[..120].TrimEnd() : text) + ".pdf";
    }

    public async Task<OrderMailDraft> DraftAsync(MaterialOrder order, CancellationToken cancellationToken)
    {
        var supplier = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).SingleAsync(s => s.Id == order.SupplierId, cancellationToken);
        var bauakte = order.BauakteId is { } b
            ? await db.Set<Bauakte>().AsNoTracking().Where(x => x.Id == b).Select(x => new { x.Number, x.Title }).SingleOrDefaultAsync(cancellationToken)
            : null;
        var sender = await db.Set<User>().AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => new { u.DisplayName, u.Phone })
            .SingleOrDefaultAsync(cancellationToken);
        var address = string.Join(", ", new[] { order.DeliveryStreet, $"{order.DeliveryPostalCode} {order.DeliveryCity}".Trim() }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var values = new Dictionary<string, string?>
        {
            ["anrede"] = supplier.ContactName is { } contact ? $"Guten Tag {contact}," : "Sehr geehrte Damen und Herren,",
            ["lieferant"] = supplier.Name,
            ["bestellnummer"] = order.Number,
            ["bauvorhaben"] = bauakte is null ? "ohne Bauvorhaben" : $"{bauakte.Number} {bauakte.Title}".Trim(),
            ["liefertermin"] = order.DeliveryDate is { } d
                ? d.ToString("dddd, dd.MM.yyyy", German) + (string.IsNullOrWhiteSpace(order.DeliveryTime) ? string.Empty : $", {order.DeliveryTime}")
                : "nach Absprache",
            ["lieferadresse"] = string.IsNullOrEmpty(address) ? "wird telefonisch mitgeteilt" : address,
            ["absender"] = sender?.DisplayName,
            ["telefon"] = sender?.Phone is { } phone ? $"Telefon {phone}" : null,
        };
        var (subject, body) = await mail.RenderAsync(MailTemplateKeys.MaterialOrder, values, cancellationToken);
        return new OrderMailDraft(supplier.Email, subject, body.TrimEnd(), FileName(order, supplier.Name), await mail.IsConfiguredAsync(cancellationToken),
            await mail.SendersAsync(currentUser.UserId, cancellationToken));
    }

    /// <param name="senderAddress">„Senden als“ (nur erlaubte Absender, sonst <see cref="ArgumentException"/>); leer = Standard-Absender.</param>
    public Task<Guid?> QueueAsync(MaterialOrder order, string to, string subject, string body, string fileName, byte[] pdf, string? senderAddress,
        CancellationToken cancellationToken) =>
        mail.QueueAsync(new MailRequest(to, subject, body, MailTemplateKeys.MaterialOrder, $"material-order:{order.Id}",
            [new MailAttachment(fileName, "application/pdf", pdf)], senderAddress, currentUser.UserId), cancellationToken);
}
