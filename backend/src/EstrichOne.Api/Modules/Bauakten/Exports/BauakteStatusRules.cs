namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>
/// Gemeinsame Regeln für Statuswechsel (Web, Sync aus den Apps, Automatik): eine Stelle für erlaubte Übergänge.
/// </summary>
public static class BauakteStatusRules
{
    /// <summary>Darf von <paramref name="from"/> nach <paramref name="to"/> gewechselt werden? Storno nur über Cancel (mit Grund).</summary>
    public static bool CanChange(BauakteStatus from, BauakteStatus to) =>
        from == to || (to != BauakteStatus.Cancelled && (from != BauakteStatus.Cancelled || to != BauakteStatus.Completed));

    /// <summary>Von Hand: jede Phase, außer Storno ohne Grund und direkt von „Storniert“ nach „Abgeschlossen“.</summary>
    public static bool CanChangePhase(BauaktePhase from, BauaktePhase to) =>
        from == to || (to != BauaktePhase.Cancelled && (from != BauaktePhase.Cancelled || to != BauaktePhase.Completed));
}

/// <summary>
/// Regeln der automatischen Statuswechsel (Einstellungen › Bauakten › Automatische Statuswechsel). Jede Regel schaltet nur
/// vorwärts und greift je Bauakte höchstens einmal; Abschließen bleibt immer eine Handlung im Büro.
/// </summary>
public enum BauakteAutoRule
{
    /// <summary>Angebot an Lexware Office gesendet oder aus Lexware Office zugeordnet: Anfrage wird „Angebot erstellt“.</summary>
    QuoteSent,

    /// <summary>Angebot angenommen oder Auftragsbestätigung erstellt bzw. zugeordnet: „Beauftragt“.</summary>
    Ordered,

    /// <summary>Alle Angebote abgelehnt, keines offen oder angenommen: „Angebot abgelehnt“.</summary>
    QuoteDeclined,

    /// <summary>Erster Einsatz eingeplant: „Geplant“.</summary>
    Scheduled,

    /// <summary>Erster Einsatztag erreicht oder Bautagebuch geschrieben: „In Ausführung“.</summary>
    Started,

    /// <summary>Erste Aktivität vor Ort (Foto, Erstbegehung): „In Ausführung“.</summary>
    SiteActivity,

    /// <summary>Alle Räume eingebracht: „Trocknung“.</summary>
    ScreedPlaced,

    /// <summary>CM-Messung belegreif oder alle Räume belegreif: „Belegreif“.</summary>
    ReadyForCovering,

    /// <summary>Abnahme unterschrieben: „Abgenommen“.</summary>
    Accepted,

    /// <summary>Schlussrechnung erstellt bzw. zugeordnet: „Abgerechnet“.</summary>
    Invoiced,

    /// <summary>Alle Rechnungen bezahlt: „Zur Abschlussprüfung“.</summary>
    Paid,
}

public static class BauakteAutoRules
{
    /// <summary>Schlüssel in den Einstellungen und im Vermerk an der Bauakte.</summary>
    public static string Key(BauakteAutoRule rule) => rule switch
    {
        BauakteAutoRule.QuoteSent => "quoteSent",
        BauakteAutoRule.Ordered => "ordered",
        BauakteAutoRule.QuoteDeclined => "quoteDeclined",
        BauakteAutoRule.Scheduled => "scheduled",
        BauakteAutoRule.Started => "started",
        BauakteAutoRule.SiteActivity => "siteActivity",
        BauakteAutoRule.ScreedPlaced => "screedPlaced",
        BauakteAutoRule.ReadyForCovering => "readyForCovering",
        BauakteAutoRule.Accepted => "accepted",
        BauakteAutoRule.Invoiced => "invoiced",
        _ => "paid",
    };

    /// <summary>Zielphase der Regel.</summary>
    public static BauaktePhase Target(BauakteAutoRule rule) => rule switch
    {
        BauakteAutoRule.QuoteSent => BauaktePhase.Quoted,
        BauakteAutoRule.Ordered => BauaktePhase.Ordered,
        BauakteAutoRule.QuoteDeclined => BauaktePhase.Declined,
        BauakteAutoRule.Scheduled => BauaktePhase.Planned,
        BauakteAutoRule.Started or BauakteAutoRule.SiteActivity => BauaktePhase.InProgress,
        BauakteAutoRule.ScreedPlaced => BauaktePhase.Drying,
        BauakteAutoRule.ReadyForCovering => BauaktePhase.ReadyForCovering,
        BauakteAutoRule.Accepted => BauaktePhase.Accepted,
        BauakteAutoRule.Invoiced => BauaktePhase.Invoiced,
        _ => BauaktePhase.Review,
    };

    /// <summary>Regeln, die nur mit Lexware Office arbeiten (Angebote, Auftragsbestätigungen, Rechnungen).</summary>
    public static bool NeedsLexware(BauakteAutoRule rule) =>
        rule is BauakteAutoRule.QuoteSent or BauakteAutoRule.Ordered or BauakteAutoRule.QuoteDeclined or BauakteAutoRule.Invoiced or BauakteAutoRule.Paid;

    /// <summary>Wichtige Wechsel: Die zuständige Person wird benachrichtigt.</summary>
    public static bool Important(BauakteAutoRule rule) =>
        rule is BauakteAutoRule.Ordered or BauakteAutoRule.QuoteDeclined or BauakteAutoRule.ReadyForCovering or BauakteAutoRule.Accepted
            or BauakteAutoRule.Paid;

    /// <summary>
    /// Darf die Regel aus <paramref name="from"/> schalten? Nur vorwärts im Ablauf; Sonderphasen (Pausiert, Storniert) und
    /// Abgeschlossen bleiben unberührt. „Angebot abgelehnt“ verlässt nur ein angenommenes Angebot bzw. eine Auftragsbestätigung.
    /// </summary>
    /// <param name="scheduledFromInquiry">Einstellung: „Geplant“ auch aus Anfrage und Angebot erstellt.</param>
    /// <param name="minimum">Zusätzliche Untergrenze (z. B. Rechnungen aus Lexware Office erst ab „In Ausführung“).</param>
    public static bool Allowed(BauakteAutoRule rule, BauaktePhase from, bool scheduledFromInquiry = false, BauaktePhase? minimum = null)
    {
        if (rule == BauakteAutoRule.Ordered && from == BauaktePhase.Declined)
        {
            return true;
        }

        if (BauaktePhases.Rank(from) is not { } rank || from == BauaktePhase.Completed)
        {
            return false;
        }

        if (minimum is { } min && rank < (int)min)
        {
            return false;
        }

        return rule switch
        {
            BauakteAutoRule.QuoteSent => from == BauaktePhase.Inquiry,
            BauakteAutoRule.Ordered => from is BauaktePhase.Inquiry or BauaktePhase.Quoted,
            BauakteAutoRule.QuoteDeclined => from is BauaktePhase.Inquiry or BauaktePhase.Quoted,
            BauakteAutoRule.Scheduled => from == BauaktePhase.Ordered || (scheduledFromInquiry && from is BauaktePhase.Inquiry or BauaktePhase.Quoted),
            BauakteAutoRule.Started or BauakteAutoRule.SiteActivity => from is BauaktePhase.Ordered or BauaktePhase.Planned,
            BauakteAutoRule.Paid => rank >= (int)BauaktePhase.InProgress && rank < (int)BauaktePhase.Review,
            _ => rank >= (int)BauaktePhase.Ordered && rank < (int)Target(rule),
        };
    }
}

/// <summary>Auslöser für automatische Statuswechsel (für Verlauf und Protokoll).</summary>
public enum BauakteAutoTrigger
{
    AssignmentDay,
    Photo,
    Diary,
    Inspection,
    Acceptance,

    /// <summary>Angebot in Lexware Office angenommen.</summary>
    LexwareQuotationAccepted,
}

/// <summary>
/// Merkmal bzw. Phase „Zur Abschlussprüfung“ aus anderen Modulen (z. B. Lexware Office), nur vorwärts. Speichert mit dem
/// nächsten <c>SaveChanges</c>; Verlauf und Protokoll vermerken „automatisch“ mit der Quelle.
/// </summary>
public interface IBauakteExternalStatus
{
    /// <summary>
    /// Zur Abschlussprüfung stellen (Regel „Alle Rechnungen bezahlt“, nur wenn eingeschaltet; nicht vor Beginn der Ausführung,
    /// nicht erneut beim selben <paramref name="stamp"/> nach „Prüfung zurückstellen“).
    /// </summary>
    Task<bool> RequestReviewAsync(Guid bauakteId, string reason, string stamp, string source, CancellationToken cancellationToken);

    /// <summary>Voraussetzung entfallen: gemerkten Stand verwerfen (die Phase selbst bleibt, bis jemand sie ändert).</summary>
    Task ForgetReviewStampAsync(Guid bauakteId, CancellationToken cancellationToken);
}

/// <summary>Automatische Statuswechsel nach den Einstellungen (Bereich Bauakte, „Automatische Statuswechsel“).</summary>
public interface IBauakteAutoStatus
{
    /// <summary>
    /// Regel anwenden, falls eingeschaltet, noch nicht angewendet und aus der aktuellen Phase erlaubt (nur vorwärts). Vermerkt
    /// den Wechsel im Verlauf („Automatisch: Grund“) und benachrichtigt bei wichtigen Wechseln die zuständige Person.
    /// Speichert mit dem nächsten SaveChanges.
    /// </summary>
    Task<bool> TryAdvanceAsync(Guid bauakteId, BauakteAutoRule rule, string reason, string? source, CancellationToken cancellationToken,
        BauaktePhase? minimum = null);

    /// <summary>„In Ausführung“ über einen Auslöser vor Ort (Einsatztag, Bautagebuch, Foto, Erstbegehung).</summary>
    Task<bool> TryStartAsync(Guid bauakteId, BauakteAutoTrigger trigger, CancellationToken cancellationToken);
}

/// <summary>Welche Bauakten haben an einem Tag einen geplanten Einsatz bzw. überhaupt Einsätze (aus der Planung).</summary>
public interface IBauakteScheduleSource
{
    Task<IReadOnlyList<Guid>> ScheduledOnAsync(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Von den angegebenen Bauakten die mit mindestens einem Einsatz.</summary>
    Task<IReadOnlyList<Guid>> WithAssignmentsAsync(IReadOnlyCollection<Guid> bauakteIds, CancellationToken cancellationToken);
}
