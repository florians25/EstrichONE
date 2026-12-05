namespace EstrichOne.Api.Modules.Lexware.Exports;

/// <summary>Verknüpfung einer Bauakte mit Lexware Office für Ausdrucke: Kontakt des Kunden und zugeordnete Belege (nur Nummern, keine Beträge).</summary>
/// <param name="ContactName">Name des verknüpften Lexware-Kontakts (Stand des letzten Abgleichs), sonst <c>null</c>.</param>
/// <param name="ContactNumber">Kundennummer in Lexware Office.</param>
/// <param name="Vouchers">Belegart (Mehrzahl, z. B. „Angebote“) mit den Belegnummern in Belegreihenfolge.</param>
public sealed record BauakteLexwareLinkInfo(string? ContactName, string? ContactNumber, IReadOnlyList<(string Type, IReadOnlyList<string> Numbers)> Vouchers);

/// <summary>Lesender Zugriff auf die in EstrichONE gespeicherten Lexware-Verknüpfungen (ohne Aufruf von Lexware Office).</summary>
public interface IBauakteLexwareLinks
{
    Task<BauakteLexwareLinkInfo> GetAsync(Guid bauakteId, Guid? customerId, CancellationToken cancellationToken);
}
