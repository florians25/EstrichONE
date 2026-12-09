using EstrichOne.Api.Modules.Organization.Exports;

namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>Eine Baustellenbedingung zum Lesen, z. B. „Wasser vor Ort“: „ja, Außenhahn an der Garage“.</summary>
/// <param name="Key">buildingAccess, delivery, mixingSite, water, power oder residualSand.</param>
public sealed record SiteCondition(string Key, string Label, string Value);

/// <summary>Wunschtermin und Baustellenbedingungen einer Bauakte für Ausdrucke und Listen anderer Module.</summary>
public sealed record BauakteSiteConditions(DateOnly? DesiredDate, IReadOnlyList<SiteCondition> Lines);

/// <summary>
/// Baustellenbedingungen der Bauakte (<see cref="BauakteProject"/>) als lesbare Zeilen, überall gleich: Bauakte (Web, Apps, PDF), Heute,
/// Tageseinteilung, „Wer fährt wohin“, Material- und Kommissionierliste. Reihenfolge: Zugang zum Gebäude, Anlieferung (Sattelzug), Mischplatz,
/// Wasser, Strom, Restsand. Leere Angaben entfallen. „nicht erfasst“ steht nur bei Wasser und Strom und nur, wenn sonst etwas erfasst ist:
/// Dann weiß die Kolonne, dass sie nachfragen muss. Web (util/siteConditions.ts), iOS und Android (SiteConditions) folgen denselben Regeln.
/// </summary>
public static class SiteConditions
{
    public const string NotRecorded = "nicht erfasst";

    /// <summary>Für Anlieferung und Kommissionierung: ohne Wasser und Strom.</summary>
    public static readonly IReadOnlySet<string> DeliveryKeys = new HashSet<string>(StringComparer.Ordinal) { "buildingAccess", "delivery", "mixingSite", "residualSand" };

    /// <summary>Formularfelder hinter einer Zeile (für „Wichtigste Angaben“: dort steht die Angabe schon).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Fields = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["buildingAccess"] = ["buildingAccess"], ["delivery"] = ["semiTrailerAccess", "semiTrailerNote"], ["mixingSite"] = ["mixingSite"],
        ["water"] = ["waterOnSite", "waterOnSiteLocation"], ["power"] = ["powerOnSite", "powerOnSiteLocation"], ["residualSand"] = ["residualSand"],
    };

    /// <summary>Zeilen mit den Bezeichnungen der Werteliste „Restsand“ (sonst der gespeicherte Schlüssel).</summary>
    public static IReadOnlyList<SiteCondition> Of(BauakteProject? project, IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>>? lists) =>
        Of(project, key => lists?.GetValueOrDefault(ValueLists.ResidualSand)?.FirstOrDefault(e => e.Key == key)?.Label ?? key);

    public static IReadOnlyList<SiteCondition> Of(BauakteProject? project, Func<string, string> residualSandLabel)
    {
        if (project is null)
        {
            return [];
        }

        var lines = new List<SiteCondition>();
        Add("buildingAccess", "Zugang zum Gebäude", project.BuildingAccess);
        Add("delivery", "Anlieferung", Join(project.SemiTrailerAccess switch { true => "Sattelzug möglich", false => "kein Sattelzug", _ => null },
            project.SemiTrailerNote));
        var photos = project.MixingSitePhotoIds?.Count ?? 0;
        Add("mixingSite", "Mischplatz", Text(project.MixingSite) ?? (photos == 0 ? null : photos == 1 ? "1 Foto" : $"{photos} Fotos"));
        var water = Supply(project.WaterOnSite, project.WaterOnSiteLocation);
        var power = Supply(project.PowerOnSite, project.PowerOnSiteLocation);
        var sand = Text(project.ResidualSand) is { } key ? residualSandLabel(key) : null;
        var any = lines.Count > 0 || water is not null || power is not null || sand is not null;
        Add("water", "Wasser vor Ort", water ?? (any ? NotRecorded : null));
        Add("power", "Strom vor Ort", power ?? (any ? NotRecorded : null));
        Add("residualSand", "Restsand", sand);
        return lines;

        void Add(string key, string label, string? value)
        {
            if (Text(value) is { } text)
            {
                lines.Add(new(key, label, text));
            }
        }
    }

    /// <summary>Kurz in einer Zeile je Bedingung, z. B. für Zellen in Ausdrucken: „Zugang zum Gebäude: Schlüssel beim Nachbarn“.</summary>
    public static IEnumerable<string> Inline(IEnumerable<SiteCondition> lines) => lines.Select(l => $"{l.Label}: {l.Value}");

    private static string? Supply(bool? onSite, string? location) => onSite switch
    {
        true => Join("ja", location),
        false => "nein",
        _ => null,
    };

    private static string? Join(string? first, string? second) =>
        (Text(first), Text(second)) switch
        {
            ({ } a, { } b) => $"{a}, {b}",
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null,
        };

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Wunschtermin und Baustellenbedingungen mehrerer Bauakten auf einmal (Ausdrucke der Planung und der Materialwirtschaft).</summary>
public interface IBauakteSiteConditions
{
    Task<IReadOnlyDictionary<Guid, BauakteSiteConditions>> GetAsync(IReadOnlyCollection<Guid> bauakteIds, CancellationToken cancellationToken);
}
