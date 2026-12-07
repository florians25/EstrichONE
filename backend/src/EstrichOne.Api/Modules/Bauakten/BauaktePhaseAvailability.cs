using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>
/// Vom Server vorerst deaktivierte Status (Serverschalter <see cref="PhaseAvailabilityOptions"/>, z. B. „Trocknung“ und
/// „Belegreif“): Prüfung beim Statuswechsel von Hand und aus den Apps, Abbildung des groben Status älterer Clients und Umstellung
/// von Bauakten, die noch in einem solchen Status stehen.
/// </summary>
public sealed class BauaktePhaseAvailability(IOptions<PhaseAvailabilityOptions> options)
{
    /// <summary>Status auf diesem Server derzeit nicht verfügbar?</summary>
    public bool IsUnavailable(BauaktePhase phase) => options.Value.Unavailable.Contains(BauakteAutoStatus.PhaseKey(phase));

    /// <summary>Vom Server deaktivierte Phasen.</summary>
    public IReadOnlyList<BauaktePhase> Unavailable => Enum.GetValues<BauaktePhase>().Where(IsUnavailable).ToList();

    /// <summary>
    /// Grober Status eines älteren Clients: „Trocknung“ (Belegreif / Trocknung) wird bei deaktivierten Status zu „In Ausführung“,
    /// damit ältere Apps weiterarbeiten können, ohne einen deaktivierten Status zu setzen.
    /// </summary>
    public BauakteStatus Legacy(BauakteStatus status) => IsUnavailable(BauaktePhases.FromStatus(status)) ? BauakteStatus.InProgress : status;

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
        var unavailable = Unavailable;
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
