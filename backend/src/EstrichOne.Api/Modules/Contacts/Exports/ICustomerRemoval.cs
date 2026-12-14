namespace EstrichOne.Api.Modules.Contacts.Exports;

/// <summary>Was mit einem Kunden geschieht, dessen Gegenstück in einem anderen System gelöscht wurde.</summary>
public enum CustomerRemovalAction
{
    /// <summary>Keine Bezüge: endgültig gelöscht wie „Kunde löschen“ (nur ein Tombstone mit ID und Kundennummer bleibt).</summary>
    Deleted,

    /// <summary>Keine Bauakte, aber andere Bezüge (Anrufe, Projektbeteiligungen, E-Mails): archiviert, die Bezüge bleiben vollständig.</summary>
    Archived,

    /// <summary>Es gibt Bauakten (auch archivierte oder im Papierkorb): Der Kunde bleibt unverändert.</summary>
    Kept,

    /// <summary>Kunde nicht (mehr) vorhanden oder schon gelöscht.</summary>
    NotFound,
}

/// <param name="Bauakten">Anzahl der Bauakten des Kunden (auch archivierte und im Papierkorb).</param>
public sealed record CustomerRemovalResult(CustomerRemovalAction Action, int Bauakten);

/// <summary>
/// Kunden entfernen, weil sein Gegenstück in einem anderen System gelöscht wurde (Lexware Office). Es gelten dieselben
/// Regeln wie beim Löschen und Archivieren von Hand: Nur Kunden ohne Bezüge werden gelöscht; mit Bezügen, aber ohne
/// Bauakte, wird archiviert. Kunden mit Bauakten bleiben immer erhalten.
/// </summary>
public interface ICustomerRemoval
{
    /// <summary>Nur prüfen, was <see cref="RemoveAsync"/> tun würde; ändert nichts.</summary>
    Task<CustomerRemovalResult> CheckAsync(Guid contactId, CancellationToken cancellationToken);

    /// <summary>Löschen oder archivieren (mit Protokolleintrag), gespeichert sofort. <paramref name="reason"/> steht im Protokoll.</summary>
    Task<CustomerRemovalResult> RemoveAsync(Guid contactId, Guid? actor, string reason, CancellationToken cancellationToken);
}
