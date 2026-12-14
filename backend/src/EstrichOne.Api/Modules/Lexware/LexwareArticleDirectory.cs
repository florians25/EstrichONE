using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Lexware.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Lexware;

internal sealed class LexwareArticleDirectory(EstrichOneDbContext db) : ILexwareArticleDirectory
{
    public async Task<IReadOnlyList<LexwareArticleInfo>> SearchAsync(string? search, int limit, CancellationToken cancellationToken)
    {
        var query = db.Set<CatalogItem>().AsNoTracking().Where(c => c.IsActive && c.Kind == CatalogItemKind.Product);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            query = query.Where(c => EF.Functions.ILike(c.Title, pattern) || (c.ArticleNumber != null && EF.Functions.ILike(c.ArticleNumber, pattern))
                || (c.Description != null && EF.Functions.ILike(c.Description, pattern)));
        }

        return await query.OrderBy(c => c.Title).Take(Math.Clamp(limit, 1, 5000)).Select(c => Info(c)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LexwareArticleInfo>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.Set<CatalogItem>().AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => Info(c)).ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> MaterialsInUseAsync(IReadOnlyCollection<Guid> materialIds, CancellationToken cancellationToken) =>
        materialIds.Count == 0 ? new HashSet<Guid>() : (await db.Set<CatalogItem>().AsNoTracking()
            .Where(c => c.MaterialId != null && materialIds.Contains(c.MaterialId.Value)).Select(c => c.MaterialId!.Value).Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();

    private static LexwareArticleInfo Info(CatalogItem c) => new(c.Id, c.Title, c.Description, c.ArticleNumber, c.Unit, c.NetPrice,
        c.Kind == CatalogItemKind.Product, c.IsActive, c.MaterialId, c.LexwareId != null);
}
