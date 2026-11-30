using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>Was die Belege einer Bauakte für die automatischen Statuswechsel bedeuten.</summary>
/// <param name="QuoteSent">Mindestens ein Angebot (nicht storniert) ist der Bauakte zugeordnet bzw. aus EstrichONE gesendet.</param>
/// <param name="OrderedReason">Grund für „Beauftragt“ (angenommenes Angebot oder Auftragsbestätigung), sonst <c>null</c>.</param>
/// <param name="Declined">Alle Angebote abgelehnt, keines offen oder angenommen, keine Auftragsbestätigung.</param>
/// <param name="FinalInvoiceFromSales">Schluss- oder Einzelrechnung aus dem Verkauf von EstrichONE (Zweck bekannt).</param>
/// <param name="InvoiceFromLexware">Rechnung aus Lexware Office zugeordnet (Zweck unbekannt, daher erst ab „In Ausführung“).</param>
public sealed record LexwareStatusFacts(bool QuoteSent, string? OrderedReason, bool Declined, bool FinalInvoiceFromSales, bool InvoiceFromLexware);

/// <summary>Regeln zu Angeboten, Auftragsbestätigungen und Rechnungen aus Lexware Office als reine Funktionen.</summary>
public static class LexwareStatusRules
{
    public const string Source = "Lexware Office";
    public const string ReviewReason = "Rechnungen vollständig bezahlt, bitte prüfen und abschließen";

    /// <summary>Ein zugeordnetes Angebot ist in Lexware Office angenommen.</summary>
    public static bool QuotationAccepted(IEnumerable<LexwareVoucherLink> links) =>
        links.Any(l => l.VoucherType == LexwareVoucherTypes.Quotation && l.Status == "accepted");

    /// <summary>
    /// Fakten aus den zugeordneten Belegen. <paramref name="purposes"/>: Zweck der im Verkauf erstellten Rechnungen nach
    /// Lexware-ID (standard, downPayment, final), damit Abschlagsrechnungen nicht als Schlussrechnung gelten.
    /// </summary>
    public static LexwareStatusFacts Facts(IEnumerable<LexwareVoucherLink> links, IReadOnlyDictionary<string, string>? purposes = null)
    {
        var list = links.Where(l => l.Status != "voided").ToList();
        var quotes = list.Where(l => l.VoucherType == LexwareVoucherTypes.Quotation).ToList();
        var confirmations = list.Where(l => l.VoucherType == LexwareVoucherTypes.OrderConfirmation).ToList();
        var accepted = quotes.FirstOrDefault(l => l.Status == "accepted");
        var ordered = accepted is not null ? $"Angebot {accepted.Number ?? string.Empty} angenommen".Replace("  ", " ", StringComparison.Ordinal)
            : confirmations.FirstOrDefault() is { } confirmation ? $"Auftragsbestätigung {confirmation.Number ?? string.Empty} erstellt".Replace("  ", " ", StringComparison.Ordinal)
            : null;
        var declined = quotes.Count > 0 && quotes.All(q => q.Status == "rejected") && confirmations.Count == 0;
        var invoices = list.Where(l => l.VoucherType == LexwareVoucherTypes.Invoice).ToList();
        var fromSales = invoices.Any(l => purposes?.GetValueOrDefault(l.LexwareId) is SalesTypes.PurposeFinal or SalesTypes.PurposeStandard);
        var fromLexware = invoices.Any(l => l.Status != "draft" && purposes?.ContainsKey(l.LexwareId) != true);
        return new LexwareStatusFacts(quotes.Count > 0, ordered, declined, fromSales, fromLexware);
    }

    /// <summary>
    /// Alle zugeordneten Rechnungen sind bezahlt: mindestens eine Rechnung, keine offen, überfällig oder im Entwurf
    /// (stornierte zählen nicht), und keine Gutschrift ist noch offen. <c>paidoff</c> (ausgeglichen, etwa durch eine
    /// Gutschrift) gilt als bezahlt. <c>Stamp</c> beschreibt den Stand, damit „Prüfung zurückstellen“ erst bei einem
    /// anderen Zahlstand erneut zur Prüfung führt.
    /// </summary>
    public static (bool Paid, string Stamp) InvoicesPaid(IEnumerable<LexwareVoucherLink> links)
    {
        var list = links.ToList();
        var invoices = list.Where(l => l.VoucherType == LexwareVoucherTypes.Invoice && l.Status != "voided").OrderBy(l => l.LexwareId, StringComparer.Ordinal).ToList();
        var openCredit = list.Any(l => l.VoucherType == LexwareVoucherTypes.CreditNote && l.Status == "open");
        var paid = invoices.Count > 0 && invoices.All(l => l.Status is "paid" or "paidoff") && !openCredit;
        var stamp = string.Join(',', list.Where(l => l.VoucherType is LexwareVoucherTypes.Invoice or LexwareVoucherTypes.CreditNote)
            .OrderBy(l => l.LexwareId, StringComparer.Ordinal).Select(l => $"{l.LexwareId}:{l.Status}"));
        return (paid, stamp);
    }
}

/// <summary>
/// Automatische Statuswechsel aus Angeboten, Auftragsbestätigungen und Rechnungen (Einstellungen › Bauakten › Automatische
/// Statuswechsel; nur mit dem Modul Lexware Office). Läuft nach dem Senden aus dem Verkauf, nach dem Zuordnen eines Belegs und
/// nach jedem Statusabgleich der zugeordneten Belege (beim Öffnen der Bauakte und im Hintergrund). Nur vorwärts; abgeschlossen
/// wird nie automatisch.
/// </summary>
public sealed class LexwareBauakteStatusService(LexwareService lexware, IBauakteAutoStatus auto, IBauakteExternalStatus bauakten, ISystemSettings system,
    ILogger<LexwareBauakteStatusService> logger)
{
    /// <summary>Bauakten je Hintergrundlauf (Lexware erlaubt zwei Anfragen je Sekunde).</summary>
    private const int BatchSize = 30;

    private static readonly string[] Rules = ["quoteSent", "ordered", "quoteDeclined", "invoiced", "paid"];

    public async Task<bool> ActiveAsync(LexwareSettingsRow row, CancellationToken cancellationToken)
    {
        var settings = await system.GetAsync(cancellationToken);
        var rules = settings.Bauakte.AutoPhase ?? new AutoPhaseSettings();
        return settings.Modules.IsEnabled(AppModules.Lexware) && row.Configured && Rules.Any(rules.IsOn);
    }

    /// <summary>Regeln mit dem gespeicherten Stand der Belege anwenden (ohne Abruf bei Lexware Office), z. B. nach dem Senden.</summary>
    public async Task<int> EvaluateStoredAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        try
        {
            var row = await lexware.SettingsAsync(cancellationToken);
            var links = await lexware.Db.Set<LexwareVoucherLink>().Where(l => l.BauakteId == bauakteId).ToListAsync(cancellationToken);
            return links.Count == 0 ? 0 : await EvaluateAsync(row, bauakteId, links, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Der Statuswechsel ist Zusatz; das Senden bzw. Zuordnen selbst ist gespeichert.
            logger.LogWarning(exception, "Automatischer Statuswechsel nach Lexware-Beleg fehlgeschlagen");
            return 0;
        }
    }

    /// <summary>Regeln für eine Bauakte mit ihren (gerade abgeglichenen) Belegen anwenden; speichert.</summary>
    public async Task<int> EvaluateAsync(LexwareSettingsRow row, Guid bauakteId, IReadOnlyList<LexwareVoucherLink> links, CancellationToken cancellationToken)
    {
        if (!await ActiveAsync(row, cancellationToken))
        {
            return 0;
        }

        var ids = links.Select(l => l.LexwareId).ToList();
        var purposes = await lexware.Db.Set<SalesVoucher>().AsNoTracking().Where(v => v.LexwareId != null && ids.Contains(v.LexwareId))
            .Select(v => new { v.LexwareId, v.Purpose }).ToDictionaryAsync(v => v.LexwareId!, v => v.Purpose, cancellationToken);
        var facts = LexwareStatusRules.Facts(links, purposes);
        var source = LexwareStatusRules.Source;
        var changes = 0;
        if (facts.QuoteSent && await auto.TryAdvanceAsync(bauakteId, BauakteAutoRule.QuoteSent, "Angebot erstellt", source, cancellationToken))
        {
            changes++;
        }

        if (facts.OrderedReason is { } ordered && await auto.TryAdvanceAsync(bauakteId, BauakteAutoRule.Ordered, ordered, source, cancellationToken))
        {
            changes++;
        }

        if (facts.Declined && await auto.TryAdvanceAsync(bauakteId, BauakteAutoRule.QuoteDeclined, "Angebot abgelehnt", source, cancellationToken))
        {
            changes++;
        }

        if ((facts.FinalInvoiceFromSales && await auto.TryAdvanceAsync(bauakteId, BauakteAutoRule.Invoiced, "Schlussrechnung erstellt", source, cancellationToken))
            || (facts.InvoiceFromLexware && await auto.TryAdvanceAsync(bauakteId, BauakteAutoRule.Invoiced, "Rechnung zugeordnet", source, cancellationToken,
                BauaktePhase.InProgress)))
        {
            changes++;
        }

        var (paid, stamp) = LexwareStatusRules.InvoicesPaid(links);
        if (!paid)
        {
            await bauakten.ForgetReviewStampAsync(bauakteId, cancellationToken);
        }
        else if (await bauakten.RequestReviewAsync(bauakteId, LexwareStatusRules.ReviewReason, stamp, source, cancellationToken))
        {
            changes++;
        }

        await lexware.Db.SaveChangesAsync(cancellationToken);
        return changes;
    }

    /// <summary>Hintergrund: Belege laufender Bauakten abgleichen (ältester Abgleich zuerst) und die Regeln anwenden.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var row = await lexware.SettingsAsync(cancellationToken);
        if (!await ActiveAsync(row, cancellationToken))
        {
            return 0;
        }

        var db = lexware.Db;
        // Auch „Angebot abgelehnt“: Ein später angenommenes Angebot macht die Bauakte zum Auftrag.
        var closed = new[] { BauaktePhase.Completed, BauaktePhase.Cancelled };
        var ids = await db.Set<LexwareVoucherLink>().AsNoTracking()
            .Join(db.Set<Bauakte>().AsNoTracking(), l => l.BauakteId, b => b.Id, (l, b) => new { l.BauakteId, l.SyncedAt, b.Phase })
            .Where(x => !closed.Contains(x.Phase))
            .GroupBy(x => x.BauakteId).Select(g => new { Id = g.Key, Oldest = g.Min(x => x.SyncedAt) })
            .OrderBy(x => x.Oldest).Take(BatchSize).Select(x => x.Id).ToListAsync(cancellationToken);
        var changes = 0;
        foreach (var id in ids)
        {
            var links = await db.Set<LexwareVoucherLink>().Where(l => l.BauakteId == id).ToListAsync(cancellationToken);
            if (await lexware.SyncAsync(row, links, force: false, cancellationToken) is { } error)
            {
                logger.LogInformation("Statusabgleich der Belege im Hintergrund unterbrochen; der nächste Lauf macht weiter");
                break;
            }

            changes += await EvaluateAsync(row, id, links, cancellationToken);
        }

        return changes;
    }
}
