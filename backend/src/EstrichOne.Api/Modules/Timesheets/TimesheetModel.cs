using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>Ablauf je Mitarbeiter und Monat.</summary>
public enum TimesheetStatus
{
    /// <summary>In Bearbeitung (Büro).</summary>
    Draft,

    /// <summary>Zur Akkordpflege übergeben.</summary>
    Piecework,

    /// <summary>Akkord gepflegt, zurück beim Büro.</summary>
    PieceworkDone,

    /// <summary>Abgeschlossen bzw. an den Steuerberater gegeben.</summary>
    Closed,
}

/// <summary>
/// Stundenzettel eines Mitarbeiters für einen Monat (Blatt „Arbeitszeitnachweis“ der bisherigen Excel). Leere Kopfwerte werden
/// berechnet: Stundenlohn aus den Stundenlöhnen bzw. dem Personalstamm, Mengen der Lohnarten aus den Tagen, Urlaubsanspruch aus
/// dem Urlaubskonto. Beim Abschluss werden Stundenlohn und Zuschlag festgeschrieben.
/// </summary>
public sealed class Timesheet : IVersionedEntity
{
    public Guid Id { get; private set; }
    public Guid EmployeeId { get; private set; }
    public int Year { get; private set; }
    public int Month { get; private set; }
    public TimesheetStatus Status { get; private set; }

    public decimal? HourlyRate { get; private set; }
    public decimal? Supplement { get; private set; }

    /// <summary>Akkordsatz in Euro je m² (nur Vorschlag für die Akkordspalte).</summary>
    public decimal? PieceRate { get; private set; }
    public decimal? DailyHours { get; private set; }
    public decimal? VacationEntitlement { get; private set; }
    public decimal? VacationCarryOver { get; private set; }
    public decimal? VacationHours { get; private set; }
    public decimal? UnpaidDays { get; private set; }
    public decimal? HolidayHours { get; private set; }
    public decimal? SickPayHours { get; private set; }
    public decimal? OtherPaidHours { get; private set; }
    public decimal? BadWeatherHours { get; private set; }
    public decimal? BadWeatherFactor { get; private set; }
    public decimal? ChristmasBonus { get; private set; }
    public decimal? AdvancePayment { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>Person der Akkordpflege (leer: alle mit dem Recht „Akkord pflegen“).</summary>
    public Guid? PieceworkUserId { get; private set; }
    public Guid? HandedOverByUserId { get; private set; }
    public DateTimeOffset? HandedOverAt { get; private set; }
    public Guid? ClosedByUserId { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public DateTimeOffset? SentToAdvisorAt { get; private set; }
    public Guid? LastEditedByUserId { get; private set; }
    public DateTimeOffset? LastEditedAt { get; private set; }

    public List<TimesheetDay> Days { get; private set; } = [];

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private Timesheet()
    {
    }

    public static Timesheet Create(Guid id, Guid employeeId, int year, int month)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2100)
        {
            throw new ArgumentException("Bitte einen gültigen Monat angeben.", nameof(month));
        }

        var sheet = new Timesheet { Id = id, EmployeeId = employeeId, Year = year, Month = month, Status = TimesheetStatus.Draft };
        var first = new DateOnly(year, month, 1);
        for (var day = first; day.Month == month; day = day.AddDays(1))
        {
            sheet.Days.Add(TimesheetDay.Create(Guid.CreateVersion7(), id, day));
        }

        return sheet;
    }

    public DateOnly FirstDay => new(Year, Month, 1);
    public DateOnly LastDay => FirstDay.AddMonths(1).AddDays(-1);

    public void ChangeHeader(TimesheetHeader header)
    {
        static decimal? Range(decimal? value, decimal min, decimal max, string message) =>
            value is { } v && (v < min || v > max) ? throw new ArgumentException(message) : value;

        HourlyRate = Range(header.HourlyRate, 0, 1000, "Bitte einen gültigen Stundenlohn angeben.");
        Supplement = Range(header.Supplement, -1000, 1000, "Bitte einen gültigen Zuschlag angeben.");
        DailyHours = Range(header.DailyHours, 0, 24, "Die Stunden je Tag müssen zwischen 0 und 24 liegen.");
        VacationEntitlement = Range(header.VacationEntitlement, 0, 100, "Bitte einen gültigen Urlaubsanspruch angeben.");
        VacationCarryOver = Range(header.VacationCarryOver, -100, 200, "Bitte einen gültigen Übertrag aus dem Vorjahr angeben.");
        VacationHours = Range(header.VacationHours, 0, 1000, "Bitte gültige Urlaubsstunden angeben.");
        UnpaidDays = Range(header.UnpaidDays, 0, 31, "Bitte gültige Tage unbezahlten Urlaubs angeben.");
        HolidayHours = Range(header.HolidayHours, 0, 1000, "Bitte gültige Feiertagsstunden angeben.");
        SickPayHours = Range(header.SickPayHours, 0, 1000, "Bitte gültige Stunden für die Lohnfortzahlung angeben.");
        OtherPaidHours = Range(header.OtherPaidHours, 0, 1000, "Bitte gültige Stunden angeben.");
        BadWeatherHours = Range(header.BadWeatherHours, 0, 1000, "Bitte gültige Schlechtwetterstunden angeben.");
        BadWeatherFactor = Range(header.BadWeatherFactor, 0, 1000, "Bitte einen gültigen Faktor für schlecht Wetter angeben.");
        ChristmasBonus = Range(header.ChristmasBonus, 0, 100000, "Bitte ein gültiges Weihnachtsgeld angeben.");
        AdvancePayment = Range(header.AdvancePayment, -100000, 100000, "Bitte einen gültigen Abschlag angeben.");
        Notes = TimesheetText.Optional(header.Notes, 2000);
        ChangePieceRate(header.PieceRate);
    }

    public void ChangePieceRate(decimal? pieceRate) =>
        PieceRate = pieceRate is < 0 or > 10000 ? throw new ArgumentException("Bitte einen gültigen Akkordsatz angeben.") : pieceRate;

    public void Edited(Guid userId, DateTimeOffset at)
    {
        LastEditedByUserId = userId;
        LastEditedAt = at;
    }

    public void HandOver(Guid? pieceworkUserId, Guid by, DateTimeOffset at)
    {
        if (Status is not (TimesheetStatus.Draft or TimesheetStatus.PieceworkDone))
        {
            throw new InvalidOperationException("Nur Stundenzettel in Bearbeitung können zur Akkordpflege übergeben werden.");
        }

        Status = TimesheetStatus.Piecework;
        PieceworkUserId = pieceworkUserId;
        HandedOverByUserId = by;
        HandedOverAt = at;
    }

    public void ReturnFromPiecework()
    {
        if (Status != TimesheetStatus.Piecework)
        {
            throw new InvalidOperationException("Der Stundenzettel ist nicht in der Akkordpflege.");
        }

        Status = TimesheetStatus.PieceworkDone;
    }

    public void Recall()
    {
        if (Status != TimesheetStatus.Piecework)
        {
            throw new InvalidOperationException("Der Stundenzettel ist nicht in der Akkordpflege.");
        }

        Status = TimesheetStatus.Draft;
    }

    /// <summary>Abschließen: Stundenlohn und Zuschlag werden mit den wirksamen Werten festgeschrieben.</summary>
    public void Close(decimal hourlyRate, decimal supplement, Guid by, DateTimeOffset at)
    {
        if (Status is not (TimesheetStatus.Draft or TimesheetStatus.PieceworkDone))
        {
            throw new InvalidOperationException(Status == TimesheetStatus.Closed
                ? "Der Stundenzettel ist bereits abgeschlossen."
                : "Der Stundenzettel ist noch in der Akkordpflege. Bitte warten Sie auf die Rückgabe oder holen Sie ihn zurück.");
        }

        HourlyRate = hourlyRate;
        Supplement = supplement;
        Status = TimesheetStatus.Closed;
        ClosedByUserId = by;
        ClosedAt = at;
    }

    public void Reopen()
    {
        if (Status != TimesheetStatus.Closed)
        {
            throw new InvalidOperationException("Nur abgeschlossene Stundenzettel können wieder geöffnet werden.");
        }

        Status = TimesheetStatus.Draft;
        ClosedAt = null;
        ClosedByUserId = null;
        SentToAdvisorAt = null;
    }

    public void SentToAdvisor(DateTimeOffset at) => SentToAdvisorAt = at;
}

/// <summary>Kopfwerte und Lohnarten zum Speichern (leer = berechnen).</summary>
public sealed record TimesheetHeader(
    decimal? HourlyRate, decimal? Supplement, decimal? PieceRate, decimal? DailyHours, decimal? VacationEntitlement, decimal? VacationCarryOver,
    decimal? VacationHours, decimal? UnpaidDays, decimal? HolidayHours, decimal? SickPayHours, decimal? OtherPaidHours, decimal? BadWeatherHours,
    decimal? BadWeatherFactor, decimal? ChristmasBonus, decimal? AdvancePayment, string? Notes);

/// <summary>Ein Tag des Stundenzettels (eine Zeile der Vorlage).</summary>
public sealed class TimesheetDay
{
    public const int MaxSiteLength = 200;

    public Guid Id { get; private set; }
    public Guid TimesheetId { get; private set; }
    public DateOnly Date { get; private set; }
    public TimeOnly? Start { get; private set; }
    public TimeOnly? End { get; private set; }
    public int? BreakMinutes { get; private set; }
    public TimesheetDayKind Kind { get; private set; }
    public decimal KindFraction { get; private set; } = 1;
    public decimal? PieceAmount { get; private set; }
    public int? Workers { get; private set; }
    public decimal? Area { get; private set; }
    public Guid? BauakteId { get; private set; }

    /// <summary>Baustelle als Text: frei eingetragen oder Nummer und Titel der gewählten Bauakte.</summary>
    public string? Site { get; private set; }

    /// <summary>Mehr als acht Stunden vom Wohnort abwesend (Verpflegungsaufwand).</summary>
    public bool Away { get; private set; }
    public string? Note { get; private set; }

    /// <summary>
    /// Tagesart aus „Urlaub und Abwesenheit“ übernommen. Solche Tage gleicht EstrichONE beim Aktualisieren mit den Abwesenheiten
    /// ab; ändert jemand die Tagesart von Hand, entfällt die Kennzeichnung und der Tag bleibt, wie er ist.
    /// </summary>
    public bool FromAbsence { get; private set; }

    private TimesheetDay()
    {
    }

    public static TimesheetDay Create(Guid id, Guid timesheetId, DateOnly date) => new() { Id = id, TimesheetId = timesheetId, Date = date };

    public bool IsEmpty => Start is null && End is null && BreakMinutes is null && Kind == TimesheetDayKind.None && PieceAmount is null && Workers is null
        && Area is null && BauakteId is null && Site is null && !Away && Note is null;

    public TimesheetDayInput Input => new(Date, Start, End, BreakMinutes, Kind, KindFraction, PieceAmount, Workers, Area, Away);

    public void ChangeTimes(TimeOnly? start, TimeOnly? end, int? breakMinutes)
    {
        if (breakMinutes is < 0 or > 1440)
        {
            throw new ArgumentException($"Die Pause am {Date:dd.MM.yyyy} ist ungültig.");
        }

        Start = start;
        End = end;
        BreakMinutes = breakMinutes is 0 && start is null && end is null ? null : breakMinutes;
    }

    /// <summary>Tagesart von Hand setzen. Weicht sie ab, entfällt die Kennzeichnung „aus Abwesenheiten“.</summary>
    public void ChangeKind(TimesheetDayKind kind, decimal fraction)
    {
        if (fraction is not (0.5m or 1m))
        {
            throw new ArgumentException($"Der Anteil am {Date:dd.MM.yyyy} muss 1 oder 0,5 sein.");
        }

        var newFraction = kind == TimesheetDayKind.None ? 1 : fraction;
        if (kind != Kind || newFraction != KindFraction)
        {
            FromAbsence = false;
        }

        Kind = kind;
        KindFraction = newFraction;
    }

    /// <summary>Tagesart aus den Abwesenheiten übernehmen (mit Kennzeichnung).</summary>
    public void ApplyAbsence(TimesheetDayKind kind, decimal fraction)
    {
        ChangeKind(kind, fraction);
        FromAbsence = true;
    }

    /// <summary>Abwesenheit wurde entfernt: übernommene Tagesart zurücksetzen.</summary>
    public void ClearAbsence()
    {
        if (FromAbsence)
        {
            Kind = TimesheetDayKind.None;
            KindFraction = 1;
            FromAbsence = false;
        }
    }

    public void ChangePiecework(decimal? pieceAmount, int? workers, decimal? area)
    {
        if (workers is < 1 or > 99)
        {
            throw new ArgumentException($"Die Anzahl Arbeiter am {Date:dd.MM.yyyy} muss zwischen 1 und 99 liegen.");
        }

        if (area is < 0 or > 100000 || pieceAmount is < -100000 or > 100000)
        {
            throw new ArgumentException($"Bitte gültige Akkordwerte am {Date:dd.MM.yyyy} angeben.");
        }

        PieceAmount = pieceAmount;
        Workers = workers;
        Area = area;
    }

    public void ChangeSite(Guid? bauakteId, string? site, bool away, string? note)
    {
        BauakteId = bauakteId;
        Site = TimesheetText.Optional(site, MaxSiteLength);
        Away = away;
        Note = TimesheetText.Optional(note, 500);
    }
}

/// <summary>Verlauf eines Stundenzettels (Übergaben, Rückgaben, Abschluss, Versand).</summary>
public sealed class TimesheetEvent
{
    public Guid Id { get; private set; }
    public Guid TimesheetId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid? UserId { get; private set; }
    public string UserName { get; private set; } = string.Empty;

    /// <summary>created, saved, handed_over, returned, recalled, closed, reopened, sent.</summary>
    public string Action { get; private set; } = string.Empty;
    public string? Comment { get; private set; }

    private TimesheetEvent()
    {
    }

    public static TimesheetEvent Create(Guid timesheetId, DateTimeOffset at, Guid? userId, string userName, string action, string? comment) => new()
    {
        Id = Guid.CreateVersion7(), TimesheetId = timesheetId, At = at, UserId = userId, UserName = userName, Action = action,
        Comment = TimesheetText.Optional(comment, 1000),
    };
}

/// <summary>Stundenlohn eines Mitarbeiters ab einem Stichtag (Stammdaten der Stundenzettel).</summary>
public sealed class TimesheetRate : IVersionedEntity
{
    public Guid Id { get; private set; }
    public Guid EmployeeId { get; private set; }
    public DateOnly ValidFrom { get; private set; }
    public decimal HourlyRate { get; private set; }

    /// <summary>Zuschlag je Stunde (Spalte K der Vorlage).</summary>
    public decimal Supplement { get; private set; }
    public string? Note { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private TimesheetRate()
    {
    }

    public static TimesheetRate Create(Guid id, Guid employeeId) => new() { Id = id, EmployeeId = employeeId };

    public void Update(DateOnly validFrom, decimal hourlyRate, decimal supplement, string? note)
    {
        if (hourlyRate is < 0 or > 1000 || supplement is < -1000 or > 1000)
        {
            throw new ArgumentException("Bitte einen gültigen Stundenlohn angeben.");
        }

        ValidFrom = validFrom;
        HourlyRate = hourlyRate;
        Supplement = supplement;
        Note = TimesheetText.Optional(note, 500);
    }
}

/// <summary>Einstellungen der Stundenzettel (eine Zeile): Steuerberater und Vorgaben.</summary>
public sealed class TimesheetSettings
{
    public static readonly Guid SingletonId = Guid.Parse("01a00000-0000-7000-8000-0000000000b1");

    public Guid Id { get; private set; } = SingletonId;
    public string? AdvisorName { get; private set; }
    public string? AdvisorEmail { get; private set; }

    /// <summary>Pause in Minuten, die beim Übernehmen geplanter Einsätze vorgeschlagen wird (über sechs Stunden Anwesenheit).</summary>
    public int DefaultBreakMinutes { get; private set; } = 30;

    public void Update(string? advisorName, string? advisorEmail, int defaultBreakMinutes)
    {
        var email = TimesheetText.Optional(advisorEmail, 320);
        if (email is not null && (!email.Contains('@', StringComparison.Ordinal) || email.Contains(' ', StringComparison.Ordinal)))
        {
            throw new ArgumentException("Die E-Mail-Adresse des Steuerberaters ist ungültig.");
        }

        if (defaultBreakMinutes is < 0 or > 240)
        {
            throw new ArgumentException("Die Pause muss zwischen 0 und 240 Minuten liegen.");
        }

        AdvisorName = TimesheetText.Optional(advisorName, 200);
        AdvisorEmail = email;
        DefaultBreakMinutes = defaultBreakMinutes;
    }
}

internal static class TimesheetText
{
    public static string? Optional(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= max ? trimmed : throw new ArgumentException($"Höchstens {max} Zeichen.");
    }
}

internal sealed class TimesheetConfiguration : IEntityTypeConfiguration<Timesheet>
{
    public void Configure(EntityTypeBuilder<Timesheet> builder)
    {
        builder.ToTable("timesheets");
        builder.ConfigureVersioned();
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasIndex(t => new { t.EmployeeId, t.Year, t.Month }).IsUnique();
        builder.HasIndex(t => new { t.Year, t.Month, t.Status });
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        foreach (var property in new[]
        {
            nameof(Timesheet.HourlyRate), nameof(Timesheet.Supplement), nameof(Timesheet.PieceRate), nameof(Timesheet.DailyHours),
            nameof(Timesheet.VacationEntitlement), nameof(Timesheet.VacationCarryOver), nameof(Timesheet.VacationHours), nameof(Timesheet.UnpaidDays),
            nameof(Timesheet.HolidayHours), nameof(Timesheet.SickPayHours), nameof(Timesheet.OtherPaidHours), nameof(Timesheet.BadWeatherHours),
            nameof(Timesheet.BadWeatherFactor), nameof(Timesheet.ChristmasBonus), nameof(Timesheet.AdvancePayment),
        })
        {
            builder.Property<decimal?>(property).HasPrecision(12, 4);
        }

        builder.Property(t => t.Notes).HasMaxLength(2000);
        builder.HasMany(t => t.Days).WithOne().HasForeignKey(d => d.TimesheetId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TimesheetDayConfiguration : IEntityTypeConfiguration<TimesheetDay>
{
    public void Configure(EntityTypeBuilder<TimesheetDay> builder)
    {
        builder.ToTable("timesheet_days");
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.HasIndex(d => new { d.TimesheetId, d.Date }).IsUnique();
        builder.HasIndex(d => d.BauakteId);
        builder.Property(d => d.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.KindFraction).HasPrecision(3, 2);
        builder.Property(d => d.PieceAmount).HasPrecision(12, 2);
        builder.Property(d => d.Area).HasPrecision(12, 2);
        builder.Property(d => d.Site).HasMaxLength(TimesheetDay.MaxSiteLength);
        builder.Property(d => d.Note).HasMaxLength(500);
    }
}

internal sealed class TimesheetEventConfiguration : IEntityTypeConfiguration<TimesheetEvent>
{
    public void Configure(EntityTypeBuilder<TimesheetEvent> builder)
    {
        builder.ToTable("timesheet_events");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => new { e.TimesheetId, e.At });
        builder.Property(e => e.UserName).HasMaxLength(200);
        builder.Property(e => e.Action).HasMaxLength(30);
        builder.Property(e => e.Comment).HasMaxLength(1000);
    }
}

internal sealed class TimesheetRateConfiguration : IEntityTypeConfiguration<TimesheetRate>
{
    public void Configure(EntityTypeBuilder<TimesheetRate> builder)
    {
        builder.ToTable("timesheet_rates");
        builder.ConfigureVersioned();
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasIndex(r => new { r.EmployeeId, r.ValidFrom }).IsUnique();
        builder.Property(r => r.HourlyRate).HasPrecision(10, 2);
        builder.Property(r => r.Supplement).HasPrecision(10, 2);
        builder.Property(r => r.Note).HasMaxLength(500);
    }
}

internal sealed class TimesheetSettingsConfiguration : IEntityTypeConfiguration<TimesheetSettings>
{
    public void Configure(EntityTypeBuilder<TimesheetSettings> builder)
    {
        builder.ToTable("timesheet_settings");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.AdvisorName).HasMaxLength(200);
        builder.Property(s => s.AdvisorEmail).HasMaxLength(320);
    }
}
