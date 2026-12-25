namespace EstrichOne.Api.Modules.Notices;

/// <summary>Ankündigung für alle Benutzer (Web-Banner, Hinweis in den Apps).</summary>
/// <param name="Severity"><c>info</c>, <c>warning</c> oder <c>critical</c>.</param>
/// <param name="RoleIds">Zielgruppe: leer = alle; sonst nur angemeldete Benutzer mit einer dieser Rollen.</param>
/// <param name="Source"><c>console</c> (Betreiber/Hosting-Konsole) oder <c>instance</c> (Administratoren der Instanz); vom Server gesetzt.</param>
/// <param name="Notify">Als Mitteilung in den Apps hervorheben (Abruf der Hinweise).</param>
public sealed record SystemAnnouncement(
    string Id,
    string Title,
    string Text,
    string Severity,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    IReadOnlyList<Guid>? RoleIds = null,
    string? Source = null,
    bool Notify = false);

/// <summary>Geplanter Wartungszeitraum. Während der Wartung sind nur Administratoren angemeldet arbeitsfähig.</summary>
/// <param name="LockApps">Apps (iPhone, iPad, Android) während der Wartung sperren. Aus: Sie arbeiten mit den Daten auf dem
/// Gerät weiter und übertragen danach. Bei einem Update sind die Apps immer gesperrt.</param>
public sealed record MaintenanceWindow(
    string? Message,
    DateTimeOffset StartsAt,
    DateTimeOffset? EndsAt,
    bool AdminsMayWork = true,
    bool LockApps = true);

/// <summary>
/// Sperre nur für Kunden: Webformular, Kundenportal und Freigabelinks (wahlweise auch das Subunternehmerportal) sind im Zeitraum geschlossen, das Büro und
/// die Apps arbeiten weiter. Ohne Ende gilt sie, bis sie aufgehoben wird.
/// </summary>
/// <param name="IsMaintenance">Überschrift „Wartungsarbeiten“, sonst „Vorübergehend geschlossen“.</param>
/// <param name="Forms">Webformulare.</param>
/// <param name="Inquiries">Kundenportal (Anfragen und Bereich mit Anmeldung).</param>
/// <param name="Approvals">Freigabelinks (Abnahme, Dokument bestätigen).</param>
/// <param name="Subcontractors">Subunternehmerportal.</param>
public sealed record PortalClosure(string? Message, DateTimeOffset StartsAt, DateTimeOffset? EndsAt, bool IsMaintenance = true, bool Forms = true,
    bool Inquiries = true, bool Approvals = true, bool Subcontractors = false)
{
    public string Title => IsMaintenance ? "Wartungsarbeiten" : "Vorübergehend geschlossen";

    /// <summary>Betrifft die Sperre diese Adresse der API?</summary>
    public bool Covers(PathString path) =>
        path.StartsWithSegments("/api/v1/public/inquiries/forms") ? Forms
        : path.StartsWithSegments("/api/v1/public/inquiries") || path.StartsWithSegments("/api/v1/public/customer") ? Inquiries
        : path.StartsWithSegments("/api/v1/public/acceptances") || path.StartsWithSegments("/api/v1/public/confirmations") ? Approvals
        : path.StartsWithSegments("/api/v1/portal") && Subcontractors;
}

/// <summary>Vollständiger Stand der Systemhinweise (wird von der Hosting-Konsole als Ganzes gesetzt).</summary>
public sealed record SystemNoticesDocument(
    IReadOnlyList<SystemAnnouncement> Announcements,
    MaintenanceWindow? Maintenance,
    PortalClosure? Portal = null);

/// <summary>Wartung aus Sicht der Clients: geplant (<c>Active = false</c>) oder laufend.</summary>
public sealed record MaintenanceState(
    bool Active,
    string? Message,
    DateTimeOffset StartsAt,
    DateTimeOffset? EndsAt,
    bool AdminsMayWork,
    string? Source = null,
    bool LockApps = true);

/// <summary>Verwaltungsansicht für Instanz-Administratoren: eigene Hinweise (bearbeitbar) und die der Konsole (nur lesen).</summary>
/// <param name="PortalUrl">Eigene Adresse des Kundenportals; null, wenn es unter der Hauptadresse läuft.</param>
public sealed record AdminNoticesResponse(SystemNoticesDocument Instance, SystemNoticesDocument Console, bool ConsoleManaged, DateTimeOffset ServerTime,
    string? PortalUrl = null);

/// <param name="SendEmail">Zusätzlich per E-Mail an alle aktiven Benutzer mit Adresse (bzw. an die Zielgruppe).</param>
public sealed record SaveAnnouncementRequest(
    string Title, string Text, string Severity, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt,
    IReadOnlyList<Guid>? RoleIds = null, bool Notify = false, bool SendEmail = false);

/// <param name="SentEmails">Anzahl eingereihter E-Mails (0, wenn kein E-Mail-Konto eingerichtet ist).</param>
public sealed record SaveAnnouncementResponse(SystemAnnouncement Announcement, int SentEmails);

/// <summary>Antwort für Clients: aktuell gültige Ankündigungen, die nächste bzw. laufende Wartung und ein laufendes Update.</summary>
/// <param name="Update">Update-Ablauf (Ankündigung mit Countdown, Update, Abschluss); <c>null</c> ohne Update.</param>
public sealed record SystemNoticesResponse(
    IReadOnlyList<SystemAnnouncement> Announcements,
    MaintenanceState? Maintenance,
    DateTimeOffset ServerTime,
    UpdateMaintenanceState? Update = null);
