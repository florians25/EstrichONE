using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Planning.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Timesheets;

public sealed record CreateTimesheetRequest(Guid EmployeeId, [property: Range(2000, 2100)] int Year, [property: Range(1, 12)] int Month);

/// <summary>Stundenzettel für alle Mitarbeiter des Monats anlegen, die noch keinen haben.</summary>
public sealed record CreateMonthRequest([property: Range(2000, 2100)] int Year, [property: Range(1, 12)] int Month);

public sealed record CreateMonthResponse(int Created, IReadOnlyList<Guid> Ids);

public sealed record SaveTimesheetRequest(TimesheetHeader Header, [property: MaxLength(31)] IReadOnlyList<TimesheetDayInputDto> Days, long? Version = null);

/// <param name="Action">handOver, return, recall, close oder reopen.</param>
/// <param name="UserId">Nur bei handOver: Person der Akkordpflege (leer: alle mit dem Recht „Akkord pflegen“).</param>
/// <param name="Comment">Hinweis im Verlauf; beim Wiederöffnen Pflicht.</param>
public sealed record TimesheetWorkflowRequest([property: Required, MaxLength(20)] string Action, Guid? UserId = null, [property: MaxLength(1000)] string? Comment = null);

/// <summary>Mehrere Stundenzettel in einem Schritt (z. B. alle markierten an die Akkordpflege übergeben).</summary>
public sealed record TimesheetBulkWorkflowRequest([property: Required, MinLength(1), MaxLength(500)] IReadOnlyList<Guid> Ids,
    [property: Required, MaxLength(20)] string Action, Guid? UserId = null, [property: MaxLength(1000)] string? Comment = null);

public sealed record TimesheetBulkResult(int Done, IReadOnlyList<string> Problems);

public sealed record PieceworkUserOption(Guid Id, string Name);

public sealed record TimesheetSiteOption(Guid Id, string? Number, string Title, string? City, string Text);

public sealed record TimesheetRateView(Guid Id, Guid EmployeeId, string EmployeeName, DateOnly ValidFrom, decimal HourlyRate, decimal Supplement, string? Note,
    long Version);

public sealed record SaveTimesheetRateRequest(Guid EmployeeId, DateOnly ValidFrom, decimal HourlyRate, decimal Supplement = 0,
    [property: MaxLength(500)] string? Note = null, long? Version = null);

public sealed record TimesheetSettingsView(string? AdvisorName, string? AdvisorEmail, int DefaultBreakMinutes, bool MailConfigured);

public sealed record SaveTimesheetSettingsRequest([property: MaxLength(200)] string? AdvisorName, [property: MaxLength(320)] string? AdvisorEmail,
    int DefaultBreakMinutes = 30);

/// <param name="IncludeOpen">Auch nicht abgeschlossene Stundenzettel aufnehmen (als Entwurf gekennzeichnet).</param>
public sealed record SendToAdvisorRequest([property: Range(2000, 2100)] int Year, [property: Range(1, 12)] int Month, [property: MaxLength(2000)] string? Message = null,
    bool IncludeOpen = false);

public sealed record SendToAdvisorResponse(string To, int Timesheets, IReadOnlyList<string> Missing);

/// <summary>Eigener Stundenzettel (Apps und Web): Monat, Status und Summen.</summary>
public sealed record MyTimesheetItem(Guid Id, int Year, int Month, string MonthTitle, TimesheetStatus Status, string StatusText, decimal Hours, decimal Piece,
    decimal VacationDays, decimal SickDays, decimal VacationRemaining);

/// <summary>Stundenzettel (Modul „Stundenzettel“): Erfassung im Büro, Akkordpflege, Abschluss, PDF und Excel für den Steuerberater.</summary>
internal static class TimesheetEndpoints
{
    private static readonly string[] Office = [Permissions.TimesheetsEdit, Permissions.TimesheetsRelease];
    private static readonly string[] Anyone = [Permissions.TimesheetsEdit, Permissions.TimesheetsRelease, Permissions.TimesheetsPiecework];

    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/timesheets").WithTags("Stundenzettel").RequireModule(AppModules.Timesheets);
        group.MapGet("/", ListAsync).WithName("ListTimesheets")
            .WithSummary("Monatsübersicht: alle Mitarbeiter des Monats mit Status und Summen (Akkordpflege: nur übergebene Stundenzettel)")
            .ProducesProblem(StatusCodes.Status400BadRequest).RequireAnyPermission(Anyone);
        group.MapPost("/", CreateAsync).WithName("CreateTimesheet")
            .WithSummary("Stundenzettel für Mitarbeiter und Monat anlegen und vorbelegen (Feiertage, Abwesenheiten, Planung); vorhandenen zurückgeben")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.TimesheetsEdit);
        group.MapPost("/month", CreateMonthAsync).WithName("CreateTimesheetsForMonth")
            .WithSummary("Fehlende Stundenzettel des Monats für alle beschäftigten Mitarbeiter anlegen").RequirePermission(Permissions.TimesheetsEdit);
        group.MapGet("/mine", MineAsync).WithName("ListMyTimesheets")
            .WithSummary("Eigene Stundenzettel (Mitarbeiter zum Benutzerkonto), neueste zuerst").RequirePermission(Permissions.TimesheetsOwn);
        group.MapGet("/piecework-users", PieceworkUsersAsync).WithName("ListTimesheetPieceworkUsers")
            .WithSummary("Personen mit dem Recht „Akkord pflegen“ (Auswahl bei der Übergabe)").RequireAnyPermission(Office);
        group.MapGet("/sites", SitesAsync).WithName("ListTimesheetSites")
            .WithSummary("Bauakten zur Auswahl als Baustelle (Suche in Nummer, Titel und Ort; laufende zuerst)").RequireAnyPermission(Office);
        group.MapGet("/settings", GetSettingsAsync).WithName("GetTimesheetSettings").RequireAnyPermission(Office);
        group.MapPut("/settings", SaveSettingsAsync).WithName("SaveTimesheetSettings")
            .WithSummary("Steuerberater (Name, E-Mail) und vorgeschlagene Pause").ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.TimesheetsRelease);
        group.MapGet("/rates", RatesAsync).WithName("ListTimesheetRates").WithSummary("Stundenlöhne mit „gültig ab“ (optional je Mitarbeiter)")
            .RequirePermission(Permissions.TimesheetsEdit);
        group.MapPut("/rates/{id:guid}", SaveRateAsync).WithName("SaveTimesheetRate").WithSummary("Stundenlohn ab einem Stichtag anlegen oder ändern")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.TimesheetsEdit);
        group.MapDelete("/rates/{id:guid}", DeleteRateAsync).WithName("DeleteTimesheetRate").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.TimesheetsEdit);
        group.MapGet("/advisor.pdf", AdvisorPdfAsync).WithName("GetTimesheetAdvisorPdf")
            .WithSummary("Sammel-PDF für den Steuerberater: Übersicht und alle Stundenzettel des Monats mit Jahresurlaub, Krankentagen, Verpflegung und Lohnarten")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.TimesheetsRelease);
        group.MapGet("/advisor.xlsx", AdvisorExcelAsync).WithName("GetTimesheetAdvisorExcel")
            .WithSummary("Excel im Aufbau der Vorlage: ein Blatt je Mitarbeiter, mit Formeln")
            .Produces(StatusCodes.Status200OK, contentType: TimesheetExcel.ContentType).ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.TimesheetsRelease);
        group.MapPost("/advisor/send", SendToAdvisorAsync).WithName("SendTimesheetsToAdvisor")
            .WithSummary("Sammel-PDF per E-Mail an den Steuerberater (Adresse in den Einstellungen der Stundenzettel)")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.TimesheetsRelease);
        group.MapPost("/workflow", BulkWorkflowAsync).WithName("TimesheetBulkWorkflow")
            .WithSummary("Ablaufschritt für mehrere Stundenzettel (z. B. alle markierten zur Akkordpflege übergeben oder abschließen)").RequireAnyPermission(Anyone);
        group.MapGet("/{id:guid}", GetAsync).WithName("GetTimesheet").WithSummary("Stundenzettel mit Tagen, Summen, Lohnarten, Jahresübersicht und Verlauf")
            .ProducesProblem(StatusCodes.Status404NotFound).RequireAnyPermission([.. Anyone, Permissions.TimesheetsOwn]);
        group.MapPut("/{id:guid}", SaveAsync).WithName("SaveTimesheet")
            .WithSummary("Speichern (Büro: alles; Akkordpflege: nur Akkord, Anzahl Arbeiter, m² und Akkordsatz)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequireAnyPermission(Permissions.TimesheetsEdit, Permissions.TimesheetsPiecework);
        group.MapPost("/{id:guid}/refill", RefillAsync).WithName("RefillTimesheet")
            .WithSummary("Aktualisieren: leere Tage aus Feiertagen, Abwesenheiten und Planung füllen, aus Abwesenheiten übernommene Tage abgleichen").ProducesProblem(StatusCodes.Status403Forbidden)
            .RequirePermission(Permissions.TimesheetsEdit);
        group.MapPost("/{id:guid}/workflow", WorkflowAsync).WithName("TimesheetWorkflow")
            .WithSummary("Ablauf: zur Akkordpflege übergeben, zurückgeben, zurückholen, abschließen, wieder öffnen")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireAnyPermission(Anyone);
        group.MapGet("/{id:guid}/pdf", PdfAsync).WithName("GetTimesheetPdf").WithSummary("Stundenzettel als PDF (Querformat, Aufbau wie die Excel-Vorlage)")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf").ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAnyPermission([.. Anyone, Permissions.TimesheetsOwn]);
        group.MapGet("/{id:guid}/xlsx", ExcelAsync).WithName("GetTimesheetExcel").WithSummary("Stundenzettel als Excel im Aufbau der Vorlage (mit Formeln)")
            .Produces(StatusCodes.Status200OK, contentType: TimesheetExcel.ContentType).ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAnyPermission(Office);
    }

    private static ProblemHttpResult Problem(TimesheetException ex) => Problem(ex.Failure switch
    {
        TimesheetFailure.NotFound => StatusCodes.Status404NotFound,
        TimesheetFailure.Forbidden => StatusCodes.Status403Forbidden,
        TimesheetFailure.Conflict => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status422UnprocessableEntity,
    }, ex.Failure switch
    {
        TimesheetFailure.NotFound => "TIMESHEET_NOT_FOUND",
        TimesheetFailure.Forbidden => "TIMESHEET_LOCKED",
        TimesheetFailure.Conflict => "TIMESHEET_CONFLICT",
        _ => "VALIDATION_FAILED",
    }, ex.Message);

    private static ProblemHttpResult Problem(int status, string code, string? detail) => TypedResults.Problem(statusCode: status,
        title: status == StatusCodes.Status404NotFound ? "Nicht gefunden" : "Stundenzettel", detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = code });

    private static async Task<Results<Ok<IReadOnlyList<TimesheetListItem>>, ProblemHttpResult>> ListAsync(
        TimesheetService service, CancellationToken cancellationToken, [FromQuery] int? year = null, [FromQuery] int? month = null)
    {
        var y = year ?? service.Today.Year;
        var m = month ?? service.Today.Month;
        if (y is < 2000 or > 2100 || m is < 1 or > 12)
        {
            return Problem(StatusCodes.Status400BadRequest, "INVALID_MONTH", "Bitte einen gültigen Monat angeben.");
        }

        return TypedResults.Ok(await service.ListAsync(y, m, cancellationToken));
    }

    private static async Task<Results<Ok<TimesheetResponse>, ProblemHttpResult>> CreateAsync(
        CreateTimesheetRequest request, TimesheetService service, CancellationToken cancellationToken)
    {
        try
        {
            var sheet = await service.CreateAsync(request.EmployeeId, request.Year, request.Month, cancellationToken);
            return TypedResults.Ok((await service.ReportAsync(await service.LoadAsync(sheet.Id, cancellationToken), cancellationToken)).View);
        }
        catch (TimesheetException ex)
        {
            return Problem(ex);
        }
    }

    private static async Task<Ok<CreateMonthResponse>> CreateMonthAsync(CreateMonthRequest request, TimesheetService service, ITimesheetStaff staff,
        EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var first = new DateOnly(request.Year, request.Month, 1);
        var employees = await staff.EmployeesAsync(first, first.AddMonths(1).AddDays(-1), cancellationToken);
        var existing = await db.Set<Timesheet>().AsNoTracking().Where(t => t.Year == request.Year && t.Month == request.Month)
            .Select(t => t.EmployeeId).ToListAsync(cancellationToken);
        var ids = new List<Guid>();
        foreach (var employee in employees.Where(e => !existing.Contains(e.EmployeeId)))
        {
            ids.Add((await service.CreateAsync(employee.EmployeeId, request.Year, request.Month, cancellationToken)).Id);
        }

        return TypedResults.Ok(new CreateMonthResponse(ids.Count, ids));
    }

    private static async Task<Ok<IReadOnlyList<MyTimesheetItem>>> MineAsync(TimesheetService service, ITimesheetStaff staff, ICurrentUser currentUser,
        EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (await staff.EmployeeOfUserAsync(currentUser.UserId, cancellationToken) is not { } me)
        {
            return TypedResults.Ok<IReadOnlyList<MyTimesheetItem>>([]);
        }

        var ids = await db.Set<Timesheet>().AsNoTracking().Where(t => t.EmployeeId == me.EmployeeId).OrderByDescending(t => t.Year).ThenByDescending(t => t.Month)
            .Take(36).Select(t => t.Id).ToListAsync(cancellationToken);
        var result = new List<MyTimesheetItem>();
        foreach (var id in ids)
        {
            var view = (await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken)).View;
            result.Add(new MyTimesheetItem(view.Id, view.Year, view.Month, view.MonthTitle, view.Status, view.StatusText, view.Totals.Hours, view.Totals.Piece,
                view.Totals.VacationDays, view.Totals.SickDays, view.YearSummary.VacationRemaining));
        }

        return TypedResults.Ok<IReadOnlyList<MyTimesheetItem>>(result);
    }

    private static async Task<Ok<IReadOnlyList<PieceworkUserOption>>> PieceworkUsersAsync(TimesheetService service, CancellationToken cancellationToken) =>
        TypedResults.Ok<IReadOnlyList<PieceworkUserOption>>((await service.PieceworkUsersAsync(cancellationToken)).Select(u => new PieceworkUserOption(u.Id, u.Name)).ToList());

    private static async Task<Ok<IReadOnlyList<TimesheetSiteOption>>> SitesAsync(EstrichOneDbContext db, CancellationToken cancellationToken,
        [FromQuery] string? search = null, [FromQuery] int? limit = null)
    {
        var query = db.Set<Bauakte>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(b => EF.Functions.ILike(b.Title, pattern, "\\") || (b.Number != null && EF.Functions.ILike(b.Number, pattern, "\\"))
                || (b.City != null && EF.Functions.ILike(b.City, pattern, "\\")));
        }

        var rows = await query.OrderBy(b => b.Status == BauakteStatus.Completed || b.Status == BauakteStatus.Cancelled ? 1 : 0)
            .ThenByDescending(b => b.UpdatedAt).Take(Math.Clamp(limit ?? 50, 1, 200))
            .Select(b => new { b.Id, b.Number, b.Title, b.City }).ToListAsync(cancellationToken);
        return TypedResults.Ok<IReadOnlyList<TimesheetSiteOption>>(rows.Select(b => new TimesheetSiteOption(b.Id, b.Number, b.Title, b.City,
            string.IsNullOrEmpty(b.Number) ? b.Title : $"{b.Number} {b.Title}")).ToList());
    }

    private static async Task<Ok<TimesheetSettingsView>> GetSettingsAsync(TimesheetService service, IMailService mail, CancellationToken cancellationToken)
    {
        var settings = await service.SettingsAsync(cancellationToken);
        return TypedResults.Ok(new TimesheetSettingsView(settings.AdvisorName, settings.AdvisorEmail, settings.DefaultBreakMinutes,
            await mail.IsConfiguredAsync(cancellationToken)));
    }

    private static async Task<Results<Ok<TimesheetSettingsView>, ProblemHttpResult>> SaveSettingsAsync(SaveTimesheetSettingsRequest request,
        EstrichOneDbContext db, IMailService mail, CancellationToken cancellationToken)
    {
        var settings = await db.Set<TimesheetSettings>().SingleOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new TimesheetSettings();
            db.Add(settings);
        }

        try
        {
            settings.Update(request.AdvisorName, request.AdvisorEmail, request.DefaultBreakMinutes);
        }
        catch (ArgumentException ex)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new TimesheetSettingsView(settings.AdvisorName, settings.AdvisorEmail, settings.DefaultBreakMinutes,
            await mail.IsConfiguredAsync(cancellationToken)));
    }

    private static async Task<Ok<IReadOnlyList<TimesheetRateView>>> RatesAsync(EstrichOneDbContext db, ITimesheetStaff staff, CancellationToken cancellationToken,
        [FromQuery] Guid? employeeId = null)
    {
        var query = db.Set<TimesheetRate>().AsNoTracking();
        if (employeeId is { } id)
        {
            query = query.Where(r => r.EmployeeId == id);
        }

        var rates = await query.OrderBy(r => r.EmployeeId).ThenByDescending(r => r.ValidFrom).ToListAsync(cancellationToken);
        var names = new Dictionary<Guid, string>();
        foreach (var employee in rates.Select(r => r.EmployeeId).Distinct())
        {
            names[employee] = (await staff.EmployeeAsync(employee, cancellationToken))?.Name ?? "Unbekannt";
        }

        return TypedResults.Ok<IReadOnlyList<TimesheetRateView>>(rates.Select(r => new TimesheetRateView(r.Id, r.EmployeeId, names[r.EmployeeId], r.ValidFrom,
            r.HourlyRate, r.Supplement, r.Note, r.Version)).OrderBy(r => r.EmployeeName).ThenByDescending(r => r.ValidFrom).ToList());
    }

    private static async Task<Results<Ok<TimesheetRateView>, ProblemHttpResult>> SaveRateAsync(Guid id, SaveTimesheetRateRequest request,
        EstrichOneDbContext db, ITimesheetStaff staff, CancellationToken cancellationToken)
    {
        if (await staff.EmployeeAsync(request.EmployeeId, cancellationToken) is not { } employee)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Der Mitarbeiter existiert nicht.");
        }

        var rate = await db.Set<TimesheetRate>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rate is not null && request.Version is { } version && version != rate.Version)
        {
            return Problem(StatusCodes.Status409Conflict, "TIMESHEET_CONFLICT", "Der Stundenlohn wurde inzwischen geändert. Bitte neu laden.");
        }

        if (await db.Set<TimesheetRate>().AnyAsync(r => r.Id != id && r.EmployeeId == request.EmployeeId && r.ValidFrom == request.ValidFrom, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "TIMESHEET_RATE_EXISTS", "Für diesen Stichtag ist bereits ein Stundenlohn hinterlegt.");
        }

        if (rate is null)
        {
            rate = TimesheetRate.Create(id, request.EmployeeId);
            db.Add(rate);
        }
        else if (rate.EmployeeId != request.EmployeeId)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Der Mitarbeiter eines Stundenlohns lässt sich nicht ändern.");
        }

        try
        {
            rate.Update(request.ValidFrom, request.HourlyRate, request.Supplement, request.Note);
        }
        catch (ArgumentException ex)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new TimesheetRateView(rate.Id, rate.EmployeeId, employee.Name, rate.ValidFrom, rate.HourlyRate, rate.Supplement, rate.Note,
            rate.Version));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteRateAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var rate = await db.Set<TimesheetRate>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rate is null)
        {
            return Problem(StatusCodes.Status404NotFound, "TIMESHEET_RATE_NOT_FOUND", "Der Stundenlohn existiert nicht.");
        }

        db.Remove(rate);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<TimesheetResponse>, ProblemHttpResult>> GetAsync(Guid id, TimesheetService service, CancellationToken cancellationToken)
    {
        try
        {
            return TypedResults.Ok((await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken)).View);
        }
        catch (TimesheetException ex)
        {
            return Problem(ex);
        }
    }

    private static async Task<Results<Ok<TimesheetResponse>, ProblemHttpResult>> SaveAsync(Guid id, SaveTimesheetRequest request, TimesheetService service,
        CancellationToken cancellationToken)
    {
        try
        {
            var sheet = await service.LoadAsync(id, cancellationToken, tracking: true);
            await service.SaveAsync(sheet, request.Header, request.Days, request.Version, cancellationToken);
            return TypedResults.Ok((await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken)).View);
        }
        catch (TimesheetException ex)
        {
            return Problem(ex);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(StatusCodes.Status409Conflict, "TIMESHEET_CONFLICT", "Der Stundenzettel wurde inzwischen geändert. Bitte laden Sie ihn neu.");
        }
    }

    private static async Task<Results<Ok<TimesheetResponse>, ProblemHttpResult>> RefillAsync(Guid id, TimesheetService service, CancellationToken cancellationToken)
    {
        try
        {
            var sheet = await service.LoadAsync(id, cancellationToken, tracking: true);
            await service.RefillAsync(sheet, cancellationToken);
            return TypedResults.Ok((await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken)).View);
        }
        catch (TimesheetException ex)
        {
            return Problem(ex);
        }
    }

    private static async Task<Results<Ok<TimesheetResponse>, ProblemHttpResult>> WorkflowAsync(Guid id, TimesheetWorkflowRequest request,
        TimesheetService service, CancellationToken cancellationToken)
    {
        try
        {
            var sheet = await service.LoadAsync(id, cancellationToken, tracking: true);
            await service.WorkflowAsync(sheet, request.Action, request.UserId, request.Comment, cancellationToken);
            return TypedResults.Ok((await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken)).View);
        }
        catch (TimesheetException ex)
        {
            return Problem(ex);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(StatusCodes.Status409Conflict, "TIMESHEET_CONFLICT", "Der Stundenzettel wurde inzwischen geändert. Bitte laden Sie ihn neu.");
        }
    }

    private static async Task<Ok<TimesheetBulkResult>> BulkWorkflowAsync(TimesheetBulkWorkflowRequest request, IServiceScopeFactory scopes,
        CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        var done = 0;
        foreach (var id in request.Ids.Distinct())
        {
            // Je Stundenzettel ein eigener Kontext: ein Fehler bei einem hält die anderen nicht auf.
            await using var scope = scopes.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<TimesheetService>();
            try
            {
                var sheet = await service.LoadAsync(id, cancellationToken, tracking: true);
                await service.WorkflowAsync(sheet, request.Action, request.UserId, request.Comment, cancellationToken);
                done++;
            }
            catch (TimesheetException ex)
            {
                problems.Add(ex.Message);
            }
        }

        return TypedResults.Ok(new TimesheetBulkResult(done, problems.Distinct().ToList()));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> PdfAsync(Guid id, TimesheetService service, IPdfBranding branding,
        CancellationToken cancellationToken)
    {
        try
        {
            var report = await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken);
            var pdf = TimesheetPdf.Single(await branding.GetAsync(cancellationToken), report.View);
            return TypedResults.File(pdf, "application/pdf", FileName("Stundenzettel", report.View.Year, report.View.Month, report.View.EmployeeName, "pdf"));
        }
        catch (TimesheetException ex)
        {
            return Problem(ex);
        }
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> ExcelAsync(Guid id, TimesheetService service, CancellationToken cancellationToken)
    {
        try
        {
            var report = await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken);
            return TypedResults.File(TimesheetExcel.Build([report.View]), TimesheetExcel.ContentType,
                FileName("Stundenzettel", report.View.Year, report.View.Month, report.View.EmployeeName, "xlsx"));
        }
        catch (TimesheetException ex)
        {
            return Problem(ex);
        }
    }

    private static async Task<List<TimesheetResponse>> MonthReportsAsync(TimesheetService service, EstrichOneDbContext db, int year, int month, bool includeOpen,
        CancellationToken cancellationToken)
    {
        var ids = await db.Set<Timesheet>().AsNoTracking().Where(t => t.Year == year && t.Month == month && (includeOpen || t.Status == TimesheetStatus.Closed))
            .Select(t => t.Id).ToListAsync(cancellationToken);
        var result = new List<TimesheetResponse>();
        foreach (var id in ids)
        {
            result.Add((await service.ReportAsync(await service.LoadAsync(id, cancellationToken), cancellationToken)).View);
        }

        return result.OrderBy(r => r.EmployeeName, StringComparer.Create(TimesheetService.German, true)).ToList();
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> AdvisorPdfAsync(TimesheetService service, EstrichOneDbContext db,
        IPdfBranding branding, [FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken, [FromQuery] bool includeOpen = false)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12)
        {
            return Problem(StatusCodes.Status400BadRequest, "INVALID_MONTH", "Bitte einen gültigen Monat angeben.");
        }

        var reports = await MonthReportsAsync(service, db, year, month, includeOpen, cancellationToken);
        if (reports.Count == 0)
        {
            return Problem(StatusCodes.Status404NotFound, "TIMESHEET_NOT_FOUND",
                includeOpen ? "Für diesen Monat gibt es keine Stundenzettel." : "Für diesen Monat ist noch kein Stundenzettel abgeschlossen.");
        }

        var settings = await service.SettingsAsync(cancellationToken);
        var pdf = TimesheetPdf.Advisor(await branding.GetAsync(cancellationToken), year, month, reports, settings.AdvisorName);
        return TypedResults.File(pdf, "application/pdf", FileName("Lohnunterlagen", year, month, null, "pdf"));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> AdvisorExcelAsync(TimesheetService service, EstrichOneDbContext db,
        [FromQuery] int year, [FromQuery] int month, CancellationToken cancellationToken, [FromQuery] bool includeOpen = false)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12)
        {
            return Problem(StatusCodes.Status400BadRequest, "INVALID_MONTH", "Bitte einen gültigen Monat angeben.");
        }

        var reports = await MonthReportsAsync(service, db, year, month, includeOpen, cancellationToken);
        if (reports.Count == 0)
        {
            return Problem(StatusCodes.Status404NotFound, "TIMESHEET_NOT_FOUND", "Für diesen Monat gibt es keine passenden Stundenzettel.");
        }

        return TypedResults.File(TimesheetExcel.Build(reports), TimesheetExcel.ContentType, FileName("Stundenzettel", year, month, null, "xlsx"));
    }

    private static async Task<Results<Ok<SendToAdvisorResponse>, ProblemHttpResult>> SendToAdvisorAsync(SendToAdvisorRequest request, TimesheetService service,
        EstrichOneDbContext db, IPdfBranding branding, IMailService mail, ITimesheetStaff staff, TimeProvider clock, CancellationToken cancellationToken)
    {
        var settings = await service.SettingsAsync(cancellationToken);
        if (settings.AdvisorEmail is not { } to)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "TIMESHEET_ADVISOR_MISSING",
                "Bitte hinterlegen Sie zuerst die E-Mail-Adresse des Steuerberaters (Stundenzettel › Einstellungen).");
        }

        if (!await mail.IsConfiguredAsync(cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "MAIL_NOT_CONFIGURED",
                "Es ist kein E-Mail-Konto eingerichtet (Verwaltung › E-Mail). Laden Sie das PDF herunter und senden Sie es selbst.");
        }

        var reports = await MonthReportsAsync(service, db, request.Year, request.Month, request.IncludeOpen, cancellationToken);
        if (reports.Count == 0)
        {
            return Problem(StatusCodes.Status409Conflict, "TIMESHEET_NOT_FOUND", "Für diesen Monat ist noch kein Stundenzettel abgeschlossen.");
        }

        var first = new DateOnly(request.Year, request.Month, 1);
        var employees = await staff.EmployeesAsync(first, first.AddMonths(1).AddDays(-1), cancellationToken);
        var missing = employees.Where(e => reports.All(r => r.EmployeeId != e.EmployeeId)).Select(e => e.Name).ToList();
        var company = await branding.GetAsync(cancellationToken);
        var monthTitle = TimesheetService.MonthTitle(request.Year, request.Month);
        var pdf = TimesheetPdf.Advisor(company, request.Year, request.Month, reports, settings.AdvisorName);
        var body = $"Guten Tag{(settings.AdvisorName is { } name ? " " + name : string.Empty)},\n\n"
            + $"anbei erhalten Sie die Stundenzettel für {monthTitle} ({reports.Count} Mitarbeiter) mit Lohnarten, Jahresurlaub, Krankentagen und "
            + "Verpflegungsaufwand.\n\n"
            + (string.IsNullOrWhiteSpace(request.Message) ? string.Empty : request.Message.Trim() + "\n\n")
            + $"Mit freundlichen Grüßen\n{company.Name}";
        await mail.QueueAsync(new MailRequest(to, $"Stundenzettel {monthTitle}, {company.Name}", body, "timesheets", $"timesheets:{request.Year}-{request.Month:00}",
            [new MailAttachment(FileName("Lohnunterlagen", request.Year, request.Month, null, "pdf"), "application/pdf", pdf)]), cancellationToken);

        var ids = reports.Select(r => r.Id).ToList();
        var now = clock.GetUtcNow();
        foreach (var sheet in await db.Set<Timesheet>().Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken))
        {
            if (sheet.Status == TimesheetStatus.Closed)
            {
                sheet.SentToAdvisor(now);
            }

            await service.AddEventAsync(sheet.Id, "sent", $"An {to}", cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SendToAdvisorResponse(to, reports.Count, missing));
    }

    private static string FileName(string prefix, int year, int month, string? employee, string extension)
    {
        var name = employee is null ? string.Empty : "_" + new string(employee.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        return $"{prefix}_{year}-{month:00}{name}.{extension}";
    }
}
