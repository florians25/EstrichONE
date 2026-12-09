namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>Herkunft des Kartenstandorts einer Bauakte.</summary>
public enum BauakteLocationSource
{
    /// <summary>Kein Standort.</summary>
    None,

    /// <summary>Von Hand gesetzt (Karte im Büro, Gerätestandort in der App, ältere Clients). Wird nie automatisch überschrieben.</summary>
    Manual,

    /// <summary>Vom Server aus der Baustellenadresse ermittelt; folgt Adressänderungen.</summary>
    Address,
}

/// <summary>Stand der automatischen Standortermittlung aus der Baustellenadresse.</summary>
public enum BauakteGeocodeState
{
    /// <summary>Nichts zu tun (Standort vorhanden, von Hand gesetzt oder Adresse unvollständig).</summary>
    None,

    /// <summary>Wartet auf die Ermittlung im Hintergrund.</summary>
    Pending,

    /// <summary>Kartendienst nicht erreichbar oder überlastet; neuer Versuch zu <see cref="Bauakte.GeocodeRetryAt"/>.</summary>
    Failed,

    /// <summary>Der Kartendienst kennt die Adresse nicht. Neuer Versuch erst nach einer Adressänderung oder auf Wunsch.</summary>
    NotFound,

    /// <summary>Automatische Standortermittlung in den Einstellungen ausgeschaltet; wird beim Einschalten nachgeholt.</summary>
    Disabled,
}

/// <summary>Regeln zur Baustellenadresse für die Standortermittlung.</summary>
public static class BauakteAddress
{
    /// <summary>Ermittelbar ist eine Adresse mit Straße und PLZ oder Ort (nur ein Ort ergäbe einen ungenauen Ortsmittelpunkt).</summary>
    public static bool IsGeocodable(string? street, string? postalCode, string? city) =>
        !string.IsNullOrWhiteSpace(street) && (!string.IsNullOrWhiteSpace(postalCode) || !string.IsNullOrWhiteSpace(city));

    /// <summary>Vergleichsschlüssel (Groß- und Kleinschreibung und Leerraum egal).</summary>
    public static string Key(string? street, string? postalCode, string? city) =>
        string.Join('|', new[] { street, postalCode, city }.Select(Normalize));

    private static string Normalize(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}
