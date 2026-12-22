using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Measurements;

public sealed record MeasurementSummaryDto(Guid Id, int Number, string Title, DateOnly MeasuredOn, MeasurementBasis Basis, MeasurementStatus Status, decimal Net,
    decimal Volume, int AreaCount, string Rules, string? CreatedByName, DateTimeOffset UpdatedAt, Guid? FileId, long Version);

public sealed record MeasurementDto(Guid Id, Guid BauakteId, int Number, string Title, DateOnly MeasuredOn, MeasurementBasis Basis, MeasurementStatus Status,
    string? Note, MeasurementRules Rules, IReadOnlyList<MeasurementArea> Areas, MeasurementResult Result, DateTimeOffset? FinalizedAt, Guid? FileId, long Version);

/// <param name="FromRooms">Räume der Bauakte mit Fläche und Aufbau als Vorlage übernehmen.</param>
/// <param name="NormId">Abrechnungsregeln; ohne Angabe die neueste gültige Ausgabe der ATV DIN 18353.</param>
public sealed record CreateMeasurementRequest(Guid Id, [property: MaxLength(MeasurementSheet.MaxTitleLength)] string? Title, DateOnly? MeasuredOn,
    MeasurementBasis Basis = MeasurementBasis.Site, bool FromRooms = true, Guid? NormId = null);

public sealed record SaveMeasurementRequest(long Version, [property: Required, MaxLength(MeasurementSheet.MaxTitleLength)] string Title, DateOnly MeasuredOn,
    MeasurementBasis Basis, [property: MaxLength(MeasurementSheet.MaxNoteLength)] string? Note, Guid? NormId,
    [property: Required, MaxLength(MeasurementSheet.MaxAreas)] IReadOnlyList<MeasurementArea> Areas);

public sealed record NormEditionDto(Guid Id, string Standard, string Edition, string Title, NormStatus Status, string? Note, decimal? OpeningLimit,
    decimal? InterruptionLimit, bool BuiltIn, bool BillingBasis);

public sealed record SaveNormEditionRequest(
    [property: Required, MaxLength(NormEdition.MaxStandardLength)] string Standard,
    [property: Required, RegularExpression("^[0-9]{4}(-[0-9]{2})?$", ErrorMessage = "Die Ausgabe bitte als Jahr und Monat angeben, z. B. 2026-12.")] string Edition,
    [property: Required, MaxLength(NormEdition.MaxTitleLength)] string Title, NormStatus Status, [property: MaxLength(NormEdition.MaxNoteLength)] string? Note,
    [property: Range(0, 100)] decimal? OpeningLimit = null, [property: Range(0, 100)] decimal? InterruptionLimit = null);

/// <summary>Digitales Aufmaß je Bauakte und Normenverzeichnis.</summary>
internal static class MeasurementEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/").WithTags("Aufmaß").RequireModule(AppModules.Measurements);
        group.MapGet("/bauakten/{id:guid}/measurements", ListAsync).WithName("ListMeasurements").WithSummary("Aufmaße der Bauakte mit Summen")
            .ProducesProblem(404).RequirePermission(Permissions.MeasurementsRead);
        group.MapPost("/bauakten/{id:guid}/measurements", CreateAsync).WithName("CreateMeasurement").WithSummary("Aufmaß anlegen, wahlweise mit den Räumen der Bauakte")
            .ProducesProblem(404).ProducesProblem(422).ProducesValidationProblem().RequirePermission(Permissions.MeasurementsEdit).RequireBauakteWrite();
        group.MapGet("/measurements/{id:guid}", GetAsync).WithName("GetMeasurement").WithSummary("Aufmaß mit Ergebnis")
            .ProducesProblem(404).RequirePermission(Permissions.MeasurementsRead);
        group.MapPut("/measurements/{id:guid}", SaveAsync).WithName("SaveMeasurement").WithSummary("Aufmaß speichern (nur Entwurf, mit Version)")
            .ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).ProducesValidationProblem().RequirePermission(Permissions.MeasurementsEdit);
        group.MapDelete("/measurements/{id:guid}", DeleteAsync).WithName("DeleteMeasurement").WithSummary("Entwurf löschen")
            .ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).RequirePermission(Permissions.MeasurementsEdit);
        group.MapPost("/measurements/{id:guid}/finalize", FinalizeAsync).WithName("FinalizeMeasurement")
            .WithSummary("Abschließen: PDF in den Dokumenten der Bauakte ablegen und gegen Änderungen sperren")
            .ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).RequirePermission(Permissions.MeasurementsEdit);
        group.MapPost("/measurements/{id:guid}/reopen", ReopenAsync).WithName("ReopenMeasurement").WithSummary("Abgeschlossenes Aufmaß wieder bearbeiten")
            .ProducesProblem(403).ProducesProblem(404).RequirePermission(Permissions.MeasurementsEdit);
        group.MapPost("/measurements/{id:guid}/apply-rooms", ApplyRoomsAsync).WithName("ApplyMeasurementToRooms")
            .WithSummary("Flächen und Dicken in „Räume und Flächen“ übernehmen (neue Räume werden angelegt)")
            .ProducesProblem(403).ProducesProblem(404).ProducesProblem(422).RequirePermission(Permissions.MeasurementsEdit).RequirePermission(Permissions.BauaktenEdit);
        group.MapGet("/measurements/{id:guid}/sheet.pdf", PdfAsync).WithName("GetMeasurementPdf").WithSummary("Aufmaßblatt als PDF")
            .Produces(200, contentType: "application/pdf").ProducesProblem(404).RequirePermission(Permissions.MeasurementsRead);
        group.MapGet("/measurements/{id:guid}/sheet.xlsx", ExcelAsync).WithName("GetMeasurementExcel").WithSummary("Aufmaßblatt als Excel-Datei")
            .Produces(200, contentType: Xlsx).ProducesProblem(404).RequirePermission(Permissions.MeasurementsRead);

        group.MapGet("/norms", NormsAsync).WithName("ListNormEditions").WithSummary("Normenverzeichnis mit Ausgaben und Stand").RequirePermission(Permissions.MeasurementsRead);
        group.MapPost("/norms", CreateNormAsync).WithName("CreateNormEdition").WithSummary("Neue Ausgabe einer Norm aufnehmen")
            .ProducesProblem(409).ProducesValidationProblem().RequirePermission(Permissions.SettingsManage);
        group.MapPut("/norms/{id:guid}", UpdateNormAsync).WithName("UpdateNormEdition").WithSummary("Stand, Titel und Hinweis ändern (Grenzwerte nur bei eigenen Ausgaben)")
            .ProducesProblem(404).ProducesProblem(409).ProducesValidationProblem().RequirePermission(Permissions.SettingsManage);
    }

    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static ProblemHttpResult Problem(int status, string code, string title, string? detail = null) =>
        TypedResults.Problem(statusCode: status, title: title, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static ProblemHttpResult NotFound() => Problem(404, "MEASUREMENT_NOT_FOUND", "Das Aufmaß gibt es nicht oder es ist nicht sichtbar.");

    private static MeasurementDto ToDto(MeasurementSheet s) => new(s.Id, s.BauakteId, s.Number, s.Title, s.MeasuredOn, s.Basis, s.Status, s.Note, s.Rules, s.Areas,
        MeasurementCalculator.Calculate(s.Areas, s.Rules), s.FinalizedAt, s.FileId, s.Version);

    private static NormEditionDto ToDto(NormEdition n) => new(n.Id, n.Standard, n.Edition, n.Title, n.Status, n.Note, n.OpeningLimit, n.InterruptionLimit, n.BuiltIn, n.IsBillingBasis);

    /// <summary>Regeln der gewählten oder der neuesten gültigen Ausgabe; Entwürfe und zurückgezogene Ausgaben scheiden aus.</summary>
    private static async Task<(MeasurementRules? Rules, ProblemHttpResult? Problem)> RulesAsync(Guid? normId, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var norms = await db.Set<NormEdition>().AsNoTracking().Where(n => n.OpeningLimit != null && n.InterruptionLimit != null).ToListAsync(cancellationToken);
        var norm = normId is { } id ? norms.SingleOrDefault(n => n.Id == id)
            : norms.Where(n => n.IsBillingBasis).OrderByDescending(n => n.Edition, StringComparer.Ordinal).FirstOrDefault();
        return norm is { IsBillingBasis: true }
            ? (new MeasurementRules(norm.Id, norm.Standard, norm.Edition, norm.OpeningLimit!.Value, norm.InterruptionLimit!.Value), null)
            : (null, Problem(422, "NORM_NOT_USABLE", "Diese Ausgabe ist keine gültige Abrechnungsgrundlage.",
                "Nur gültige Ausgaben mit Abrechnungsregeln sind wählbar, keine Entwürfe."));
    }

    private static string? Invalid(IReadOnlyList<MeasurementArea> areas)
    {
        if (areas.Any(a => a is null || a.Lines is null || a.ThicknessPoints is null || a.Lines.Any(l => l is null || l.Expression is null)))
        {
            return "Das Aufmaß ist unvollständig übertragen worden.";
        }

        if (areas.Select(a => a.Id).Distinct().Count() != areas.Count)
        {
            return "Jede Fläche braucht eine eigene Kennung.";
        }

        if (areas.Any(a => string.IsNullOrWhiteSpace(a.Name) || a.Name.Length > 100))
        {
            return "Jede Fläche braucht einen Namen (höchstens 100 Zeichen).";
        }

        if (areas.Any(a => a.Floor?.Length > 50 || a.ScreedType?.Length > 100 || a.Note?.Length > 1_000))
        {
            return "Geschoss, Estrichart oder Bemerkung ist zu lang.";
        }

        if (areas.Any(a => a.ThicknessMillimeters is < 10 or > 300 || a.ThicknessPoints.Any(p => p is < 1 or > 500) || a.ThicknessPoints.Count > 200))
        {
            return "Solldicken müssen zwischen 10 und 300 mm liegen, gemessene Dicken zwischen 1 und 500 mm.";
        }

        return areas.Any(a => a.Lines.Count > MeasurementSheet.MaxLines || a.Lines.Any(l => l.Text?.Length > 200 || l.Expression.Length > Formula.MaxLength
            || l.Perimeter?.Length > Formula.MaxLength || Math.Abs(l.Count) > 100_000 || !Enum.IsDefined(l.Kind) || (l.Target is { } t && !Enum.IsDefined(t))))
            ? $"Höchstens {MeasurementSheet.MaxLines} Zeilen je Fläche, Bezeichnungen und Rechenansätze höchstens 200 Zeichen."
            : null;
    }

    private static async Task<Results<Ok<List<MeasurementSummaryDto>>, ProblemHttpResult>> ListAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return BauakteWriteProblems.NotFound();
        }

        var list = await db.Set<MeasurementSheet>().AsNoTracking().Where(s => s.BauakteId == id).OrderByDescending(s => s.Number).ToListAsync(cancellationToken);
        var users = list.Select(s => s.CreatedByUserId).Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => users.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        return TypedResults.Ok(list.Select(s =>
        {
            var result = MeasurementCalculator.Calculate(s.Areas, s.Rules);
            return new MeasurementSummaryDto(s.Id, s.Number, s.Title, s.MeasuredOn, s.Basis, s.Status, result.Net, result.Volume, s.Areas.Count,
                $"{s.Rules.Standard}:{s.Rules.Edition}", names.GetValueOrDefault(s.CreatedByUserId), s.UpdatedAt, s.FileId, s.Version);
        }).ToList());
    }

    private static async Task<Results<Created<MeasurementDto>, Ok<MeasurementDto>, ProblemHttpResult>> CreateAsync(
        Guid id, CreateMeasurementRequest request, IBauakteAccess access, IBauakteRooms rooms, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (await db.Set<MeasurementSheet>().IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(s => s.Id == request.Id, cancellationToken) is { } existing)
        {
            // Wiederholte Anfrage (z. B. nach Verbindungsabbruch): dasselbe Aufmaß, keine Dublette.
            return existing.BauakteId == id && existing.DeletedAt is null ? TypedResults.Ok(ToDto(existing)) : Problem(409, "ID_CONFLICT", "Diese Kennung ist bereits vergeben.");
        }

        var (rules, problem) = await RulesAsync(request.NormId, db, cancellationToken);
        if (rules is null)
        {
            return problem!;
        }

        var areas = request.FromRooms ? (await rooms.AreasAsync(id, cancellationToken)).Take(MeasurementSheet.MaxAreas).Select(r => new MeasurementArea(
            Guid.CreateVersion7(), r.Id, r.Floor, r.Name, r.ScreedType, r.ThicknessMillimeters, r.Heated, [],
            r.AreaSquareMeters is { } a and > 0 ? [new MeasurementLine(MeasurementKind.Area, null, 1, a.ToString("0.###", German))] : [])) : [];
        var number = (await db.Set<MeasurementSheet>().IgnoreQueryFilters().Where(s => s.BauakteId == id).MaxAsync(s => (int?)s.Number, cancellationToken) ?? 0) + 1;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);
        var sheet = MeasurementSheet.Create(request.Id == Guid.Empty ? Guid.CreateVersion7() : request.Id, id, number,
            string.IsNullOrWhiteSpace(request.Title) ? $"Aufmaß {number}" : request.Title, request.MeasuredOn ?? today, request.Basis, rules, areas, user.UserId);
        db.Add(sheet);
        Record(audit, "bauakte.measurement_created", sheet, user);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/v1/measurements/{sheet.Id}", ToDto(sheet));
    }

    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static void Record(IAuditLog audit, string action, MeasurementSheet sheet, ICurrentUser user) =>
        audit.Record(action, user.UserId, "bauakte", sheet.BauakteId.ToString(), new Dictionary<string, string?> { ["measurement"] = $"{sheet.Number}", ["title"] = sheet.Title });

    private static async Task<MeasurementSheet?> VisibleAsync(Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var sheet = await db.Set<MeasurementSheet>().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        return sheet is not null && await access.CanReadAsync(sheet.BauakteId, cancellationToken) ? sheet : null;
    }

    /// <summary>Zum Ändern laden: sichtbar und Schreibrecht an der Bauakte.</summary>
    private static async Task<(MeasurementSheet? Sheet, ProblemHttpResult? Problem)> WritableAsync(Guid id, IBauakteAccess access, EstrichOneDbContext db,
        CancellationToken cancellationToken)
    {
        if (await VisibleAsync(id, access, db, cancellationToken) is not { } sheet)
        {
            return (null, NotFound());
        }

        return BauakteWriteProblems.For(await access.CheckWriteAsync(sheet.BauakteId, cancellationToken)) is { } denied ? (null, denied) : (sheet, null);
    }

    private static async Task<Results<Ok<MeasurementDto>, ProblemHttpResult>> GetAsync(Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken) =>
        await VisibleAsync(id, access, db, cancellationToken) is { } sheet ? TypedResults.Ok(ToDto(sheet)) : NotFound();

    private static ProblemHttpResult Conflict() => Problem(409, "VERSION_CONFLICT", "Das Aufmaß wurde inzwischen geändert.", "Bitte neu laden und die Änderung noch einmal eingeben.");

    private static ProblemHttpResult Locked() => Problem(409, "MEASUREMENT_FINAL", "Das Aufmaß ist abgeschlossen.", "Zum Ändern bitte erst wieder öffnen.");

    private static async Task<Results<Ok<MeasurementDto>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveMeasurementRequest request, IBauakteAccess access, IBauakteRooms rooms, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var (sheet, denied) = await WritableAsync(id, access, db, cancellationToken);
        if (sheet is null)
        {
            return denied!;
        }

        if (sheet.Status == MeasurementStatus.Final)
        {
            return Locked();
        }

        if (sheet.Version != request.Version)
        {
            return Conflict();
        }

        if (Invalid(request.Areas) is { } invalid)
        {
            return Problem(422, "MEASUREMENT_INVALID", invalid);
        }

        var known = (await rooms.AreasAsync(sheet.BauakteId, cancellationToken)).Select(r => r.Id).ToHashSet();
        var rules = sheet.Rules;
        if (request.NormId is { } norm && norm != rules.NormId)
        {
            (var changed, denied) = await RulesAsync(norm, db, cancellationToken);
            if (changed is null)
            {
                return denied!;
            }

            rules = changed;
        }

        // Verknüpfungen zu gelöschten oder fremden Räumen entfallen.
        sheet.Update(request.Title, request.MeasuredOn, request.Basis, request.Note, rules,
            request.Areas.Select(a => a.RoomId is { } room && !known.Contains(room) ? a with { RoomId = null } : a));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict();
        }

        return TypedResults.Ok(ToDto(sheet));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, TimeProvider clock, CancellationToken cancellationToken)
    {
        var (sheet, denied) = await WritableAsync(id, access, db, cancellationToken);
        if (sheet is null)
        {
            return denied!;
        }

        if (sheet.Status == MeasurementStatus.Final)
        {
            return Locked();
        }

        sheet.Delete(clock.GetUtcNow());
        Record(audit, "bauakte.measurement_deleted", sheet, user);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MeasurementDto>, ProblemHttpResult>> FinalizeAsync(
        Guid id, IBauakteAccess access, IBauakteReportSource source, IPdfBranding branding, IGeneratedDocuments documents, EstrichOneDbContext db, ICurrentUser user,
        IAuditLog audit, TimeProvider clock, CancellationToken cancellationToken)
    {
        var (sheet, denied) = await WritableAsync(id, access, db, cancellationToken);
        if (sheet is null)
        {
            return denied!;
        }

        if (sheet.Status == MeasurementStatus.Final)
        {
            return TypedResults.Ok(ToDto(sheet));
        }

        var result = MeasurementCalculator.Calculate(sheet.Areas, sheet.Rules);
        if (sheet.Areas.Count == 0 || result.HasProblems)
        {
            return Problem(422, "MEASUREMENT_INCOMPLETE", "Das Aufmaß ist noch nicht vollständig.",
                sheet.Areas.Count == 0 ? "Es gibt noch keine Fläche." : "Bitte die markierten Zeilen und negative Flächen prüfen.");
        }

        if (await source.GetAsync(sheet.BauakteId, cancellationToken) is not { } info)
        {
            return NotFound();
        }

        var now = clock.GetUtcNow();
        sheet.Complete(Guid.Empty, user.UserId, now);
        var pdf = MeasurementOutput.Pdf(sheet, result, info, await branding.GetAsync(cancellationToken), now);
        var file = await documents.StoreAsync(sheet.BauakteId, user.UserId, FileName(sheet, info, "pdf"), pdf, "protocol", "Aufmaß", sheet.Title, cancellationToken);
        sheet.Complete(file, user.UserId, now);
        Record(audit, "bauakte.measurement_finalized", sheet, user);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(sheet));
    }

    private static async Task<Results<Ok<MeasurementDto>, ProblemHttpResult>> ReopenAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, CancellationToken cancellationToken)
    {
        var (sheet, denied) = await WritableAsync(id, access, db, cancellationToken);
        if (sheet is null)
        {
            return denied!;
        }

        if (sheet.Status == MeasurementStatus.Final)
        {
            sheet.Reopen();
            Record(audit, "bauakte.measurement_reopened", sheet, user);
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.Ok(ToDto(sheet));
    }

    private static async Task<Results<Ok<MeasurementDto>, ProblemHttpResult>> ApplyRoomsAsync(
        Guid id, IBauakteAccess access, IBauakteRooms rooms, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, CancellationToken cancellationToken)
    {
        var (sheet, denied) = await WritableAsync(id, access, db, cancellationToken);
        if (sheet is null)
        {
            return denied!;
        }

        var result = MeasurementCalculator.Calculate(sheet.Areas, sheet.Rules);
        if (result.HasProblems)
        {
            return Problem(422, "MEASUREMENT_INCOMPLETE", "Das Aufmaß ist noch nicht vollständig.", "Bitte die markierten Zeilen und negative Flächen prüfen.");
        }

        var linked = await rooms.ApplyAreasAsync(sheet.BauakteId, sheet.Areas.Zip(result.Areas).Select(p => new BauakteRoomUpdate(
            p.First.Id, p.First.RoomId, p.First.Name, p.First.Floor, p.Second.Net, p.First.ScreedType, p.First.ThicknessMillimeters, p.First.Heated)).ToList(), cancellationToken);
        sheet.LinkRooms(linked);
        Record(audit, "bauakte.measurement_applied", sheet, user);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(sheet));
    }

    private static string FileName(MeasurementSheet sheet, BauakteReportInfo info, string extension)
    {
        var name = $"Aufmaß {sheet.Number} {info.Number}".Trim();
        return string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' ? '-' : c)) + "." + extension;
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> PdfAsync(Guid id, IBauakteAccess access, IBauakteReportSource source, IPdfBranding branding,
        EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await VisibleAsync(id, access, db, cancellationToken) is not { } sheet || await source.GetAsync(sheet.BauakteId, cancellationToken) is not { } info)
        {
            return NotFound();
        }

        var pdf = MeasurementOutput.Pdf(sheet, MeasurementCalculator.Calculate(sheet.Areas, sheet.Rules), info, await branding.GetAsync(cancellationToken), clock.GetUtcNow());
        return TypedResults.File(pdf, "application/pdf", FileName(sheet, info, "pdf"));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> ExcelAsync(Guid id, IBauakteAccess access, IBauakteReportSource source, EstrichOneDbContext db,
        CancellationToken cancellationToken) =>
        await VisibleAsync(id, access, db, cancellationToken) is { } sheet && await source.GetAsync(sheet.BauakteId, cancellationToken) is { } info
            ? TypedResults.File(MeasurementOutput.Excel(sheet, MeasurementCalculator.Calculate(sheet.Areas, sheet.Rules), info), Xlsx, FileName(sheet, info, "xlsx"))
            : NotFound();

    private static async Task<Ok<List<NormEditionDto>>> NormsAsync(EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var list = await db.Set<NormEdition>().AsNoTracking().ToListAsync(cancellationToken);
        return TypedResults.Ok(list.OrderBy(n => n.Standard, StringComparer.Ordinal).ThenByDescending(n => n.Edition, StringComparer.Ordinal).Select(ToDto).ToList());
    }

    private static ProblemHttpResult Duplicate() => Problem(409, "NORM_EXISTS", "Diese Ausgabe ist mit diesem Stand schon im Verzeichnis.");

    private static async Task<Results<Created<NormEditionDto>, ProblemHttpResult>> CreateNormAsync(
        SaveNormEditionRequest request, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (request.OpeningLimit is null != request.InterruptionLimit is null)
        {
            return Problem(422, "NORM_LIMITS", "Bitte beide Grenzwerte angeben oder keinen.");
        }

        var (standard, edition) = (request.Standard.Trim(), request.Edition.Trim());
        if (await db.Set<NormEdition>().AnyAsync(n => n.Standard == standard && n.Edition == edition && n.Status == request.Status, cancellationToken))
        {
            return Duplicate();
        }

        var norm = NormEdition.Create(Guid.CreateVersion7(), standard, edition, request.Title, request.Status, request.Note, request.OpeningLimit, request.InterruptionLimit);
        db.Add(norm);
        audit.Record("norm.created", user.UserId, "norm", norm.Id.ToString(), new Dictionary<string, string?> { ["norm"] = $"{standard}:{edition}", ["status"] = $"{request.Status}" });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/v1/norms/{norm.Id}", ToDto(norm));
    }

    private static async Task<Results<Ok<NormEditionDto>, ProblemHttpResult>> UpdateNormAsync(
        Guid id, SaveNormEditionRequest request, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (await db.Set<NormEdition>().SingleOrDefaultAsync(n => n.Id == id, cancellationToken) is not { } norm)
        {
            return Problem(404, "NORM_NOT_FOUND", "Diese Ausgabe gibt es nicht.");
        }

        if (!norm.BuiltIn && request.OpeningLimit is null != request.InterruptionLimit is null)
        {
            return Problem(422, "NORM_LIMITS", "Bitte beide Grenzwerte angeben oder keinen.");
        }

        if (await db.Set<NormEdition>().AnyAsync(n => n.Id != id && n.Standard == norm.Standard && n.Edition == norm.Edition && n.Status == request.Status, cancellationToken))
        {
            return Duplicate();
        }

        norm.Update(request.Title, request.Status, request.Note);
        norm.ChangeLimits(request.OpeningLimit, request.InterruptionLimit);
        audit.Record("norm.updated", user.UserId, "norm", norm.Id.ToString(),
            new Dictionary<string, string?> { ["norm"] = $"{norm.Standard}:{norm.Edition}", ["status"] = $"{request.Status}" });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(norm));
    }
}
