using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>Dokumentarten (Werteliste „documentCategory“) an Dateien, auch im Papierkorb.</summary>
internal sealed class FileValueListUsage(EstrichOneDbContext db) : IValueListUsage
{
    public async Task<string?> DescribeAsync(string list, string key, CancellationToken cancellationToken)
    {
        if (list != ValueLists.DocumentCategory)
        {
            return null;
        }

        var count = await db.Set<FileRecord>().IgnoreQueryFilters().CountAsync(f => f.Category == key, cancellationToken);
        return count switch
        {
            0 => null,
            1 => "1 Dokument",
            _ => $"{count} Dokumenten",
        };
    }
}
