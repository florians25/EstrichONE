namespace EstrichOne.Api.Modules.Identity.Exports;

/// <summary>Letzte Nutzung eines Kontos über alle Sitzungen (auch beendete).</summary>
/// <param name="LastSeenAt">Letzter Zugriff, auf wenige Minuten genau.</param>
/// <param name="Online">Gerade aktiv: eine laufende Sitzung mit Zugriff innerhalb von <see cref="IUserActivity.OnlineWindow"/>.</param>
/// <param name="Client">Programm der letzten Nutzung: <c>web</c>, <c>desktop</c>, <c>ios</c>, <c>android</c> oder <c>other</c>.</param>
public sealed record UserActivity(DateTimeOffset LastSeenAt, bool Online, string Client);

/// <summary>
/// Wer ist gerade aktiv, wer war wann zuletzt online (Benutzerverwaltung). Es gibt nur den jeweils letzten Zeitpunkt,
/// keinen Verlauf und keine Auswertung der Arbeitszeit.
/// </summary>
public interface IUserActivity
{
    /// <summary>So lange nach dem letzten Zugriff gilt ein Konto als online.</summary>
    static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(5);

    Task<IReadOnlyDictionary<Guid, UserActivity>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
