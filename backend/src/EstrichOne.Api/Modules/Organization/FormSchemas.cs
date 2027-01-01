using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Organization;

/// <summary>
/// Formular-Schema (B7): Gruppen und Felder der Basisdaten, im Web-Designer gebaut; gilt für Web-Assistent,
/// Basisdaten-Anzeige und App. Eingebaute Felder zeigen auf feste Bauakten-Felder, eigene auf <c>project.custom.&lt;key&gt;</c>.
/// </summary>
public sealed class FormSchema : IVersionedEntity
{
    public Guid Id { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public string Definition { get; private set; } = "[]";

    /// <summary>
    /// Formular „bauakte“: Schlüssel der „Wichtigsten Angaben“ (höchstens zehn, geordnet) als JSON-Liste, in der Verwaltung
    /// gewählt. <c>null</c>: Vorgabe (<see cref="BauakteKeyFields.Default"/>). Formular „bautagebuch“: Kurzfragen im Tagesbericht
    /// (höchstens drei, geordnet, <see cref="DiaryQuickQuestions"/>).
    /// </summary>
    public string? KeyFields { get; private set; }

    /// <summary>Formular „bautagebuch“: Tagesbericht-Einstellungen als JSON (<see cref="DailyReportSettings"/>); <c>null</c>: Vorgabe.</summary>
    public string? DailyReport { get; private set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private FormSchema()
    {
    }

    public static FormSchema Create(Guid id, string key, string definition) => new() { Id = id, Key = key, Definition = definition };

    public void Change(string definition) => Definition = definition;

    public void ChangeKeyFields(string? keyFields) => KeyFields = keyFields;

    public void ChangeDailyReport(string? dailyReport) => DailyReport = dailyReport;
}

internal sealed class FormSchemaConfiguration : IEntityTypeConfiguration<FormSchema>
{
    public void Configure(EntityTypeBuilder<FormSchema> builder)
    {
        builder.ToTable("form_schemas");
        builder.ConfigureVersioned();
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Key).HasMaxLength(40);
        builder.Property(e => e.Definition).HasColumnType("jsonb");
        builder.Property(e => e.KeyFields).HasColumnType("jsonb");
        builder.Property(e => e.DailyReport).HasColumnType("jsonb");
        builder.HasIndex(e => e.Key).IsUnique();
    }
}

/// <param name="Photos">
/// Erstbegehung: Fotos je Punkt. Bauakte (nur eingebaute Felder, z. B. Mischplatz): Fotos zum Feld; ihre Datei-IDs stehen unter
/// <c>&lt;Pfad&gt;PhotoIds</c> (z. B. <c>project.mixingSitePhotoIds</c>).
/// </param>
/// <param name="ShowIf">Feld nur anzeigen, wenn das Ja/Nein-Feld mit diesem Schlüssel auf „ja“ steht (z. B. „Wo“ bei Wasser vor Ort).</param>
/// <param name="Inactive">Nur Bautagebuch: Feld bzw. Standardabschnitt ausgeblendet; erfasste Werte bleiben erhalten und erscheinen weiter im Bericht.</param>
/// <param name="ObjectTypes">Nur Bautagebuch: Feld nur bei Bauakten mit dieser Objektart (Schlüssel der Werteliste „objectType“); leer oder fehlend: bei allen.</param>
public sealed record FormSchemaField(
    [property: Required, MaxLength(40)] string Key,
    [property: Required, MaxLength(100)] string Label,
    [property: Required, MaxLength(20)] string Type,
    string? Path = null,
    [property: MaxLength(40)] string? List = null,
    [property: MaxLength(20)] string? Unit = null,
    bool Required = false,
    [property: MaxLength(300)] string? Help = null,
    bool Badge = false,
    bool Builtin = false,
    bool Photos = false,
    [property: MaxLength(80)] string? Target = null,
    [property: MaxLength(40)] string? ShowIf = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Inactive = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? ObjectTypes = null);

public sealed record FormSchemaGroup(
    [property: Required, MaxLength(40)] string Key,
    [property: Required, MaxLength(100)] string Label,
    IReadOnlyList<FormSchemaField> Fields);

public sealed record ValueListOption(string Key, string Label, string? ShortLabel);

/// <param name="KeyFields">
/// Formular „bauakte“: Schlüssel der „Wichtigsten Angaben“ in Anzeigereihenfolge (höchstens zehn, nur vorhandene Felder),
/// gewählt in der Verwaltung oder die Vorgabe. Alle übrigen Felder stehen unter „Alle Basisdaten“. Formular „bautagebuch“: Kurzfragen
/// des Tagesberichts (höchstens drei); Felder mit „nur bei Ja“ (ShowIf) auf eine Kurzfrage erscheinen dazu. Fehlt bei älteren Servern.
/// </param>
/// <param name="DailyReport">Nur „bautagebuch“: Tagesbericht-Einstellungen (Felder, Textbausteine, Zusatzangaben im Web). Fehlt bei älteren Servern.</param>
public sealed record FormSchemaResponse(Guid Id, string Key, long Version, IReadOnlyList<FormSchemaGroup> Groups,
    IReadOnlyDictionary<string, IReadOnlyList<ValueListOption>>? Lists = null, IReadOnlyList<string>? KeyFields = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DailyReportConfig? DailyReport = null);

/// <summary>Wählbares Feld für die „Wichtigsten Angaben“.</summary>
public sealed record BauakteKeyFieldOption(string Key, string Label, string Type, string Group);

/// <param name="KeyFields">Wirksame Auswahl in Anzeigereihenfolge (gespeicherte Auswahl oder Vorgabe, nur vorhandene Felder).</param>
/// <param name="IsDefault">Keine eigene Auswahl gespeichert: Es gilt die Vorgabe.</param>
/// <param name="DefaultKeyFields">Vorgabe ab Werk (nur vorhandene Felder).</param>
/// <param name="MaxCount">Höchstzahl der Wichtigsten Angaben (10).</param>
/// <param name="Available">Wählbare Felder in der Reihenfolge des Formulars (ohne mehrzeilige Texte; Bemerkungen stehen immer separat).</param>
public sealed record BauakteKeyFieldsResponse(IReadOnlyList<string> KeyFields, bool IsDefault, IReadOnlyList<string> DefaultKeyFields, int MaxCount,
    IReadOnlyList<BauakteKeyFieldOption> Available, long Version);

/// <param name="KeyFields">Schlüssel in Anzeigereihenfolge (0 bis 10, ohne Doppelte, nur Felder des Formulars); <c>null</c> stellt die Vorgabe wieder her.</param>
public sealed record SaveBauakteKeyFieldsRequest(IReadOnlyList<string>? KeyFields);

/// <summary>
/// „Wichtigste Angaben“ der Bauakte: bis zu zehn Felder der Basisdaten, die Web, Apps und Ausdrucke vorne zeigen; der Rest steht
/// unter „Alle Basisdaten“. Bemerkungen (Freitext der Bauakte) sind kein wählbares Feld, sie stehen immer separat.
/// </summary>
public static class BauakteKeyFields
{
    public const int Max = 10;

    /// <summary>Vorgabe: Projektart und alle Angaben zum Estrich, die die Kolonne zuerst braucht.</summary>
    public static readonly IReadOnlyList<string> Default =
    [
        "projectType", "screedType", "baseLeveling", "construction", "nominalThicknessMm", "totalArea", "underfloorHeating", "heatingType", "strengthClass", "desiredDate",
    ];

    /// <summary>Wählbar sind alle Felder außer mehrzeiligen Texten (die stehen als Textblöcke).</summary>
    public static bool Selectable(FormSchemaField field) => field.Type != "textarea";

    public static IReadOnlyList<string>? Stored(FormSchema schema) =>
        schema.KeyFields is null ? null : JsonSerializer.Deserialize<List<string>>(schema.KeyFields, FormSchemaEndpoints.Json) ?? [];

    /// <summary>Wirksame Auswahl: gespeichert oder Vorgabe, nur vorhandene wählbare Felder, höchstens zehn.</summary>
    public static IReadOnlyList<string> Effective(FormSchema schema, IReadOnlyList<FormSchemaGroup> groups)
    {
        var available = groups.SelectMany(g => g.Fields).Where(Selectable).Select(f => f.Key).ToHashSet();
        return [.. (Stored(schema) ?? Default).Where(available.Contains).Distinct().Take(Max)];
    }
}

/// <summary>
/// Kurzfragen im Tagesbericht: höchstens drei kleine Fragen (ja/nein, Zahl, kurze Auswahl oder kurzer Text) aus den eigenen Feldern des
/// Formulars „Bautagebuch“, in der Verwaltung gewählt. Felder mit „nur bei Ja“ auf eine gewählte Frage erscheinen als Nachfrage dazu.
/// Alles andere fragt die Erfassung nicht mehr ab; früher erfasste Werte bleiben erhalten und stehen weiter im Bericht.
/// </summary>
public static class DiaryQuickQuestions
{
    public const int Max = 3;

    /// <summary>Vorgabe ab Werk (je Mandant beim Start angelegt): besenrein und Behinderungen.</summary>
    public static readonly IReadOnlyList<string> Default = ["besenrein", "behinderung"];

    private static readonly HashSet<string> Types = ["boolean", "number", "integer", "select", "text"];

    /// <summary>Wählbar: eigene Felder kompakter Typen, keine Nachfragen (mit „nur bei Ja“).</summary>
    public static bool Selectable(FormSchemaField field) => !field.Builtin && field.Type != DiaryFormFields.Section && Types.Contains(field.Type)
        && field.ShowIf is null;

    /// <summary>Wirksame Auswahl: gespeichert oder Vorgabe, nur vorhandene wählbare und aktive Felder, höchstens drei.</summary>
    public static IReadOnlyList<string> Effective(FormSchema schema, IReadOnlyList<FormSchemaGroup> groups)
    {
        var available = groups.SelectMany(g => g.Fields).Where(f => Selectable(f) && !f.Inactive).Select(f => f.Key).ToHashSet();
        return [.. (BauakteKeyFields.Stored(schema) ?? Default).Where(available.Contains).Distinct().Take(Max)];
    }
}

public sealed record SaveFormSchemaRequest([property: Required] IReadOnlyList<FormSchemaGroup> Groups);

/// <summary>Eingebaute Felder der Bauakte: Typ, Ablage und Liste sind fest; Beschriftung, Pflicht, Gruppe und Reihenfolge frei.</summary>
internal static class BauakteFormFields
{
    public const string SchemaKey = FormSchemaKeys.Bauakte;

    public static readonly IReadOnlyDictionary<string, FormSchemaField> Builtin = new[]
    {
        new FormSchemaField("projectType", "Projektart", "select", "project.projectType", ValueLists.ProjectType, Badge: true, Builtin: true),
        new FormSchemaField("objectType", "Objektart", "select", "project.objectType", ValueLists.ObjectType, Badge: true, Builtin: true),
        new FormSchemaField("floors", "Geschosse", "text", "project.floors", Help: "z. B. KG, EG, OG", Builtin: true),
        new FormSchemaField("totalArea", "Gesamtfläche", "number", "project.totalArea", Unit: "m²", Builtin: true),
        new FormSchemaField("priority", "Priorität", "select", "project.priority", ValueLists.Priority, Badge: true, Builtin: true),
        new FormSchemaField("desiredDate", "Wunschtermin", "date", "project.desiredDate", Help: "Wunsch des Kunden; die Ausführung ergibt sich aus der Planung",
            Builtin: true),
        new FormSchemaField("plannedStart", "Ausführung von", "date", "plannedStart", Builtin: true),
        new FormSchemaField("plannedEnd", "Ausführung bis", "date", "plannedEnd", Builtin: true),
        new FormSchemaField("screedType", "Estrichart", "select", "project.screedType", ValueLists.ScreedType, Badge: true, Builtin: true),
        new FormSchemaField("baseLeveling", "Ausgleich Bodenplatte", "select", "project.baseLeveling", ValueLists.BaseLeveling, Badge: true, Builtin: true),
        new FormSchemaField("construction", "Konstruktion", "select", "project.construction", ValueLists.Construction, Badge: true, Builtin: true),
        new FormSchemaField("nominalThicknessMm", "Nenndicke", "integer", "project.nominalThicknessMm", Unit: "mm", Badge: true, Builtin: true),
        new FormSchemaField("strengthClass", "Festigkeitsklasse", "select", "project.strengthClass", ValueLists.StrengthClass, Badge: true, Builtin: true),
        new FormSchemaField("underfloorHeating", "Fußbodenheizung", "boolean", "project.underfloorHeating", Badge: true, Builtin: true),
        new FormSchemaField("heatingType", "Art der Fußbodenheizung", "select", "project.heatingType", ValueLists.HeatingType, Builtin: true,
            ShowIf: "underfloorHeating"),
        new FormSchemaField("insulation", "Dämmung", "text", "project.insulation", ValueLists.Insulation, Help: "z. B. EPS 035 DEO", Builtin: true),
        new FormSchemaField("insulationThicknessMm", "Dämmdicke", "integer", "project.insulationThicknessMm", Unit: "mm", Builtin: true),
        new FormSchemaField("buildingAccess", "Zugang zum Gebäude", "text", "project.buildingAccess", Help: "z. B. Schlüssel beim Nachbarn, Zugang über Garage",
            Builtin: true),
        new FormSchemaField("mixingSite", "Mischplatz", "text", "project.mixingSite", Help: "Lage und Beschreibung, Fotos möglich", Builtin: true, Photos: true),
        new FormSchemaField("semiTrailerAccess", "Anlieferung mit Sattelzug möglich", "boolean", "project.semiTrailerAccess", Builtin: true),
        new FormSchemaField("semiTrailerNote", "Hinweise zur Anlieferung", "text", "project.semiTrailerNote", Help: "z. B. Zufahrt nur bis 7,5 t, Wendemöglichkeit",
            Builtin: true),
        new FormSchemaField("waterOnSite", "Wasser vor Ort", "boolean", "project.waterOnSite", Builtin: true),
        new FormSchemaField("waterOnSiteLocation", "Ort Wasseranschluss", "text", "project.waterOnSiteLocation", Help: "Wo? z. B. Außenhahn an der Garage", Builtin: true,
            ShowIf: "waterOnSite"),
        new FormSchemaField("powerOnSite", "Strom vor Ort", "boolean", "project.powerOnSite", Builtin: true),
        new FormSchemaField("powerOnSiteLocation", "Ort Stromanschluss", "text", "project.powerOnSiteLocation", Help: "Wo? z. B. Baustromverteiler an der Einfahrt",
            Builtin: true, ShowIf: "powerOnSite"),
        new FormSchemaField("residualSand", "Restsand", "select", "project.residualSand", ValueLists.ResidualSand, Builtin: true),
    }.ToDictionary(f => f.Key);

    private static readonly string[] ProjectKeys = ["projectType", "objectType", "floors", "totalArea", "desiredDate", "plannedStart", "plannedEnd", "priority"];
    private static readonly string[] ScreedKeys = ["screedType", "baseLeveling", "construction", "nominalThicknessMm", "strengthClass", "underfloorHeating", "heatingType",
        "insulation", "insulationThicknessMm"];
    internal static readonly string[] SiteKeys = ["buildingAccess", "mixingSite", "semiTrailerAccess", "semiTrailerNote", "waterOnSite", "waterOnSiteLocation",
        "powerOnSite", "powerOnSiteLocation", "residualSand"];

    /// <summary>
    /// Früheres eingebautes Feld „Zugang / Besonderheiten“: aufgegangen in „Hinweise und Zugang“ (siteNotes der Bauakte).
    /// Aus gespeicherten Formularen entfernt es die Migration SiteNotesAndAccess; beim Speichern wird es übergangen.
    /// </summary>
    public const string RetiredSiteAccessKey = "siteAccess";

    /// <summary>Ziel für Angaben der Erstbegehung: Der Server hängt den Text an „Hinweise und Zugang“ an.</summary>
    public const string SiteAccessTarget = "project.siteAccess";

    public static IReadOnlyList<FormSchemaGroup> Default() =>
    [
        new("bauvorhaben", "Bauvorhaben", [.. ProjectKeys.Select(k => Builtin[k])]),
        new("estrich", "Estrich", [.. ScreedKeys.Select(k => Builtin[k])]),
        new("baustelle", "Baustelle", [.. SiteKeys.Select(k => Builtin[k])]),
    ];
}

/// <summary>Erstbegehung: Prüfpunkte (check) und Messwerte; Felder mit Ziel ergänzen die Basisdaten.</summary>
internal static class InspectionFormFields
{
    public static readonly IReadOnlyDictionary<string, FormSchemaField> Builtin = new[]
    {
        new FormSchemaField("substrate", "Untergrund tragfähig, eben und sauber", "check", Photos: true, Builtin: true),
        new FormSchemaField("edgeInsulation", "Randdämmstreifen vorhanden", "check", Photos: true, Builtin: true),
        new FormSchemaField("heatingPressureTest", "Heizung: Druckprüfung erfolgt", "check", Photos: true, Builtin: true),
        new FormSchemaField("access", "Zufahrt und Pumpenstandort geklärt", "check", Builtin: true),
        new FormSchemaField("utilities", "Wasser und Strom vor Ort", "check", Builtin: true),
    }.ToDictionary(f => f.Key);

    public static IReadOnlyList<FormSchemaGroup> Default() =>
    [
        new("pruefpunkte", "Prüfpunkte", [.. Builtin.Values]),
        new("messwerte", "Messwerte und Aufbau", [
            new FormSchemaField("measuredArea", "Gemessene Fläche", "number", Unit: "m²", Target: "project.totalArea"),
            new FormSchemaField("screedType", "Estrichart", "select", List: ValueLists.ScreedType, Target: "project.screedType"),
            new FormSchemaField("thickness", "Estrichdicke", "integer", Unit: "mm", Target: "project.nominalThicknessMm"),
            new FormSchemaField("underfloorHeating", "Fußbodenheizung", "boolean", Target: "project.underfloorHeating"),
            new FormSchemaField("heatingType", "Art der Fußbodenheizung", "select", List: ValueLists.HeatingType, Target: "project.heatingType",
                ShowIf: "underfloorHeating"),
            new FormSchemaField("water", "Wasser vor Ort", "boolean", Target: "project.waterOnSite"),
            new FormSchemaField("power", "Strom vor Ort", "boolean", Target: "project.powerOnSite"),
        ]),
    ];
}

/// <summary>
/// Bautagebuch (Tagesdoku): eingebaute Standardabschnitte (Typ „section“, fest; Beschriftung, Hinweis, Reihenfolge, aktiv und Objektarten frei)
/// und eigene Felder für Baustellenwerte (Werte im Tagesbericht unter <c>values</c>). Ab Werk mit drei typischen Baustellenwerten.
/// </summary>
internal static class DiaryFormFields
{
    public const string Section = "section";

    public static readonly IReadOnlyDictionary<string, FormSchemaField> Builtin = new[]
    {
        new FormSchemaField("weather", "Wetter", Section, Help: "Wetterlage, Temperatur morgens und mittags, Niederschlag, Wind", Builtin: true),
        new FormSchemaField("worktime", "Arbeitszeit und Kolonne", Section, Builtin: true),
        new FormSchemaField("staff", "Personal vor Ort", Section, Help: "Aus der Tagesbesetzung vorbelegt, Stunden änderbar", Builtin: true),
        new FormSchemaField("equipment", "Geräte und Fahrzeuge", Section, Builtin: true),
        new FormSchemaField("work", "Ausgeführte Leistungen", Section, Help: "Räume und Flächen mit m², Estrichart und Dicke", Builtin: true),
        new FormSchemaField("deliveries", "Materialeingang und Lieferscheine", Section, Builtin: true),
        new FormSchemaField("text", "Tagesbericht", Section, Help: "Was wurde gemacht? Freier Text, Diktat möglich", Builtin: true),
        new FormSchemaField("hindrances", "Behinderungen und Bedenken", Section, Help: "Mit Kennzeichen für die Behinderungsanzeige nach § 6 VOB/B", Builtin: true),
        new FormSchemaField("incidents", "Besondere Vorkommnisse", Section, Builtin: true),
        new FormSchemaField("instructions", "Anordnungen des Auftraggebers", Section, Builtin: true),
        new FormSchemaField("visitors", "Besucher", Section, Builtin: true),
        new FormSchemaField("media", "Fotos, Videos und Sprachnotizen", Section, Builtin: true),
        new FormSchemaField("signature", "Unterschrift Bauleiter", Section, Builtin: true),
    }.ToDictionary(f => f.Key);

    /// <summary>Gruppe der Kurzfragen ab Werk (Vorgabe der Kurzfragen im Tagesbericht).</summary>
    public const string QuickGroup = "kurzfragen";

    /// <summary>Kurzfragen ab Werk: besenrein (ja/nein) und Behinderungen (ja/nein, bei Ja ein kurzer Text).</summary>
    public static IReadOnlyList<FormSchemaField> QuickDefaults() =>
    [
        new("besenrein", "Baustelle besenrein hinterlassen?", "boolean"),
        new("behinderung", "Behinderungen?", "boolean", Help: "Zum Beispiel Vorgewerk nicht fertig oder Zufahrt gesperrt"),
        new("behinderungText", "Welche Behinderung?", "text", ShowIf: "behinderung"),
    ];

    public static IReadOnlyList<FormSchemaGroup> Default() =>
    [
        new(QuickGroup, "Kurzfragen", QuickDefaults()),
        new("tag", "Arbeitstag", [Builtin["worktime"]]),
        new("einsatz", "Personal und Leistung", [Builtin["staff"], Builtin["equipment"], Builtin["work"]]),
        new("baustellenwerte", "Baustellenwerte", [
            new FormSchemaField("estrichTemperatur", "Estrichtemperatur bei Einbau", "number", Unit: "°C", Help: "Gemessen im eingebrachten Estrich"),
            new FormSchemaField("raumluftfeuchte", "Raumluftfeuchte", "integer", Unit: "%", Help: "Relative Luftfeuchte im Gebäude"),
            new FormSchemaField("fensterEingebaut", "Fenster eingebaut", "boolean", Help: "Gebäude geschlossen (Zugluft, Frost)"),
        ]),
        new("bericht", "Bericht", [Builtin["text"], Builtin["hindrances"], Builtin["incidents"], Builtin["instructions"], Builtin["visitors"]]),
        new("nachweis", "Nachweise", [Builtin["media"], Builtin["signature"]]),
        new(DeliveriesGroup, "Materialeingang", [Builtin["deliveries"]]),
        new(WeatherGroup, "Wetter", [Builtin["weather"]]),
    ];

    /// <summary>Gruppe am Ende des Formulars, in der das Wetter ab Werk steht (geringe Priorität, kompakt).</summary>
    public const string WeatherGroup = "wetter";

    /// <summary>Gruppe am Ende des Formulars (vor dem Wetter), in der Materialeingang und Lieferscheine ab Werk stehen (geringe Priorität, kompakt).</summary>
    public const string DeliveriesGroup = "material";

    /// <summary>
    /// Datenanpassung für Formulare ohne gewählte Kurzfragen: fehlende Felder der Vorgabe (<see cref="QuickDefaults"/>) kommen in die Gruppe
    /// „Kurzfragen“ (neu an erster Stelle). Vorhandene Felder gleichen Schlüssels bleiben, wie sie sind. <c>null</c>, wenn nichts zu tun ist.
    /// </summary>
    public static string? AddQuickQuestions(string definition)
    {
        if (JsonNode.Parse(definition) is not JsonArray groups)
        {
            return null;
        }

        var present = groups.OfType<JsonObject>().SelectMany(g => g["fields"] as JsonArray ?? []).Select(f => f?["key"]?.GetValue<string>()).ToHashSet();
        var missing = QuickDefaults().Where(f => !present.Contains(f.Key)).ToList();
        if (missing.Count == 0)
        {
            return null;
        }

        var group = groups.OfType<JsonObject>().FirstOrDefault(g => g["key"]?.GetValue<string>() == QuickGroup);
        if (group is null)
        {
            group = new JsonObject { ["key"] = QuickGroup, ["label"] = "Kurzfragen", ["fields"] = new JsonArray() };
            groups.Insert(0, group);
        }

        var fields = group["fields"] as JsonArray ?? [];
        group["fields"] = fields;
        foreach (var field in missing)
        {
            fields.Add(JsonSerializer.SerializeToNode(field, FormSchemaEndpoints.Json));
        }

        return groups.ToJsonString();
    }

    /// <summary>Alle Datenanpassungen der Vorgabe nacheinander (Wetter, Materialeingang); <c>null</c>, wenn nichts zu tun ist.</summary>
    public static string? MoveMinorSectionsLast(string definition)
    {
        var weather = MoveWeatherLast(definition);
        var deliveries = MoveDeliveriesLast(weather ?? definition);
        return deliveries ?? weather;
    }

    /// <summary>
    /// Datenanpassung der früheren Vorgabe (Materialeingang in „Personal und Leistung“): Steht die Gruppe „einsatz“ noch unverändert mit genau
    /// Personal, Geräte, Leistungen und Materialeingang in dieser Reihenfolge, wandert der Materialeingang samt seinen Einstellungen in eine
    /// eigene Gruppe „Materialeingang“ am Ende (vor dem Wetter, falls dieses dort steht). Eine selbst angepasste Reihenfolge bleibt unberührt.
    /// </summary>
    public static string? MoveDeliveriesLast(string definition)
    {
        if (JsonNode.Parse(definition) is not JsonArray groups || groups.Any(g => g?["key"]?.GetValue<string>() == DeliveriesGroup))
        {
            return null;
        }

        var group = groups.OfType<JsonObject>().FirstOrDefault(g => g["key"]?.GetValue<string>() == "einsatz");
        if (group?["fields"] is not JsonArray fields || fields.Count != 4
            || !fields.Select(f => f?["key"]?.GetValue<string>()).SequenceEqual(["staff", "equipment", "work", "deliveries"]))
        {
            return null;
        }

        var deliveries = fields[3]!;
        fields.RemoveAt(3);
        var target = new JsonObject { ["key"] = DeliveriesGroup, ["label"] = "Materialeingang", ["fields"] = new JsonArray(deliveries) };
        var last = groups[^1] as JsonObject;
        if (last?["key"]?.GetValue<string>() == WeatherGroup)
        {
            groups.Insert(groups.Count - 1, target);
        }
        else
        {
            groups.Add(target);
        }

        return groups.ToJsonString();
    }

    /// <summary>
    /// Datenanpassung der früheren Vorgabe („Tag und Wetter“ mit Wetter vor der Arbeitszeit ganz oben): Steht die Gruppe „tag“
    /// noch unverändert an erster Stelle mit genau Wetter und Arbeitszeit in dieser Reihenfolge, wandert das Wetter samt seinen
    /// Einstellungen (Beschriftung, aktiv, Objektarten) in eine eigene letzte Gruppe „Wetter“. Eine selbst angepasste Reihenfolge
    /// bleibt unberührt. Liefert die neue Definition oder <c>null</c>, wenn nichts zu tun ist.
    /// </summary>
    public static string? MoveWeatherLast(string definition)
    {
        if (JsonNode.Parse(definition) is not JsonArray groups || groups.Count == 0 || groups[0] is not JsonObject first)
        {
            return null;
        }

        if (first["key"]?.GetValue<string>() != "tag" || first["fields"] is not JsonArray fields || fields.Count != 2
            || fields[0]?["key"]?.GetValue<string>() != "weather" || fields[1]?["key"]?.GetValue<string>() != "worktime"
            || groups.Any(g => g?["key"]?.GetValue<string>() == WeatherGroup))
        {
            return null;
        }

        var weather = fields[0]!;
        fields.RemoveAt(0);
        if (first["label"]?.GetValue<string>() == "Tag und Wetter")
        {
            first["label"] = "Arbeitstag";
        }

        groups.Add(new JsonObject { ["key"] = WeatherGroup, ["label"] = "Wetter", ["fields"] = new JsonArray(weather) });
        return groups.ToJsonString();
    }
}

internal sealed class FormSchemaSeed(EstrichOneDbContext db) : IDataInitializer
{
    public int Order => 26;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var present = await db.Set<FormSchema>().Select(s => s.Key).ToListAsync(cancellationToken);
        if (!present.Contains(FormSchemaKeys.Bauakte))
        {
            db.Add(FormSchema.Create(Guid.CreateVersion7(), FormSchemaKeys.Bauakte, JsonSerializer.Serialize(BauakteFormFields.Default(), FormSchemaEndpoints.Json)));
        }

        if (!present.Contains(FormSchemaKeys.Erstbegehung))
        {
            db.Add(FormSchema.Create(Guid.CreateVersion7(), FormSchemaKeys.Erstbegehung, JsonSerializer.Serialize(InspectionFormFields.Default(), FormSchemaEndpoints.Json)));
        }

        if (!present.Contains(FormSchemaKeys.Bautagebuch))
        {
            var created = FormSchema.Create(Guid.CreateVersion7(), FormSchemaKeys.Bautagebuch, JsonSerializer.Serialize(DiaryFormFields.Default(), FormSchemaEndpoints.Json));
            created.ChangeKeyFields(JsonSerializer.Serialize(DiaryQuickQuestions.Default, FormSchemaEndpoints.Json));
            db.Add(created);
        }
        else if (await db.Set<FormSchema>().SingleOrDefaultAsync(s => s.Key == FormSchemaKeys.Bautagebuch, cancellationToken) is { } diary)
        {
            if (DiaryFormFields.MoveMinorSectionsLast(diary.Definition) is { } moved)
            {
                // Wetter, Materialeingang und Lieferscheine haben im Tagebuch geringe Priorität: frühere Vorgabe ans Ende, eigene Reihenfolgen bleiben.
                diary.Change(moved);
            }

            if (diary.KeyFields is null)
            {
                // Einmalig je Mandant: Kurzfragen der Vorgabe anlegen und wählen. Danach entscheidet allein die Verwaltung.
                if (DiaryFormFields.AddQuickQuestions(diary.Definition) is { } withQuestions)
                {
                    diary.Change(withQuestions);
                }

                diary.ChangeKeyFields(JsonSerializer.Serialize(DiaryQuickQuestions.Default, FormSchemaEndpoints.Json));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

internal static partial class FormSchemaEndpoints
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> Types = ["text", "textarea", "number", "integer", "select", "boolean", "date"];

    /// <summary>Zusätzliche Typen eigener Felder im Bautagebuch: Uhrzeit und Foto (Liste von Datei-IDs der Bauakte).</summary>
    private static readonly HashSet<string> DiaryTypes = ["time", "photo"];

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,39}$")]
    private static partial Regex KeyPattern();

    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/forms").WithTags("Stammdaten");
        group.MapGet("/{key}", GetAsync).WithName("GetFormSchema")
            .WithSummary("Formular-Schema (z. B. „bauakte“: Basisdaten) mit den aktiven Wertelisten der Auswahlfelder")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.BauaktenRead);
        group.MapPut("/{key}", SaveAsync).WithName("SaveFormSchema")
            .WithSummary("Formular-Designer: Gruppen und Felder speichern (eingebaute Felder und eigene Felder)")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.SettingsManage);
        group.MapGet("/{key}/key-fields", GetKeyFieldsAsync).WithName("GetBauakteKeyFields")
            .WithSummary("Gewählte Felder in Anzeigereihenfolge (bzw. Vorgabe) und wählbare Felder: „bauakte“ Wichtigste Angaben (bis 5), "
                + "„bautagebuch“ Kurzfragen im Tagesbericht (bis 3)")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.BauaktenRead);
        group.MapPut("/{key}/key-fields", SaveKeyFieldsAsync).WithName("SaveBauakteKeyFields")
            .WithSummary("Wichtigste Angaben der Bauakte (bis zu 5 Felder) bzw. Kurzfragen im Tagesbericht (bis zu 3 Felder) festlegen, geordnet; "
                + "null stellt die Vorgabe wieder her")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.SettingsManage);
    }

    internal static IReadOnlyList<FormSchemaGroup> Groups(FormSchema schema) =>
        JsonSerializer.Deserialize<List<FormSchemaGroup>>(schema.Definition, Json) ?? [];

    internal static FormSchemaResponse ToResponse(FormSchema schema, IReadOnlyDictionary<string, IReadOnlyList<ValueListOption>>? lists = null)
    {
        var groups = Groups(schema);
        return new(schema.Id, schema.Key, schema.Version, groups, lists,
            schema.Key switch
            {
                FormSchemaKeys.Bauakte => BauakteKeyFields.Effective(schema, groups),
                FormSchemaKeys.Bautagebuch => DiaryQuickQuestions.Effective(schema, groups),
                _ => null,
            },
            schema.Key == FormSchemaKeys.Bautagebuch ? DailyReportSettings.Effective(schema.DailyReport) : null);
    }

    private static async Task<Results<Ok<FormSchemaResponse>, ProblemHttpResult>> GetAsync(
        string key, EstrichOneDbContext db, IValueLists valueLists, HttpContext http, CancellationToken cancellationToken)
    {
        var schema = await db.Set<FormSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (schema is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Formular nicht gefunden");
        }

        var groups = Groups(schema);
        var used = groups.SelectMany(g => g.Fields).Select(f => f.List).OfType<string>().ToHashSet();
        var lists = (await valueLists.GetAllAsync(cancellationToken))
            .Where(l => used.Contains(l.Key))
            .ToDictionary(l => l.Key, l => (IReadOnlyList<ValueListOption>)l.Value.Where(e => e.IsActive).Select(e => new ValueListOption(e.Key, e.Label, e.ShortLabel)).ToList());
        http.Response.Headers.ETag = $"\"{schema.Version}\"";
        return TypedResults.Ok(ToResponse(schema, lists));
    }

    private static async Task<Results<Ok<FormSchemaResponse>, ProblemHttpResult>> SaveAsync(
        string key, SaveFormSchemaRequest request, EstrichOneDbContext db, IAuditLog audit, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (key is not (FormSchemaKeys.Bauakte or FormSchemaKeys.Erstbegehung or FormSchemaKeys.Bautagebuch))
        {
            return Problem("UNKNOWN_FORM", "Unbekanntes Formular.");
        }

        var inspection = key == FormSchemaKeys.Erstbegehung;
        var diary = key == FormSchemaKeys.Bautagebuch;
        var builtins = inspection ? InspectionFormFields.Builtin : diary ? DiaryFormFields.Builtin : BauakteFormFields.Builtin;

        var groups = new List<FormSchemaGroup>();
        var seen = new HashSet<string>();
        foreach (var g in request.Groups)
        {
            if (!KeyPattern().IsMatch(g.Key) || string.IsNullOrWhiteSpace(g.Label))
            {
                return Problem("INVALID_GROUP", "Jede Gruppe braucht einen Schlüssel und eine Bezeichnung.");
            }

            var fields = new List<FormSchemaField>();
            foreach (var f in g.Fields)
            {
                if (!KeyPattern().IsMatch(f.Key) || !seen.Add(f.Key) || string.IsNullOrWhiteSpace(f.Label))
                {
                    return Problem("INVALID_FIELD", $"Feld „{f.Key}“: Schlüssel fehlt, ist ungültig oder doppelt.");
                }

                if (!inspection && f.Key == BauakteFormFields.RetiredSiteAccessKey)
                {
                    // Aufgegangen in „Hinweise und Zugang“: kein eigenes Feld mehr (auch nicht als eigenes Feld gleichen Namens).
                    seen.Remove(f.Key);
                    continue;
                }

                if (diary)
                {
                    var types = f.ObjectTypes?.Select(t => t.Trim()).Where(t => t.Length is > 0 and <= 40).Distinct().ToList();
                    var objectTypes = types is { Count: > 0 } ? types : null;
                    if (builtins.TryGetValue(f.Key, out var section))
                    {
                        fields.Add(section with { Label = f.Label.Trim(), Required = f.Required, Help = f.Help, Inactive = f.Inactive, ObjectTypes = objectTypes });
                        continue;
                    }

                    if (!(Types.Contains(f.Type) || DiaryTypes.Contains(f.Type)) || (f.Type == "select" && string.IsNullOrWhiteSpace(f.List)))
                    {
                        return Problem("INVALID_FIELD", $"Feld „{f.Label}“: unbekannter Typ oder Auswahlfeld ohne Werteliste.");
                    }

                    // „Nur bei Ja“: Nachfrage zu einem Ja/Nein-Feld (z. B. „Welche Behinderung?“ zu „Behinderungen?“).
                    var showIf = string.IsNullOrWhiteSpace(f.ShowIf) || f.ShowIf == f.Key || !KeyPattern().IsMatch(f.ShowIf) ? null : f.ShowIf;
                    fields.Add(new FormSchemaField(f.Key, f.Label.Trim(), f.Type, null, f.Type == "select" ? f.List : null, f.Unit, f.Required, f.Help,
                        ShowIf: showIf, Inactive: f.Inactive, ObjectTypes: objectTypes));
                    continue;
                }

                if (builtins.TryGetValue(f.Key, out var builtin))
                {
                    // Eingebaut: Typ, Ablage und Liste bleiben fest.
                    // Fotos und Bedingung „nur bei Ja“ der Bauakte sind wie Typ und Ablage fest.
                    fields.Add(builtin with { Label = f.Label.Trim(), Required = f.Required, Help = f.Help, Badge = !inspection && f.Badge,
                        Photos = inspection ? f.Photos : builtin.Photos });
                    continue;
                }

                if (!(Types.Contains(f.Type) || (inspection && f.Type == "check")) || (f.Type == "select" && string.IsNullOrWhiteSpace(f.List)))
                {
                    return Problem("INVALID_FIELD", $"Feld „{f.Label}“: unbekannter Typ oder Auswahlfeld ohne Werteliste.");
                }

                if (inspection)
                {
                    var target = string.IsNullOrWhiteSpace(f.Target) || f.Type == "check" ? null : f.Target.Trim();
                    if (target is not null && !ValidTarget(target))
                    {
                        return Problem("INVALID_TARGET", $"Feld „{f.Label}“: unbekanntes Ziel in den Basisdaten ({target}).");
                    }

                    // „Nur bei Ja“: Angabe zu einem Ja/Nein-Feld der Erstbegehung (z. B. Art der Fußbodenheizung zu Fußbodenheizung).
                    var inspectionShowIf = string.IsNullOrWhiteSpace(f.ShowIf) || f.ShowIf == f.Key || f.Type == "check" || !KeyPattern().IsMatch(f.ShowIf)
                        ? null : f.ShowIf;
                    fields.Add(new FormSchemaField(f.Key, f.Label.Trim(), f.Type, null, f.Type == "select" ? f.List : null, f.Unit, f.Required, f.Help,
                        false, false, f.Photos, target, inspectionShowIf));
                    continue;
                }

                fields.Add(new FormSchemaField(f.Key, f.Label.Trim(), f.Type, $"project.custom.{f.Key}", f.Type == "select" ? f.List : null,
                    f.Unit, f.Required, f.Help, f.Badge, false));
            }

            groups.Add(new FormSchemaGroup(g.Key, g.Label.Trim(), fields));
        }

        var schema = await db.Set<FormSchema>().SingleOrDefaultAsync(s => s.Key == key, cancellationToken);
        var definition = JsonSerializer.Serialize(groups, Json);
        if (schema is null)
        {
            schema = FormSchema.Create(Guid.CreateVersion7(), key, definition);
            db.Add(schema);
        }
        else
        {
            schema.Change(definition);
        }

        audit.Record("formSchema.saved", currentUser.UserId, "formSchema", key,
            new Dictionary<string, string?> { ["fields"] = string.Join(',', seen) });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToResponse(schema));
    }

    internal static async Task<FormSchema> SchemaAsync(EstrichOneDbContext db, string key, CancellationToken cancellationToken)
    {
        var schema = await db.Set<FormSchema>().SingleOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (schema is null)
        {
            schema = FormSchema.Create(Guid.CreateVersion7(), key, DefaultDefinition(key));
            db.Add(schema);
        }

        return schema;
    }

    private static string DefaultDefinition(string key) =>
        JsonSerializer.Serialize(key == FormSchemaKeys.Bautagebuch ? DiaryFormFields.Default() : BauakteFormFields.Default(), Json);

    private static bool HasKeyFields(string key) => key is FormSchemaKeys.Bauakte or FormSchemaKeys.Bautagebuch;

    private static bool KeyFieldSelectable(string key, FormSchemaField field) =>
        key == FormSchemaKeys.Bautagebuch ? DiaryQuickQuestions.Selectable(field) && !field.Inactive : BauakteKeyFields.Selectable(field);

    private static BauakteKeyFieldsResponse KeyFieldsResponse(FormSchema schema)
    {
        var groups = Groups(schema);
        var diary = schema.Key == FormSchemaKeys.Bautagebuch;
        var available = groups.SelectMany(g => g.Fields.Where(f => KeyFieldSelectable(schema.Key, f)).Select(f => new BauakteKeyFieldOption(f.Key, f.Label, f.Type, g.Label))).ToList();
        var keys = available.Select(a => a.Key).ToHashSet();
        return diary
            ? new(DiaryQuickQuestions.Effective(schema, groups), schema.KeyFields is null, [.. DiaryQuickQuestions.Default.Where(keys.Contains)],
                DiaryQuickQuestions.Max, available, schema.Version)
            : new(BauakteKeyFields.Effective(schema, groups), schema.KeyFields is null, [.. BauakteKeyFields.Default.Where(keys.Contains)],
                BauakteKeyFields.Max, available, schema.Version);
    }

    private static async Task<Results<Ok<BauakteKeyFieldsResponse>, ProblemHttpResult>> GetKeyFieldsAsync(string key, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (!HasKeyFields(key))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Formular nicht gefunden");
        }

        var schema = await db.Set<FormSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == key, cancellationToken)
            ?? FormSchema.Create(Guid.Empty, key, DefaultDefinition(key));
        return TypedResults.Ok(KeyFieldsResponse(schema));
    }

    private static async Task<Results<Ok<BauakteKeyFieldsResponse>, ProblemHttpResult>> SaveKeyFieldsAsync(
        string key, SaveBauakteKeyFieldsRequest request, EstrichOneDbContext db, IAuditLog audit, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (!HasKeyFields(key))
        {
            return KeyFieldProblem("UNKNOWN_FORM", "Unbekanntes Formular.");
        }

        var diary = key == FormSchemaKeys.Bautagebuch;
        var max = diary ? DiaryQuickQuestions.Max : BauakteKeyFields.Max;
        var schema = await SchemaAsync(db, key, cancellationToken);
        var fields = Groups(schema).SelectMany(g => g.Fields).ToDictionary(f => f.Key);
        if (request.KeyFields is { } keys)
        {
            if (keys.Count > max)
            {
                return KeyFieldProblem("TOO_MANY_KEY_FIELDS", diary ? $"Höchstens {max} Kurzfragen im Tagesbericht." : $"Höchstens {max} wichtigste Angaben.");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fieldKey in keys)
            {
                if (!seen.Add(fieldKey))
                {
                    return KeyFieldProblem("DUPLICATE_KEY_FIELD", $"Das Feld „{(fields.TryGetValue(fieldKey, out var d) ? d.Label : fieldKey)}“ ist doppelt gewählt.");
                }

                if (!fields.TryGetValue(fieldKey, out var field))
                {
                    return KeyFieldProblem("UNKNOWN_KEY_FIELD", diary
                        ? $"Unbekanntes Feld „{fieldKey}“. Wählbar sind die eigenen Felder des Formulars Bautagebuch."
                        : $"Unbekanntes Feld „{fieldKey}“. Wählbar sind die Felder des Formulars Basisdaten.");
                }

                if (!KeyFieldSelectable(key, field))
                {
                    return KeyFieldProblem("UNKNOWN_KEY_FIELD", diary
                        ? $"Das Feld „{field.Label}“ eignet sich nicht als Kurzfrage. Wählbar sind aktive eigene Felder mit Ja/Nein, Zahl, Auswahl oder kurzem Text."
                        : $"Das Feld „{field.Label}“ ist ein mehrzeiliger Text und steht immer als eigener Textblock.");
                }
            }
        }

        schema.ChangeKeyFields(request.KeyFields is null ? null : JsonSerializer.Serialize(request.KeyFields, Json));
        audit.Record("formSchema.keyFieldsSaved", currentUser.UserId, "formSchema", key,
            new Dictionary<string, string?> { ["keyFields"] = request.KeyFields is null ? "(Vorgabe)" : string.Join(',', request.KeyFields) });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(KeyFieldsResponse(schema));
    }

    private static ProblemHttpResult KeyFieldProblem(string code, string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Ungültige Auswahl", detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    /// <summary>Ziel einer Erstbegehungs-Angabe: eingebautes Basisdaten-Feld oder eigenes Feld (project.custom.x).</summary>
    private static bool ValidTarget(string target) =>
        BauakteFormFields.Builtin.Values.Any(b => b.Path == target)
        || target == BauakteFormFields.SiteAccessTarget
        || (target.StartsWith("project.custom.", StringComparison.Ordinal) && KeyPattern().IsMatch(target["project.custom.".Length..]));

    private static ProblemHttpResult Problem(string code, string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Ungültiges Formular", detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}

/// <summary>Formular-Schemas für die App.</summary>
internal sealed class FormSchemaSource(EstrichOneDbContext db) : ISyncEntitySource
{
    public string EntityType => "formSchema";

    public string? RequiredPermission => null;

    public async Task<IReadOnlyDictionary<Guid, JsonNode>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Set<FormSchema>().AsNoTracking().Where(s => ids.Contains(s.Id)).ToListAsync(cancellationToken))
            .ToDictionary(s => s.Id, s => SyncPayload.ToNode(FormSchemaEndpoints.ToResponse(s))!);
}

internal sealed class FormSchemaStore(EstrichOneDbContext db) : IFormSchemas
{
    public async Task<IReadOnlyDictionary<string, string>> TargetsAsync(string schemaKey, CancellationToken cancellationToken)
    {
        var schema = await db.Set<FormSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == schemaKey, cancellationToken);
        return schema is null ? new Dictionary<string, string>()
            : FormSchemaEndpoints.Groups(schema).SelectMany(g => g.Fields).Where(f => f.Target is not null).ToDictionary(f => f.Key, f => f.Target!);
    }

    public async Task<IReadOnlyList<FormFieldInfo>> FieldsAsync(string schemaKey, CancellationToken cancellationToken)
    {
        var schema = await db.Set<FormSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == schemaKey, cancellationToken);
        return schema is null ? [] : [.. FormSchemaEndpoints.Groups(schema).SelectMany(g => g.Fields.Select(f => new FormFieldInfo(f.Key, f.Label, f.Type, f.Unit, f.List, f.Path, g.Label,
            f.Inactive, f.ObjectTypes, f.ShowIf)))];
    }

    public async Task<IReadOnlyList<FormFieldInfo>> DiaryQuestionsAsync(CancellationToken cancellationToken)
    {
        var schema = await db.Set<FormSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == FormSchemaKeys.Bautagebuch, cancellationToken);
        if (schema is null)
        {
            return [];
        }

        var groups = FormSchemaEndpoints.Groups(schema);
        var fields = groups.SelectMany(g => g.Fields.Select(f => new FormFieldInfo(f.Key, f.Label, f.Type, f.Unit, f.List, f.Path, g.Label, f.Inactive, f.ObjectTypes,
            f.ShowIf))).ToDictionary(f => f.Key);
        return [.. DiaryQuickQuestions.Effective(schema, groups).Select(k => fields[k])];
    }

    public async Task<IReadOnlyList<FormFieldInfo>> KeyFieldsAsync(CancellationToken cancellationToken)
    {
        var schema = await db.Set<FormSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == FormSchemaKeys.Bauakte, cancellationToken);
        if (schema is null)
        {
            return [];
        }

        var groups = FormSchemaEndpoints.Groups(schema);
        var fields = groups.SelectMany(g => g.Fields.Select(f => new FormFieldInfo(f.Key, f.Label, f.Type, f.Unit, f.List, f.Path, g.Label, ShowIf: f.ShowIf)))
            .ToDictionary(f => f.Key);
        return [.. BauakteKeyFields.Effective(schema, groups).Select(k => fields[k])];
    }
}
