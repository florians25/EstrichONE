namespace EstrichOne.Api.Modules.Measurements;

/// <param name="Quantity">Ergebnis der Zeile (Anzahl mal Ansatz), auf drei Stellen gerundet; ohne gültigen Ansatz <c>null</c>.</param>
/// <param name="Deducted">Nur Aussparung und Unterbrechung: wird abgezogen (über der Grenze) oder übermessen.</param>
/// <param name="WorkingLength">Nur abgezogene Aussparung: Abwicklungslänge für das Anarbeiten in m.</param>
public sealed record MeasurementLineResult(decimal? Quantity, bool? Deducted, decimal? WorkingLength, string? Problem);

public sealed record MeasurementAreaResult(Guid Id, IReadOnlyList<MeasurementLineResult> Lines, decimal Gross, decimal Deduction, decimal Net,
    decimal? AverageThickness, int? MinThickness, int? MaxThickness, decimal? Volume);

/// <summary>Menge einer Leistung über alle Flächen, z. B. Randdämmstreifen in m.</summary>
public sealed record MeasurementTotal(MeasurementKind Kind, string Unit, decimal Quantity);

/// <summary>Fläche je Estrichart und Dicke.</summary>
public sealed record MeasurementScreedTotal(string ScreedType, int? ThicknessMillimeters, bool Heated, decimal Area, decimal? Volume);

/// <param name="Overmeasured">Übermessene Aussparungen (nicht abgezogen), zur Information.</param>
/// <param name="WorkingLength">Anarbeiten an abgezogene Aussparungen in m.</param>
public sealed record MeasurementResult(IReadOnlyList<MeasurementAreaResult> Areas, decimal Gross, decimal Deduction, decimal Overmeasured, decimal Net, decimal Volume,
    decimal WorkingLength, IReadOnlyList<MeasurementTotal> Totals, IReadOnlyList<MeasurementScreedTotal> Screeds, bool HasProblems);

/// <summary>
/// Rechnet ein Aufmaß nach den Regeln der gewählten Ausgabe der ATV DIN 18353: Jede Aussparung und jede Unterbrechung wird für sich mit der
/// Grenze verglichen (bis einschließlich Grenze übermessen, darüber vollständig abgezogen). Fugen mindern die Fläche nie. Für abgezogene
/// Aussparungen entsteht die Abwicklungslänge gesondert.
/// </summary>
internal static class MeasurementCalculator
{
    public static readonly IReadOnlyList<MeasurementKind> Lengths =
        [MeasurementKind.EdgeStrip, MeasurementKind.MovementJoint, MeasurementKind.ControlJoint, MeasurementKind.Profile, MeasurementKind.Edge];

    public static readonly IReadOnlyList<MeasurementKind> Pieces = [MeasurementKind.Step, MeasurementKind.MeasuringPoint, MeasurementKind.Fixture];

    public static string Unit(MeasurementKind kind) => Pieces.Contains(kind) ? "St" : kind is MeasurementKind.Area or MeasurementKind.Opening ? "m²" : "m";

    private static decimal Round(decimal value, int decimals = 3) => Math.Round(value, decimals, MidpointRounding.AwayFromZero);

    public static MeasurementResult Calculate(IReadOnlyList<MeasurementArea> areas, MeasurementRules rules)
    {
        var results = new List<MeasurementAreaResult>();
        var totals = Lengths.Concat(Pieces).ToDictionary(k => k, _ => 0m);
        decimal overmeasured = 0, working = 0;
        foreach (var area in areas)
        {
            var lines = area.Lines.Select(line => Line(line, rules)).ToList();
            var gross = Sum(area, lines, (l, _) => l.Kind == MeasurementKind.Area);
            var deduction = Sum(area, lines, (l, r) => l.Kind == MeasurementKind.Opening && r.Deducted == true);
            overmeasured += Sum(area, lines, (l, r) => l.Kind == MeasurementKind.Opening && r.Deducted == false);
            working += lines.Sum(l => l.WorkingLength ?? 0);
            foreach (var kind in Lengths.Concat(Pieces))
            {
                totals[kind] += Sum(area, lines, (l, _) => l.Kind == kind) - Sum(area, lines, (l, r) => l.Kind == MeasurementKind.Interruption && l.Target == kind && r.Deducted == true);
            }

            var net = Round(gross - deduction, 2);
            var points = area.ThicknessPoints;
            decimal? thickness = points.Count > 0 ? Round((decimal)points.Average(), 1) : area.ThicknessMillimeters;
            results.Add(new MeasurementAreaResult(area.Id, lines, Round(gross, 2), Round(deduction, 2), net, thickness, points.Count > 0 ? points.Min() : null,
                points.Count > 0 ? points.Max() : null, thickness is { } t ? Round(net * t / 1000m) : null));
        }

        var screeds = areas.Zip(results).GroupBy(p => (Type: string.IsNullOrWhiteSpace(p.First.ScreedType) ? "Ohne Estrichart" : p.First.ScreedType.Trim(),
                p.First.ThicknessMillimeters, p.First.Heated))
            .Select(g => new MeasurementScreedTotal(g.Key.Type, g.Key.ThicknessMillimeters, g.Key.Heated, g.Sum(p => p.Second.Net),
                g.All(p => p.Second.Volume is null) ? null : g.Sum(p => p.Second.Volume ?? 0)))
            .OrderBy(s => s.ScreedType, StringComparer.CurrentCulture).ThenBy(s => s.ThicknessMillimeters).ToList();
        return new MeasurementResult(results, results.Sum(r => r.Gross), results.Sum(r => r.Deduction), Round(overmeasured, 2), results.Sum(r => r.Net),
            Round(results.Sum(r => r.Volume ?? 0), 2), Round(working, 2),
            totals.Where(t => t.Value != 0).Select(t => new MeasurementTotal(t.Key, Unit(t.Key), Round(t.Value, 2))).ToList(), screeds,
            results.Any(r => r.Net < 0 || r.Lines.Any(l => l.Problem is not null)));
    }

    private static decimal Sum(MeasurementArea area, List<MeasurementLineResult> results, Func<MeasurementLine, MeasurementLineResult, bool> filter) =>
        area.Lines.Zip(results).Where(p => filter(p.First, p.Second)).Sum(p => p.Second.Quantity ?? 0);

    private static MeasurementLineResult Line(MeasurementLine line, MeasurementRules rules)
    {
        if (Formula.Evaluate(line.Expression, out var error) is not { } single)
        {
            return new MeasurementLineResult(null, null, null, error);
        }

        decimal quantity;
        try
        {
            quantity = Round(single * line.Count);
        }
        catch (OverflowException)
        {
            return new MeasurementLineResult(null, null, null, "Das Ergebnis ist zu groß.");
        }

        if (Math.Abs(quantity) > 10_000_000m)
        {
            return new MeasurementLineResult(null, null, null, "Das Ergebnis ist zu groß.");
        }

        if (line.Kind is not (MeasurementKind.Opening or MeasurementKind.Interruption))
        {
            return new MeasurementLineResult(quantity, null, null, null);
        }

        if (single < 0 || line.Count < 0)
        {
            return new MeasurementLineResult(null, null, null, "Aussparungen und Unterbrechungen bitte ohne Minuszeichen eingeben.");
        }

        if (line.Kind == MeasurementKind.Interruption)
        {
            return line.Target is { } target && Lengths.Contains(target)
                ? new MeasurementLineResult(quantity, single > rules.InterruptionLimit, null, null)
                : new MeasurementLineResult(quantity, null, null, "Bitte wählen, zu welchem Längenmaß die Unterbrechung gehört.");
        }

        if (single <= rules.OpeningLimit)
        {
            return new MeasurementLineResult(quantity, false, null, null);
        }

        if (!string.IsNullOrWhiteSpace(line.Perimeter))
        {
            return Formula.Evaluate(line.Perimeter, out var perimeterError) is { } perimeter && perimeter >= 0
                ? new MeasurementLineResult(quantity, true, Round(perimeter * line.Count), null)
                : new MeasurementLineResult(quantity, true, null, perimeterError ?? "Der Umfang darf nicht negativ sein.");
        }

        return Formula.Rectangle(line.Expression) is { } r
            ? new MeasurementLineResult(quantity, true, Round(2 * (r.A + r.B) * line.Count), null)
            : new MeasurementLineResult(quantity, true, null, "Bitte den Umfang der Aussparung angeben (Anarbeiten).");
    }
}
