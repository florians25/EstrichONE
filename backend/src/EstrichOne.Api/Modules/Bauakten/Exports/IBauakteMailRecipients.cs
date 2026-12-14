namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>Möglicher Empfänger einer E-Mail aus der Bauakte.</summary>
/// <param name="Source">Herkunft für die Anzeige, z. B. „Kunde“, „Ansprechpartner des Kunden“, „Architekt“.</param>
/// <param name="Preselected">Vorausgewählt (Haupt-E-Mail des Kunden bzw. Hauptkontakt).</param>
public sealed record BauakteMailRecipient(string Name, string Address, string Source, bool Preselected);

/// <summary>Angaben einer Bauakte für E-Mails an Kunden und Beteiligte (Platzhalter und Empfänger).</summary>
/// <param name="Salutation">Fertige Anrede, z. B. „Sehr geehrte Frau Muster,“ oder „Sehr geehrte Damen und Herren,“.</param>
public sealed record BauakteMailContext(
    Guid BauakteId, string? Number, string Title, string Site, Guid? CustomerId, string? CustomerName, string Salutation,
    IReadOnlyList<BauakteMailRecipient> Recipients);

public interface IBauakteMailRecipients
{
    /// <summary><c>null</c>, wenn die Bauakte fehlt. Prüft keine Rechte (Aufrufer prüft Lesezugriff).</summary>
    Task<BauakteMailContext?> GetAsync(Guid bauakteId, CancellationToken cancellationToken);
}

/// <summary>Anrede aus Kontaktangaben (Anrede, Titel, Name).</summary>
public static class MailSalutation
{
    public const string Neutral = "Sehr geehrte Damen und Herren,";

    public static string For(string? salutation, string? title, string? name)
    {
        var last = (name ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (last is null)
        {
            return Neutral;
        }

        var titled = string.IsNullOrWhiteSpace(title) ? last : $"{title.Trim()} {last}";
        return salutation?.Trim().ToLowerInvariant() switch
        {
            "herr" or "herrn" => $"Sehr geehrter Herr {titled},",
            "frau" => $"Sehr geehrte Frau {titled},",
            _ => Neutral,
        };
    }
}
