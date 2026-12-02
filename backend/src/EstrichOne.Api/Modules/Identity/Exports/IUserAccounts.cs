namespace EstrichOne.Api.Modules.Identity.Exports;

/// <summary>Benutzerkonten anlegen (Ersteinrichtung, Benutzerverwaltung).</summary>
public interface IUserAccounts
{
    /// <exception cref="PasswordRejectedException">Passwort verletzt die Passwortregeln.</exception>
    /// <exception cref="DuplicateUserException">Anmeldename oder E-Mail ist bereits vergeben.</exception>
    Task<User> CreateLocalUserAsync(string displayName, string userName, string? email, string password,
        bool mustChangePassword, CancellationToken cancellationToken);

    /// <summary>
    /// Setzt ein Einmalpasswort (Wechsel bei der nächsten Anmeldung erzwungen) und beendet alle Sitzungen.
    /// Speichert noch nicht.
    /// </summary>
    Task<string> ResetPasswordAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Neues, selbst gewähltes Passwort (z. B. nach „Passwort vergessen“ mit geprüftem Link); prüft die Passwortregeln und
    /// beendet alle Sitzungen. Speichert noch nicht.
    /// </summary>
    /// <exception cref="PasswordRejectedException">Passwort verletzt die Passwortregeln.</exception>
    Task SetPasswordAsync(Guid userId, string password, CancellationToken cancellationToken);

    /// <summary>Sperrt bzw. entsperrt ein Konto; Sperren beendet alle Sitzungen sofort. Speichert noch nicht.</summary>
    Task SetActiveAsync(Guid userId, bool active, CancellationToken cancellationToken);

    /// <summary>
    /// Bestätigung kritischer Aktionen (z. B. Bauakte löschen) mit dem eigenen Passwort. Konten ohne lokales
    /// Passwort (nur SSO) können so nicht bestätigen.
    /// </summary>
    Task<bool> VerifyPasswordAsync(Guid userId, string password, CancellationToken cancellationToken);

    /// <summary>Zufälliges, gut lesbares Einmalpasswort (ohne verwechselbare Zeichen).</summary>
    string GenerateOneTimePassword();

    /// <summary>
    /// Fehlversuche im laufenden Zeitfenster je Benutzer und, falls erreicht, die automatische Sperre nach zu vielen
    /// Fehlversuchen (nicht zu verwechseln mit einem deaktivierten Konto). Nur Benutzer mit Fehlversuchen sind enthalten.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, LoginLockout>> GetLoginLockoutsAsync(IReadOnlyCollection<User> users, CancellationToken cancellationToken);

    /// <summary>
    /// Hebt die automatische Sperre sofort auf: löscht die Fehlversuche des Kontos (Anmeldename und E-Mail).
    /// Wirkt sofort (ohne SaveChanges); liefert die Zahl der gelöschten Fehlversuche.
    /// </summary>
    Task<int> ClearFailedLoginsAsync(User user, CancellationToken cancellationToken);
}

/// <summary>Fehlversuche eines Kontos im Zeitfenster; <paramref name="LockedUntil"/> ist gesetzt, solange die Anmeldung gesperrt ist.</summary>
public sealed record LoginLockout(int FailedAttempts, DateTimeOffset? LockedUntil);

public sealed class PasswordRejectedException(string reason) : Exception(reason);

public sealed class DuplicateUserException() : Exception("Anmeldename oder E-Mail-Adresse ist bereits vergeben.");
