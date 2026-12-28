using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

public sealed record SaveInternalAreaRequest(
    [property: Required, MaxLength(InternalArea.MaxCodeLength)] string Code, [property: Required, MaxLength(60)] string Name,
    [property: MaxLength(7)] string? Color, bool IsActive = true, int SortOrder = 0);

/// <summary>Personen auf einen internen Bereich planen: je Tag ein Eintrag mit allen Personen.</summary>
/// <param name="Days">Tage (höchstens 31); der Client lässt Wochenenden und Feiertage nach Wunsch weg.</param>
/// <param name="StartTime">Leer = ganztägig.</param>
/// <param name="Ids">Optional je Tag eine vom Client erzeugte ID (gleiche Reihenfolge wie <paramref name="Days"/>), z. B. für Rückgängig.</param>
/// <param name="DryRun">Nur prüfen: Konflikte zeigen, nichts speichern.</param>
public sealed record PlanInternalRequest(
    Guid AreaId, [property: Required, MaxLength(50)] IReadOnlyList<Guid> UserIds, [property: Required, MaxLength(31)] IReadOnlyList<DateOnly> Days,
    TimeOnly? StartTime = null, TimeOnly? EndTime = null, [property: MaxLength(500)] string? Notes = null, bool DryRun = false,
    [property: MaxLength(31)] IReadOnlyList<Guid>? Ids = null);

/// <summary>Ergebnis einer Einplanung auf interne Bereiche: betroffene Einträge mit Konflikten.</summary>
public sealed record InternalPlanResult(IReadOnlyList<InternalAssignmentView> Items, IReadOnlyList<string> Warnings, bool DryRun);

/// <summary>Einen Eintrag anlegen oder vollständig ersetzen (Bearbeiten, Person herausnehmen, Rückgängig).</summary>
public sealed record SaveInternalAssignmentRequest(
    Guid AreaId, DateOnly Day, TimeOnly? StartTime, TimeOnly? EndTime, [property: Required, MaxLength(50)] IReadOnlyList<Guid> UserIds,
    [property: MaxLength(500)] string? Notes = null);

/// <summary>
/// Interne Planbereiche (Stammdaten, Recht <c>settings.manage</c>) und Einplanungen darauf (Recht <c>planning.manage</c>). Gelesen werden
/// beide mit <c>planning.read</c>; die Einträge stehen außerdem in <c>/planning/range</c>, <c>/cockpit</c>, <c>/day</c> und <c>/today</c>.
/// </summary>
internal static class InternalAreaEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var planning = api.MapGroup("/planning").WithTags("Planung").RequireModule(AppModules.Planning);
        planning.MapGet("/areas", ListAreasAsync).WithName("ListInternalAreas")
            .WithSummary("Interne Planbereiche (z. B. VERW Verwaltung), nach Reihenfolge; inaktive mit all=true")
            .RequirePermission(Permissions.PlanningRead);
        planning.MapPut("/areas/{id:guid}", SaveAreaAsync).WithName("SaveInternalArea")
            .WithSummary("Internen Planbereich anlegen oder ändern (Kürzel bis 6 Zeichen, eindeutig)")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.SettingsManage);
        planning.MapDelete("/areas/{id:guid}", DeleteAreaAsync).WithName("DeleteInternalArea")
            .WithSummary("Internen Planbereich löschen; mit Einplanungen nicht möglich (dann deaktivieren)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.SettingsManage);
        planning.MapGet("/internal", ListAsync).WithName("ListInternalAssignments")
            .WithSummary("Einplanungen auf interne Bereiche im Zeitraum (from, to, höchstens 62 Tage) mit Konflikten")
            .ProducesProblem(StatusCodes.Status400BadRequest).RequirePermission(Permissions.PlanningRead);
        planning.MapPost("/internal", PlanAsync).WithName("PlanInternal")
            .WithSummary("Personen auf einen internen Bereich planen (ein oder mehrere Tage, ganztägig oder von bis); ein Eintrag desselben Bereichs "
                + "mit gleicher Uhrzeit am Tag wird um die Personen ergänzt")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.PlanningManage);
        planning.MapPut("/internal/{id:guid}", SaveAsync).WithName("SaveInternalAssignment")
            .WithSummary("Einplanung auf einen internen Bereich anlegen oder ersetzen (z. B. Person herausnehmen, Uhrzeit ändern)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.PlanningManage);
        planning.MapDelete("/internal/{id:guid}", DeleteAsync).WithName("DeleteInternalAssignment")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.PlanningManage);
    }

    private static async Task<Ok<IReadOnlyList<InternalAreaView>>> ListAreasAsync(EstrichOneDbContext db, CancellationToken cancellationToken,
        [FromQuery] bool all = false)
    {
        var areas = await db.Set<InternalArea>().AsNoTracking().Where(a => all || a.IsActive).OrderBy(a => a.SortOrder).ThenBy(a => a.Code)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<InternalAreaView>>(areas.Select(InternalAreaView.Of).ToList());
    }

    private static async Task<Results<Ok<InternalAreaView>, ProblemHttpResult>> SaveAreaAsync(
        Guid id, SaveInternalAreaRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (await db.Set<InternalArea>().AnyAsync(a => a.Id != id && a.Code == code, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "Kürzel vergeben", $"Das Kürzel „{code}“ ist bereits vergeben.", "AREA_CODE_TAKEN");
        }

        var area = await db.Set<InternalArea>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (area is null)
        {
            area = InternalArea.Create(id);
            db.Add(area);
        }

        try
        {
            area.Update(code, request.Name, request.Color, request.IsActive, request.SortOrder);
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(InternalAreaView.Of(area));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAreaAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var area = await db.Set<InternalArea>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (area is null)
        {
            return Problem(StatusCodes.Status404NotFound, "Nicht gefunden", null, "NOT_FOUND");
        }

        if (await db.Set<InternalAssignment>().AnyAsync(a => a.AreaId == id, cancellationToken)
            || await db.Set<StandardPlanRule>().AnyAsync(r => r.AreaId == id, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "Bereich wird verwendet",
                "Auf diesen Bereich sind bereits Personen geplant oder ein Standard-Arbeitsplan verweist darauf. Bitte deaktivieren statt löschen.", "AREA_IN_USE");
        }

        db.Remove(area);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<IReadOnlyList<InternalAssignmentView>>, ProblemHttpResult>> ListAsync(
        PlanningService planning, CancellationToken cancellationToken, [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null)
    {
        if (from is not { } start || to is not { } end || end < start || end.DayNumber - start.DayNumber > 62)
        {
            return Problem(StatusCodes.Status400BadRequest, "Ungültiger Zeitraum", "Bitte from und to angeben (höchstens 62 Tage).", "INVALID_RANGE");
        }

        var range = await planning.RangeAsync(start, end, null, cancellationToken);
        return TypedResults.Ok(range.Internal ?? []);
    }

    private static async Task<Results<Ok<InternalPlanResult>, ProblemHttpResult>> PlanAsync(
        PlanInternalRequest request, EstrichOneDbContext db, PlanningService planning, CancellationToken cancellationToken)
    {
        var days = (request.Days ?? []).Distinct().Order().ToList();
        var userIds = (request.UserIds ?? []).Distinct().ToList();
        if (days.Count is 0 or > 31 || userIds.Count == 0)
        {
            return Validation("Bitte mindestens eine Person und einen bis 31 Tage wählen.");
        }

        if (request.Ids is { } ids && ids.Count != (request.Days ?? []).Count)
        {
            return Validation("Je Tag eine ID angeben oder keine.");
        }

        if (await db.Set<InternalArea>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AreaId, cancellationToken) is not { IsActive: true })
        {
            return Problem(StatusCodes.Status404NotFound, "Bereich nicht gefunden", "Den internen Bereich gibt es nicht oder er ist deaktiviert.", "AREA_NOT_FOUND");
        }

        if (await UnknownUsersAsync(db, userIds, cancellationToken))
        {
            return Validation("Unbekannte Mitarbeiter.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var touched = new List<Guid>();
        try
        {
            var existing = await db.Set<InternalAssignment>()
                .Where(a => a.AreaId == request.AreaId && days.Contains(a.Day) && a.StartTime == request.StartTime && a.EndTime == request.EndTime)
                .ToListAsync(cancellationToken);
            if (request.StartTime is not null)
            {
                // Neue Uhrzeit für schon eingeplante Personen: ersetzt die bisherige zur selben Zeit, statt einen zweiten Eintrag daneben zu legen.
                var span = (request.StartTime.Value, request.EndTime ?? TimeOnly.MaxValue);
                var others = (await db.Set<InternalAssignment>().Where(a => a.AreaId == request.AreaId && days.Contains(a.Day)).ToListAsync(cancellationToken))
                    .Where(a => !existing.Contains(a) && a.UserIds.Any(userIds.Contains) && PlanningService.SpansOverlap(a.Span(), span));
                foreach (var other in others)
                {
                    RemovePeople(db, other, userIds);
                }
            }

            foreach (var day in days)
            {
                var entry = existing.FirstOrDefault(a => a.Day == day);
                if (entry is null)
                {
                    var index = (request.Days ?? []).ToList().IndexOf(day);
                    var id = request.Ids is { } given ? given[index] : Guid.CreateVersion7();
                    if (await db.Set<InternalAssignment>().AnyAsync(a => a.Id == id, cancellationToken))
                    {
                        id = Guid.CreateVersion7();
                    }

                    entry = InternalAssignment.Create(id);
                    entry.Update(request.AreaId, day, request.StartTime, request.EndTime, userIds, request.Notes);
                    db.Add(entry);
                }
                else
                {
                    entry.Update(entry.AreaId, entry.Day, entry.StartTime, entry.EndTime, entry.UserIds.Concat(userIds).ToList(),
                        string.IsNullOrWhiteSpace(request.Notes) ? entry.Notes : request.Notes);
                }

                touched.Add(entry.Id);
            }

            await db.SaveChangesAsync(cancellationToken);
            var items = await ViewsAsync(planning, days, touched, cancellationToken);
            if (request.DryRun)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            else
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return TypedResults.Ok(new InternalPlanResult(items, items.SelectMany(i => i.Warnings).Distinct().ToList(), request.DryRun));
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Validation(exception.Message);
        }
    }

    /// <summary>Personen aus einem Eintrag nehmen; ohne weitere Personen entfällt er (ohne Speichern).</summary>
    internal static void RemovePeople(EstrichOneDbContext db, InternalAssignment entry, IReadOnlyCollection<Guid> userIds)
    {
        var rest = entry.UserIds.Where(id => !userIds.Contains(id)).ToList();
        if (rest.Count == 0)
        {
            db.Remove(entry);
        }
        else
        {
            entry.Update(entry.AreaId, entry.Day, entry.StartTime, entry.EndTime, rest, entry.Notes);
        }
    }

    private static async Task<Results<Ok<InternalAssignmentView>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveInternalAssignmentRequest request, EstrichOneDbContext db, PlanningService planning, CancellationToken cancellationToken)
    {
        if (!await db.Set<InternalArea>().AnyAsync(a => a.Id == request.AreaId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "Bereich nicht gefunden", null, "AREA_NOT_FOUND");
        }

        var userIds = (request.UserIds ?? []).Distinct().ToList();
        if (await UnknownUsersAsync(db, userIds, cancellationToken))
        {
            return Validation("Unbekannte Mitarbeiter.");
        }

        var entry = await db.Set<InternalAssignment>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        var created = entry is null;
        if (created && await StandardOfAsync(db, id, cancellationToken) is { } standard)
        {
            // Eintrag aus dem Standard-Arbeitsplan ändern: für diesen Tag gilt die Regel nicht mehr, der geänderte Eintrag wird gespeichert.
            await StandardPlanEndpoints.AddSkipAsync(db, standard.Rule.Id, standard.Day, cancellationToken);
        }

        entry ??= InternalAssignment.Create(id);
        try
        {
            entry.Update(request.AreaId, request.Day, request.StartTime, request.EndTime, userIds, request.Notes);
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }

        if (created)
        {
            db.Add(entry);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ViewsAsync(planning, [entry.Day], [entry.Id], cancellationToken)).Single());
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        // Gelesen und entfernt (nicht per ExecuteDelete), damit Kalender und Cockpit die Änderung live erhalten.
        var entry = await db.Set<InternalAssignment>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (entry is null)
        {
            // Eintrag aus dem Standard-Arbeitsplan: nur an diesem Tag herausnehmen (Ausnahme), die Regel bleibt.
            if (await StandardOfAsync(db, id, cancellationToken) is not { } standard)
            {
                return Problem(StatusCodes.Status404NotFound, "Nicht gefunden", null, "NOT_FOUND");
            }

            await StandardPlanEndpoints.AddSkipAsync(db, standard.Rule.Id, standard.Day, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return TypedResults.NoContent();
        }

        db.Remove(entry);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Regel und Tag, wenn die ID ein Eintrag des Standard-Arbeitsplans ist.</summary>
    private static async Task<(StandardPlanRule Rule, DateOnly Day)?> StandardOfAsync(EstrichOneDbContext db, Guid id, CancellationToken cancellationToken) =>
        StandardPlan.Resolve(id, await db.Set<StandardPlanRule>().AsNoTracking().ToListAsync(cancellationToken));

    private static async Task<bool> UnknownUsersAsync(EstrichOneDbContext db, List<Guid> userIds, CancellationToken cancellationToken) =>
        await db.Set<User>().CountAsync(u => userIds.Contains(u.Id) && !u.IsPortalUser, cancellationToken) != userIds.Count;

    private static async Task<List<InternalAssignmentView>> ViewsAsync(PlanningService planning, IReadOnlyList<DateOnly> days, IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken)
    {
        var range = await planning.RangeAsync(days.Min(), days.Max(), null, cancellationToken);
        return (range.Internal ?? []).Where(i => ids.Contains(i.Id)).ToList();
    }

    private static ProblemHttpResult Problem(int status, string title, string? detail, string code) =>
        TypedResults.Problem(statusCode: status, title: title, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static ProblemHttpResult Validation(string detail) =>
        Problem(StatusCodes.Status422UnprocessableEntity, "Ungültige Angaben", detail, "VALIDATION_FAILED");
}
