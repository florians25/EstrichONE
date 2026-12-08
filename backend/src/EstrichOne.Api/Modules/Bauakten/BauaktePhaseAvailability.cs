using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>
/// Deaktivierte Status (Modul „Trocknung und Belegreife“ aus bzw. Serverschalter <see cref="PhaseAvailabilityOptions"/>, z. B.
/// „Trocknung“ und „Belegreif“): Prüfung beim Statuswechsel von Hand und aus den Apps, Abbildung des groben Status älterer
/// Clients und Umstellung von Bauakten, die noch in einem solchen Status stehen. Je Anfrage einmal gelesen.
/// </summary>
public sealed class BauaktePhaseAvailability(ISystemSettings settings)
{
    private IReadOnlyList<BauaktePhase>? unavailable;

    /// <summary>Derzeit deaktivierte Phasen.</summary>
    public async Task<IReadOnlyList<BauaktePhase>> UnavailableAsync(CancellationToken cancellationToken)
    {
        if (unavailable is null)
        {
            var keys = (await settings.GetAsync(cancellationToken)).Bauakte.UnavailablePhases ?? [];
            unavailable = Enum.GetValues<BauaktePhase>().Where(p => keys.Contains(BauakteAutoStatus.PhaseKey(p))).ToList();
        }

        return unavailable;
    }

    /// <summary>Status derzeit nicht verfügbar?</summary>
    public async Task<bool> IsUnavailableAsync(BauaktePhase phase, CancellationToken cancellationToken) =>
        (await UnavailableAsync(cancellationToken)).Contains(phase);

    /// <summary>
    /// Grober Status eines älteren Clients: „Trocknung“ (Belegreif / Trocknung) wird bei deaktivierten Status zu „In Ausführung“,
    /// damit ältere Apps weiterarbeiten können, ohne einen deaktivierten Status zu setzen.
    /// </summary>
    public async Task<BauakteStatus> LegacyAsync(BauakteStatus status, CancellationToken cancellationToken) =>
        await IsUnavailableAsync(BauaktePhases.FromStatus(status), cancellationToken) ? BauakteStatus.InProgress : status;

    /// <summary>Meldung, wenn jemand einen deaktivierten Status wählt.</summary>
    public static string Message(BauaktePhase phase) =>
        $"Der Status „{BauaktePhases.Name(phase)}“ ist derzeit deaktiviert. Bitte „{BauaktePhases.Name(BauaktePhase.InProgress)}“ oder „{BauaktePhases.Name(BauaktePhase.Accepted)}“ wählen.";

    public const string Code = "STATUS_UNAVAILABLE";

    /// <summary>Grund im Verlauf, wenn eine Bauakte aus einem deaktivierten Status auf „In Ausführung“ kommt.</summary>
    internal const string CorrectionReason = "Status „Trocknung“ und „Belegreif“ vorerst deaktiviert";

    /// <summary>Vermerk der Regel im Verlauf.</summary>
    internal const string CorrectionRule = "phaseUnavailable";

    /// <summary>
    /// Bauakten in einem deaktivierten Status (auch gelöschte) auf „In Ausführung“ stellen: Die Arbeiten laufen fachlich bis zur
    /// Abnahme, von dort geht es mit „Abgenommen“ weiter. Messdaten (CM-Messungen, Räume) bleiben unverändert; der Verlauf
    /// vermerkt „Automatisch: …“. Liefert die Zahl der umgestellten Bauakten und speichert selbst.
    /// </summary>
    internal async Task<int> CorrectAsync(EstrichOneDbContext db, IAuditLog audit, CancellationToken cancellationToken)
    {
        var unavailable = await UnavailableAsync(cancellationToken);
        if (unavailable.Count == 0)
        {
            return 0;
        }

        var affected = await db.Set<Bauakte>().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(b => unavailable.Contains(b.Phase))
            .ToListAsync(cancellationToken);
        foreach (var bauakte in affected)
        {
            var from = bauakte.Phase;
            bauakte.ChangePhase(BauaktePhase.InProgress);
            audit.Record($"bauakte.{BauakteHistoryActions.StatusChanged}", null, BauakteHistory.EntityType, bauakte.Id.ToString(),
                new Dictionary<string, string?>
                {
                    ["from"] = from.ToString(), ["to"] = bauakte.Phase.ToString(), ["auto"] = "true", ["rule"] = CorrectionRule,
                    ["reason"] = CorrectionReason,
                });
        }

        if (affected.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return affected.Count;
    }
}
