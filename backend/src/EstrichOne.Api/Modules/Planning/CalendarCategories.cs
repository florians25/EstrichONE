using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Kategorie eines Termins mit Farbe (z. B. Baustelle, Besprechung, Büro). Firmenweit gepflegt; die Farbe einer Kachel ergibt
/// sich aus eigener Terminfarbe, sonst Kategoriefarbe, sonst Kalenderfarbe.
/// </summary>
public sealed class CalendarCategory : IVersionedEntity
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Farbe aus der Kalenderpalette (#RRGGBB).</summary>
    public string Color { get; private set; } = "#0064D9";
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private CalendarCategory()
    {
    }

    public static CalendarCategory Create(Guid id) => new() { Id = id };

    public void Update(string name, string color, int sortOrder, bool isActive)
    {
        Name = PlanningText.Required(name, 60, "Bitte einen Namen für die Kategorie angeben.");
        var parsed = PlanningText.Color(color) ?? throw new ArgumentException("Bitte eine Farbe wählen.", nameof(color));
        if (!CalendarPalette.Colors.Any(p => string.Equals(p.Color, parsed, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Bitte eine Farbe aus der Palette wählen.", nameof(color));
        }

        Color = parsed.ToUpperInvariant();
        SortOrder = sortOrder;
        IsActive = isActive;
    }
}

/// <summary>Vorgaben (feste IDs; die Migration legt sie an, neue Datenbanken ebenso). Allgemein gehalten, frei änderbar.</summary>
public static class StandardCalendarCategories
{
    public static readonly Guid Site = Guid.Parse("01a20000-0000-7000-8000-000000000001");
    public static readonly Guid Meeting = Guid.Parse("01a20000-0000-7000-8000-000000000002");
    public static readonly Guid Office = Guid.Parse("01a20000-0000-7000-8000-000000000003");
    public static readonly Guid Customer = Guid.Parse("01a20000-0000-7000-8000-000000000004");
    public static readonly Guid Vacation = Guid.Parse("01a20000-0000-7000-8000-000000000005");
    public static readonly Guid Private = Guid.Parse("01a20000-0000-7000-8000-000000000006");

    public static IReadOnlyList<(Guid Id, string Name, string Color)> All { get; } =
    [
        (Site, "Baustelle", "#188918"),
        (Meeting, "Besprechung", "#0064D9"),
        (Office, "Büro", "#5D6D7E"),
        (Customer, "Kundentermin", "#E76500"),
        (Vacation, "Urlaub", "#00838F"),
        (Private, "Privat", "#7800A4"),
    ];

    public static List<CalendarCategory> Create() => All.Select((c, i) =>
    {
        var category = CalendarCategory.Create(c.Id);
        category.Update(c.Name, c.Color, (i + 1) * 10, true);
        return category;
    }).ToList();
}

internal sealed class CalendarCategoryConfiguration : IEntityTypeConfiguration<CalendarCategory>
{
    public void Configure(EntityTypeBuilder<CalendarCategory> builder)
    {
        builder.ToTable("calendar_categories");
        builder.ConfigureVersioned();
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(60);
        builder.Property(c => c.Color).HasMaxLength(7);
        builder.HasData(StandardCalendarCategories.Create().Select(c => new
        {
            c.Id, c.Name, c.Color, c.SortOrder, c.IsActive, Version = 1L,
            CreatedAt = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero),
        }));
    }
}

/// <param name="Hidden">Vom Benutzer im Kalender ausgeblendet (Filter, gilt auf allen Geräten).</param>
/// <param name="UsageCount">Anzahl der Termine mit dieser Kategorie (nur für „Kalender verwalten“).</param>
public sealed record CalendarCategoryResponse(Guid Id, string Name, string Color, int SortOrder, bool IsActive, long Version, bool Hidden = false,
    int UsageCount = 0);

public sealed record SaveCalendarCategoryRequest(
    [property: Required, MaxLength(60)] string Name, [property: Required, MaxLength(7)] string Color, int SortOrder = 0, bool IsActive = true);

/// <summary>Kategorien der Termine: lesen alle mit Kalender, pflegen mit „Kalender verwalten“.</summary>
internal static class CalendarCategoryEndpoints
{
    public const string PreferencePrefix = "category:";

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/categories", ListAsync).WithName("ListCalendarCategories")
            .WithSummary("Kategorien mit Farbe (aktive; mit all=true auch inaktive) und eigener Sichtbarkeit (Filter)")
            .RequireAnyPermission(Permissions.CalendarRead, Permissions.PlanningRead);
        group.MapPut("/categories/{id:guid}", SaveAsync).WithName("SaveCalendarCategory")
            .WithSummary("Kategorie anlegen oder ändern: Name, Farbe aus der Palette, Reihenfolge, aktiv")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarAdmin);
        group.MapDelete("/categories/{id:guid}", DeleteAsync).WithName("DeleteCalendarCategory")
            .WithSummary("Kategorie löschen; Termine behalten ihre Daten und verlieren nur die Kategorie")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.CalendarAdmin);
    }

    private static async Task<Ok<List<CalendarCategoryResponse>>> ListAsync(CalendarService service, EstrichOneDbContext db,
        CancellationToken cancellationToken, bool all = false)
    {
        var userId = service.UserId;
        var hidden = await db.Set<CalendarUserSetting>().AsNoTracking()
            .Where(s => s.UserId == userId && s.Key.StartsWith(PreferencePrefix) && s.Hidden).Select(s => s.Key).ToListAsync(cancellationToken);
        var rights = await service.RightsAsync(cancellationToken);
        var counts = rights.Admin
            ? await db.Set<CalendarEvent>().AsNoTracking().Where(e => e.CategoryId != null).GroupBy(e => e.CategoryId!.Value)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken)
            : [];
        var list = await db.Set<CalendarCategory>().AsNoTracking().Where(c => all || c.IsActive).OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(list.Select(c => new CalendarCategoryResponse(c.Id, c.Name, c.Color, c.SortOrder, c.IsActive, c.Version,
            hidden.Contains(PreferencePrefix + c.Id), counts.GetValueOrDefault(c.Id))).ToList());
    }

    private static async Task<Results<Ok<CalendarCategoryResponse>, ProblemHttpResult>> SaveAsync(Guid id, SaveCalendarCategoryRequest request,
        CalendarService service, EstrichOneDbContext db, IAuditLog audit, CalendarHub hub, CancellationToken cancellationToken)
    {
        try
        {
            var category = await db.Set<CalendarCategory>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
            var created = category is null;
            if (category is null)
            {
                category = CalendarCategory.Create(id);
                db.Add(category);
            }

            category.Update(request.Name, request.Color, request.SortOrder, request.IsActive);
            var name = category.Name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
            if (await db.Set<CalendarCategory>().AnyAsync(c => c.Id != id && EF.Functions.ILike(c.Name, name), cancellationToken))
            {
                return CalendarEndpoints.Validation("Diese Kategorie gibt es schon.");
            }

            audit.Record(created ? "calendar.category.created" : "calendar.category.updated", service.UserId, "calendarCategory", id.ToString(),
                new Dictionary<string, string?> { ["name"] = category.Name, ["color"] = category.Color });
            await db.SaveChangesAsync(cancellationToken);
            hub.Publish(new CalendarChange("calendar"));
            return TypedResults.Ok(new CalendarCategoryResponse(category.Id, category.Name, category.Color, category.SortOrder, category.IsActive,
                category.Version));
        }
        catch (ArgumentException exception)
        {
            return CalendarEndpoints.Validation(exception.Message);
        }
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(Guid id, CalendarService service, EstrichOneDbContext db,
        IAuditLog audit, CalendarHub hub, CancellationToken cancellationToken)
    {
        var category = await db.Set<CalendarCategory>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return CalendarEndpoints.NotFound("Kategorie nicht gefunden");
        }

        db.Remove(category);
        audit.Record("calendar.category.deleted", service.UserId, "calendarCategory", id.ToString(), new Dictionary<string, string?> { ["name"] = category.Name });
        await db.SaveChangesAsync(cancellationToken);
        await db.Set<CalendarUserSetting>().Where(s => s.Key == PreferencePrefix + id).ExecuteDeleteAsync(cancellationToken);
        hub.Publish(new CalendarChange("calendar"));
        return TypedResults.NoContent();
    }
}
