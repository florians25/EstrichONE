using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>
/// Angaben einer Anfrage direkt in die Basisdaten der Bauakte: Feste Angaben (Fläche, Estrich, Wunschtermin) und jede Zusatzangabe,
/// deren Bezeichnung einem Feld des Formulars „bauakte“ entspricht, auch eigenen Feldern des Betriebs. Was sich nicht eindeutig
/// zuordnen lässt, bleibt in <see cref="Result.Rest"/> und kommt in die Bemerkungen; so geht nichts verloren.
/// </summary>
internal static class InquiryProject
{
    private const string Prefix = "project.";
    private const string CustomPrefix = "project.custom.";
    private const int MaxText = 100;
    private const int MaxCustomText = 2000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly char[] FloorSeparators = [',', ';', '/', '+', '&'];

    /// <summary>Übliche Bezeichnungen in Webformularen, die anders heißen als das Feld der Bauakte.</summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Stockwerk"] = "floors", ["Stockwerke"] = "floors", ["Etage"] = "floors", ["Etagen"] = "floors", ["Geschoss"] = "floors",
        ["Fußbodenheizung vorhanden oder geplant"] = "underfloorHeating", ["Estrichdicke"] = "nominalThicknessMm", ["Estrichstärke"] = "nominalThicknessMm",
        ["Gebäudeart"] = "objectType", ["Gebäudetyp"] = "objectType",
    };

    private static readonly Dictionary<string, string> Floors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Keller"] = "KG", ["Kellergeschoss"] = "KG", ["KG"] = "KG", ["Untergeschoss"] = "UG", ["UG"] = "UG", ["Erdgeschoss"] = "EG", ["EG"] = "EG",
        ["Obergeschoss"] = "OG", ["OG"] = "OG", ["Dachgeschoss"] = "DG", ["DG"] = "DG", ["Garage"] = "Garage", ["Tiefgarage"] = "Tiefgarage",
        ["1. Obergeschoss"] = "1. OG", ["1. OG"] = "1. OG", ["2. Obergeschoss"] = "2. OG", ["2. OG"] = "2. OG", ["3. Obergeschoss"] = "3. OG", ["3. OG"] = "3. OG",
    };

    /// <param name="ScreedTaken">Die Estrichangabe steht vollständig in den Basisdaten.</param>
    /// <param name="Rest">Zusatzangaben ohne passendes Feld.</param>
    public sealed record Result(BauakteProject Project, bool ScreedTaken, IReadOnlyList<InquiryAnswer> Rest);

    public static Result From(CallRecord call, string? projectType, IReadOnlyList<FormFieldInfo> fields,
        IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>> lists)
    {
        var values = new JsonObject();
        var custom = new JsonObject();
        var rest = new List<InquiryAnswer>();
        foreach (var answer in call.Answers)
        {
            var label = Label(answer.Label);
            var key = Aliases.GetValueOrDefault(label);
            var field = fields.FirstOrDefault(f => Same(f.Label, label)) ?? fields.FirstOrDefault(f => key is not null && f.Key == key);
            if (field?.Path is not { } path || !path.StartsWith(Prefix, StringComparison.Ordinal) || Value(field, answer.Value, lists) is not { } value)
            {
                rest.Add(answer);
                continue;
            }

            var (target, name) = path.StartsWith(CustomPrefix, StringComparison.Ordinal) ? (custom, path[CustomPrefix.Length..]) : (values, path[Prefix.Length..]);
            if (!target.TryAdd(name, value))
            {
                rest.Add(answer);
            }
        }

        if (custom.Count > 0)
        {
            values["custom"] = custom;
        }

        var project = values.Deserialize<BauakteProject>(Json)!;
        var (screed, construction) = Screed(call.ScreedType, lists);
        project = project with
        {
            ProjectType = projectType ?? project.ProjectType,
            TotalArea = call.AreaSquareMeters ?? project.TotalArea,
            DesiredDate = call.DesiredStart ?? project.DesiredDate,
            ScreedType = screed ?? project.ScreedType,
            Construction = construction ?? project.Construction,
        };
        return new(project, screed is not null || construction is not null, rest);
    }

    private static (string? ScreedType, string? Construction) Screed(string? text, IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>> lists)
    {
        // Bezeichnungen der Vorlagen für Webformulare; Schlüssel nur, wenn der Betrieb sie in seinen Wertelisten führt.
        var (screed, construction) = text?.Trim().ToLowerInvariant() switch
        {
            "zementestrich" => ("ct", null),
            "calciumsulfatestrich" or "anhydritestrich" => ("caf", null),
            "heizestrich" => (null, "heated"),
            _ => ((string?)null, (string?)null),
        };
        return (Known(ValueLists.ScreedType, screed) ?? Entry(ValueLists.ScreedType, text, lists), Known(ValueLists.Construction, construction)
            ?? Entry(ValueLists.Construction, text, lists));

        string? Known(string list, string? key) =>
            key is not null && lists.TryGetValue(list, out var entries) && entries.Any(e => e.IsActive && e.Key == key) ? key : null;
    }

    private static JsonValue? Value(FormFieldInfo field, string text, IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>> lists)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        switch (field.Type)
        {
            case "select":
                return field.List is { } list && Entry(list, text, lists) is { } key ? JsonValue.Create(key) : null;
            case "boolean":
                return text.ToLowerInvariant() switch { "ja" => JsonValue.Create(true), "nein" => JsonValue.Create(false), _ => null };
            case "number" or "integer":
                var number = field.Unit is { } unit && text.EndsWith(unit, StringComparison.OrdinalIgnoreCase) ? text[..^unit.Length].Trim() : text;
                return decimal.TryParse(number, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, German, out var parsed) && parsed >= 0
                    && parsed <= (field.Type == "integer" ? 1000 : 1_000_000)
                    && (field.Type == "number" || parsed == decimal.Truncate(parsed)) ? field.Type == "integer" ? JsonValue.Create((int)parsed) : JsonValue.Create(parsed) : null;
            case "date":
                return DateOnly.TryParseExact(text, ["dd.MM.yyyy", "yyyy-MM-dd"], German, DateTimeStyles.None, out var day)
                    ? JsonValue.Create(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null;
            case "text" or "textarea":
                if (field.Key == "floors")
                {
                    return FloorText(text);
                }

                return text.Length <= (field.Path!.StartsWith(CustomPrefix, StringComparison.Ordinal) ? MaxCustomText : MaxText) ? JsonValue.Create(text) : null;
            default:
                return null;
        }
    }

    /// <summary>„Erdgeschoss und Obergeschoss“ wird „EG, OG“; ist ein Teil unbekannt, bleibt die Angabe in den Bemerkungen.</summary>
    private static JsonValue? FloorText(string text)
    {
        var parts = text.Replace(" und ", ",", StringComparison.OrdinalIgnoreCase).Split(FloorSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var floors = parts.Select(p => Floors.GetValueOrDefault(p)).ToList();
        return floors.Count == 0 || floors.Contains(null) ? null : JsonValue.Create(string.Join(", ", floors.Distinct()));
    }

    /// <summary>Gleiche Bezeichnung oder Kurzform wie ein aktiver Eintrag der Werteliste.</summary>
    private static string? Entry(string list, string? text, IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>> lists) =>
        string.IsNullOrWhiteSpace(text) || !lists.TryGetValue(list, out var entries) ? null
            : entries.FirstOrDefault(e => e.IsActive && (Same(e.Label, text) || Same(e.ShortLabel, text)))?.Key;

    /// <summary>„Nenndicke (mm):“ wird „Nenndicke“.</summary>
    private static string Label(string label)
    {
        var text = label.Trim().TrimEnd(':', '?').Trim();
        var bracket = text.EndsWith(')') ? text.LastIndexOf('(') : -1;
        return bracket > 0 ? text[..bracket].Trim() : text;
    }

    private static bool Same(string? a, string b) => a is not null && a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
}
