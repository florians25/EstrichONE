using System.Text.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Organization;

/// <summary>Feld der Tagesbericht-Erfassung in den Apps (und im Web-Dialog „Tagesbericht erfassen“).</summary>
/// <param name="Key">text, media, openTasks, remarks, staff, hindrances oder weather.</param>
/// <param name="Visible">In der Erfassung angezeigt. „Was wurde gemacht?“ ist immer sichtbar.</param>
/// <param name="Required">Pflichtangabe beim Speichern.</param>
/// <param name="Label">Überschrift bzw. Frage.</param>
/// <param name="Placeholder">Platzhalter im leeren Eingabefeld (optional).</param>
public sealed record DailyReportField(string Key, bool Visible, bool Required, string Label, string? Placeholder = null);

/// <summary>
/// Tagesbericht je Mandant (Verwaltung › Stammdaten › Tagesbericht): welche Felder die App abfragt, ihre Beschriftungen und Platzhalter,
/// die Textbausteine (Schnellknöpfe) und welche Zusatzangaben das Web-Bautagebuch zeigt. Ohne gespeicherte Einstellung gilt die Vorgabe,
/// die dem bisherigen Verhalten entspricht.
/// </summary>
/// <param name="Fields">Felder der Erfassung in Anzeigereihenfolge.</param>
/// <param name="Phrases">Textbausteine für „Was wurde gemacht?“ in Anzeigereihenfolge.</param>
/// <param name="WebSections">Zusatzangaben im Web-Bautagebuch (Büro und Bauleitung), siehe <see cref="DailyReportSettings.WebSectionKeys"/>.</param>
/// <param name="IsDefault">Keine eigene Einstellung gespeichert.</param>
public sealed record DailyReportConfig(IReadOnlyList<DailyReportField> Fields, IReadOnlyList<string> Phrases, IReadOnlyList<string> WebSections,
    bool IsDefault = false);

/// <param name="Fields">Felder (fehlende Felder behalten die Vorgabe).</param>
/// <param name="Phrases">Textbausteine.</param>
/// <param name="WebSections">Zusatzangaben im Web-Bautagebuch.</param>
public sealed record SaveDailyReportRequest(IReadOnlyList<DailyReportField>? Fields, IReadOnlyList<string>? Phrases, IReadOnlyList<string>? WebSections);

/// <summary>Vorgabe, Prüfung und Speicherung der Tagesbericht-Einstellungen (am Formular „bautagebuch“).</summary>
public static class DailyReportSettings
{
    public const int MaxPhrases = 30;
    public const int MaxPhraseLength = 60;
    public const int MaxLabelLength = 60;
    public const int MaxPlaceholderLength = 120;

    /// <summary>Felder der Erfassung ab Werk: wie bisher drei Texte mit Fotos und Videos; Personal, Behinderungen und Wetter aus.</summary>
    public static readonly IReadOnlyList<DailyReportField> DefaultFields =
    [
        new("text", true, true, "Was wurde gemacht?", "Zum Beispiel Estrich im EG eingebracht, 65 mm"),
        new("media", true, false, "Fotos und Videos"),
        new("openTasks", true, false, "Was ist noch zu tun?", "Für den nächsten Tag oder Einsatz"),
        new("remarks", true, false, "Sonstige Anmerkungen", "Optional"),
        new("staff", false, false, "Personal und Stunden"),
        new("hindrances", false, false, "Behinderungen", "Zum Beispiel Zufahrt gesperrt, Vorgewerk nicht fertig"),
        new("weather", false, false, "Wetter"),
    ];

    /// <summary>Textbausteine ab Werk.</summary>
    public static readonly IReadOnlyList<string> DefaultPhrases =
    [
        "Estrich eingebracht", "Randdämmstreifen gesetzt", "Folie verlegt", "Aufheizen begonnen",
        "CM-Messung durchgeführt", "Baustelle nicht frei", "Wartezeit wegen Vorgewerk", "Material angeliefert",
    ];

    /// <summary>Zusatzangaben im Web-Bautagebuch; Wetter und Materialeingang stehen dort eingeklappt.</summary>
    public static readonly IReadOnlyList<string> WebSectionKeys =
        ["staff", "work", "hindrances", "instructions", "incidents", "remarks", "equipment", "visitors", "deliveries", "weather"];

    /// <summary>Ab Werk sichtbare Zusatzangaben im Web-Bautagebuch.</summary>
    public static readonly IReadOnlyList<string> DefaultWebSections = ["staff", "work", "hindrances", "instructions", "incidents", "remarks", "deliveries", "weather"];

    public static DailyReportConfig Default { get; } = new(DefaultFields, DefaultPhrases, DefaultWebSections, true);

    /// <summary>Wirksame Einstellung: gespeichert (fehlende Felder aus der Vorgabe) oder Vorgabe.</summary>
    public static DailyReportConfig Effective(string? stored)
    {
        if (stored is null)
        {
            return Default;
        }

        var saved = JsonSerializer.Deserialize<SaveDailyReportRequest>(stored, FormSchemaEndpoints.Json);
        return saved is null ? Default : Normalize(saved) with { IsDefault = false };
    }

    /// <summary>Prüfen und bereinigen; ungültige Angaben werfen <see cref="ArgumentException"/>.</summary>
    public static DailyReportConfig Normalize(SaveDailyReportRequest request)
    {
        var sent = new Dictionary<string, DailyReportField>(StringComparer.Ordinal);
        foreach (var field in request.Fields ?? [])
        {
            if (!DefaultFields.Any(d => d.Key == field.Key))
            {
                throw new ArgumentException($"Unbekanntes Feld „{field.Key}“.");
            }

            if (!sent.TryAdd(field.Key, field))
            {
                throw new ArgumentException($"Das Feld „{field.Key}“ ist doppelt angegeben.");
            }
        }

        var fields = new List<DailyReportField>();
        foreach (var d in DefaultFields)
        {
            var f = sent.GetValueOrDefault(d.Key) ?? d;
            var label = string.IsNullOrWhiteSpace(f.Label) ? d.Label : f.Label.Trim();
            var placeholder = string.IsNullOrWhiteSpace(f.Placeholder) ? null : f.Placeholder.Trim();
            if (label.Length > MaxLabelLength)
            {
                throw new ArgumentException($"Die Bezeichnung „{label}“ ist länger als {MaxLabelLength} Zeichen.");
            }

            if (placeholder?.Length > MaxPlaceholderLength)
            {
                throw new ArgumentException($"Der Platzhalter zu „{label}“ ist länger als {MaxPlaceholderLength} Zeichen.");
            }

            // „Was wurde gemacht?“ ist immer sichtbar und Pflicht: Ohne Text wäre ein Tagesbericht leer.
            var always = d.Key == "text";
            var visible = always || f.Visible;
            fields.Add(new(d.Key, visible, always || (visible && f.Required), label, placeholder));
        }

        var phrases = new List<string>();
        foreach (var phrase in (request.Phrases ?? DefaultPhrases).Select(p => p?.Trim() ?? string.Empty).Where(p => p.Length > 0))
        {
            if (phrase.Length > MaxPhraseLength)
            {
                throw new ArgumentException($"Der Textbaustein „{phrase}“ ist länger als {MaxPhraseLength} Zeichen.");
            }

            if (phrases.Contains(phrase, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Der Textbaustein „{phrase}“ ist doppelt.");
            }

            phrases.Add(phrase);
        }

        if (phrases.Count > MaxPhrases)
        {
            throw new ArgumentException($"Höchstens {MaxPhrases} Textbausteine.");
        }

        var sections = (request.WebSections ?? DefaultWebSections).Distinct(StringComparer.Ordinal).ToList();
        if (sections.FirstOrDefault(s => !WebSectionKeys.Contains(s)) is { } unknown)
        {
            throw new ArgumentException($"Unbekannte Zusatzangabe „{unknown}“.");
        }

        return new(fields, phrases, [.. WebSectionKeys.Where(sections.Contains)]);
    }
}

/// <summary>Endpunkte der Tagesbericht-Einstellungen.</summary>
internal static class DailyReportEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/forms/bautagebuch/daily-report").WithTags("Stammdaten");
        group.MapGet(string.Empty, GetAsync).WithName("GetDailyReportConfig")
            .WithSummary("Tagesbericht: Felder der App-Erfassung, Textbausteine und Zusatzangaben im Web-Bautagebuch (gespeichert oder Vorgabe)")
            .RequirePermission(Permissions.BauaktenRead);
        group.MapPut(string.Empty, SaveAsync).WithName("SaveDailyReportConfig")
            .WithSummary("Tagesbericht einstellen; ohne Angaben (alle Listen null) gilt wieder die Vorgabe")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.SettingsManage);
    }

    private static async Task<Ok<DailyReportConfig>> GetAsync(EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var stored = await db.Set<FormSchema>().AsNoTracking().Where(s => s.Key == FormSchemaKeys.Bautagebuch).Select(s => s.DailyReport)
            .FirstOrDefaultAsync(cancellationToken);
        return TypedResults.Ok(DailyReportSettings.Effective(stored));
    }

    private static async Task<Results<Ok<DailyReportConfig>, ProblemHttpResult>> SaveAsync(
        SaveDailyReportRequest request, EstrichOneDbContext db, IAuditLog audit, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        var reset = request.Fields is null && request.Phrases is null && request.WebSections is null;
        DailyReportConfig config;
        try
        {
            config = reset ? DailyReportSettings.Default : DailyReportSettings.Normalize(request);
        }
        catch (ArgumentException exception)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Ungültige Einstellung", detail: exception.Message,
                extensions: new Dictionary<string, object?> { ["code"] = "INVALID_DAILY_REPORT" });
        }

        var schema = await FormSchemaEndpoints.SchemaAsync(db, FormSchemaKeys.Bautagebuch, cancellationToken);
        schema.ChangeDailyReport(reset ? null
            : JsonSerializer.Serialize(new SaveDailyReportRequest(config.Fields, config.Phrases, config.WebSections), FormSchemaEndpoints.Json));
        audit.Record("formSchema.dailyReportSaved", currentUser.UserId, "formSchema", FormSchemaKeys.Bautagebuch,
            new Dictionary<string, string?>
            {
                ["fields"] = reset ? "(Vorgabe)" : string.Join(',', config.Fields.Where(f => f.Visible).Select(f => f.Key)),
                ["phrases"] = config.Phrases.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(DailyReportSettings.Effective(schema.DailyReport));
    }
}
