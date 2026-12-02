using EstrichOne.Api.Modules.Timesheets;

namespace EstrichOne.Api.Tests.Timesheets;

/// <summary>
/// Rechenregeln der Excel-Vorlage „Arbeitszeitnachweis“ mit synthetischen Werten (docs/stundenzettel-rechenregeln.md).
/// Jeder Test nennt die nachgebildete Formel der Vorlage.
/// </summary>
public sealed class TimesheetCalculatorTests
{
    private static readonly DateOnly Monday = new(2027, 3, 1);

    private static TimesheetDayInput Day(int offset, string? start, string? end, int? pause, TimesheetDayKind kind = TimesheetDayKind.None,
        decimal fraction = 1, decimal? piece = null, int? workers = null, decimal? area = null, bool away = false) =>
        new(Monday.AddDays(offset), start is null ? null : TimeOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            end is null ? null : TimeOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture), pause, kind, fraction, piece, workers, area, away);

    [Fact]
    public void Duration_IsModOfEndMinusStartMinusBreak()
    {
        // F = MOD(D-C-E;1): 07:00 bis 16:00 mit 0:30 Pause = 8:30.
        TimesheetCalculator.Minutes(new TimeOnly(7, 0), new TimeOnly(16, 0), 30).ShouldBe(510);
        // Ohne Pause.
        TimesheetCalculator.Minutes(new TimeOnly(6, 15), new TimeOnly(14, 45), null).ShouldBe(510);
        // Über Mitternacht: MOD macht aus dem negativen Wert den Rest des Tages (22:00 bis 06:00, 0:30 Pause = 7:30).
        TimesheetCalculator.Minutes(new TimeOnly(22, 0), new TimeOnly(6, 0), 30).ShouldBe(450);
        // Pause größer als die Anwesenheit: MOD liefert wie Excel den positiven Rest (1 h − 2 h = 23 h).
        TimesheetCalculator.Minutes(new TimeOnly(8, 0), new TimeOnly(9, 0), 120).ShouldBe(1380);
        // Ohne Anfang oder Ende keine Dauer.
        TimesheetCalculator.Minutes(new TimeOnly(7, 0), null, 30).ShouldBe(0);
        TimesheetCalculator.Minutes(null, null, null).ShouldBe(0);
    }

    [Fact]
    public void Wage_IsDurationTimes24TimesHourlyRate_PlusSupplement()
    {
        // J = F*24*$M$6, K = F*24*$M$7, L = J+K (ungerundet wie Excel).
        var result = TimesheetCalculator.Day(Day(0, "07:00", "16:00", 30), hourlyRate: 18.75m, supplement: 1.5m);
        result.Minutes.ShouldBe(510);
        result.Hours.ShouldBe(8.5m);
        result.Wage.ShouldBe(159.375m);
        result.Supplement.ShouldBe(12.75m);
        result.Total.ShouldBe(172.125m);

        // Ungerade Minuten: 7:20 Stunden × 18,75 € = 137,50 €.
        TimesheetCalculator.Day(Day(1, "07:00", "14:50", 30), 18.75m, 0).Wage.ShouldBe(137.5m);
        // Leerer Tag: alles 0.
        TimesheetCalculator.Day(Day(2, null, null, null), 18.75m, 1.5m).Total.ShouldBe(0);
    }

    [Fact]
    public void Totals_SumColumnsAndCountDayKinds()
    {
        var days = new[]
        {
            Day(0, "07:00", "16:00", 30, piece: 120.5m, workers: 2, area: 80, away: true),
            Day(1, "07:00", "15:30", 30, piece: 80m, workers: 3, area: 45.25m),
            Day(2, null, null, null, TimesheetDayKind.Vacation),
            Day(3, "07:00", "11:00", null, TimesheetDayKind.Vacation, 0.5m),
            Day(4, null, null, null, TimesheetDayKind.Sick),
            Day(7, null, null, null, TimesheetDayKind.Holiday),
            Day(8, null, null, null, TimesheetDayKind.Unpaid),
            Day(9, null, null, null, TimesheetDayKind.BadWeather),
        };
        var totals = TimesheetCalculator.Totals(days, 20m, 0);
        totals.Minutes.ShouldBe(510 + 480 + 240);
        totals.Hours.ShouldBe(20.5m);
        totals.Wage.ShouldBe(410m);
        totals.Piece.ShouldBe(200.5m);
        totals.Area.ShouldBe(125.25m);
        totals.AwayDays.ShouldBe(1);
        totals.VacationDays.ShouldBe(1.5m);
        totals.SickDays.ShouldBe(1m);
        totals.HolidayDays.ShouldBe(1m);
        totals.UnpaidDays.ShouldBe(1m);
        totals.BadWeatherDays.ShouldBe(1m);
    }

    [Fact]
    public void WageTypes_FollowTheTemplate_AndGrossIsTheSumOfAmounts()
    {
        var totals = new TimesheetTotals(Minutes: 9600, Hours: 160, Wage: 3000, Supplement: 0, Total: 3000, Piece: 200.5m, Area: 0, AwayDays: 0,
            VacationDays: 2, SickDays: 3, HolidayDays: 1, UnpaidDays: 1, BadWeatherDays: 0, OtherPaidDays: 0);
        var wages = TimesheetCalculator.Wages(totals, new TimesheetWageInput(18.75m, 0, 8, BadWeatherHours: 4, BadWeatherFactor: 12.5m,
            ChristmasBonus: 500, AdvancePayment: 1000));
        var lines = wages.Lines.ToDictionary(l => l.Key);

        // Akkordlohn: Menge = Betrag = SUMME(G9:G39), Faktor 0.
        lines["piecework"].Quantity.ShouldBe(200.5m);
        lines["piecework"].Amount.ShouldBe(200.5m);
        lines["piecework"].Factor.ShouldBe(0);
        // Urlaub: K42 = F42*I42 mit I42 = Stundenlohn; Menge = Urlaubstage × 8 Stunden.
        lines["vacation"].Quantity.ShouldBe(16);
        lines["vacation"].Amount.ShouldBe(300m);
        // Unbezahlter Urlaub: Einheit Tag, Faktor 0.
        lines["unpaid"].Unit.ShouldBe("Tag");
        lines["unpaid"].Quantity.ShouldBe(1);
        lines["unpaid"].Amount.ShouldBe(0);
        // Feiertag und Lohnfortzahlung: Stunden × Stundenlohn.
        lines["holiday"].Amount.ShouldBe(150m);
        lines["sickPay"].Quantity.ShouldBe(24);
        lines["sickPay"].Amount.ShouldBe(450m);
        // Weihnachtsgeld pauschal, schlecht Wetter = Stunden × eigener Faktor.
        lines["christmas"].Amount.ShouldBe(500);
        lines["badWeather"].Amount.ShouldBe(50m);
        lines.ContainsKey("otherPaid").ShouldBeFalse();

        // M48 = SUMME(K41:L47); der Abschlag wird ausgewiesen, nicht abgezogen.
        wages.Gross.ShouldBe(200.5m + 300 + 0 + 150 + 450 + 500 + 50);
        wages.Advance.ShouldBe(1000);
        wages.TimeWageHours.ShouldBe(160);
        wages.PaidHours.ShouldBe(160 + 16 + 8 + 24 + 4);
        wages.Lines.Select(l => l.Name).ShouldBe(["Akkordlohn", "Urlaub", "unbezahlter Urlaub", "Feiertag", "Lohnfortzahlung", "Weihnachtsgeld", "schlecht Wetter"]);
    }

    [Fact]
    public void WageTypes_ManualQuantitiesWin_AndOtherPaidAbsenceAppearsOnlyWhenUsed()
    {
        var totals = TimesheetCalculator.Totals([Day(0, null, null, null, TimesheetDayKind.Vacation), Day(1, null, null, null, TimesheetDayKind.OtherPaid)], 20, 0);
        var wages = TimesheetCalculator.Wages(totals, new TimesheetWageInput(20m, 0, 7.5m, VacationHours: 10));
        var vacation = wages.Lines.Single(l => l.Key == "vacation");
        vacation.Quantity.ShouldBe(10);
        vacation.Amount.ShouldBe(200);
        vacation.Computed.ShouldBeFalse();
        var other = wages.Lines.Single(l => l.Key == "otherPaid");
        other.Quantity.ShouldBe(7.5m);
        other.Amount.ShouldBe(150);
        wages.Gross.ShouldBe(350);
    }

    [Fact]
    public void Year_RemainingVacationAndSickTotalsRunAlongThePeriods()
    {
        var holidays = new HashSet<DateOnly> { new(2027, 3, 26), new(2027, 3, 29) }; // Karfreitag, Ostermontag
        bool IsWorkDay(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !holidays.Contains(d);
        var days = new List<TimesheetYearDay>();
        // Urlaub Mo 04.01. bis Fr 08.01. und Mo 11.01.: ein Zeitraum über das Wochenende (6 Tage).
        for (var d = new DateOnly(2027, 1, 4); d <= new DateOnly(2027, 1, 11); d = d.AddDays(1))
        {
            if (IsWorkDay(d))
            {
                days.Add(new TimesheetYearDay(d, false, 1));
            }
        }

        days.Add(new TimesheetYearDay(new DateOnly(2027, 2, 15), false, 0.5m));
        // Do 25.03. und Di 30.03.: Feiertage und Wochenende dazwischen, also ein Zeitraum.
        days.Add(new TimesheetYearDay(new DateOnly(2027, 3, 25), false, 1));
        days.Add(new TimesheetYearDay(new DateOnly(2027, 3, 30), false, 1));
        days.Add(new TimesheetYearDay(new DateOnly(2027, 2, 9), true, 1));
        days.Add(new TimesheetYearDay(new DateOnly(2027, 2, 10), true, 1));
        days.Add(new TimesheetYearDay(new DateOnly(2027, 4, 6), true, 1));
        var meals = new[] { 15, 12, 17, 8, 0, 0, 0, 0, 0, 0, 0, 0 };

        var year = TimesheetCalculator.Year(2027, 30, 5, days, IsWorkDay, meals);

        // R10 = P10+Q10.
        year.TotalEntitlement.ShouldBe(35);
        // R13 = R10-Q13, R14 = R13-Q14 …
        year.Vacation.Select(p => (p.Text, p.Days, p.Running)).ShouldBe([
            ("04.01. bis 11.01.2027", 6m, 29m), ("15.02.2027", 0.5m, 28.5m), ("25.03. bis 30.03.2027", 2m, 26.5m)]);
        year.VacationTaken.ShouldBe(8.5m);
        year.VacationRemaining.ShouldBe(26.5m);
        // R31 = Q31, R32 = R31+Q32 …
        year.Sick.Select(p => (p.Text, p.Days, p.Running)).ShouldBe([("09.02. bis 10.02.2027", 2m, 2m), ("06.04.2027", 1m, 3m)]);
        year.SickTotal.ShouldBe(3);
        // V20 = U12+…+U17+W12+…+W17.
        year.MealTotal.ShouldBe(52);
        year.MealDays.Count.ShouldBe(12);
    }

    [Fact]
    public void PieceSuggestion_IsAreaTimesRateDividedByWorkers()
    {
        TimesheetCalculator.PieceSuggestion(120, 3, 4.5m).ShouldBe(180m);
        TimesheetCalculator.PieceSuggestion(100, 3, 1m).ShouldBe(33.33m);
        TimesheetCalculator.PieceSuggestion(100, null, 2m).ShouldBe(200m);
        TimesheetCalculator.PieceSuggestion(100, 2, null).ShouldBeNull();
        TimesheetCalculator.PieceSuggestion(null, 2, 2m).ShouldBeNull();
    }

    [Fact]
    public void SickWithCertificate_CountsAsSickness_ForSickPayAndTheYear()
    {
        // Mo Krank, Di und Mi Krank mit AU, Do Krank mit AU halber Tag: 3,5 Krankheitstage, davon 2,5 mit AU.
        var days = new[]
        {
            Day(0, null, null, null, TimesheetDayKind.Sick), Day(1, null, null, null, TimesheetDayKind.SickCertified),
            Day(2, null, null, null, TimesheetDayKind.SickCertified), Day(3, null, null, null, TimesheetDayKind.SickCertified, 0.5m),
        };
        var totals = TimesheetCalculator.Totals(days, 20, 0);
        totals.SickDays.ShouldBe(3.5m);
        totals.SickCertifiedDays.ShouldBe(2.5m);
        // Lohnfortzahlung = Krankheitstage (mit und ohne AU) × Stunden je Tag × Stundenlohn.
        var sickPay = TimesheetCalculator.Wages(totals, new TimesheetWageInput(20, 0, 8)).Lines.Single(l => l.Key == "sickPay");
        sickPay.Quantity.ShouldBe(28);
        sickPay.Amount.ShouldBe(560);

        static bool IsWorkDay(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        var year = TimesheetCalculator.Year(2027, 30, 0, [
            new(Monday, true, 1), new(Monday.AddDays(1), true, 1, Certified: true), new(Monday.AddDays(7), true, 1, Certified: true)], IsWorkDay, []);
        year.Sick.Select(p => p.Text).ShouldBe(["01.03. bis 02.03.2027 (davon 1 mit AU)", "08.03.2027 mit AU"]);
        year.SickTotal.ShouldBe(3);
        year.SickCertifiedTotal.ShouldBe(2);
    }
}
