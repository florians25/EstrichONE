namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>Ansprechpartner der Baustelle.</summary>
public sealed record SiteContact(string? Name, string? Phone, string? Email);

/// <summary>Bauakte aus einem anderen Modul anlegen (z. B. Anfrage → Bauakte), mit Nummer und Verlauf.</summary>
public interface IBauakteFactory
{
    /// <param name="originNote">Fester Hinweis zur Herkunft über den Bemerkungen; danach nicht mehr änderbar.</param>
    /// <param name="project">Schon bekannte Basisdaten; Auswahlwerte als Schlüssel der Wertelisten.</param>
    /// <param name="siteContact">Ansprechpartner vor Ort; zu lange Angaben entfallen.</param>
    /// <returns>ID und Nummer der neuen Bauakte; <c>null</c>, wenn der Kunde nicht existiert.</returns>
    Task<(Guid Id, string? Number)?> CreateAsync(Guid id, string title, string? street, string? postalCode, string? city, string? description,
        Guid? customerId, BauakteStatus status, string? originNote, BauakteProject? project, SiteContact? siteContact, CancellationToken cancellationToken);
}
