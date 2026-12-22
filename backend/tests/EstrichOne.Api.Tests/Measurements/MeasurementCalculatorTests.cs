using EstrichOne.Api.Modules.Measurements;

namespace EstrichOne.Api.Tests.Measurements;

/// <summary>Rechenansatz und Abrechnungsregeln der ATV DIN 18353:2023-09, vor allem genau an den Grenzen.</summary>
public sealed class MeasurementCalculatorTests
{
    private static readonly MeasurementRules Rules = new(null, "ATV DIN 18353", "2023-09", 0.10m, 1.00m);

    private static MeasurementLine Line(MeasurementKind kind, string expression, decimal count = 1, MeasurementKind? target = null, string? perimeter = null) =>
        new(kind, null, count, expression, target, perimeter);

    private static MeasurementArea Area(IReadOnlyList<MeasurementLine> lines, int? thickness = null, params int[] points) =>
        new(Guid.CreateVersion7(), null, "EG", "Wohnen", "Zementestrich", thickness, false, points, lines);

    private static MeasurementResult Calculate(params MeasurementLine[] lines) => MeasurementCalculator.Calculate([Area(lines)], Rules);

    [Theory]
    [InlineData("4,20*3,85", 16.17)]
    [InlineData("4.2 x 3.85", 16.17)]
    [InlineData("(4,20 + 1,30) * 2", 11)]
    [InlineData("5 × 4 - 2 * 1,5", 17)]
    [InlineData("4*3/2", 6)]
    [InlineData("4*3:2", 6)]
    [InlineData("10-2-3", 5)]
    [InlineData("-(2-5)", 3)]
    public void Formula_Evaluates(string text, double expected) => Formula.Evaluate(text, out _).ShouldBe((decimal)expected);

    [Theory]
    [InlineData("")]
    [InlineData("4,2*")]
    [InlineData("(4*2")]
    [InlineData("4 m * 2")]
    [InlineData("1,2,3")]
    [InlineData("3/0")]
    [InlineData("99999999999999999999*99999999999999999999")]
    [InlineData("((((((((((((((((((((((((((((((((((((((((((((((((((((1))))))))))))))))))))))))))))))))))))))))))))))))))))")]
    public void Formula_ExplainsErrors(string text)
    {
        Formula.Evaluate(text, out var error).ShouldBeNull();
        error.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Openings_UpToLimit_AreOvermeasured_AndLargerOnesDeductedCompletely()
    {
        var result = Calculate(Line(MeasurementKind.Area, "10*5"), Line(MeasurementKind.Opening, "0,10"), Line(MeasurementKind.Opening, "0,4*0,4"));
        result.Gross.ShouldBe(50m);
        result.Overmeasured.ShouldBe(0.10m);
        result.Deduction.ShouldBe(0.16m);
        result.Net.ShouldBe(49.84m);
        result.WorkingLength.ShouldBe(1.60m);
        result.HasProblems.ShouldBeFalse();
    }

    [Fact]
    public void ManySmallOpenings_AreComparedOneByOne_NotAsSum()
    {
        // 20 Stützen je 0,09 m² sind zusammen 1,80 m², trotzdem kein Abzug: Die Grenze gilt je Aussparung.
        var result = Calculate(Line(MeasurementKind.Area, "100"), Line(MeasurementKind.Opening, "0,3*0,3", 20));
        result.Net.ShouldBe(100m);
        result.Overmeasured.ShouldBe(1.80m);
        result.WorkingLength.ShouldBe(0m);
    }

    [Fact]
    public void OpeningsBelowTwoAndAHalfSquareMeters_AreStillDeducted() =>
        Calculate(Line(MeasurementKind.Area, "100"), Line(MeasurementKind.Opening, "2*1,2")).Net.ShouldBe(97.60m);

    [Fact]
    public void Joints_NeverReduceTheArea()
    {
        var result = Calculate(Line(MeasurementKind.Area, "8*5"), Line(MeasurementKind.MovementJoint, "5"), Line(MeasurementKind.EdgeStrip, "2*(8+5)"));
        result.Net.ShouldBe(40m);
        result.Totals.Single(t => t.Kind == MeasurementKind.EdgeStrip).Quantity.ShouldBe(26m);
    }

    [Fact]
    public void Interruptions_UpToOneMeter_StayInTheLength_LongerOnesAreDeducted()
    {
        var result = Calculate(Line(MeasurementKind.EdgeStrip, "26"), Line(MeasurementKind.Interruption, "1,00", 3, MeasurementKind.EdgeStrip),
            Line(MeasurementKind.Interruption, "1,01", 2, MeasurementKind.EdgeStrip));
        result.Totals.Single(t => t.Kind == MeasurementKind.EdgeStrip).Quantity.ShouldBe(23.98m);
    }

    [Fact]
    public void IrregularOpening_NeedsItsPerimeter()
    {
        Calculate(Line(MeasurementKind.Area, "20"), Line(MeasurementKind.Opening, "0,785")).HasProblems.ShouldBeTrue();
        var result = Calculate(Line(MeasurementKind.Area, "20"), Line(MeasurementKind.Opening, "0,785", 2, perimeter: "3,14"));
        result.HasProblems.ShouldBeFalse();
        result.WorkingLength.ShouldBe(6.28m);
    }

    [Fact]
    public void Volume_UsesMeasuredThickness_OtherwiseThePlannedOne()
    {
        var measured = MeasurementCalculator.Calculate([Area([Line(MeasurementKind.Area, "100")], 65, 60, 70, 71)], Rules);
        measured.Areas[0].AverageThickness.ShouldBe(67m);
        measured.Areas[0].MinThickness.ShouldBe(60);
        measured.Volume.ShouldBe(6.70m);
        MeasurementCalculator.Calculate([Area([Line(MeasurementKind.Area, "100")], 65)], Rules).Volume.ShouldBe(6.50m);
    }

    [Fact]
    public void NegativeResult_IsReported() => Calculate(Line(MeasurementKind.Area, "1"), Line(MeasurementKind.Opening, "2*2")).HasProblems.ShouldBeTrue();
}
