namespace EstrichOne.Api.Modules.Planning.Exports;

/// <summary>Kontaktdaten eines Mitarbeiters aus dem Personalstamm (z. B. für die E-Mail-Signatur).</summary>
public sealed record StaffContactCard(string? JobTitle, string? Phone, string? Mobile, string? Email);

public interface IStaffContactCards
{
    /// <summary>Daten des mit dem Benutzerkonto verknüpften Mitarbeiters; <c>null</c> ohne Verknüpfung.</summary>
    Task<StaffContactCard?> ForUserAsync(Guid userId, CancellationToken cancellationToken);
}
