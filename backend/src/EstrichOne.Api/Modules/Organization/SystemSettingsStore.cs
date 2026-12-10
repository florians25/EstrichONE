using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Organization;

/// <summary>Einstellungen der Installation als ein JSON-Dokument (eine Zeile, ADR 0004).</summary>
public sealed class SystemSettingsRow : IVersionedEntity
{
    public const int SingletonId = 1;

    public int Id { get; private set; } = SingletonId;
    public string Data { get; private set; } = "{}";

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public void Update(string data) => Data = data;
}

internal sealed class SystemSettingsRowConfiguration : IEntityTypeConfiguration<SystemSettingsRow>
{
    public void Configure(EntityTypeBuilder<SystemSettingsRow> builder)
    {
        builder.ToTable("system_settings");
        builder.ConfigureVersioned();
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Data).HasColumnType("jsonb");
    }
}

internal sealed class SystemSettingsStore(EstrichOneDbContext db, IOptions<ModuleAvailabilityOptions> availability,
    IOptions<PhaseAvailabilityOptions> phases) : ISystemSettings
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public async Task<SystemSettings> GetAsync(CancellationToken cancellationToken)
    {
        var row = await db.Set<SystemSettingsRow>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return Effective(await NumberRangeService.OverlayAsync(db, Parse(row?.Data), cancellationToken), availability.Value, phases.Value);
    }

    /// <summary>
    /// Wirksamer Stand: Module und Status, die dieser Server nicht anbietet, gelten als aus (gespeichert bleibt der eigene
    /// Schalter bzw. die eigene Statusauswahl).
    /// </summary>
    internal static SystemSettings Effective(SystemSettings settings, ModuleAvailabilityOptions availability, PhaseAvailabilityOptions phases)
    {
        var modules = phases.Apply(settings.Modules);
        var result = settings with { Modules = availability.Unavailable.Count == 0 ? modules : modules.Effective(availability.Unavailable) };
        var unavailablePhases = phases.UnavailableFor(modules);
        return unavailablePhases.Count == 0 ? result : result with { Bauakte = result.Bauakte with { UnavailablePhases = unavailablePhases } };
    }

    internal static SystemSettings Parse(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            return new SystemSettings().Normalize();
        }

        try
        {
            return (JsonSerializer.Deserialize<SystemSettings>(data, Json) ?? new SystemSettings()).Normalize();
        }
        catch (JsonException)
        {
            return new SystemSettings().Normalize();
        }
    }
}

public sealed record SystemSettingsResponse(SystemSettings Settings, long Version);

public sealed record SaveSystemSettingsRequest([property: Required] SystemSettings Settings, long? Version = null);

internal static class SystemSettingsEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings").WithTags("Einstellungen");
        settings.MapGet("/", GetAsync).WithName("GetSystemSettings")
            .WithSummary("Einstellungen der Installation (für alle Angemeldeten lesbar: Karte, Darstellung, Vorgaben)");
        settings.MapPut("/", SaveAsync).WithName("SaveSystemSettings")
            .ProducesProblem(StatusCodes.Status412PreconditionFailed).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.SettingsManage);
    }

    private static async Task<Ok<SystemSettingsResponse>> GetAsync(EstrichOneDbContext db, IOptions<ModuleAvailabilityOptions> availability,
        IOptions<PhaseAvailabilityOptions> phases, CancellationToken cancellationToken)
    {
        var row = await db.Set<SystemSettingsRow>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var settings = await NumberRangeService.OverlayAsync(db, SystemSettingsStore.Parse(row?.Data), cancellationToken);
        return TypedResults.Ok(new SystemSettingsResponse(SystemSettingsStore.Effective(settings, availability.Value, phases.Value), row?.Version ?? 0));
    }

    private static async Task<Results<Ok<SystemSettingsResponse>, ProblemHttpResult>> SaveAsync(
        SaveSystemSettingsRequest request, EstrichOneDbContext db, IAuditLog audit, ICurrentUser currentUser, ITwoFactorState twoFactor,
        NumberRangeService numberRanges, IOptions<ModuleAvailabilityOptions> availability, IOptions<PhaseAvailabilityOptions> phases,
        CancellationToken cancellationToken)
    {
        var row = await db.Set<SystemSettingsRow>().SingleOrDefaultAsync(cancellationToken);
        // Zwei-Faktor-Pflicht nur einschalten, wer sie selbst nutzt – sonst sperrt man sich die Einstellungen sofort selbst.
        if (request.Settings.Session?.RequireTwoFactorForAdmins == true && !SystemSettingsStore.Parse(row?.Data).Session.RequireTwoFactorForAdmins
            && !await twoFactor.IsEnabledAsync(currentUser.UserId, cancellationToken))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Erst selbst einrichten",
                detail: "Bitte zuerst für das eigene Konto die Zwei-Faktor-Anmeldung einrichten (Konto › Anmeldung und Sicherheit) und anschließend die Pflicht einschalten.",
                extensions: new Dictionary<string, object?> { ["code"] = "TWO_FACTOR_SETUP_FIRST" });
        }

        if (row is not null && request.Version is { } version && version != row.Version)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status412PreconditionFailed, title: "Geändert",
                detail: "Die Einstellungen wurden inzwischen geändert. Bitte neu laden.",
                extensions: new Dictionary<string, object?> { ["code"] = "VERSION_CONFLICT" });
        }

        if (row is null)
        {
            row = new SystemSettingsRow();
            db.Add(row);
        }

        var before = SystemSettingsStore.Parse(row.Data);
        // Nicht verfügbare Module zeigt GET als aus; ihr gespeicherter Schalter bleibt beim Speichern unverändert.
        var unavailable = availability.Value.Unavailable;
        var normalized = request.Settings.Normalize();
        normalized = normalized with { Modules = normalized.Modules.KeepUnavailable(before.Modules, unavailable).WithSubModuleDefaults(before.Modules) };
        // Ältere Oberflächen kennen „Trocknung und Belegreife“ nicht: ohne Angabe bleibt der gespeicherte Schalter.
        normalized = normalized with
        {
            Modules = normalized.Modules with
            {
                DryingPhases = normalized.Modules.DryingPhases ?? before.Modules.DryingPhases,
                Inspections = normalized.Modules.Inspections ?? before.Modules.Inspections,
            },
        };
        row.Update(JsonSerializer.Serialize(normalized, SystemSettingsStore.Json));
        audit.Record("settings.saved", currentUser.UserId, "settings", "system");
        ModuleEndpoints.RecordChanges(audit, currentUser.UserId, phases.Value.Apply(before.Modules), phases.Value.Apply(normalized.Modules));
        // Ältere Oberflächen ändern die Muster von Bauakten und Kunden hier; Quelle sind die Nummernkreise.
        foreach (var (key, pattern) in new[] { (NumberRangeKeys.Bauakte, normalized.Numbering.BauaktePattern), (NumberRangeKeys.Customer, normalized.Numbering.CustomerPattern) })
        {
            if (await numberRanges.ApplyLegacyPatternAsync(key, pattern, cancellationToken))
            {
                audit.Record("settings.number_range.saved", currentUser.UserId, "number_range", key, new Dictionary<string, string?> { ["after"] = pattern });
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SystemSettingsResponse(
            SystemSettingsStore.Effective(await NumberRangeService.OverlayAsync(db, normalized, cancellationToken), availability.Value, phases.Value), row.Version));
    }
}
