using System.Text.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Termine offline in den Apps anlegen, ändern, löschen und beantworten (docs/sync-protokoll.md, Abschnitt Kalender).
/// Dieselben Regeln wie die REST-Endpunkte: die Operationen rufen deren Logik auf. <c>calendarEvent.save</c> trägt die
/// Felder von <c>PUT /calendar/events/{id}</c> samt <c>expectedVersion</c>; eine parallele Änderung im Büro führt zu
/// <c>VERSION_CONFLICT</c>, die App lädt den Termin dann neu.
/// </summary>
internal sealed class CalendarSync(CalendarService service, EstrichOneDbContext db, IBauakteAccess bauakten, CalendarNotifications notifications,
    IUserPermissions permissions, ISystemSettings settings, TimeProvider clock) : ISyncOperationHandler
{
    public IReadOnlyCollection<string> OperationTypes { get; } = ["calendarEvent.save", "calendarEvent.delete", "calendarEvent.respond"];

    public async Task<SyncOperationResult> ApplyAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var modules = (await settings.GetAsync(cancellationToken)).Modules;
        if (!modules.IsEnabled(AppModules.Calendar))
        {
            return SyncOperationResult.Rejected(op.OpId, "MODULE_DISABLED", "Der Kalender ist abgeschaltet.");
        }

        var granted = await permissions.GetAsync(cancellationToken);
        if (!granted.Contains(Permissions.CalendarRead) && !granted.Contains(Permissions.PlanningRead))
        {
            return SyncOperationResult.Rejected(op.OpId, "PERMISSION_DENIED", "Für diese Aktion fehlt die Berechtigung.");
        }

        switch (op.Type)
        {
            case "calendarEvent.save":
            {
                var request = Deserialize<SaveCalendarEventRequest>(op);
                var result = await CalendarEndpoints.SaveEventAsync(op.EntityId, request, service, db, bauakten, notifications, cancellationToken);
                return result.Result switch
                {
                    Ok<CalendarEventDetail> ok => new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: ok.Value!.Version,
                        Entity: SyncPayload.ToNode(ok.Value)),
                    ProblemHttpResult problem => Rejected(op, problem),
                    _ => SyncOperationResult.Rejected(op.OpId, "UNKNOWN", "Unbekanntes Ergebnis."),
                };
            }
            case "calendarEvent.delete":
            {
                var occurrence = SyncPayload.Read<string>(op.Payload, "occurrence");
                var scope = SyncPayload.Read<string>(op.Payload, "scope");
                var result = await CalendarEndpoints.DeleteEventAsync(op.EntityId, service, db, notifications, cancellationToken, occurrence, scope);
                return result.Result switch
                {
                    NoContent => new SyncOperationResult(op.OpId, SyncOperationStatus.Applied),
                    // Schon gelöscht (z. B. im Büro): Ziel erreicht.
                    ProblemHttpResult { StatusCode: StatusCodes.Status404NotFound } => new SyncOperationResult(op.OpId, SyncOperationStatus.Applied),
                    ProblemHttpResult problem => Rejected(op, problem),
                    _ => SyncOperationResult.Rejected(op.OpId, "UNKNOWN", "Unbekanntes Ergebnis."),
                };
            }
            default:
            {
                var request = Deserialize<RespondCalendarEventRequest>(op);
                var result = await CalendarEndpoints.RespondAsync(op.EntityId, request, service, db, notifications, clock, cancellationToken);
                return result.Result switch
                {
                    Ok<CalendarEventDetail> ok => new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: ok.Value!.Version,
                        Entity: SyncPayload.ToNode(ok.Value)),
                    ProblemHttpResult problem => Rejected(op, problem),
                    _ => SyncOperationResult.Rejected(op.OpId, "UNKNOWN", "Unbekanntes Ergebnis."),
                };
            }
        }
    }

    private static T Deserialize<T>(SyncOperation op)
    {
        try
        {
            return op.Payload.Deserialize<T>(SyncPayload.Json) ?? throw new SyncValidationException("Die Angaben zum Termin fehlen.");
        }
        catch (JsonException)
        {
            throw new SyncValidationException("Die Angaben zum Termin sind unvollständig oder ungültig.");
        }
    }

    private static SyncOperationResult Rejected(SyncOperation op, ProblemHttpResult problem)
    {
        var code = problem.ProblemDetails.Extensions.TryGetValue("code", out var value) && value?.ToString() is { Length: > 0 } c
            ? c
            : problem.StatusCode switch
            {
                StatusCodes.Status403Forbidden => "PERMISSION_DENIED",
                StatusCodes.Status404NotFound => "NOT_FOUND",
                StatusCodes.Status409Conflict => "VERSION_CONFLICT",
                _ => "VALIDATION_FAILED",
            };
        return SyncOperationResult.Rejected(op.OpId, code, problem.ProblemDetails.Detail ?? problem.ProblemDetails.Title ?? "Abgelehnt.");
    }
}
