namespace EstrichOne.Api.Modules.Organization.Exports;

public static class FormSchemaKeys
{
    public const string Bauakte = "bauakte";
    public const string Erstbegehung = "erstbegehung";

    /// <summary>Bautagebuch (Tagesdoku): eigene Felder für Baustellenwerte, davon höchstens drei als Kurzfragen im Tagesbericht.</summary>
    public const string Bautagebuch = "bautagebuch";
}

/// <param name="Path">Ablage in der Bauakte, z. B. <c>project.totalArea</c> oder <c>project.custom.x</c>.</param>
/// <param name="Group">Bezeichnung der Gruppe im Formular.</param>
/// <param name="Inactive">Feld ausgeblendet (nur Bautagebuch); erfasste Werte bleiben erhalten.</param>
/// <param name="ObjectTypes">Nur für diese Objektarten der Bauakte (Werteliste „objectType“); leer: für alle.</param>
/// <param name="ShowIf">Nachfrage: nur bei „ja“ im Ja/Nein-Feld mit diesem Schlüssel (z. B. „Welche Behinderung?“).</param>
public sealed record FormFieldInfo(string Key, string Label, string Type, string? Unit, string? List, string? Path = null, string? Group = null,
    bool Inactive = false, IReadOnlyList<string>? ObjectTypes = null, string? ShowIf = null);

/// <summary>Formular-Schemas der Stammdaten (Basisdaten, Erstbegehung).</summary>
public interface IFormSchemas
{
    /// <summary>Felder mit Zuordnung zu einem Basisdaten-Pfad: Feldschlüssel → Pfad (z. B. measuredArea → project.totalArea).</summary>
    Task<IReadOnlyDictionary<string, string>> TargetsAsync(string schemaKey, CancellationToken cancellationToken);

    /// <summary>Alle Felder in Anzeigereihenfolge (für Ausdrucke).</summary>
    Task<IReadOnlyList<FormFieldInfo>> FieldsAsync(string schemaKey, CancellationToken cancellationToken);

    /// <summary>
    /// „Wichtigste Angaben“ der Bauakte in Anzeigereihenfolge (Verwaltung › Stammdaten, höchstens fünf, sonst die Vorgabe).
    /// Alle übrigen Felder aus <see cref="FieldsAsync"/> gehören zu „Alle Basisdaten“; Bemerkungen stehen immer separat.
    /// </summary>
    Task<IReadOnlyList<FormFieldInfo>> KeyFieldsAsync(CancellationToken cancellationToken);

    /// <summary>Kurzfragen des Tagesberichts in Anzeigereihenfolge (Verwaltung › Stammdaten, höchstens drei).</summary>
    Task<IReadOnlyList<FormFieldInfo>> DiaryQuestionsAsync(CancellationToken cancellationToken);
}
