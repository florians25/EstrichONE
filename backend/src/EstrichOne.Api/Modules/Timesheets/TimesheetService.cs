using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Planning.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>Ein Tag mit Rechenergebnis für Web, PDF und Excel.</summary>
/// <param name="AbsenceHint">Abwesenheit laut „Urlaub und Abwesenheit“ (Hinweis, wenn die Tagesart abweicht).</param>
/// <param name="PieceSuggestion">Akkordvorschlag aus m², Anzahl Arbeiter und Akkordsatz.</param>
/// <param name="FromAbsence">Tagesart aus „Urlaub und Abwesenheit“ übernommen (wird beim Aktualisieren abgeglichen).</param>
public sealed record TimesheetDayView(
    DateOnly Date, string Weekday, bool Weekend, string? HolidayName, TimeOnly? Start, TimeOnly? End, int? BreakMinutes, TimesheetDayKind Kind,
    decimal KindFraction, decimal? PieceAmount, int? Workers, decimal? Area, Guid? BauakteId, string? Site, bool Away, string? Note, int Minutes,
    decimal Hours, decimal Wage, decimal Supplement, decimal Total, decimal? PieceSuggestion, string? AbsenceHint, bool FromAbsence = false);

public sealed record TimesheetEventView(DateTimeOffset At, string UserName, string Action, string Text, string? Comment);

/// <summary>Was der angemeldete Benutzer mit dem Stundenzettel tun darf.</summary>
/// <param name="EditAll">Alle Spalten und Kopfwerte (Büro, Status In Bearbeitung oder Akkord gepflegt).</param>
/// <param name="EditPiecework">Nur Akkord, Anzahl Arbeiter, m² und Akkordsatz (Akkordpflege, Status Zur Akkordpflege).</param>
public sealed record TimesheetAbilities(bool EditAll, bool EditPiecework, bool HandOver, bool Return, bool Recall, bool Close, bool Reopen, bool Export);

/// <summary>Stundenzettel mit allen berechneten Werten (wie die Excel-Vorlage).</summary>
/// <param name="RateSource">Woher der Stundenlohn stammt, z. B. „Stundenlohn ab 01.01.2026“.</param>
public sealed record TimesheetResponse(
    Guid Id, Guid EmployeeId, string EmployeeName, string? PersonnelNumber, int Year, int Month, string MonthTitle, TimesheetStatus Status,
    string StatusText, decimal HourlyRateEffective, decimal SupplementEffective, string RateSource, decimal DailyHoursEffective, TimesheetHeader Header,
    IReadOnlyList<TimesheetDayView> Days, TimesheetTotals Totals, TimesheetWages Wages, TimesheetYearSummary YearSummary, string YearSource,
    Guid? PieceworkUserId, string? PieceworkUserName, DateTimeOffset? HandedOverAt, DateTimeOffset? ClosedAt, string? ClosedByName,
    DateTimeOffset? SentToAdvisorAt, IReadOnlyList<TimesheetEventView> History, TimesheetAbilities Can, long Version);

/// <summary>Zeile der Monatsübersicht: ein Mitarbeiter, mit oder ohne Stundenzettel.</summary>
public sealed record TimesheetListItem(
    Guid EmployeeId, string EmployeeName, string? PersonnelNumber, Guid? TimesheetId, TimesheetStatus? Status, string StatusText, decimal Hours,
    decimal Piece, decimal Gross, decimal VacationDays, decimal SickDays, string? PieceworkUserName, DateTimeOffset? UpdatedAt,
    DateTimeOffset? SentToAdvisorAt);

/// <summary>Speichern: Kopfwerte und alle Tage (Datum als Schlüssel).</summary>
public sealed record TimesheetDayInputDto(
    DateOnly Date, TimeOnly? Start, TimeOnly? End, int? BreakMinutes, TimesheetDayKind Kind, decimal? KindFraction, decimal? PieceAmount, int? Workers,
    decimal? Area, Guid? BauakteId, string? Site, bool Away, string? Note);

internal enum TimesheetFailure
{
    NotFound,
    Forbidden,
    Conflict,
    Validation,
}

internal sealed class TimesheetException(TimesheetFailure failure, string message) : Exception(message)
{
    public TimesheetFailure Failure { get; } = failure;
}

/// <summary>Alles, was PDF und Excel brauchen (ein Mitarbeiter, ein Monat).</summary>
internal sealed record TimesheetReport(
    Timesheet Sheet, StaffMember Employee, TimesheetResponse View);

/// <summary>Stundenzettel anlegen, vorbelegen, berechnen, speichern und durch den Ablauf führen.</summary>
internal sealed class TimesheetService(
    EstrichOneDbContext db, ICurrentUser currentUser, IUserPermissions permissions, IRoleAssignments roles, ITimesheetStaff staff,
    ISystemSettings systemSettings, INotifier notifier, TimeProvider clock)
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private IReadOnlySet<string>? _permissions;
    private ModuleSettings? _modules;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);

    public static string StatusText(TimesheetStatus? status) => status switch
    {
        TimesheetStatus.Draft => "In Bearbeitung",
        TimesheetStatus.Piecework => "Zur Akkordpflege übergeben",
        TimesheetStatus.PieceworkDone => "Akkord gepflegt",
        TimesheetStatus.Closed => "Abgeschlossen",
        _ => "Nicht angelegt",
    };

    public static string MonthTitle(int year, int month) => new DateOnly(year, month, 1).ToString("MMMM yyyy", German);

    public async Task<bool> HasAsync(string permission, CancellationToken cancellationToken) =>
        (_permissions ??= await permissions.GetAsync(cancellationToken)).Contains(permission);

    private async Task<ModuleSettings> ModulesAsync(CancellationToken cancellationToken) =>
        _modules ??= (await systemSettings.GetAsync(cancellationToken)).Modules;

    public async Task<TimesheetSettings> SettingsAsync(CancellationToken cancellationToken) =>
        await db.Set<TimesheetSettings>().SingleOrDefaultAsync(cancellationToken) ?? new TimesheetSettings();

    // ---- Lesen ---------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<TimesheetListItem>> ListAsync(int year, int month, CancellationToken cancellationToken)
    {
        var office = await HasAsync(Permissions.TimesheetsEdit, cancellationToken) || await HasAsync(Permissions.TimesheetsRelease, cancellationToken);
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var employees = await staff.EmployeesAsync(first, last, cancellationToken);
        var sheets = await db.Set<Timesheet>().AsNoTracking().Include(t => t.Days).Where(t => t.Year == year && t.Month == month).ToListAsync(cancellationToken);
        var byEmployee = sheets.ToDictionary(s => s.EmployeeId);

        // Mitarbeiter, die nicht mehr im Personalstamm stehen, aber einen Stundenzettel haben, bleiben sichtbar.
        var missing = sheets.Where(s => employees.All(e => e.EmployeeId != s.EmployeeId)).ToList();
        var all = employees.ToList();
        foreach (var sheet in missing)
        {
            if (await staff.EmployeeAsync(sheet.EmployeeId, cancellationToken) is { } member)
            {
                all.Add(member);
            }
        }

        var userIds = sheets.Select(s => s.PieceworkUserId).OfType<Guid>().Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var rates = await RatesAsync(all.Select(e => e.EmployeeId).ToList(), cancellationToken);
        var result = new List<TimesheetListItem>();
        foreach (var employee in all)
        {
            byEmployee.TryGetValue(employee.EmployeeId, out var sheet);
            if (!office && sheet?.Status is not (TimesheetStatus.Piecework or TimesheetStatus.PieceworkDone))
            {
                // Akkordpflege sieht nur die übergebenen bzw. von ihr zurückgegebenen Stundenzettel.
                continue;
            }

            if (sheet is null)
            {
                result.Add(new TimesheetListItem(employee.EmployeeId, employee.Name, employee.PersonnelNumber, null, null, StatusText(null), 0, 0, 0, 0, 0,
                    null, null, null));
                continue;
            }

            var (rate, supplement, _) = EffectiveRate(sheet, employee, rates);
            var totals = TimesheetCalculator.Totals(sheet.Days.OrderBy(d => d.Date).Select(d => d.Input).ToList(), rate, supplement);
            var wages = TimesheetCalculator.Wages(totals, WageInput(sheet, employee, rate, supplement));
            result.Add(new TimesheetListItem(employee.EmployeeId, employee.Name, employee.PersonnelNumber, sheet.Id, sheet.Status, StatusText(sheet.Status),
                totals.Hours, totals.Piece, wages.Gross, totals.VacationDays, totals.SickDays,
                sheet.PieceworkUserId is { } p ? users.GetValueOrDefault(p) : null, sheet.UpdatedAt, sheet.SentToAdvisorAt));
        }

        return result.OrderBy(r => r.EmployeeName, StringComparer.Create(German, true)).ToList();
    }

    public async Task<Timesheet> LoadAsync(Guid id, CancellationToken cancellationToken, bool tracking = false)
    {
        var query = db.Set<Timesheet>().Include(t => t.Days).AsQueryable();
        if (!tracking)
        {
            query = query.AsNoTracking();
        }

        var sheet = await query.SingleOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new TimesheetException(TimesheetFailure.NotFound, "Der Stundenzettel existiert nicht.");
        await EnsureVisibleAsync(sheet, cancellationToken);
        return sheet;
    }

    /// <summary>Büro sieht alle, die Akkordpflege übergebene, jeder den eigenen (Recht „eigene Stundenzettel“).</summary>
    private async Task EnsureVisibleAsync(Timesheet sheet, CancellationToken cancellationToken)
    {
        if (await HasAsync(Permissions.TimesheetsEdit, cancellationToken) || await HasAsync(Permissions.TimesheetsRelease, cancellationToken))
        {
            return;
        }

        if (await HasAsync(Permissions.TimesheetsPiecework, cancellationToken) && sheet.Status is TimesheetStatus.Piecework or TimesheetStatus.PieceworkDone)
        {
            return;
        }

        if (await HasAsync(Permissions.TimesheetsOwn, cancellationToken)
            && await staff.EmployeeOfUserAsync(currentUser.UserId, cancellationToken) is { } me && me.EmployeeId == sheet.EmployeeId)
        {
            return;
        }

        throw new TimesheetException(TimesheetFailure.NotFound, "Der Stundenzettel existiert nicht.");
    }

    public async Task<TimesheetReport> ReportAsync(Timesheet sheet, CancellationToken cancellationToken)
    {
        var employee = await staff.EmployeeAsync(sheet.EmployeeId, cancellationToken)
            ?? throw new TimesheetException(TimesheetFailure.NotFound, "Der Mitarbeiter existiert nicht mehr.");
        var rates = await RatesAsync([sheet.EmployeeId], cancellationToken);
        var (rate, supplement, rateSource) = EffectiveRate(sheet, employee, rates);
        var holidays = await staff.HolidaysAsync(sheet.FirstDay, sheet.LastDay, cancellationToken);
        var modules = await ModulesAsync(cancellationToken);
        var absences = modules.IsEnabled(AppModules.Absence)
            ? (await staff.AbsenceDaysAsync(sheet.EmployeeId, sheet.FirstDay, sheet.LastDay, cancellationToken)).ToDictionary(a => a.Day)
            : [];
        var dailyHours = DailyHours(sheet, employee);
        var days = sheet.Days.OrderBy(d => d.Date).Select(d =>
        {
            var result = TimesheetCalculator.Day(d.Input, rate, supplement);
            absences.TryGetValue(d.Date, out var absence);
            var hint = absence is not null && KindOf(absence.Category) != d.Kind
                ? $"Laut Abwesenheiten: {absence.TypeName}{(absence.Fraction < 1 ? " (halber Tag)" : string.Empty)}"
                : null;
            return new TimesheetDayView(d.Date, d.Date.ToString("ddd", German)[..2], d.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday,
                holidays.GetValueOrDefault(d.Date), d.Start, d.End, d.BreakMinutes, d.Kind, d.KindFraction, d.PieceAmount, d.Workers, d.Area, d.BauakteId,
                d.Site, d.Away, d.Note, result.Minutes, result.Hours, result.Wage, result.Supplement, result.Total,
                TimesheetCalculator.PieceSuggestion(d.Area, d.Workers, sheet.PieceRate), hint, d.FromAbsence);
        }).ToList();
        var totals = TimesheetCalculator.Totals(sheet.Days.OrderBy(d => d.Date).Select(d => d.Input).ToList(), rate, supplement);
        var wages = TimesheetCalculator.Wages(totals, WageInput(sheet, employee, rate, supplement));
        var (year, yearSource) = await YearAsync(sheet, employee, cancellationToken);

        var events = await db.Set<TimesheetEvent>().AsNoTracking().Where(e => e.TimesheetId == sheet.Id).OrderByDescending(e => e.At).ToListAsync(cancellationToken);
        var userIds = new[] { sheet.PieceworkUserId, sheet.ClosedByUserId }.OfType<Guid>().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var header = new TimesheetHeader(sheet.HourlyRate, sheet.Supplement, sheet.PieceRate, sheet.DailyHours, sheet.VacationEntitlement,
            sheet.VacationCarryOver, sheet.VacationHours, sheet.UnpaidDays, sheet.HolidayHours, sheet.SickPayHours, sheet.OtherPaidHours,
            sheet.BadWeatherHours, sheet.BadWeatherFactor, sheet.ChristmasBonus, sheet.AdvancePayment, sheet.Notes);
        var view = new TimesheetResponse(sheet.Id, sheet.EmployeeId, employee.Name, employee.PersonnelNumber, sheet.Year, sheet.Month,
            MonthTitle(sheet.Year, sheet.Month), sheet.Status, StatusText(sheet.Status), rate, supplement, rateSource, dailyHours, header, days, totals, wages,
            year, yearSource, sheet.PieceworkUserId, sheet.PieceworkUserId is { } p ? users.GetValueOrDefault(p) : null, sheet.HandedOverAt, sheet.ClosedAt,
            sheet.ClosedByUserId is { } c ? users.GetValueOrDefault(c) : null, sheet.SentToAdvisorAt,
            events.Select(e => new TimesheetEventView(e.At, e.UserName, e.Action, EventText(e.Action), e.Comment)).ToList(),
            await AbilitiesAsync(sheet, cancellationToken), sheet.Version);
        return new TimesheetReport(sheet, employee, view);
    }

    public static string EventText(string action) => action switch
    {
        "created" => "Angelegt",
        "saved" => "Gespeichert",
        "refilled" => "Aus Abwesenheiten und Planung aktualisiert",
        "handed_over" => "Zur Akkordpflege übergeben",
        "piecework_saved" => "Akkord gespeichert",
        "returned" => "Akkord gepflegt, zurück an das Büro",
        "recalled" => "Aus der Akkordpflege zurückgeholt",
        "closed" => "Abgeschlossen",
        "reopened" => "Wieder geöffnet",
        "sent" => "An den Steuerberater gesendet",
        _ => action,
    };

    public async Task<TimesheetAbilities> AbilitiesAsync(Timesheet sheet, CancellationToken cancellationToken)
    {
        var edit = await HasAsync(Permissions.TimesheetsEdit, cancellationToken);
        var piece = await HasAsync(Permissions.TimesheetsPiecework, cancellationToken);
        var release = await HasAsync(Permissions.TimesheetsRelease, cancellationToken);
        var s = sheet.Status;
        var office = s is TimesheetStatus.Draft or TimesheetStatus.PieceworkDone;
        return new TimesheetAbilities(
            EditAll: edit && office,
            EditPiecework: piece && s == TimesheetStatus.Piecework,
            HandOver: edit && office,
            Return: piece && s == TimesheetStatus.Piecework,
            Recall: edit && s == TimesheetStatus.Piecework,
            Close: release && office,
            Reopen: release && s == TimesheetStatus.Closed,
            Export: edit || release);
    }

    private async Task<Dictionary<Guid, List<TimesheetRate>>> RatesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken cancellationToken) =>
        (await db.Set<TimesheetRate>().AsNoTracking().Where(r => employeeIds.Contains(r.EmployeeId)).ToListAsync(cancellationToken))
        .GroupBy(r => r.EmployeeId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.ValidFrom).ToList());

    /// <summary>Stundenlohn: im Stundenzettel geändert, sonst der am Monatsersten gültige Stundenlohn, sonst der Stundensatz aus dem Personalstamm.</summary>
    internal static (decimal Rate, decimal Supplement, string Source) EffectiveRate(Timesheet sheet, StaffMember employee,
        IReadOnlyDictionary<Guid, List<TimesheetRate>> rates)
    {
        var valid = rates.GetValueOrDefault(sheet.EmployeeId)?.LastOrDefault(r => r.ValidFrom <= sheet.FirstDay);
        var baseRate = valid?.HourlyRate ?? employee.HourlyRate ?? 0;
        var baseSupplement = valid?.Supplement ?? 0;
        var source = sheet.Status == TimesheetStatus.Closed && sheet.HourlyRate is not null
            ? "Beim Abschluss festgeschrieben"
            : sheet.HourlyRate is not null
                ? "Im Stundenzettel geändert"
                : valid is not null
                    ? $"Stundenlohn ab {valid.ValidFrom:dd.MM.yyyy}"
                    : employee.HourlyRate is not null ? "Stundensatz aus dem Personalstamm" : "Kein Stundenlohn hinterlegt";
        return (sheet.HourlyRate ?? baseRate, sheet.Supplement ?? baseSupplement, source);
    }

    /// <summary>Stunden je Urlaubs-, Feiertags- und Krankheitstag: im Stundenzettel, sonst Wochenstunden ÷ Arbeitstage, sonst 8.</summary>
    internal static decimal DailyHours(Timesheet sheet, StaffMember employee)
    {
        if (sheet.DailyHours is { } manual)
        {
            return manual;
        }

        var workDays = Enumerable.Range(0, 7).Count(bit => (employee.WorkDaysMask & (1 << bit)) != 0);
        return employee.WeeklyHours is > 0 && workDays > 0 ? Math.Round(employee.WeeklyHours.Value / workDays, 2) : TimesheetCalculator.DefaultDailyHours;
    }

    private static TimesheetWageInput WageInput(Timesheet sheet, StaffMember employee, decimal rate, decimal supplement) => new(
        rate, supplement, DailyHours(sheet, employee), sheet.VacationHours, sheet.UnpaidDays, sheet.HolidayHours, sheet.SickPayHours, sheet.OtherPaidHours,
        sheet.BadWeatherHours, sheet.BadWeatherFactor, sheet.ChristmasBonus, sheet.AdvancePayment);

    /// <summary>
    /// Jahresübersicht bis zum Monatsende: Monate mit Stundenzettel zählen nach dessen Tagen, Monate ohne nach „Urlaub und
    /// Abwesenheit“ (falls eingeschaltet). Verpflegungstage nur aus Stundenzetteln.
    /// </summary>
    private async Task<(TimesheetYearSummary Summary, string Source)> YearAsync(Timesheet sheet, StaffMember employee, CancellationToken cancellationToken)
    {
        var year = sheet.Year;
        var absenceOn = (await ModulesAsync(cancellationToken)).IsEnabled(AppModules.Absence);
        var others = await db.Set<Timesheet>().AsNoTracking().Include(t => t.Days)
            .Where(t => t.EmployeeId == sheet.EmployeeId && t.Year == year && t.Month <= sheet.Month && t.Id != sheet.Id).ToListAsync(cancellationToken);
        var sheets = others.Append(sheet).ToDictionary(t => t.Month);
        var days = new List<TimesheetYearDay>();
        var meals = new int[12];
        var fromAbsences = false;
        for (var month = 1; month <= sheet.Month; month++)
        {
            if (sheets.TryGetValue(month, out var s))
            {
                days.AddRange(s.Days.Where(d => d.Kind is TimesheetDayKind.Vacation or TimesheetDayKind.Sick or TimesheetDayKind.SickCertified)
                    .Select(d => new TimesheetYearDay(d.Date, d.Kind != TimesheetDayKind.Vacation, d.KindFraction, d.Kind == TimesheetDayKind.SickCertified)));
                meals[month - 1] = s.Days.Count(d => d.Away);
            }
            else if (absenceOn)
            {
                var first = new DateOnly(year, month, 1);
                var absences = await staff.AbsenceDaysAsync(sheet.EmployeeId, first, first.AddMonths(1).AddDays(-1), cancellationToken);
                fromAbsences |= absences.Count > 0;
                days.AddRange(absences.Where(a => a.Category is StaffAbsenceCategory.Vacation or StaffAbsenceCategory.Sick or StaffAbsenceCategory.SickCertified)
                    .Select(a => new TimesheetYearDay(a.Day, a.Category != StaffAbsenceCategory.Vacation, a.Fraction,
                        a.Category == StaffAbsenceCategory.SickCertified)));
            }
        }

        decimal entitlement, carry;
        if (absenceOn && (sheet.VacationEntitlement is null || sheet.VacationCarryOver is null))
        {
            var account = await staff.VacationAccountAsync(sheet.EmployeeId, year, cancellationToken);
            entitlement = sheet.VacationEntitlement ?? account.Entitlement;
            carry = sheet.VacationCarryOver ?? account.CarryOver;
        }
        else
        {
            entitlement = sheet.VacationEntitlement ?? employee.VacationDaysPerYear;
            carry = sheet.VacationCarryOver ?? employee.VacationCarryOver;
        }

        var holidays = await staff.HolidaysAsync(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), cancellationToken);
        var summary = TimesheetCalculator.Year(year, entitlement, carry, days, d => employee.IsWorkDay(d) && !holidays.ContainsKey(d), meals);
        var source = fromAbsences
            ? "Urlaub und Krankheit aus den Stundenzetteln des Jahres, für Monate ohne Stundenzettel aus „Urlaub und Abwesenheit“."
            : "Urlaub und Krankheit aus den Stundenzetteln des Jahres.";
        return (summary, source);
    }

    // ---- Anlegen und Vorbelegen --------------------------------------------------------------------------------------

    public async Task<Timesheet> CreateAsync(Guid employeeId, int year, int month, CancellationToken cancellationToken)
    {
        if (!await HasAsync(Permissions.TimesheetsEdit, cancellationToken))
        {
            throw new TimesheetException(TimesheetFailure.Forbidden, "Sie dürfen keine Stundenzettel anlegen.");
        }

        var existing = await db.Set<Timesheet>().Include(t => t.Days)
            .SingleOrDefaultAsync(t => t.EmployeeId == employeeId && t.Year == year && t.Month == month, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var employee = await staff.EmployeeAsync(employeeId, cancellationToken)
            ?? throw new TimesheetException(TimesheetFailure.NotFound, "Der Mitarbeiter existiert nicht.");
        Timesheet sheet;
        try
        {
            sheet = Timesheet.Create(Guid.CreateVersion7(), employeeId, year, month);
        }
        catch (ArgumentException ex)
        {
            throw new TimesheetException(TimesheetFailure.Validation, ex.Message);
        }

        if (!employee.IsActiveIn(sheet.FirstDay, sheet.LastDay))
        {
            throw new TimesheetException(TimesheetFailure.Validation, $"{employee.Name} ist im {MonthTitle(year, month)} nicht beschäftigt.");
        }

        await PrefillAsync(sheet, employee, cancellationToken);
        db.Add(sheet);
        await AddEventAsync(sheet.Id, "created", null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return sheet;
    }

    /// <summary>
    /// Vorbelegung beim Anlegen und Aktualisieren. Leere Tage: Feiertage an Arbeitstagen, genehmigte Abwesenheiten (Urlaub,
    /// Krankheit, Krank mit AU, unbezahlt, sonstige; Kennzeichnung „aus Abwesenheiten“) und geplante Einsätze (Baustelle, Beginn
    /// und Ende, Pause bei mehr als sechs Stunden, Verpflegung bei mehr als acht Stunden). Tage mit der Kennzeichnung „aus
    /// Abwesenheiten“ werden an geänderte oder gelöschte Abwesenheiten angeglichen (nur die Tagesart). Alle übrigen Tage mit
    /// Eingaben, auch von Hand gesetzte Tagesarten, bleiben unverändert.
    /// </summary>
    public async Task<int> PrefillAsync(Timesheet sheet, StaffMember employee, CancellationToken cancellationToken)
    {
        var modules = await ModulesAsync(cancellationToken);
        var holidays = await staff.HolidaysAsync(sheet.FirstDay, sheet.LastDay, cancellationToken);
        var absenceOn = modules.IsEnabled(AppModules.Absence);
        var absences = absenceOn
            ? (await staff.AbsenceDaysAsync(sheet.EmployeeId, sheet.FirstDay, sheet.LastDay, cancellationToken)).ToDictionary(a => a.Day)
            : [];
        var planned = modules.IsEnabled(AppModules.Planning) && employee.UserId is { } userId
            ? (await staff.PlannedDaysAsync(userId, sheet.FirstDay, sheet.LastDay, cancellationToken)).GroupBy(p => p.Day).ToDictionary(g => g.Key, g => g.ToList())
            : [];
        var bauakteIds = planned.Values.SelectMany(p => p).Select(p => p.BauakteId).Distinct().ToList();
        var sites = await SiteNamesAsync(bauakteIds, cancellationToken);
        var settings = await SettingsAsync(cancellationToken);
        var changed = 0;
        foreach (var day in sheet.Days.OrderBy(d => d.Date))
        {
            absences.TryGetValue(day.Date, out var absence);
            // Ohne das Modul „Urlaub und Abwesenheit“ gibt es nichts abzugleichen; übernommene Tage bleiben dann, wie sie sind.
            if (day.FromAbsence && absenceOn)
            {
                if (absence is not null)
                {
                    var kind = KindOf(absence.Category);
                    if (kind != day.Kind || absence.Fraction != day.KindFraction)
                    {
                        day.ApplyAbsence(kind, absence.Fraction);
                        changed++;
                    }

                    continue;
                }

                day.ClearAbsence();
                changed++;
            }

            if (!day.IsEmpty)
            {
                continue;
            }

            if (holidays.ContainsKey(day.Date) && employee.IsWorkDay(day.Date))
            {
                day.ChangeKind(TimesheetDayKind.Holiday, 1);
                changed++;
                continue;
            }

            if (absence is not null)
            {
                day.ApplyAbsence(KindOf(absence.Category), absence.Fraction);
                changed++;
                if (absence.Fraction >= 1)
                {
                    continue;
                }
            }

            if (planned.TryGetValue(day.Date, out var assignments))
            {
                var first = assignments.First();
                var start = assignments.Select(a => a.Start).Where(t => t is not null).Min();
                var end = assignments.Select(a => a.End).Where(t => t is not null).Max();
                int? pause = start is { } s && end is { } e && (e - s).TotalHours > 6 ? settings.DefaultBreakMinutes : null;
                day.ChangeTimes(start, end, pause);
                var site = string.Join(", ", assignments.Select(a => a.BauakteId).Distinct().Select(id => sites.GetValueOrDefault(id)).OfType<string>());
                day.ChangeSite(first.BauakteId, site.Length > TimesheetDay.MaxSiteLength ? site[..TimesheetDay.MaxSiteLength] : site,
                    start is { } a && end is { } b && (b - a).TotalHours > 8, null);
                changed++;
            }
        }

        return changed;
    }

    internal static TimesheetDayKind KindOf(StaffAbsenceCategory category) => category switch
    {
        StaffAbsenceCategory.Vacation => TimesheetDayKind.Vacation,
        StaffAbsenceCategory.Sick => TimesheetDayKind.Sick,
        StaffAbsenceCategory.SickCertified => TimesheetDayKind.SickCertified,
        StaffAbsenceCategory.Unpaid => TimesheetDayKind.Unpaid,
        _ => TimesheetDayKind.OtherPaid,
    };

    public async Task<Dictionary<Guid, string>> SiteNamesAsync(IReadOnlyCollection<Guid> bauakteIds, CancellationToken cancellationToken) =>
        bauakteIds.Count == 0
            ? []
            : (await db.Set<Bauakte>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(b => bauakteIds.Contains(b.Id))
                .Select(b => new { b.Id, b.Number, b.Title }).ToListAsync(cancellationToken))
            .ToDictionary(b => b.Id, b => string.IsNullOrEmpty(b.Number) ? b.Title : $"{b.Number} {b.Title}");

    public async Task RefillAsync(Timesheet sheet, CancellationToken cancellationToken)
    {
        var abilities = await AbilitiesAsync(sheet, cancellationToken);
        if (!abilities.EditAll)
        {
            throw new TimesheetException(TimesheetFailure.Forbidden, "Der Stundenzettel kann in diesem Status nicht geändert werden.");
        }

        var employee = await staff.EmployeeAsync(sheet.EmployeeId, cancellationToken)
            ?? throw new TimesheetException(TimesheetFailure.NotFound, "Der Mitarbeiter existiert nicht mehr.");
        await PrefillAsync(sheet, employee, cancellationToken);
        sheet.Edited(currentUser.UserId, clock.GetUtcNow());
        await AddEventAsync(sheet.Id, "refilled", null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    // ---- Speichern ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// Speichern. Büro (Status In Bearbeitung oder Akkord gepflegt): alles. Akkordpflege (Status Zur Akkordpflege): nur Akkord,
    /// Anzahl Arbeiter, m² und Akkordsatz; weicht etwas anderes ab, wird nichts gespeichert.
    /// </summary>
    public async Task SaveAsync(Timesheet sheet, TimesheetHeader header, IReadOnlyList<TimesheetDayInputDto> days, long? version,
        CancellationToken cancellationToken)
    {
        if (version is { } v && v != sheet.Version)
        {
            throw new TimesheetException(TimesheetFailure.Conflict, "Der Stundenzettel wurde inzwischen geändert. Bitte laden Sie ihn neu.");
        }

        var can = await AbilitiesAsync(sheet, cancellationToken);
        if (!can.EditAll && !can.EditPiecework)
        {
            throw new TimesheetException(TimesheetFailure.Forbidden, sheet.Status switch
            {
                TimesheetStatus.Closed => "Der Stundenzettel ist abgeschlossen. Zum Ändern muss er wieder geöffnet werden.",
                TimesheetStatus.Piecework => "Der Stundenzettel ist in der Akkordpflege. Holen Sie ihn zurück, um ihn zu ändern.",
                _ => "Sie dürfen diesen Stundenzettel nicht ändern.",
            });
        }

        var byDate = days.GroupBy(d => d.Date).ToDictionary(g => g.Key, g => g.Last());
        if (byDate.Keys.Any(d => d < sheet.FirstDay || d > sheet.LastDay))
        {
            throw new TimesheetException(TimesheetFailure.Validation, "Ein Tag liegt außerhalb des Monats.");
        }

        var bauakteIds = byDate.Values.Select(d => d.BauakteId).OfType<Guid>().Distinct().ToList();
        var sites = await SiteNamesAsync(bauakteIds, cancellationToken);
        if (bauakteIds.Any(id => !sites.ContainsKey(id)))
        {
            throw new TimesheetException(TimesheetFailure.Validation, "Eine gewählte Bauakte existiert nicht.");
        }

        try
        {
            if (can.EditAll)
            {
                sheet.ChangeHeader(header);
                foreach (var day in sheet.Days)
                {
                    if (!byDate.TryGetValue(day.Date, out var input))
                    {
                        continue;
                    }

                    day.ChangeTimes(input.Start, input.End, input.BreakMinutes);
                    day.ChangeKind(input.Kind, input.Kind == TimesheetDayKind.None ? 1 : input.KindFraction ?? 1);
                    day.ChangePiecework(input.PieceAmount, input.Workers, input.Area);
                    var site = input.BauakteId is { } bauakte && string.IsNullOrWhiteSpace(input.Site) ? sites[bauakte] : input.Site;
                    day.ChangeSite(input.BauakteId, site, input.Away, input.Note);
                }

                sheet.Edited(currentUser.UserId, clock.GetUtcNow());
                await AddEventAsync(sheet.Id, "saved", null, cancellationToken, collapse: true);
            }
            else
            {
                EnsureOnlyPiecework(sheet, header, byDate);
                sheet.ChangePieceRate(header.PieceRate);
                foreach (var day in sheet.Days)
                {
                    if (byDate.TryGetValue(day.Date, out var input))
                    {
                        day.ChangePiecework(input.PieceAmount, input.Workers, input.Area);
                    }
                }

                sheet.Edited(currentUser.UserId, clock.GetUtcNow());
                await AddEventAsync(sheet.Id, "piecework_saved", null, cancellationToken, collapse: true);
            }
        }
        catch (ArgumentException ex)
        {
            throw new TimesheetException(TimesheetFailure.Validation, ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void EnsureOnlyPiecework(Timesheet sheet, TimesheetHeader header, Dictionary<DateOnly, TimesheetDayInputDto> days)
    {
        static bool Same(decimal? a, decimal? b) => a == b;
        var headerChanged = !Same(header.HourlyRate, sheet.HourlyRate) || !Same(header.Supplement, sheet.Supplement) || !Same(header.DailyHours, sheet.DailyHours)
            || !Same(header.VacationEntitlement, sheet.VacationEntitlement) || !Same(header.VacationCarryOver, sheet.VacationCarryOver)
            || !Same(header.VacationHours, sheet.VacationHours) || !Same(header.UnpaidDays, sheet.UnpaidDays) || !Same(header.HolidayHours, sheet.HolidayHours)
            || !Same(header.SickPayHours, sheet.SickPayHours) || !Same(header.OtherPaidHours, sheet.OtherPaidHours)
            || !Same(header.BadWeatherHours, sheet.BadWeatherHours) || !Same(header.BadWeatherFactor, sheet.BadWeatherFactor)
            || !Same(header.ChristmasBonus, sheet.ChristmasBonus) || !Same(header.AdvancePayment, sheet.AdvancePayment)
            || (TimesheetText.Optional(header.Notes, int.MaxValue) ?? string.Empty) != (sheet.Notes ?? string.Empty);
        var dayChanged = sheet.Days.Any(d => days.TryGetValue(d.Date, out var input) && (input.Start != d.Start || input.End != d.End
            || (input.BreakMinutes ?? 0) != (d.BreakMinutes ?? 0) || input.Kind != d.Kind
            || (input.Kind != TimesheetDayKind.None && (input.KindFraction ?? 1) != d.KindFraction) || input.BauakteId != d.BauakteId
            || (input.BauakteId is null && (TimesheetText.Optional(input.Site, int.MaxValue) ?? string.Empty) != (d.Site ?? string.Empty))
            || input.Away != d.Away || (TimesheetText.Optional(input.Note, int.MaxValue) ?? string.Empty) != (d.Note ?? string.Empty)));
        if (headerChanged || dayChanged)
        {
            throw new TimesheetException(TimesheetFailure.Forbidden,
                "In der Akkordpflege dürfen nur die Spalten Akkord, Anzahl Arbeiter und m² sowie der Akkordsatz geändert werden.");
        }
    }

    // ---- Ablauf ------------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<(Guid Id, string Name)>> PieceworkUsersAsync(CancellationToken cancellationToken)
    {
        var ids = await roles.GetUserIdsWithPermissionAsync(Permissions.TimesheetsPiecework, cancellationToken);
        return (await db.Set<User>().AsNoTracking().Where(u => ids.Contains(u.Id) && u.IsActive).OrderBy(u => u.DisplayName)
            .Select(u => new { u.Id, u.DisplayName }).ToListAsync(cancellationToken)).Select(u => (u.Id, u.DisplayName)).ToList();
    }

    /// <summary>Ablaufschritt: handOver, return, recall, close, reopen.</summary>
    public async Task WorkflowAsync(Timesheet sheet, string action, Guid? pieceworkUserId, string? comment, CancellationToken cancellationToken)
    {
        var can = await AbilitiesAsync(sheet, cancellationToken);
        var now = clock.GetUtcNow();
        var employee = await staff.EmployeeAsync(sheet.EmployeeId, cancellationToken);
        var label = $"{employee?.Name ?? "Mitarbeiter"}, {MonthTitle(sheet.Year, sheet.Month)}";
        try
        {
            switch (action)
            {
                case "handOver":
                    Require(can.HandOver, sheet);
                    var candidates = await PieceworkUsersAsync(cancellationToken);
                    if (candidates.Count == 0)
                    {
                        throw new TimesheetException(TimesheetFailure.Validation,
                            "Niemand hat das Recht „Akkord pflegen“. Bitte weisen Sie einer Person die Rolle „Akkordpflege“ zu (Verwaltung › Benutzer).");
                    }

                    if (pieceworkUserId is { } target && candidates.All(c => c.Id != target))
                    {
                        throw new TimesheetException(TimesheetFailure.Validation, "Die gewählte Person darf den Akkord nicht pflegen.");
                    }

                    sheet.HandOver(pieceworkUserId, currentUser.UserId, now);
                    await AddEventAsync(sheet.Id, "handed_over", Comment(comment, pieceworkUserId, candidates), cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                    await notifier.NotifyAsync(pieceworkUserId is { } one ? [one] : candidates.Select(c => c.Id),
                        new NotificationRequest(NotificationCategory.Work, "Stundenzettel zur Akkordpflege", label, $"/stundenzettel/{sheet.Id}", "timesheet",
                            sheet.Id, Event: NotificationEvents.TimesheetHandedOver), cancellationToken);
                    return;
                case "return":
                    Require(can.Return, sheet);
                    sheet.ReturnFromPiecework();
                    await AddEventAsync(sheet.Id, "returned", comment, cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                    var office = sheet.HandedOverByUserId is { } by ? [by] : await roles.GetUserIdsWithPermissionAsync(Permissions.TimesheetsEdit, cancellationToken);
                    await notifier.NotifyAsync(office, new NotificationRequest(NotificationCategory.Work, "Akkord gepflegt", label, $"/stundenzettel/{sheet.Id}",
                        "timesheet", sheet.Id, Event: NotificationEvents.TimesheetReturned), cancellationToken);
                    return;
                case "recall":
                    Require(can.Recall, sheet);
                    sheet.Recall();
                    await AddEventAsync(sheet.Id, "recalled", comment, cancellationToken);
                    break;
                case "close":
                    Require(can.Close, sheet);
                    var member = employee ?? throw new TimesheetException(TimesheetFailure.NotFound, "Der Mitarbeiter existiert nicht mehr.");
                    var (rate, supplement, _) = EffectiveRate(sheet, member, await RatesAsync([sheet.EmployeeId], cancellationToken));
                    sheet.Close(rate, supplement, currentUser.UserId, now);
                    await AddEventAsync(sheet.Id, "closed", comment, cancellationToken);
                    break;
                case "reopen":
                    Require(can.Reopen, sheet);
                    if (string.IsNullOrWhiteSpace(comment))
                    {
                        throw new TimesheetException(TimesheetFailure.Validation, "Bitte geben Sie einen Grund für das Wiederöffnen an.");
                    }

                    sheet.Reopen();
                    await AddEventAsync(sheet.Id, "reopened", comment, cancellationToken);
                    break;
                default:
                    throw new TimesheetException(TimesheetFailure.Validation, "Unbekannter Ablaufschritt.");
            }
        }
        catch (InvalidOperationException ex)
        {
            throw new TimesheetException(TimesheetFailure.Conflict, ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? Comment(string? comment, Guid? userId, IReadOnlyList<(Guid Id, string Name)> candidates)
    {
        var to = userId is { } id ? $"An {candidates.First(c => c.Id == id).Name}" : "An alle mit dem Recht „Akkord pflegen“";
        return string.IsNullOrWhiteSpace(comment) ? to : $"{to}: {comment.Trim()}";
    }

    private static void Require(bool allowed, Timesheet sheet)
    {
        if (!allowed)
        {
            throw new TimesheetException(TimesheetFailure.Forbidden,
                $"Dieser Schritt ist im Status „{StatusText(sheet.Status)}“ oder mit Ihren Rechten nicht möglich.");
        }
    }

    public async Task AddEventAsync(Guid timesheetId, string action, string? comment, CancellationToken cancellationToken, bool collapse = false)
    {
        var now = clock.GetUtcNow();
        if (collapse)
        {
            // Mehrfaches Speichern derselben Person kurz hintereinander bleibt ein Eintrag im Verlauf.
            var last = await db.Set<TimesheetEvent>().Where(e => e.TimesheetId == timesheetId).OrderByDescending(e => e.At).FirstOrDefaultAsync(cancellationToken);
            if (last is not null && last.Action == action && last.UserId == currentUser.UserId && now - last.At < TimeSpan.FromMinutes(30))
            {
                return;
            }
        }

        var name = await db.Set<User>().AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
        db.Add(TimesheetEvent.Create(timesheetId, now, currentUser.UserId, name ?? "System", action, comment));
    }
}
