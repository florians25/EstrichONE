using EstrichOne.Api.Modules.Planning;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>Ruhepausen nach § 4 Arbeitszeitgesetz: Grenzen an 6 und 9 Stunden Arbeitszeit, Lücken ab 15 Minuten als Pause.</summary>
public sealed class BreakRulesTests
{
    private static (TimeOnly, TimeOnly) Span(int fromHour, int fromMinute, int toHour, int toMinute) =>
        (new TimeOnly(fromHour, fromMinute), new TimeOnly(toHour, toMinute));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(360, 0)]
    [InlineData(361, 30)]
    [InlineData(540, 30)]
    [InlineData(541, 45)]
    public void Required_FollowsTheLimitsOfWorkingTime(int work, int expected) => BreakRules.Required(work).ShouldBe(expected);

    [Theory]
    // Anwesenheit (von, bis) → Pause und Arbeitszeit in Minuten.
    [InlineData(6, 0, 12, 0, 0, 360)]
    [InlineData(6, 0, 12, 30, 30, 360)]
    [InlineData(6, 0, 12, 10, 15, 355)]
    [InlineData(6, 0, 13, 0, 30, 390)]
    [InlineData(6, 0, 15, 30, 30, 540)]
    [InlineData(6, 0, 15, 40, 40, 540)]
    [InlineData(6, 0, 15, 45, 45, 540)]
    [InlineData(6, 0, 18, 0, 45, 675)]
    public void Calculate_UsesWorkingTime_NotPresence(int fromHour, int fromMinute, int toHour, int toMinute, int pause, int work)
    {
        var result = BreakRules.Calculate([Span(fromHour, fromMinute, toHour, toMinute)])!.Value;
        result.BreakMinutes.ShouldBe(pause);
        result.WorkMinutes.ShouldBe(work);
        (result.BreakMinutes + result.WorkMinutes).ShouldBe((int)(new TimeOnly(toHour, toMinute) - new TimeOnly(fromHour, fromMinute)).TotalMinutes);
    }

    [Fact]
    public void Gaps_FromFifteenMinutes_CountAsBreak_AndAtLeastTheStatutoryMinimum()
    {
        // 90 Minuten Lücke sind mehr als das Minimum: Pause 1:30.
        var split = BreakRules.Calculate([Span(6, 30, 11, 0), Span(12, 30, 16, 45)])!.Value;
        split.BreakMinutes.ShouldBe(90);
        split.WorkMinutes.ShouldBe(525);

        // 20 Minuten Lücke werden angerechnet und auf 30 Minuten ergänzt.
        var topped = BreakRules.Calculate([Span(7, 0, 11, 0), Span(11, 20, 15, 0)])!.Value;
        topped.BreakMinutes.ShouldBe(30);
        topped.WorkMinutes.ShouldBe(450);

        // 10 Minuten Lücke sind keine Pause und zählen als Arbeitszeit.
        BreakRules.CreditedGaps([Span(7, 0, 11, 0), Span(11, 10, 12, 0)]).ShouldBe(0);
        BreakRules.Calculate([Span(7, 0, 11, 0), Span(11, 10, 12, 0)])!.Value.BreakMinutes.ShouldBe(0);
    }

    [Fact]
    public void Overlaps_AreNoGap_AndEmptyDaysHaveNoResult()
    {
        BreakRules.CreditedGaps([Span(7, 0, 15, 0), Span(13, 0, 14, 0), Span(15, 30, 16, 0)]).ShouldBe(30);
        BreakRules.Calculate([]).ShouldBeNull();
        BreakRules.Break(0).ShouldBe(0);
    }
}
