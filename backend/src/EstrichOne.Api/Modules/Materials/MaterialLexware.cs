using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Materials.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

internal sealed class MaterialLexware(EstrichOneDbContext db, INumberRanges numberRanges) : IMaterialLexware
{
    public async Task<IReadOnlyList<MaterialLexwareItem>> ListAsync(IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken)
    {
        var query = db.Set<Material>().AsNoTracking();
        if (ids is not null)
        {
            query = query.Where(m => ids.Contains(m.Id));
        }

        return await query.OrderBy(m => m.Name).Select(m => Item(m)).ToListAsync(cancellationToken);
    }

    public async Task<bool> ApplyAsync(Guid id, MaterialLexwareValues values, CancellationToken cancellationToken)
    {
        var material = await db.Set<Material>().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (material is null)
        {
            return false;
        }

        material.ApplyLexware(values);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<MaterialLexwareItem> CreateAsync(Guid id, MaterialLexwareValues values, CancellationToken cancellationToken)
    {
        var material = Material.Create(id);
        var number = await numberRanges.NextAsync(NumberRangeKeys.Material, cancellationToken); // immer aus dem Nummernkreis
        material.Update(string.IsNullOrWhiteSpace(values.Name) ? "Artikel aus Lexware Office" : values.Name, null, MaterialCategory.Other,
            string.IsNullOrWhiteSpace(values.Unit) ? "Stk" : values.Unit, null, null, null, isActive: true);
        material.ApplyLexware(values);
        material.SetNumber(number);
        db.Add(material);
        await db.SaveChangesAsync(cancellationToken);
        return Item(material);
    }

    private static MaterialLexwareItem Item(Material m) =>
        new(m.Id, m.Name, m.Number, m.Unit, m.Description, m.SalesPrice, m.TaxRate, m.IsActive, m.CreatedAt, m.UpdatedAt, m.ArticleNumber);
}
