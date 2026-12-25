namespace EstrichOne.Api.Modules.Notices.Exports;

/// <param name="Title">„Wartungsarbeiten“ bzw. „Vorübergehend geschlossen“.</param>
public sealed record UpcomingPause(DateTimeOffset At, string Title);

/// <summary>Steht eine Wartung, ein Update oder eine Sperre des Kundenportals bevor? Für Seiten ohne Anmeldung (Webformular, Kundenportal).</summary>
public interface IMaintenanceOutlook
{
    /// <summary>Nächste Unterbrechung dieser Seite innerhalb der Frist; sonst <c>null</c>.</summary>
    /// <param name="page">Adresse der API, z. B. <c>/api/v1/public/inquiries/forms/…</c>.</param>
    UpcomingPause? StartsWithin(TimeSpan period, PathString page);
}
