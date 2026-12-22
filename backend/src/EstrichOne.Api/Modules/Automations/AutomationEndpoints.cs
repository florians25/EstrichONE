using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Automations;

public sealed record AutomationRuleDto(Guid Id, string Name, bool Enabled, AutomationTrigger Trigger, int? Days, IReadOnlyList<BauaktePhase> Phases, IReadOnlyList<AutomationAction> Actions,
    DateTimeOffset? ActiveSince, DateTimeOffset? LastRunAt, int Runs, int Failed);

public sealed record SaveAutomationRuleRequest([property: Required, MaxLength(100)] string Name, bool Enabled, AutomationTrigger Trigger, [property: Range(0, 365)] int? Days,
    IReadOnlyList<BauaktePhase>? Phases, [property: Required, MinLength(1), MaxLength(AutomationRule.MaxActions)] IReadOnlyList<AutomationAction> Actions);

public sealed record AutomationRunDto(Guid Id, Guid RuleId, string RuleName, Guid BauakteId, string Bauakte, DateTimeOffset At, AutomationOutcome Outcome, string Message);

public sealed record AutomationPreviewItem(Guid BauakteId, string Bauakte, DateTimeOffset At);

/// <param name="Period">Betrachteter Zeitraum in Worten.</param>
public sealed record AutomationPreview(string Period, int Total, IReadOnlyList<AutomationPreviewItem> Items);

public sealed record AutomationPlaceholder(string Key, string Description);

/// <param name="CustomerMailsAllowed">Automatische E-Mails aus Regeln sind unter System, E-Mail freigegeben.</param>
public sealed record AutomationOptions(IReadOnlyList<AutomationPlaceholder> Placeholders, bool CustomerMailsAllowed, IReadOnlyList<AutomationTarget> Users, IReadOnlyList<AutomationTarget> Roles);

/// <summary>Person oder Rolle zur Auswahl.</summary>
public sealed record AutomationTarget(Guid Id, string Name);

internal static class AutomationEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/automations").WithTags("Automatisierungen").RequireModule(AppModules.Automations).RequirePermission(Permissions.AutomationsManage);
        group.MapGet("/", ListAsync).WithName("ListAutomationRules").WithSummary("Regeln mit Anzahl der Ausführungen der letzten 30 Tage");
        group.MapGet("/options", OptionsAsync).WithName("GetAutomationOptions").WithSummary("Platzhalter und Freigabe für Kundenmails");
        group.MapPut("/{id:guid}", SaveAsync).WithName("SaveAutomationRule").WithSummary("Regel anlegen oder ändern").ProducesProblem(422).ProducesValidationProblem();
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteAutomationRule").WithSummary("Regel mit ihrem Laufprotokoll löschen");
        group.MapPost("/preview", PreviewAsync).WithName("PreviewAutomationRule").WithSummary("Probelauf: welche Bauakten die Regel treffen würde, ohne etwas auszuführen")
            .ProducesProblem(422).ProducesValidationProblem();
        group.MapGet("/runs", RunsAsync).WithName("ListAutomationRuns").WithSummary("Laufprotokoll, neueste zuerst (höchstens 200)");
    }

    private static ProblemHttpResult Invalid(string detail) => TypedResults.Problem(statusCode: 422, title: "Die Regel ist unvollständig.", detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = "AUTOMATION_INVALID" });

    private static AutomationRule Build(Guid id, SaveAutomationRuleRequest request, Guid userId, DateTimeOffset now)
    {
        var rule = new AutomationRule(id);
        rule.Update(request.Name, request.Enabled, request.Trigger, request.Days, request.Phases ?? [], request.Actions, userId, now);
        return rule;
    }

    internal static string? Validate(SaveAutomationRuleRequest request)
    {
        if (!Enum.IsDefined(request.Trigger) || request.Actions.Any(a => a is null || !Enum.IsDefined(a.Kind)) || (request.Phases ?? []).Any(p => !Enum.IsDefined(p)))
        {
            return "Auslöser, Status oder Aktion ist unbekannt.";
        }

        if (request.Trigger is AutomationTrigger.DaysBeforeStart or AutomationTrigger.DaysInStatus or AutomationTrigger.DaysWithoutChange && request.Days is null)
        {
            return "Bitte die Anzahl der Tage angeben.";
        }

        if (request.Trigger is AutomationTrigger.DaysInStatus or AutomationTrigger.DaysWithoutChange && request.Days < 1)
        {
            return "Bitte mindestens einen Tag angeben.";
        }

        foreach (var action in request.Actions)
        {
            if (action.Title?.Length > 200 || action.Text?.Length > 4_000 || action.DueInDays is < 0 or > 365)
            {
                return "Ein Text ist zu lang oder die Frist liegt nicht zwischen 0 und 365 Tagen.";
            }

            switch (action.Kind)
            {
                case AutomationActionKind.ChangeStatus when action.Phase is not { } phase || !Enum.IsDefined(phase) || BauaktePhases.IsClosed(phase):
                    return "Bitte einen Status wählen. Abschließen, Ablehnen und Stornieren bleiben eine Handlung im Büro.";
                case AutomationActionKind.CreateTask or AutomationActionKind.Notify or AutomationActionKind.MailCustomer when string.IsNullOrWhiteSpace(action.Title):
                    return "Bitte bei jeder Aktion Titel bzw. Betreff angeben.";
                case AutomationActionKind.MailCustomer when string.IsNullOrWhiteSpace(action.Text):
                    return "Bitte den Text der E-Mail angeben.";
                case AutomationActionKind.Notify when !action.ToResponsible && action.UserId is null && action.RoleId is null:
                    return "Bitte bei der Benachrichtigung einen Empfänger wählen.";
            }
        }

        return null;
    }

    private static async Task<Ok<List<AutomationRuleDto>>> ListAsync(EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow().AddDays(-30);
        var rules = await db.Set<AutomationRule>().AsNoTracking().OrderByDescending(r => r.Enabled).ThenBy(r => r.Name).ToListAsync(cancellationToken);
        var counts = await db.Set<AutomationRun>().AsNoTracking().Where(r => r.At >= since).GroupBy(r => r.RuleId)
            .Select(g => new { g.Key, Count = g.Count(), Failed = g.Count(r => r.Outcome == AutomationOutcome.Failed), Last = g.Max(r => r.At) }).ToDictionaryAsync(g => g.Key, cancellationToken);
        return TypedResults.Ok(rules.Select(r => ToDto(r, counts.GetValueOrDefault(r.Id) is { } c ? (c.Last, c.Count, c.Failed) : (null, 0, 0))).ToList());
    }

    private static AutomationRuleDto ToDto(AutomationRule r, (DateTimeOffset? Last, int Count, int Failed) runs) =>
        new(r.Id, r.Name, r.Enabled, r.Trigger, r.Days, r.Phases, r.Actions, r.ActiveSince, runs.Last, runs.Count, runs.Failed);

    private static async Task<Ok<AutomationOptions>> OptionsAsync(ICustomerMailSender mail, IRoleAssignments roles, EstrichOneDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(new AutomationOptions(AutomationEngine.Placeholders.Select(p => new AutomationPlaceholder(p.Key, p.Description)).ToList(),
            (await mail.GetAvailabilityAsync(cancellationToken)).CanSendAutomatic(AutomaticMailTypes.Automations),
            await db.Set<User>().AsNoTracking().Where(u => u.IsActive && !u.IsPortalUser).OrderBy(u => u.DisplayName).Select(u => new AutomationTarget(u.Id, u.DisplayName)).ToListAsync(cancellationToken),
            (await roles.GetRoleNamesAsync(cancellationToken)).Select(r => new AutomationTarget(r.Key, r.Value)).OrderBy(r => r.Name, StringComparer.CurrentCulture).ToList()));

    private static async Task<Results<Ok<AutomationRuleDto>, ProblemHttpResult>> SaveAsync(Guid id, SaveAutomationRuleRequest request, EstrichOneDbContext db, ICurrentUser currentUser,
        IAuditLog audit, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (Validate(request) is { } problem)
        {
            return Invalid(problem);
        }

        var rule = await db.Set<AutomationRule>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rule is null)
        {
            rule = Build(id, request, currentUser.UserId, clock.GetUtcNow());
            db.Add(rule);
        }
        else
        {
            rule.Update(request.Name, request.Enabled, request.Trigger, request.Days, request.Phases ?? [], request.Actions, currentUser.UserId, clock.GetUtcNow());
        }

        audit.Record("automation.saved", currentUser.UserId, "automation", id.ToString(), new Dictionary<string, string?> { ["name"] = rule.Name, ["enabled"] = rule.Enabled ? "true" : "false" });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(rule, (null, 0, 0)));
    }

    private static async Task<NoContent> DeleteAsync(Guid id, EstrichOneDbContext db, ICurrentUser currentUser, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (await db.Set<AutomationRule>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken) is { } rule)
        {
            db.Remove(rule);
            audit.Record("automation.deleted", currentUser.UserId, "automation", id.ToString(), new Dictionary<string, string?> { ["name"] = rule.Name });
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AutomationPreview>, ProblemHttpResult>> PreviewAsync(SaveAutomationRuleRequest request, EstrichOneDbContext db, AutomationEngine engine,
        ICurrentUser currentUser, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (Validate(request) is { } problem)
        {
            return Invalid(problem);
        }

        var now = clock.GetUtcNow();
        var rule = Build(Guid.CreateVersion7(), request, currentUser.UserId, now);
        var matches = await engine.FindAsync(rule, now.AddDays(-30), cancellationToken);
        var ids = matches.Select(m => m.BauakteId).Distinct().ToList();
        var names = await db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id)).Select(b => new { b.Id, Name = b.Number + " " + b.Title }).ToDictionaryAsync(b => b.Id, b => b.Name, cancellationToken);
        return TypedResults.Ok(new AutomationPreview(rule.Trigger == AutomationTrigger.DaysBeforeStart ? "heute" : "in den letzten 30 Tagen", matches.Count,
            matches.OrderByDescending(m => m.At).Take(20).Select(m => new AutomationPreviewItem(m.BauakteId, names.GetValueOrDefault(m.BauakteId, string.Empty).Trim(), m.At)).ToList()));
    }

    private static async Task<Ok<List<AutomationRunDto>>> RunsAsync(EstrichOneDbContext db, CancellationToken cancellationToken, Guid? ruleId = null) =>
        TypedResults.Ok(await db.Set<AutomationRun>().AsNoTracking().Where(r => ruleId == null || r.RuleId == ruleId).OrderByDescending(r => r.At).Take(200)
            .Select(r => new AutomationRunDto(r.Id, r.RuleId, db.Set<AutomationRule>().Where(x => x.Id == r.RuleId).Select(x => x.Name).FirstOrDefault() ?? string.Empty, r.BauakteId,
                db.Set<Bauakte>().Where(b => b.Id == r.BauakteId).Select(b => b.Number + " " + b.Title).FirstOrDefault() ?? string.Empty, r.At, r.Outcome, r.Message))
            .ToListAsync(cancellationToken));
}
