using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Lexware.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Lexware;

internal sealed class BauakteLexwareLinks(EstrichOneDbContext db) : IBauakteLexwareLinks
{
    /// <summary>Verkaufsbelege in der Reihenfolge des Ablaufs.</summary>
    private static readonly string[] Order =
        [LexwareVoucherTypes.Quotation, LexwareVoucherTypes.OrderConfirmation, LexwareVoucherTypes.Invoice, LexwareVoucherTypes.CreditNote];

    public async Task<BauakteLexwareLinkInfo> GetAsync(Guid bauakteId, Guid? customerId, CancellationToken cancellationToken)
    {
        var contact = customerId is { } id
            ? await db.Set<LexwareContactLink>().AsNoTracking().Where(l => l.ContactId == id).Select(l => new { l.LexwareName, l.LexwareNumber })
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        var links = await db.Set<LexwareVoucherLink>().AsNoTracking().Where(l => l.BauakteId == bauakteId && Order.Contains(l.VoucherType))
            .Select(l => new { l.VoucherType, l.Number, l.VoucherDate, l.LinkedAt }).ToListAsync(cancellationToken);
        var vouchers = Order
            .Select(type => (Type: LexwareTaxTypes.VoucherName(type), Numbers: (IReadOnlyList<string>)links.Where(l => l.VoucherType == type)
                .OrderBy(l => l.VoucherDate ?? DateOnly.MaxValue).ThenBy(l => l.LinkedAt).Select(l => l.Number ?? "Entwurf ohne Nummer").ToList()))
            .Where(v => v.Numbers.Count > 0).ToList();
        return new BauakteLexwareLinkInfo(contact?.LexwareName, contact?.LexwareNumber, vouchers);
    }
}
