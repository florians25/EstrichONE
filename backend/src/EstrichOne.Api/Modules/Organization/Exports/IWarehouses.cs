namespace EstrichOne.Api.Modules.Organization.Exports;

/// <summary>Wirksames Lager (Hauptlager) aus Einstellungen und Firmendaten.</summary>
public interface IWarehouses
{
    Task<WarehouseLocation> GetAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Wirksames Lager: eigene Anschrift oder die des Firmensitzes (<see cref="AtCompanyAddress"/>). Telefon ohne eigene Angabe am Firmensitz die
/// Firmennummer. Standort nur, wenn ermittelt oder von Hand gesetzt.
/// </summary>
public sealed record WarehouseLocation(string Name, bool AtCompanyAddress, string? Street, string? PostalCode, string? City, string? Phone,
    string? ContactName, string? Hours, double? Latitude, double? Longitude)
{
    public const string DefaultName = "Lager";

    /// <summary>„Straße, PLZ Ort“ (leer: null).</summary>
    public string? AddressLine => Join(", ", Street, Join(" ", PostalCode, City));

    /// <summary>Bezeichnung mit Ort, z. B. „Lager, Industriestraße 4, 84030 Ergolding“.</summary>
    public string Label => Join(", ", Name, AddressLine) ?? Name;

    /// <summary>Ansprechpartner mit Telefon, z. B. für „Ansprechpartner vor Ort“ einer Bestellung ins Lager.</summary>
    public string? ContactLine => Join(", ", ContactName, Phone);

    public static WarehouseLocation Resolve(WarehouseSettings settings, CompanyInfo? company)
    {
        var name = string.IsNullOrWhiteSpace(settings.Name) ? DefaultName : settings.Name.Trim();
        return settings.UseCompanyAddress
            ? new WarehouseLocation(name, true, company?.Street, company?.PostalCode, company?.City, settings.Phone ?? company?.Phone, settings.ContactName,
                settings.Hours, settings.Latitude, settings.Longitude)
            : new WarehouseLocation(name, false, settings.Street, settings.PostalCode, settings.City, settings.Phone, settings.ContactName, settings.Hours,
                settings.Latitude, settings.Longitude);
    }

    private static string? Join(string separator, params string?[] parts)
    {
        var text = string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return text.Length == 0 ? null : text;
    }
}
