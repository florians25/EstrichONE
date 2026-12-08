using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>
/// Werteliste-Einträge in den Kennwerten der Bauakten (auch gelöschte und archivierte, die wiederhergestellt werden können):
/// alle Felder des Formulars Basisdaten mit dieser Liste, eingebaute wie eigene (<c>project.custom.*</c>).
/// </summary>
internal sealed class BauakteValueListUsage(EstrichOneDbContext db, IFormSchemas forms) : IValueListUsage
{
    public async Task<string?> DescribeAsync(string list, string key, CancellationToken cancellationToken)
    {
        var paths = (await forms.FieldsAsync(FormSchemaKeys.Bauakte, cancellationToken))
            .Where(f => f.List == list && f.Path is { } p && p.StartsWith("project.", StringComparison.Ordinal))
            .Select(f => f.Path!["project.".Length..].Split('.'))
            .ToList();
        var count = 0;
        foreach (var path in paths)
        {
            count += (await db.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM bauakten
                WHERE project #> {path} = to_jsonb({key}::text)
                   OR (jsonb_typeof(project #> {path}) = 'array' AND jsonb_exists(project #> {path}, {key}))
                """).ToListAsync(cancellationToken)).Single();
        }

        return count switch
        {
            0 => null,
            1 => "1 Bauakte",
            _ => $"{count} Bauakten",
        };
    }
}
