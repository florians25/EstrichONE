namespace EstrichOne.Api.Modules.Lexware.Exports;

/// <summary>Artikel aus „Artikel und Leistungen“ in Kurzform (z. B. für Bestellpositionen).</summary>
/// <param name="MaterialId">Verknüpfter Artikel des Materialstamms (liefert ggf. den Lieferanten).</param>
/// <param name="Linked">Mit einem Artikel in Lexware Office verknüpft (abgeglichen).</param>
public sealed record LexwareArticleInfo(
    Guid Id, string Title, string? Description, string? ArticleNumber, string? Unit, decimal NetPrice, bool IsProduct, bool IsActive, Guid? MaterialId,
    bool Linked);

/// <summary>Lesender Zugriff anderer Module auf „Artikel und Leistungen“ (Artikelabgleich mit Lexware Office).</summary>
public interface ILexwareArticleDirectory
{
    /// <summary>
    /// Aktive Artikel (Ware, keine Leistungen), nach Bezeichnung. <paramref name="search"/> sucht in Bezeichnung, Artikelnummer und Beschreibung.
    /// </summary>
    Task<IReadOnlyList<LexwareArticleInfo>> SearchAsync(string? search, int limit, CancellationToken cancellationToken);

    /// <summary>Genau diese Artikel (auch inaktive).</summary>
    Task<IReadOnlyList<LexwareArticleInfo>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Artikel des Materialstamms (aus <paramref name="materialIds"/>), mit denen ein Eintrag in „Artikel und Leistungen“ verknüpft ist.</summary>
    Task<IReadOnlySet<Guid>> MaterialsInUseAsync(IReadOnlyCollection<Guid> materialIds, CancellationToken cancellationToken);
}
