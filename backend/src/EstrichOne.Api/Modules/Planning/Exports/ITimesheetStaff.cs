namespace EstrichOne.Api.Modules.Planning.Exports;

/// <summary>Mitarbeiter aus dem Personalstamm für die Stundenzettel.</summary>
/// <param name="WorkDaysMask">Arbeitstage als Bitmaske (Bit 0 = Sonntag … Bit 6 = Samstag).</param>
/// <param name="HourlyRate">Stundensatz aus dem Personalstamm (Vorgabe, wenn im Stundenzettel kein Stundenlohn gepflegt ist).</param>
public sealed record StaffMember(
    Guid EmployeeId, Guid? UserId, string Name, string? PersonnelNumber, DateOnly? EntryDate, DateOnly? ExitDate, int WorkDaysMask,
    decimal? WeeklyHours, decimal? HourlyRate, decimal VacationDaysPerYear, decimal VacationCarryOver)
{
    public bool IsActiveIn(DateOnly from, DateOnly to) => (EntryDate is null || EntryDate <= to) && (ExitDate is null || ExitDate >= from);

    public bool IsWorkDay(DateOnly day) => (WorkDaysMask & (1 << (int)day.DayOfWeek)) != 0;
}

/// <summary>Art eines Abwesenheitstages für den Stundenzettel.</summary>
public enum StaffAbsenceCategory
{
    /// <summary>Urlaub (zählt vom Urlaubskonto).</summary>
    Vacation,

    /// <summary>Krankheit mit Entgeltfortzahlung.</summary>
    Sick,

    /// <summary>Unbezahlte Abwesenheit (unbezahlter Urlaub, Kind krank ohne Entgelt).</summary>
    Unpaid,

    /// <summary>Sonstige bezahlte Abwesenheit (Berufsschule, Fortbildung, Sonderurlaub, Überstundenabbau).</summary>
    OtherPaid,

    /// <summary>Krankheit mit Entgeltfortzahlung und Arbeitsunfähigkeitsbescheinigung (Art „Krank mit AU“, hochgeladene AU oder abgerufene eAU).</summary>
    SickCertified,
}

/// <summary>Ein Tag einer genehmigten Abwesenheit (nur Arbeitstage nach Arbeitszeitmodell, ohne Feiertage).</summary>
/// <param name="Fraction">1 oder 0,5 (halber Tag).</param>
/// <param name="TypeName">Name der Abwesenheitsart, z. B. „Berufsschule“.</param>
public sealed record StaffAbsenceDay(DateOnly Day, StaffAbsenceCategory Category, decimal Fraction, string TypeName);

/// <summary>Urlaubskonto eines Jahres aus „Urlaub und Abwesenheit“.</summary>
public sealed record StaffVacationAccount(decimal Entitlement, decimal CarryOver);

/// <summary>Geplanter Einsatz einer Person an einem Tag (Disposition).</summary>
public sealed record StaffPlannedDay(DateOnly Day, Guid BauakteId, TimeOnly? Start, TimeOnly? End);

/// <summary>Personal, Abwesenheiten, Feiertage und Einsätze für das Modul Stundenzettel (nur lesend).</summary>
public interface ITimesheetStaff
{
    /// <summary>Mitarbeiter, die im Zeitraum beschäftigt sind, nach Name sortiert.</summary>
    Task<IReadOnlyList<StaffMember>> EmployeesAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken);

    Task<StaffMember?> EmployeeAsync(Guid employeeId, CancellationToken cancellationToken);

    /// <summary>Mitarbeiter zum Benutzerkonto (eigene Stundenzettel).</summary>
    Task<StaffMember?> EmployeeOfUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Gesetzliche Feiertage (Bundesland aus den Personaleinstellungen) mit Namen.</summary>
    Task<IReadOnlyDictionary<DateOnly, string>> HolidaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken);

    /// <summary>Genehmigte Abwesenheiten je Arbeitstag (Krankheit hat Vorrang vor Urlaub).</summary>
    Task<IReadOnlyList<StaffAbsenceDay>> AbsenceDaysAsync(Guid employeeId, DateOnly first, DateOnly last, CancellationToken cancellationToken);

    /// <summary>Anspruch und Übertrag aus dem Vorjahr (Urlaubskonto bzw. Personalstamm).</summary>
    Task<StaffVacationAccount> VacationAccountAsync(Guid employeeId, int year, CancellationToken cancellationToken);

    /// <summary>Einsätze der Person (über Kolonne oder direkt eingeplant), je Tag nach Uhrzeit und Reihenfolge.</summary>
    Task<IReadOnlyList<StaffPlannedDay>> PlannedDaysAsync(Guid userId, DateOnly first, DateOnly last, CancellationToken cancellationToken);
}
