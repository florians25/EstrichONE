namespace EstrichOne.Api.Modules.CustomerAccess.Exports;

/// <summary>Angemeldeter Kunde im Kundenportal.</summary>
/// <param name="Email">Adresse des Zugangs in Kleinbuchstaben; sie ist durch den Einladungslink bestätigt.</param>
/// <param name="BauakteIds">Für ihn freigegebene Bauakten.</param>
public sealed record CustomerPortalViewer(Guid ContactId, string Email, IReadOnlyCollection<Guid> BauakteIds);

/// <summary>Eintrag, den ein anderes Modul im Kundenportal zeigt.</summary>
/// <param name="State">Stand in Worten.</param>
/// <param name="Url">Adresse innerhalb des Kundenportals; ohne Adresse nennt <paramref name="Hint"/> den Weg.</param>
/// <param name="NeedsAnswer">Der Kunde muss etwas tun (Abnahme, Bestätigung).</param>
public sealed record CustomerPortalItem(string Title, string? Detail, DateTimeOffset At, string State, string? Url, string? Hint, bool NeedsAnswer, Guid? BauakteId = null);

/// <summary>Module melden hier, was ein Kunde bei ihnen sehen darf. Jedes Modul prüft selbst, dass der Eintrag diesem Kunden gehört.</summary>
public interface ICustomerPortalSource
{
    /// <summary>Schlüssel des Moduls; ist es ausgeschaltet, wird die Quelle nicht gefragt.</summary>
    string ModuleKey { get; }

    Task<IReadOnlyList<CustomerPortalItem>> ListAsync(CustomerPortalViewer viewer, CancellationToken cancellationToken);
}
