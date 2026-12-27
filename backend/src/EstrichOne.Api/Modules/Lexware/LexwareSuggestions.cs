using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>
/// Geprüfter, nicht sicher zuordenbarer Beleg eines Kunden. <see cref="Offered"/>: Er wird als Belegvorschlag gezeigt, solange
/// der Kunde eine offene Bauakte hat. Zugeordnet wird erst nach Bestätigung. Der Eintrag merkt sich auch, wann der Beleg zuletzt
/// einzeln gelesen wurde (Reihenfolge der nächsten Prüfung).
/// </summary>
public sealed class LexwareVoucherSuggestion
{
    public string LexwareId { get; set; } = string.Empty;
    public string VoucherType { get; set; } = string.Empty;
    public string LexwareContactId { get; set; } = string.Empty;
    public string? Number { get; set; }
    public DateOnly? VoucherDate { get; set; }
    public decimal? GrossAmount { get; set; }
    public string Currency { get; set; } = "EUR";
    public string Status { get; set; } = string.Empty;

    /// <summary>Am besten passende Bauakte; leer, wenn mehrere gleich gut passen.</summary>
    public Guid? BauakteId { get; set; }
    public string? Reason { get; set; }
    public bool Offered { get; set; }
    public DateTimeOffset CheckedAt { get; set; }

    /// <summary>Vom Benutzer abgelehnt: wird weder vorgeschlagen noch automatisch zugeordnet.</summary>
    public DateTimeOffset? DismissedAt { get; set; }
    public Guid? DismissedByUserId { get; set; }
}

internal sealed class LexwareVoucherSuggestionConfiguration : IEntityTypeConfiguration<LexwareVoucherSuggestion>
{
    public void Configure(EntityTypeBuilder<LexwareVoucherSuggestion> builder)
    {
        builder.ToTable("lexware_voucher_suggestions");
        builder.HasKey(s => s.LexwareId);
        builder.Property(s => s.LexwareId).HasMaxLength(100);
        builder.Property(s => s.VoucherType).HasMaxLength(30);
        builder.Property(s => s.LexwareContactId).HasMaxLength(100);
        builder.Property(s => s.Number).HasMaxLength(100);
        builder.Property(s => s.GrossAmount).HasPrecision(14, 2);
        builder.Property(s => s.Currency).HasMaxLength(3);
        builder.Property(s => s.Status).HasMaxLength(20);
        builder.Property(s => s.Reason).HasMaxLength(200);
    }
}

/// <summary>Offene Bauakte des Kunden mit den Angaben für den Vergleich.</summary>
public sealed record SuggestionBauakte(Guid Id, DateOnly From, VoucherRankingTarget Target);

/// <summary>Regeln der Belegvorschläge als reine Funktion.</summary>
public static class LexwareSuggestionRules
{
    public const string ReasonOnlyOpen = "Einzige offene Bauakte des Kunden";
    public const string ReasonChoose = "Mehrere offene Bauakten, bitte wählen";

    /// <summary>So lange vor Anlage der Bauakte darf der Beleg datiert sein (Angebot vor Auftrag).</summary>
    public const int DaysBefore = 90;

    /// <returns>Beste Bauakte (leer bei Gleichstand) und Grund; <c>null</c>: kein Vorschlag.</returns>
    public static (Guid? BauakteId, string Reason)? Suggest(LexwareVoucher voucher, IReadOnlyList<SuggestionBauakte> open)
    {
        if (voucher.Status is "draft" or "voided")
        {
            return null;
        }

        // Ältere Belege gehören zu früheren Baustellen und kommen nur in Frage, wenn mehr als der Kunde übereinstimmt.
        var ranked = open.Select(b => (Bauakte: b, Rank: LexwareVoucherRanking.Rank(b.Target, new VoucherRankingInput(voucher.ContactId, voucher.ContactName, voucher.Text))))
            .Where(r => r.Rank.Suggested || voucher.VoucherDate is not { } date || date >= r.Bauakte.From.AddDays(-DaysBefore))
            .OrderByDescending(r => r.Rank.Score).ToList();
        if (ranked.Count == 0)
        {
            return null;
        }

        var (best, rank) = ranked[0];
        if (ranked.Count > 1 && ranked[1].Rank.Score == rank.Score)
        {
            return (null, ReasonChoose);
        }

        // Dass der Kunde stimmt, gilt für jeden Vorschlag und ist kein eigener Grund.
        var reasons = rank.Reasons.Where(r => r is not (LexwareVoucherRanking.ReasonContact or LexwareVoucherRanking.ReasonCustomerName)).Take(2).ToList();
        if (open.Count == 1)
        {
            reasons.Add(ReasonOnlyOpen);
        }

        return (best.Id, reasons.Count > 0 ? string.Join(", ", reasons) : "Belegdatum passt zur Bauakte");
    }
}

/// <summary>Bauakte zur Auswahl im Belegvorschlag.</summary>
public sealed record LexwareSuggestionBauakte(Guid Id, string? Number, string Title, string? City);

/// <summary>Belegvorschlag: Beleg eines Kunden mit offener Bauakte, dessen Zuordnung nicht sicher ist.</summary>
/// <param name="SuggestedBauakteId">Am besten passende Bauakte; leer, wenn der Benutzer wählen muss.</param>
/// <param name="Bauakten">Offene Bauakten des Kunden.</param>
/// <param name="DismissedAt">Gesetzt, wenn der Vorschlag abgelehnt wurde.</param>
public sealed record LexwareVoucherSuggestionResponse(string LexwareId, string Type, string? Number, DateOnly? VoucherDate, decimal? GrossAmount, string Currency,
    string Status, string Url, Guid CustomerId, string CustomerName, Guid? SuggestedBauakteId, string? Reason, IReadOnlyList<LexwareSuggestionBauakte> Bauakten,
    DateTimeOffset? DismissedAt);

public sealed record LexwareSuggestionCount(int Count);

/// <summary>Endpunkte der Belegvorschläge. Bestätigt wird über „Beleg der Bauakte zuordnen“ (<c>AssignLexwareVoucher</c>).</summary>
internal static class LexwareSuggestionEndpoints
{
    public static void Map(IEndpointRouteBuilder api, string tag)
    {
        var group = api.MapGroup("/lexware/suggestions").WithTags(tag).RequireModule(AppModules.Lexware).AddEndpointFilter(LexwareEndpoints.GuardAsync)
            .RequirePermission(Permissions.LexwareSuggestions).RequirePermission(Permissions.InvoicesRead);
        group.MapGet("/", ListAsync).WithName("ListLexwareVoucherSuggestions")
            .WithSummary("Belegvorschläge: nicht sicher zuordenbare Belege von Kunden mit offener Bauakte (dismissed=true: abgelehnte; bauakteId: nur Kunde dieser Bauakte)");
        group.MapGet("/count", CountAsync).WithName("CountLexwareVoucherSuggestions").WithSummary("Zahl der offenen Belegvorschläge");
        group.MapPost("/check", CheckAsync).WithName("CheckLexwareVoucherSuggestions")
            .WithSummary("Belege jetzt prüfen: sichere zuordnen, unsichere vorschlagen (je Lauf begrenzt)")
            .ProducesProblem(StatusCodes.Status424FailedDependency).RequirePermission(Permissions.InvoicesAssign);
        group.MapPost("/{lexwareId}/dismiss", DismissAsync).WithName("DismissLexwareVoucherSuggestion")
            .WithSummary("Vorschlag ablehnen: Der Beleg wird nicht mehr vorgeschlagen und nicht automatisch zugeordnet")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.InvoicesAssign);
        group.MapPost("/{lexwareId}/restore", RestoreAsync).WithName("RestoreLexwareVoucherSuggestion")
            .WithSummary("Abgelehnten Vorschlag wieder zeigen")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.InvoicesAssign);
    }

    private static async Task<List<LexwareVoucherSuggestionResponse>> LoadAsync(LexwareService lexware, IBauakteAccess access, bool dismissed, Guid? bauakteId,
        CancellationToken cancellationToken)
    {
        var db = lexware.Db;
        var links = db.Set<LexwareVoucherLink>().AsNoTracking();
        var rows = await db.Set<LexwareVoucherSuggestion>().AsNoTracking()
            .Where(s => s.Offered && (s.DismissedAt != null) == dismissed && !links.Any(l => l.LexwareId == s.LexwareId))
            .Join(db.Set<LexwareContactLink>().AsNoTracking(), s => s.LexwareContactId, l => l.LexwareContactId, (s, l) => new { Row = s, l.ContactId })
            .Join(db.Set<Contact>().AsNoTracking(), x => x.ContactId, c => c.Id, (x, c) => new { x.Row, CustomerId = c.Id, c.Name })
            .OrderByDescending(x => x.Row.VoucherDate).ThenByDescending(x => x.Row.Number).ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var customers = rows.Select(r => r.CustomerId).Distinct().ToList();
        var bauakten = (await (await access.VisibleAsync(db.Set<Bauakte>().AsNoTracking(), cancellationToken))
                .Where(b => b.DeletedAt == null && b.CustomerId != null && customers.Contains(b.CustomerId.Value)
                    && b.Status != BauakteStatus.Completed && b.Status != BauakteStatus.Cancelled)
                .OrderByDescending(b => b.CreatedAt)
                .Select(b => new { CustomerId = b.CustomerId!.Value, Item = new LexwareSuggestionBauakte(b.Id, b.Number, b.Title, b.City) })
                .ToListAsync(cancellationToken))
            .ToLookup(b => b.CustomerId, b => b.Item);
        var settings = await lexware.SettingsAsync(cancellationToken);
        return rows.Select(r => (r, Open: bauakten[r.CustomerId].ToList()))
            .Where(x => x.Open.Count > 0 && (bauakteId is null || x.Open.Any(b => b.Id == bauakteId)))
            .Select(x => new LexwareVoucherSuggestionResponse(x.r.Row.LexwareId, x.r.Row.VoucherType, x.r.Row.Number, x.r.Row.VoucherDate, x.r.Row.GrossAmount,
                x.r.Row.Currency, lexware.DisplayStatus(x.r.Row.VoucherType, x.r.Row.Status, null),
                lexware.VoucherUrl(settings, x.r.Row.VoucherType, x.r.Row.LexwareId, x.r.Row.Status), x.r.CustomerId, x.r.Name,
                x.Open.Any(b => b.Id == x.r.Row.BauakteId) ? x.r.Row.BauakteId : null, x.r.Row.Reason, x.Open, x.r.Row.DismissedAt))
            .ToList();
    }

    private static async Task<Ok<List<LexwareVoucherSuggestionResponse>>> ListAsync(LexwareService lexware, IBauakteAccess access,
        CancellationToken cancellationToken, bool dismissed = false, Guid? bauakteId = null) =>
        TypedResults.Ok(await LoadAsync(lexware, access, dismissed, bauakteId, cancellationToken));

    private static async Task<Ok<LexwareSuggestionCount>> CountAsync(LexwareService lexware, IBauakteAccess access, CancellationToken cancellationToken) =>
        TypedResults.Ok(new LexwareSuggestionCount((await LoadAsync(lexware, access, false, null, cancellationToken)).Count));

    private static async Task<Results<Ok<AutoAssignRun>, ProblemHttpResult>> CheckAsync(LexwareAutoAssignService service, CancellationToken cancellationToken)
    {
        var run = await service.RunAsync(null, cancellationToken);
        return run.Error is null ? TypedResults.Ok(run)
            : TypedResults.Problem(statusCode: StatusCodes.Status424FailedDependency, title: "Lexware Office nicht erreichbar", detail: run.Error,
                extensions: new Dictionary<string, object?> { ["code"] = "LEXWARE_UNAVAILABLE" });
    }

    private static Task<Results<NoContent, ProblemHttpResult>> DismissAsync(string lexwareId, LexwareService lexware, IAuditLog audit, ICurrentUser user,
        CancellationToken cancellationToken) => DecideAsync(lexwareId, true, lexware, audit, user, cancellationToken);

    private static Task<Results<NoContent, ProblemHttpResult>> RestoreAsync(string lexwareId, LexwareService lexware, IAuditLog audit, ICurrentUser user,
        CancellationToken cancellationToken) => DecideAsync(lexwareId, false, lexware, audit, user, cancellationToken);

    private static async Task<Results<NoContent, ProblemHttpResult>> DecideAsync(string lexwareId, bool dismiss, LexwareService lexware, IAuditLog audit,
        ICurrentUser user, CancellationToken cancellationToken)
    {
        if (await lexware.Db.Set<LexwareVoucherSuggestion>().SingleOrDefaultAsync(s => s.LexwareId == lexwareId, cancellationToken) is not { } row)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Nicht gefunden", detail: "Diesen Vorschlag gibt es nicht mehr.",
                extensions: new Dictionary<string, object?> { ["code"] = "SUGGESTION_NOT_FOUND" });
        }

        if (row.DismissedAt is not null != dismiss)
        {
            row.DismissedAt = dismiss ? lexware.Clock.GetUtcNow() : null;
            row.DismissedByUserId = dismiss ? user.UserId : null;
            audit.Record(dismiss ? "lexware.suggestion_dismissed" : "lexware.suggestion_restored", user.UserId, "lexware", lexwareId,
                new Dictionary<string, string?> { ["kind"] = row.VoucherType, ["number"] = row.Number });
            await lexware.Db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }
}
