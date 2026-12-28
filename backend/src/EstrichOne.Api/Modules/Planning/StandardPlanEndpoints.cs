using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Regel des Standard-Arbeitsplans anlegen oder ändern.</summary>
/// <param name="Weekdays">Bitmaske: Montag = 1, Dienstag = 2, Mittwoch = 4, Donnerstag = 8, Freitag = 16, Samstag = 32, Sonntag = 64.</param>
/// <param name="StartTime">Leer = ganztägig.</param>
/// <param name="ReplaceExisting">
/// Von Hand angelegte oder geänderte Einträge der Person in diesem Bereich ab heute durch die Regel ersetzen, damit die neuen Zeiten überall gelten.
/// </param>
/// <param name="ReplacesRuleId">Bisherige Regel, die diese ab <paramref name="ValidFrom"/> ablöst: Sie endet am Vortag, ihre Ausnahmen gehen über.</param>
public sealed record SaveStandardPlanRuleRequest(
    Guid UserId, Guid AreaId, [property: Range(1, 127)] int Weekdays, TimeOnly? StartTime = null, TimeOnly? EndTime = null, DateOnly? ValidFrom = null,
    DateOnly? ValidTo = null, [property: MaxLength(500)] string? Notes = null, bool ReplaceExisting = false,
    Guid? ReplacesRuleId = null);

/// <summary>Tag einer Regel (Ausnahme anlegen bzw. Regel ab diesem Tag beenden).</summary>
public sealed record StandardPlanDayRequest(DateOnly Day);

/// <summary>
/// Standard-Arbeitsplan: wiederkehrende Einplanung einer Person auf einen internen Bereich (z. B. montags und mittwochs 09:00 bis 15:00 Uhr
/// in VERW). Die Einträge erscheinen ohne Speichern in <c>/planning/range</c>, <c>/planning/internal</c>, Cockpit, Heute, Druckplänen und
/// Apps (Feld <c>standardRuleId</c>). Lesen mit <c>planning.read</c>, Pflegen mit <c>planning.manage</c>.
/// </summary>
internal static class StandardPlanEndpoints
{
    private static readonly string[] DayNames = ["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"];

    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/planning/standard").WithTags("Planung").RequireModule(AppModules.Planning);
        group.MapGet("", ListAsync).WithName("ListStandardPlanRules")
            .WithSummary("Regeln des Standard-Arbeitsplans (optional userId); beendete nur mit all=true")
            .RequirePermission(Permissions.PlanningRead);
        group.MapPut("/{id:guid}", SaveAsync).WithName("SaveStandardPlanRule")
            .WithSummary("Regel anlegen oder ändern: Person, Bereich, Wochentage, Uhrzeit (leer = ganztägig), gültig ab/bis")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.PlanningManage);
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteStandardPlanRule")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.PlanningManage);
        group.MapPost("/{id:guid}/skip", SkipAsync).WithName("SkipStandardPlanDay")
            .WithSummary("Ausnahme: an diesem Tag gilt die Regel nicht (Entplanen „Nur dieser Tag“)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.PlanningManage);
        group.MapDelete("/{id:guid}/skip/{day}", UnskipAsync).WithName("UnskipStandardPlanDay")
            .WithSummary("Ausnahme wieder entfernen (Rückgängig)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.PlanningManage);
        group.MapPost("/{id:guid}/end", EndAsync).WithName("EndStandardPlanRule")
            .WithSummary("Regel ab diesem Tag beenden (gilt bis zum Vortag)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.PlanningManage);
    }

    private static async Task<Ok<IReadOnlyList<StandardPlanRuleView>>> ListAsync(EstrichOneDbContext db, CancellationToken cancellationToken,
        [FromQuery] Guid? userId = null, [FromQuery] bool all = false)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var rules = await db.Set<StandardPlanRule>().AsNoTracking()
            .Where(r => (userId == null || r.UserId == userId) && (all || r.ValidTo == null || r.ValidTo >= today)).ToListAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<StandardPlanRuleView>>(await ViewsAsync(db, rules, cancellationToken));
    }

    internal static async Task<List<StandardPlanRuleView>> ViewsAsync(EstrichOneDbContext db, IReadOnlyCollection<StandardPlanRule> rules,
        CancellationToken cancellationToken)
    {
        var userIds = rules.Select(r => r.UserId).Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var areas = await db.Set<InternalArea>().AsNoTracking().ToDictionaryAsync(a => a.Id, cancellationToken);
        return rules.Select(r =>
            {
                var area = areas.GetValueOrDefault(r.AreaId);
                return new StandardPlanRuleView(r.Id, r.UserId, users.GetValueOrDefault(r.UserId) ?? "Unbekannt", r.AreaId, area?.Code ?? "INTERN",
                    area?.Name ?? "Interner Bereich", area?.Color, r.Weekdays, r.StartTime, r.EndTime, r.ValidFrom, r.ValidTo, r.Notes,
                    Summary(r, area?.Code), r.Version);
            })
            .OrderBy(v => v.UserName, StringComparer.CurrentCulture).ThenBy(v => v.StartTime ?? TimeOnly.MinValue).ToList();
    }

    /// <summary>Kurzform wie „Mo, Mi 09:00 bis 15:00 Uhr, VERW“.</summary>
    public static string Summary(StandardPlanRule rule, string? areaCode)
    {
        var days = Enumerable.Range(0, 7).Where(i => (rule.Weekdays & (1 << i)) != 0).ToList();
        var text = rule.Weekdays == 0b001_1111 ? "Mo bis Fr" : string.Join(", ", days.Select(i => DayNames[i]));
        var time = rule.StartTime is { } s ? rule.EndTime is { } e ? $"{s:HH\\:mm} bis {e:HH\\:mm} Uhr" : $"ab {s:HH\\:mm} Uhr" : "ganztags";
        return $"{text} {time}, {areaCode ?? "INTERN"}";
    }

    private static async Task<Results<Ok<StandardPlanRuleView>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveStandardPlanRuleRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (await db.Set<InternalArea>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AreaId, cancellationToken) is not { IsActive: true })
        {
            return Problem(StatusCodes.Status404NotFound, "Bereich nicht gefunden", "Den internen Bereich gibt es nicht oder er ist deaktiviert.", "AREA_NOT_FOUND");
        }

        if (!await db.Set<User>().AnyAsync(u => u.Id == request.UserId && !u.IsPortalUser, cancellationToken))
        {
            return Validation("Unbekannter Mitarbeiter.");
        }

        var rule = await db.Set<StandardPlanRule>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        var created = rule is null;
        if (rule is not null && rule.UserId != request.UserId)
        {
            return Validation("Die Person einer Regel lässt sich nicht ändern. Bitte eine neue Regel anlegen.");
        }

        rule ??= StandardPlanRule.Create(id, request.UserId);
        try
        {
            rule.Update(request.AreaId, request.Weekdays, request.StartTime, request.EndTime, request.ValidFrom, request.ValidTo, request.Notes);
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }

        if (created)
        {
            db.Add(rule);
        }

        if (request.ReplaceExisting)
        {
            await ReplaceEntriesAsync(db, rule, request.ReplacesRuleId, cancellationToken);
        }

        if (created && request.ReplacesRuleId is { } oldId && request.ValidFrom is { } start
            && await db.Set<StandardPlanRule>().SingleOrDefaultAsync(r => r.Id == oldId, cancellationToken) is { } old)
        {
            if (old.UserId == rule.UserId)
            {
                // Vom Nachverfolger lesen: Ausnahmen geänderter Tage sind oben schon entfernt.
                var skips = await db.Set<StandardPlanSkip>().Where(s => s.RuleId == oldId && s.Day >= start).ToListAsync(cancellationToken);
                db.AddRange(skips.Where(s => db.Entry(s).State != EntityState.Deleted).Select(s => StandardPlanSkip.Create(rule.Id, s.Day)));
            }

            old.EndBefore(start);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ViewsAsync(db, [rule], cancellationToken)).Single());
    }

    /// <summary>
    /// Eigene Einträge der Person ab heute an den Tagen der Regel entfernen: geänderte Tage dieser Regel (samt Ausnahme) und Einträge im selben
    /// Bereich zur selben Zeit. Bewusst entplante Tage bleiben frei.
    /// </summary>
    private static async Task ReplaceEntriesAsync(EstrichOneDbContext db, StandardPlanRule rule, Guid? replacedId, CancellationToken cancellationToken)
    {
        var from = DateOnly.FromDateTime(DateTime.Now);
        var span = rule.StartTime is { } s ? (s, rule.EndTime ?? TimeOnly.MaxValue) : (TimeOnly.MinValue, TimeOnly.MaxValue);
        var entries = await db.Set<InternalAssignment>().Where(a => a.Day >= from && a.AreaId == rule.AreaId).ToListAsync(cancellationToken);
        foreach (var entry in entries.Where(a => a.UserIds.Contains(rule.UserId) && rule.AppliesTo(a.Day)))
        {
            var own = entry.Id == StandardPlan.VirtualId(rule.Id, entry.Day) ? rule.Id
                : replacedId is { } old && entry.Id == StandardPlan.VirtualId(old, entry.Day) ? old : (Guid?)null;
            if (own is null && !PlanningService.SpansOverlap(entry.Span(), span))
            {
                continue;
            }

            InternalAreaEndpoints.RemovePeople(db, entry, [rule.UserId]);
            if (own is { } ruleId && await db.Set<StandardPlanSkip>().SingleOrDefaultAsync(x => x.RuleId == ruleId && x.Day == entry.Day, cancellationToken) is { } skip)
            {
                db.Remove(skip);
            }
        }
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var rule = await db.Set<StandardPlanRule>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rule is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Nicht gefunden", null, "NOT_FOUND");
        }

        db.Remove(rule);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SkipAsync(Guid id, StandardPlanDayRequest request, EstrichOneDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.Set<StandardPlanRule>().AnyAsync(r => r.Id == id, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "Nicht gefunden", null, "NOT_FOUND");
        }

        await AddSkipAsync(db, id, request.Day, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Ausnahme vormerken (ohne Speichern); vorhandene bleibt.</summary>
    internal static async Task AddSkipAsync(EstrichOneDbContext db, Guid ruleId, DateOnly day, CancellationToken cancellationToken)
    {
        if (!await db.Set<StandardPlanSkip>().AnyAsync(s => s.RuleId == ruleId && s.Day == day, cancellationToken))
        {
            db.Add(StandardPlanSkip.Create(ruleId, day));
        }
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UnskipAsync(Guid id, DateOnly day, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var skip = await db.Set<StandardPlanSkip>().SingleOrDefaultAsync(s => s.RuleId == id && s.Day == day, cancellationToken);
        if (skip is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Nicht gefunden", null, "NOT_FOUND");
        }

        db.Remove(skip);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<StandardPlanRuleView>, ProblemHttpResult>> EndAsync(Guid id, StandardPlanDayRequest request, EstrichOneDbContext db,
        CancellationToken cancellationToken)
    {
        var rule = await db.Set<StandardPlanRule>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rule is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Nicht gefunden", null, "NOT_FOUND");
        }

        rule.EndBefore(request.Day);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ViewsAsync(db, [rule], cancellationToken)).Single());
    }

    private static ProblemHttpResult Problem(int status, string title, string? detail, string code) =>
        TypedResults.Problem(statusCode: status, title: title, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static ProblemHttpResult Validation(string detail) =>
        Problem(StatusCodes.Status422UnprocessableEntity, "Ungültige Angaben", detail, "VALIDATION_FAILED");
}
