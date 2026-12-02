namespace EstrichOne.Api.Modules.Timesheets;

/// <summary>Besondere Art eines Tages im Stundenzettel (zusätzlich zu oder statt Arbeitszeit).</summary>
public enum TimesheetDayKind
{
    /// <summary>Kein besonderer Tag (Arbeit oder frei).</summary>
    None,
    Vacation,
    Sick,
    Holiday,

    /// <summary>Unbezahlter Urlaub (Lohnart „unbezahlter Urlaub“, Einheit Tag).</summary>
    Unpaid,

    /// <summary>Schlechtwetter (Lohnart „schlecht Wetter“).</summary>
    BadWeather,

    /// <summary>Sonstige bezahlte Abwesenheit (Berufsschule, Fortbildung, Sonderurlaub).</summary>
    OtherPaid,

    /// <summary>Krank mit Arbeitsunfähigkeitsbescheinigung (AU); zählt wie „Krank“ für Lohnfortzahlung und Krankentage.</summary>
    SickCertified,
}

/// <summary>Eingaben eines Tages (Spalten C bis I der Vorlage).</summary>
/// <param name="BreakMinutes">Pause (Spalte E) in Minuten.</param>
/// <param name="KindFraction">Anteil der Tagesart (1 oder 0,5 bei halbem Urlaubstag).</param>
/// <param name="PieceAmount">Akkord in Euro (Spalte G).</param>
/// <param name="Workers">Anzahl Arbeiter (Spalte H).</param>
/// <param name="Area">m² (Spalte I).</param>
public sealed record TimesheetDayInput(
    DateOnly Date, TimeOnly? Start, TimeOnly? End, int? BreakMinutes, TimesheetDayKind Kind = TimesheetDayKind.None, decimal KindFraction = 1,
    decimal? PieceAmount = null, int? Workers = null, decimal? Area = null, bool Away = false);

/// <summary>Ergebnis eines Tages: Arbeitsdauer (Spalte F) und Lohn (Spalten J bis L), ungerundet wie in Excel.</summary>
public sealed record TimesheetDayResult(int Minutes, decimal Hours, decimal Wage, decimal Supplement, decimal Total);

/// <summary>Summen der Tageszeilen.</summary>
/// <param name="SickDays">Krankheitstage insgesamt (Krank und Krank mit AU).</param>
/// <param name="SickCertifiedDays">Davon Krank mit AU.</param>
public sealed record TimesheetTotals(
    int Minutes, decimal Hours, decimal Wage, decimal Supplement, decimal Total, decimal Piece, decimal Area, int AwayDays,
    decimal VacationDays, decimal SickDays, decimal HolidayDays, decimal UnpaidDays, decimal BadWeatherDays, decimal OtherPaidDays,
    decimal SickCertifiedDays = 0);

/// <summary>Kopfwerte und Eingaben der Lohnarten. Leere Mengen werden aus den Tagen berechnet.</summary>
/// <param name="HourlyRate">Stundenlohn (Zelle M6), zugleich Faktor für Urlaub, Feiertag und Lohnfortzahlung.</param>
/// <param name="Supplement">Zuschlag je Stunde (Zelle M7, Spalte K).</param>
/// <param name="DailyHours">Stunden je Urlaubs-, Feiertags- und Krankheitstag (Vorlage: 8).</param>
public sealed record TimesheetWageInput(
    decimal HourlyRate, decimal Supplement, decimal DailyHours, decimal? VacationHours = null, decimal? UnpaidDays = null, decimal? HolidayHours = null,
    decimal? SickPayHours = null, decimal? OtherPaidHours = null, decimal? BadWeatherHours = null, decimal? BadWeatherFactor = null,
    decimal? ChristmasBonus = null, decimal? AdvancePayment = null);

/// <summary>Eine Zeile der Lohnarten-Tabelle (Zeilen 41 bis 47 der Vorlage).</summary>
/// <param name="Quantity">Menge (Spalte F); bei „Akkordlohn“ wie in der Vorlage die Summe der Akkordspalte in Euro.</param>
/// <param name="Factor">Faktor (Spalte I).</param>
/// <param name="Amount">Betrag (Spalte K).</param>
/// <param name="Hours">Stunden der Zeile für „Bez. Std.“ (nur Lohnarten in Stunden).</param>
public sealed record TimesheetWageLine(string Key, string Name, string Unit, decimal? Quantity, decimal Factor, decimal Amount, bool QuantityIsMoney = false,
    decimal Hours = 0, bool Computed = true);

/// <summary>Lohnarten mit Lohn/Gehalt (Zelle M48), Abschlag (F48), Zeitlohn- und bezahlten Stunden.</summary>
public sealed record TimesheetWages(IReadOnlyList<TimesheetWageLine> Lines, decimal Gross, decimal Advance, decimal TimeWageHours, decimal PaidHours);

/// <summary>Ein Tag mit Urlaub oder Krankheit für die Jahresübersicht.</summary>
/// <param name="Certified">Krank mit AU.</param>
public sealed record TimesheetYearDay(DateOnly Date, bool Sick, decimal Fraction, bool Certified = false);

/// <summary>Zeitraum der Jahresübersicht (Urlaub: Resturlaub danach; Krankheit: Summe bis hier).</summary>
/// <param name="CertifiedDays">Krankheit: davon Tage mit AU.</param>
public sealed record TimesheetPeriod(DateOnly From, DateOnly To, decimal Days, decimal Running, decimal CertifiedDays = 0)
{
    private string Range => From == To
        ? From.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture)
        : From.Year == To.Year
            ? $"{From:dd.MM.} bis {To:dd.MM.yyyy}"
            : $"{From:dd.MM.yyyy} bis {To:dd.MM.yyyy}";

    /// <summary>Zeitraum als Text; Krankheit mit AU mit Zusatz „mit AU“ bzw. „davon n mit AU“.</summary>
    public string Text => CertifiedDays <= 0
        ? Range
        : CertifiedDays >= Days
            ? $"{Range} mit AU"
            : $"{Range} (davon {CertifiedDays.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("de-DE"))} mit AU)";
}

/// <summary>Urlaub, Krankentage und Verpflegungsaufwand des laufenden Jahres (rechter Teil der Vorlage).</summary>
public sealed record TimesheetYearSummary(
    int Year, decimal Entitlement, decimal CarryOver, decimal TotalEntitlement, IReadOnlyList<TimesheetPeriod> Vacation, decimal VacationTaken,
    decimal VacationRemaining, IReadOnlyList<TimesheetPeriod> Sick, decimal SickTotal, IReadOnlyList<int> MealDays, int MealTotal,
    decimal SickCertifiedTotal = 0);

/// <summary>
/// Rechenregeln der Excel-Vorlage „Arbeitszeitnachweis“ (docs/stundenzettel-rechenregeln.md). Werte bleiben ungerundet wie in
/// Excel; gerundet wird erst in der Anzeige (zwei Nachkommastellen).
/// </summary>
public static class TimesheetCalculator
{
    public const decimal DefaultDailyHours = 8;

    /// <summary>
    /// Arbeitsdauer (Spalte F): <c>=MOD(Ende-Anfang-Pause;1)</c> in Minuten. Über Mitternacht zählt wie in Excel der Rest
    /// des Tages. Ohne Anfang oder Ende ist die Dauer 0 (Excel würde aus einer leeren Zelle 0:00 machen).
    /// </summary>
    public static int Minutes(TimeOnly? start, TimeOnly? end, int? breakMinutes)
    {
        if (start is not { } s || end is not { } e)
        {
            return 0;
        }

        var raw = (e.Hour * 60 + e.Minute) - (s.Hour * 60 + s.Minute) - (breakMinutes ?? 0);
        return ((raw % 1440) + 1440) % 1440;
    }

    /// <summary>Tageszeile: Lohn (J) = Dauer × 24 × Stundenlohn, Zuschlag (K) = Dauer × 24 × Zuschlag, Lohn gesamt (L) = J + K.</summary>
    public static TimesheetDayResult Day(TimesheetDayInput day, decimal hourlyRate, decimal supplement)
    {
        var minutes = Minutes(day.Start, day.End, day.BreakMinutes);
        var hours = minutes / 60m;
        var wage = minutes * hourlyRate / 60m;
        var extra = minutes * supplement / 60m;
        return new TimesheetDayResult(minutes, hours, wage, extra, wage + extra);
    }

    /// <summary>Akkordvorschlag (nicht in der Vorlage, Hilfe für die Akkordpflege): m² × Akkordsatz ÷ Anzahl Arbeiter, auf Cent gerundet.</summary>
    public static decimal? PieceSuggestion(decimal? area, int? workers, decimal? pieceRate) =>
        area is > 0 && pieceRate is > 0 ? Math.Round(area.Value * pieceRate.Value / Math.Max(workers ?? 1, 1), 2, MidpointRounding.AwayFromZero) : null;

    public static TimesheetTotals Totals(IReadOnlyList<TimesheetDayInput> days, decimal hourlyRate, decimal supplement)
    {
        int minutes = 0, away = 0;
        decimal wage = 0, extra = 0, piece = 0, area = 0;
        var kinds = new Dictionary<TimesheetDayKind, decimal>();
        foreach (var day in days)
        {
            var result = Day(day, hourlyRate, supplement);
            minutes += result.Minutes;
            wage += result.Wage;
            extra += result.Supplement;
            piece += day.PieceAmount ?? 0;
            area += day.Area ?? 0;
            away += day.Away ? 1 : 0;
            if (day.Kind != TimesheetDayKind.None)
            {
                kinds[day.Kind] = kinds.GetValueOrDefault(day.Kind) + day.KindFraction;
            }
        }

        decimal Of(TimesheetDayKind kind) => kinds.GetValueOrDefault(kind);
        return new TimesheetTotals(minutes, minutes / 60m, wage, extra, wage + extra, piece, area, away, Of(TimesheetDayKind.Vacation),
            Of(TimesheetDayKind.Sick) + Of(TimesheetDayKind.SickCertified), Of(TimesheetDayKind.Holiday), Of(TimesheetDayKind.Unpaid),
            Of(TimesheetDayKind.BadWeather), Of(TimesheetDayKind.OtherPaid), Of(TimesheetDayKind.SickCertified));
    }

    /// <summary>
    /// Lohnarten wie in der Vorlage: Akkordlohn = SUMME(Akkord), Urlaub/Feiertag/Lohnfortzahlung = Stunden × Stundenlohn,
    /// unbezahlter Urlaub = Tage × 0, Weihnachtsgeld pauschal, schlecht Wetter = Stunden × Faktor; Lohn/Gehalt = SUMME der Beträge.
    /// Der Abschlag wird nur ausgewiesen, nicht abgezogen. „Sonstige bezahlte Abwesenheit“ erscheint nur, wenn es solche Tage gibt.
    /// </summary>
    public static TimesheetWages Wages(TimesheetTotals totals, TimesheetWageInput input)
    {
        var rate = input.HourlyRate;
        var daily = input.DailyHours;
        TimesheetWageLine Hours(string key, string name, decimal? manual, decimal days, decimal factor)
        {
            var quantity = manual ?? days * daily;
            return new TimesheetWageLine(key, name, "Stunden", quantity, factor, quantity * factor, Hours: quantity, Computed: manual is null);
        }

        var lines = new List<TimesheetWageLine>
        {
            new("piecework", "Akkordlohn", "Stunden", totals.Piece, 0, totals.Piece, QuantityIsMoney: true),
            Hours("vacation", "Urlaub", input.VacationHours, totals.VacationDays, rate),
            new("unpaid", "unbezahlter Urlaub", "Tag", input.UnpaidDays ?? totals.UnpaidDays, 0, 0, Computed: input.UnpaidDays is null),
            Hours("holiday", "Feiertag", input.HolidayHours, totals.HolidayDays, rate),
            Hours("sickPay", "Lohnfortzahlung", input.SickPayHours, totals.SickDays, rate),
            new("christmas", "Weihnachtsgeld", "Pauschal", null, 0, input.ChristmasBonus ?? 0, Computed: input.ChristmasBonus is null),
            Hours("badWeather", "schlecht Wetter", input.BadWeatherHours, totals.BadWeatherDays, input.BadWeatherFactor ?? 0),
        };
        var other = Hours("otherPaid", "Sonstige bezahlte Abwesenheit", input.OtherPaidHours, totals.OtherPaidDays, rate);
        if (other.Quantity is > 0)
        {
            lines.Add(other);
        }

        var gross = lines.Sum(l => l.Amount);
        var paidHours = totals.Hours + lines.Where(l => l.Unit == "Stunden" && l.Key != "piecework").Sum(l => l.Hours);
        return new TimesheetWages(lines, gross, input.AdvancePayment ?? 0, totals.Hours, paidHours);
    }

    /// <summary>
    /// Jahresübersicht: Urlaub (Gesamtanspruch = Anspruch + Vorjahr, Rest = Rest davor − Tage des Zeitraums), Krankentage
    /// (Insgesamt = Summe bis hier) und Verpflegungsaufwand (Gesamt-Anzahl = Summe der zwölf Monate). Aufeinanderfolgende Tage
    /// derselben Art bilden einen Zeitraum, auch über Wochenenden und Feiertage hinweg.
    /// </summary>
    public static TimesheetYearSummary Year(int year, decimal entitlement, decimal carryOver, IReadOnlyList<TimesheetYearDay> days,
        Func<DateOnly, bool> isWorkDay, IReadOnlyList<int> mealDays)
    {
        var total = entitlement + carryOver;
        var vacation = Periods(days.Where(d => !d.Sick).ToList(), isWorkDay, total, subtract: true);
        var sick = Periods(days.Where(d => d.Sick).ToList(), isWorkDay, 0, subtract: false);
        var taken = vacation.Sum(p => p.Days);
        var meals = Enumerable.Range(0, 12).Select(i => i < mealDays.Count ? mealDays[i] : 0).ToList();
        return new TimesheetYearSummary(year, entitlement, carryOver, total, vacation, taken, total - taken, sick, sick.Sum(p => p.Days), meals, meals.Sum(),
            sick.Sum(p => p.CertifiedDays));
    }

    private static List<TimesheetPeriod> Periods(List<TimesheetYearDay> days, Func<DateOnly, bool> isWorkDay, decimal start, bool subtract)
    {
        var result = new List<TimesheetPeriod>();
        var ordered = days.Where(d => d.Fraction > 0).OrderBy(d => d.Date).ToList();
        var running = start;
        var index = 0;
        while (index < ordered.Count)
        {
            var from = ordered[index].Date;
            var to = from;
            var sum = ordered[index].Fraction;
            var certified = ordered[index].Certified ? ordered[index].Fraction : 0;
            index++;
            while (index < ordered.Count && OnlyFreeDaysBetween(to, ordered[index].Date, isWorkDay))
            {
                to = ordered[index].Date;
                sum += ordered[index].Fraction;
                certified += ordered[index].Certified ? ordered[index].Fraction : 0;
                index++;
            }

            running = subtract ? running - sum : running + sum;
            result.Add(new TimesheetPeriod(from, to, sum, running, certified));
        }

        return result;
    }

    private static bool OnlyFreeDaysBetween(DateOnly previous, DateOnly next, Func<DateOnly, bool> isWorkDay)
    {
        for (var day = previous.AddDays(1); day < next; day = day.AddDays(1))
        {
            if (isWorkDay(day))
            {
                return false;
            }
        }

        return true;
    }
}
