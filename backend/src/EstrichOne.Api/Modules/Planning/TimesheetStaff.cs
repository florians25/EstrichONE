using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Planning.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Personalstamm, genehmigte Abwesenheiten, Feiertage und Einsätze für das Modul Stundenzettel.</summary>
internal sealed class TimesheetStaff(EstrichOneDbContext db, HrService hr, PlanningService planning) : ITimesheetStaff
{
    public async Task<IReadOnlyList<StaffMember>> EmployeesAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var (from, to) = (first, last);
        var employees = await db.Set<Employee>().AsNoTracking()
            .Where(e => (e.EntryDate == null || e.EntryDate <= to) && (e.ExitDate == null || e.ExitDate >= from))
            .OrderBy(e => e.LastName).ThenBy(e => e.FirstName).ToListAsync(cancellationToken);
        return employees.Select(Member).ToList();
    }

    public async Task<StaffMember?> EmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await db.Set<Employee>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == employeeId, cancellationToken) is { } e ? Member(e) : null;

    public async Task<StaffMember?> EmployeeOfUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Set<Employee>().AsNoTracking().FirstOrDefaultAsync(e => e.UserId == userId, cancellationToken) is { } e ? Member(e) : null;

    public async Task<IReadOnlyDictionary<DateOnly, string>> HolidaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var (from, to) = (first, last);
        var state = (await hr.SettingsAsync(cancellationToken)).State;
        return Enumerable.Range(from.Year, to.Year - from.Year + 1).SelectMany(y => GermanHolidays.For(y, state))
            .Where(h => h.Date >= from && h.Date <= to).GroupBy(h => h.Date).ToDictionary(g => g.Key, g => g.First().Name);
    }

    public async Task<IReadOnlyList<StaffAbsenceDay>> AbsenceDaysAsync(Guid employeeId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var (from, to) = (first, last);
        var employee = await db.Set<Employee>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == employeeId, cancellationToken);
        if (employee?.UserId is not { } userId)
        {
            return [];
        }

        var absences = await db.Set<Absence>().AsNoTracking().Where(a => a.UserId == userId && a.From <= to && a.To >= from).ToListAsync(cancellationToken);
        var types = await hr.TypesAsync(cancellationToken);
        var holidays = await hr.HolidaysAsync(from, to, cancellationToken);
        var result = new List<StaffAbsenceDay>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (!VacationCalculator.IsWorkDay(employee.WorkDays, day, holidays))
            {
                continue;
            }

            var covering = absences.Where(a => a.From <= day && day <= a.To).Select(a =>
            {
                var type = types.GetValueOrDefault(HrService.TypeOf(a));
                var span = new AbsenceSpan(a.From, a.To, HrService.TypeOf(a), a.HalfDayStart, a.HalfDayEnd);
                return (Category: Categorize(a.Kind, type, a.HasCertificate), Fraction: span.Fraction(day), Name: type?.Name ?? KindName(a.Kind));
            }).ToList();
            if (covering.Count == 0)
            {
                continue;
            }

            // Krankheit geht vor (§ 9 BUrlG: Krank im Urlaub zählt nicht als Urlaub), dann Urlaub, dann der Rest.
            var chosen = covering.OrderBy(c => c.Category switch
            {
                StaffAbsenceCategory.SickCertified => 0,
                StaffAbsenceCategory.Sick => 0,
                StaffAbsenceCategory.Vacation => 1,
                StaffAbsenceCategory.Unpaid => 2,
                _ => 3,
            }).ThenByDescending(c => c.Fraction).First();
            result.Add(new StaffAbsenceDay(day, chosen.Category, chosen.Fraction, chosen.Name));
        }

        return result;
    }

    public async Task<StaffVacationAccount> VacationAccountAsync(Guid employeeId, int year, CancellationToken cancellationToken)
    {
        var employee = await db.Set<Employee>().AsNoTracking().SingleAsync(e => e.Id == employeeId, cancellationToken);
        var summary = await hr.AccountAsync(employee, year, includeSick: false, cancellationToken);
        return new StaffVacationAccount(summary.Entitlement + summary.Adjustment, summary.CarryOver);
    }

    public async Task<IReadOnlyList<StaffPlannedDay>> PlannedDaysAsync(Guid userId, DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var (from, to) = (first, last);
        var range = await planning.RangeAsync(from, to, userId, cancellationToken);
        return range.Assignments.Select(a => new StaffPlannedDay(a.Day, a.BauakteId, a.StartTime, a.EndTime)).ToList();
    }

    /// <summary>
    /// Kategorie für den Stundenzettel. Bezahlte Krankheit gilt als „Krank mit AU“, wenn die Art „Krank mit AU“ gewählt ist oder
    /// eine AU-Bescheinigung hochgeladen bzw. die eAU abgerufen wurde.
    /// </summary>
    internal static StaffAbsenceCategory Categorize(AbsenceKind kind, AbsenceType? type, bool hasCertificate = false)
    {
        if (type?.CountsAsVacation == true || (type is null && kind == AbsenceKind.Vacation))
        {
            return StaffAbsenceCategory.Vacation;
        }

        var paid = type?.IsPaid ?? true;
        if (kind == AbsenceKind.Sick)
        {
            return !paid
                ? StaffAbsenceCategory.Unpaid
                : hasCertificate || type?.Key == StandardAbsenceTypes.SickCertifiedKey ? StaffAbsenceCategory.SickCertified : StaffAbsenceCategory.Sick;
        }

        return paid ? StaffAbsenceCategory.OtherPaid : StaffAbsenceCategory.Unpaid;
    }

    private static string KindName(AbsenceKind kind) => kind switch
    {
        AbsenceKind.Vacation => "Urlaub",
        AbsenceKind.Sick => "Krankheit",
        AbsenceKind.Training => "Fortbildung",
        AbsenceKind.SpecialLeave => "Sonderurlaub",
        AbsenceKind.School => "Berufsschule",
        _ => "Abwesenheit",
    };

    private static StaffMember Member(Employee e) => new(e.Id, e.UserId, e.DisplayName, e.PersonnelNumber, e.EntryDate, e.ExitDate, e.WorkDays,
        e.WeeklyHours, e.HourlyRate, e.VacationDaysPerYear, e.VacationCarryOver);
}
