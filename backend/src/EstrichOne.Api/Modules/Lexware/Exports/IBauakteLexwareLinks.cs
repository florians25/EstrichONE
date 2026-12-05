namespace EstrichOne.Api.Modules.Lexware.Exports;

/// <summary>Verknüpfung einer Bauakte mit Lexware Office für Ausdrucke: Kontakt des Kunden und zugeordnete Belege (nur Nummern, keine Beträge).</summary>
/// <param name="ContactName">Name des verknüpften Lexware-Kontakts (Stand des letzten Abgleichs), sonst <c>null</c>.</param>
/// <param name="ContactNumber">Kundennummer in Lexware Office.</param>
/// <param name="Vouchers">Zugeordnete Verkaufsbelege in Ablaufreihenfolge (Angebot, Auftragsbestätigung, Rechnung, Gutschrift).</param>
public sealed record BauakteLexwareLinkInfo(string? ContactName, string? ContactNumber, IReadOnlyList<BauakteLexwareVoucherInfo> Vouchers);

/// <summary>Beleg aus Lexware Office: Art (Einzahl, z. B. „Angebot“), Nummer (Entwürfe ohne Nummer) und Belegdatum.</summary>
public sealed record BauakteLexwareVoucherInfo(string Type, string? Number, DateOnly? Date);

/// <summary>Lesender Zugriff auf die in EstrichONE gespeicherten Lexware-Verknüpfungen (ohne Aufruf von Lexware Office).</summary>
public interface IBauakteLexwareLinks
{
    Task<BauakteLexwareLinkInfo> GetAsync(Guid bauakteId, Guid? customerId, CancellationToken cancellationToken);
}
