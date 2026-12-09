namespace EstrichOne.Api.Modules.Materials.Exports;

/// <summary>Artikel des Materialstamms mit den Feldern, die mit Lexware Office abgeglichen werden.</summary>
/// <param name="Number">Eigene Materialnummer aus dem Nummernkreis (füllt in Lexware Office eine leere Artikelnummer).</param>
/// <param name="SalesPrice">Verkaufspreis netto (nicht der Einkaufspreis).</param>
public sealed record MaterialLexwareItem(
    Guid Id, string Name, string? Number, string Unit, string? Description, decimal? SalesPrice, decimal TaxRate, bool IsActive,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>
/// Werte aus Lexware Office für einen Artikel des Materialstamms. Nur gesetzte Werte werden übernommen; Bezeichnung und
/// Einheit werden nie geleert. <see cref="HasDescription"/> und <see cref="HasSalesPrice"/> unterscheiden „leeren“ von „unverändert“.
/// </summary>
public sealed record MaterialLexwareValues(
    string? Name = null, string? Unit = null, string? Description = null, bool HasDescription = false,
    decimal? SalesPrice = null, bool HasSalesPrice = false, decimal? TaxRate = null);

/// <summary>Schreibender Zugriff des Lexware-Abgleichs auf den Materialstamm.</summary>
public interface IMaterialLexware
{
    /// <summary>Alle nicht gelöschten Artikel des Materialstamms, mit <paramref name="ids"/> nur diese.</summary>
    Task<IReadOnlyList<MaterialLexwareItem>> ListAsync(IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken);

    /// <summary>Werte übernehmen und speichern. <c>false</c>, wenn es den Artikel nicht (mehr) gibt.</summary>
    Task<bool> ApplyAsync(Guid id, MaterialLexwareValues values, CancellationToken cancellationToken);

    /// <summary>
    /// Neuer Artikel im Materialstamm (Kategorie „Sonstiges“, ohne Lieferant). Die Materialnummer ist die Artikelnummer aus
    /// Lexware Office, wenn sie frei ist, sonst die nächste aus dem Nummernkreis.
    /// </summary>
    Task<MaterialLexwareItem> CreateAsync(Guid id, MaterialLexwareValues values, CancellationToken cancellationToken);
}

/// <summary>Wird nach dem Speichern eines Artikels im Materialstamm über die API benachrichtigt (z. B. Lexware: sofort abgleichen).</summary>
public interface IMaterialSavedListener
{
    void MaterialSaved(Guid id);
}
