using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Plans;

public sealed record PlanSummaryDto(Guid FileId, int Shapes, DateTimeOffset UpdatedAt);

/// <param name="Version">0, solange noch nichts gespeichert ist.</param>
public sealed record PlanMarkupDto(Guid FileId, Guid BauakteId, PlanData Data, long Version, DateTimeOffset? UpdatedAt);

public sealed record SavePlanMarkupRequest([property: Range(0, long.MaxValue)] long Version, [property: Required] PlanData Data);

/// <summary>Digitale Baupläne: Messungen und Markierungen zu Dokumenten der Bauakte.</summary>
internal static class PlanEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/").WithTags("Baupläne").RequireModule(AppModules.Plans);
        group.MapGet("/bauakten/{id:guid}/plans", ListAsync).WithName("ListPlanMarkups").WithSummary("Dokumente der Bauakte mit Messungen")
            .ProducesProblem(404).RequirePermission(Permissions.DocumentsRead);
        group.MapGet("/plans/{fileId:guid}", GetAsync).WithName("GetPlanMarkup").WithSummary("Maßstab, Messungen und Markierungen eines Plans")
            .ProducesProblem(404).RequirePermission(Permissions.DocumentsRead);
        group.MapPut("/plans/{fileId:guid}", SaveAsync).WithName("SavePlanMarkup").WithSummary("Messungen und Markierungen speichern (mit Version)")
            .ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).ProducesValidationProblem()
            .RequirePermission(Permissions.DocumentsRead).RequirePermission(Permissions.PlansEdit);
    }

    private static ProblemHttpResult Problem(int status, string code, string title, string? detail = null) =>
        TypedResults.Problem(statusCode: status, title: title, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static ProblemHttpResult NotFound() => Problem(404, "NOT_FOUND", "Plan nicht gefunden.");

    private static ProblemHttpResult Conflict() =>
        Problem(409, "VERSION_CONFLICT", "Der Plan wurde inzwischen geändert.", "Bitte neu laden und die Messung noch einmal eintragen.");

    /// <summary>Bauakte des Dokuments, wenn der Benutzer sie sehen darf.</summary>
    private static async Task<Guid?> BauakteOfAsync(Guid fileId, IStoredFiles files, IBauakteAccess access, CancellationToken cancellationToken) =>
        (await files.FindAsync([fileId], cancellationToken)).GetValueOrDefault(fileId) is { IsStored: true, BauakteId: { } bauakte }
        && await access.CanReadAsync(bauakte, cancellationToken) ? bauakte : null;

    private static async Task<Results<Ok<List<PlanSummaryDto>>, ProblemHttpResult>> ListAsync(Guid id, IBauakteAccess access, EstrichOneDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return Problem(404, "NOT_FOUND", "Bauakte nicht gefunden.");
        }

        var markups = await db.Set<PlanMarkup>().AsNoTracking().Where(m => m.BauakteId == id).ToListAsync(cancellationToken);
        return TypedResults.Ok(markups.Where(m => m.Data.Shapes.Count > 0).Select(m => new PlanSummaryDto(m.FileId, m.Data.Shapes.Count, m.UpdatedAt)).ToList());
    }

    private static async Task<Results<Ok<PlanMarkupDto>, ProblemHttpResult>> GetAsync(Guid fileId, IStoredFiles files, IBauakteAccess access, EstrichOneDbContext db,
        CancellationToken cancellationToken)
    {
        if (await BauakteOfAsync(fileId, files, access, cancellationToken) is not { } bauakte)
        {
            return NotFound();
        }

        var markup = await db.Set<PlanMarkup>().AsNoTracking().SingleOrDefaultAsync(m => m.FileId == fileId, cancellationToken);
        return TypedResults.Ok(markup is null ? new PlanMarkupDto(fileId, bauakte, PlanData.Empty, 0, null) : ToDto(markup));
    }

    private static PlanMarkupDto ToDto(PlanMarkup markup) => new(markup.FileId, markup.BauakteId, markup.Data, markup.Version, markup.UpdatedAt);

    private static async Task<Results<Ok<PlanMarkupDto>, ProblemHttpResult>> SaveAsync(Guid fileId, SavePlanMarkupRequest request, IStoredFiles files, IBauakteAccess access,
        EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (await BauakteOfAsync(fileId, files, access, cancellationToken) is not { } bauakte)
        {
            return NotFound();
        }

        if (BauakteWriteProblems.For(await access.CheckWriteAsync(bauakte, cancellationToken)) is { } denied)
        {
            return denied;
        }

        if (PlanMarkup.Problem(request.Data) is { } invalid)
        {
            return Problem(422, "PLAN_INVALID", invalid);
        }

        var markup = await db.Set<PlanMarkup>().SingleOrDefaultAsync(m => m.FileId == fileId, cancellationToken);
        if ((markup?.Version ?? 0) != request.Version)
        {
            return Conflict();
        }

        if (markup is null)
        {
            // Im Verlauf steht nur der Beginn, nicht jeder Strich.
            markup = PlanMarkup.Create(fileId, bauakte);
            db.Add(markup);
            audit.Record("bauakte.plan_measured", user.UserId, "bauakte", bauakte.ToString(), new Dictionary<string, string?> { ["file"] = fileId.ToString() });
        }

        markup.Replace(request.Data, user.UserId);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict();
        }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Conflict();
        }

        return TypedResults.Ok(ToDto(markup));
    }
}
