using System.Globalization;

namespace EstrichOne.Api.Modules.Fuel;

/// <summary>Hinweis zu einem Tankbeleg (blockiert nichts; das Büro entscheidet).</summary>
/// <param name="Code">odometer_backwards, odometer_jump, consumption_unusual, duplicate, exceeds_tank, price_mismatch, price_unusual,
/// sum_mismatch, missing_liters, missing_image.</param>
public sealed record FuelWarning(string Code, string Text);

/// <summary>Beleg in der Form, die die Plausibilitätsprüfung braucht.</summary>
/// <param name="Liters">Liter Kraftstoff in den Tank des Fahrzeugs (Kanister, AdBlue und Wäsche zählen nicht zum Verbrauch).</param>
internal sealed record FuelEntry(
    Guid Id, string Number, Guid? VehicleId, Guid UserId, DateOnly Date, TimeOnly? Time, int? OdometerKm, decimal Liters, decimal AdBlueLiters,
    decimal AmountGross, FuelType FuelType, FuelReceiptStatus Status, Guid? ImageFileId, DateTimeOffset CreatedAt, string Source,
    IReadOnlyList<FuelReceiptItem> Items)
{
    public static FuelEntry Of(FuelReceipt r) => new(r.Id, r.Number, r.VehicleId, r.UserId, r.Date, r.Time, r.OdometerKm, r.TankLiters,
        r.Items.Where(i => i.Kind == FuelItemKind.AdBlue).Sum(i => i.Liters ?? 0), r.AmountGross, r.FuelType, r.Status, r.ImageFileId, r.CreatedAt,
        r.Source, r.Items.OrderBy(i => i.Position).ToList());

    /// <summary>Kraftstoff in den Tank des Fahrzeugs (nur dann zählt der Beleg zum Verbrauch).</summary>
    public bool IsFuel => Liters > 0;

    public bool Counts => Status != FuelReceiptStatus.Rejected;

    /// <summary>Vergleichsgruppe: das Fahrzeug, ohne Fahrzeug die Person.</summary>
    public Guid Group => VehicleId ?? UserId;
}

/// <summary>Gefahrene Strecke seit dem vorigen Tanken, Verbrauch und Hinweise eines Belegs.</summary>
internal sealed record FuelEvaluation(int? DistanceKm, decimal? ConsumptionPer100Km, IReadOnlyList<FuelWarning> Warnings);

/// <summary>Auswertung je Monat (Liter Kraftstoff, AdBlue, Kosten brutto, Strecke, Ø-Verbrauch).</summary>
public sealed record FuelMonthStatistics(string Month, int Receipts, decimal Liters, decimal AdBlueLiters, decimal Cost, int DistanceKm,
    decimal? AverageConsumption);

/// <summary>Auswertung eines Fahrzeugs im Zeitraum, mit Monaten.</summary>
public sealed record FuelVehicleStatistics(Guid VehicleId, string VehicleName, string? Identifier, int Receipts, decimal Liters, decimal AdBlueLiters,
    decimal Cost, int DistanceKm, decimal? AverageConsumption, int? LastOdometerKm, IReadOnlyList<FuelMonthStatistics> Months);

/// <summary>
/// Plausibilität und Verbrauch (Tanken von voll zu voll): Der Verbrauch eines Belegs sind seine Liter auf die Strecke seit dem
/// vorigen Kraftstoffbeleg desselben Fahrzeugs mit Kilometerstand. Abgelehnte Belege zählen nicht mit.
/// </summary>
internal static class FuelAnalysis
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Ohne Vergleichswerte des Fahrzeugs gelten Verbräuche außerhalb dieses Bereichs (l/100 km) als auffällig.</summary>
    public const decimal PlausibleMin = 3m;
    public const decimal PlausibleMax = 45m;

    /// <summary>Plausible Literpreise in Euro (brutto) für Kraftstoff und AdBlue.</summary>
    public const decimal FuelPriceMin = 1.00m;
    public const decimal FuelPriceMax = 3.50m;
    public const decimal AdBluePriceMin = 0.30m;
    public const decimal AdBluePriceMax = 4.00m;

    /// <summary>Mehr Kilometer seit dem vorigen Tanken gelten als auffällig (Tippfehler im Kilometerstand oder fehlender Beleg).</summary>
    public const int DistanceMax = 2500;

    public static IReadOnlyDictionary<Guid, FuelEvaluation> Evaluate(IReadOnlyCollection<FuelEntry> entries, IReadOnlyDictionary<Guid, decimal?> tankCapacities)
    {
        var result = new Dictionary<Guid, FuelEvaluation>();
        foreach (var vehicle in entries.GroupBy(e => e.Group))
        {
            var ordered = vehicle.OrderBy(e => e.Date).ThenBy(e => e.OdometerKm ?? int.MaxValue).ThenBy(e => e.CreatedAt).ToList();
            var counted = ordered.Where(e => e.Counts).ToList();
            var segments = new Dictionary<Guid, (int Distance, decimal Consumption)>();
            FuelEntry? previousFuel = null;
            foreach (var entry in counted.Where(e => e.IsFuel && e.OdometerKm is not null))
            {
                if (previousFuel is { OdometerKm: { } before } && entry.OdometerKm > before)
                {
                    var distance = entry.OdometerKm.Value - before;
                    segments[entry.Id] = (distance, Math.Round(entry.Liters / distance * 100m, 1));
                }

                previousFuel = entry;
            }

            var typical = Median(segments.Values.Select(s => s.Consumption).ToList());
            tankCapacities.TryGetValue(vehicle.Key, out var tank);
            foreach (var entry in ordered)
            {
                var warnings = new List<FuelWarning>();
                var withOdometer = counted.Where(e => e.OdometerKm is not null && e.Id != entry.Id).ToList();
                if (entry.OdometerKm is { } km)
                {
                    var earlierHigher = withOdometer.Where(e => e.Date < entry.Date && e.OdometerKm > km).OrderByDescending(e => e.Date).FirstOrDefault();
                    var laterLower = withOdometer.Where(e => e.Date > entry.Date && e.OdometerKm < km).OrderBy(e => e.Date).FirstOrDefault();
                    if (earlierHigher is not null)
                    {
                        warnings.Add(new("odometer_backwards",
                            $"Kilometerstand {Km(km)} ist kleiner als beim früheren Beleg {earlierHigher.Number} ({Km(earlierHigher.OdometerKm!.Value)} am {Day(earlierHigher.Date)})."));
                    }
                    else if (laterLower is not null)
                    {
                        warnings.Add(new("odometer_backwards",
                            $"Kilometerstand {Km(km)} ist größer als beim späteren Beleg {laterLower.Number} ({Km(laterLower.OdometerKm!.Value)} am {Day(laterLower.Date)})."));
                    }
                    else if (withOdometer.Where(e => e.Date < entry.Date || (e.Date == entry.Date && e.OdometerKm <= km)).MaxBy(e => e.OdometerKm) is { } previous
                        && km - previous.OdometerKm!.Value > DistanceMax)
                    {
                        warnings.Add(new("odometer_jump",
                            $"Seit dem Beleg {previous.Number} ({Km(previous.OdometerKm!.Value)} am {Day(previous.Date)}) wären es {Km(km - previous.OdometerKm!.Value)}. Bitte den Kilometerstand prüfen."));
                    }
                }

                warnings.AddRange(ItemWarnings(entry.Items));

                segments.TryGetValue(entry.Id, out var segment);
                var hasSegment = segments.ContainsKey(entry.Id);
                if (hasSegment && IsUnusual(segment.Consumption, typical, segments.Count))
                {
                    warnings.Add(new("consumption_unusual", typical is { } t && segments.Count >= 3
                        ? $"Verbrauch {Number(segment.Consumption)} l/100 km weicht stark vom üblichen Wert dieses Fahrzeugs ab (Ø {Number(t)} l/100 km)."
                        : $"Verbrauch {Number(segment.Consumption)} l/100 km ist auffällig (Strecke {Km(segment.Distance)} seit dem vorigen Tanken)."));
                }

                var duplicate = ordered.FirstOrDefault(e => e.Id != entry.Id && e.Counts && e.Date == entry.Date && e.AmountGross == entry.AmountGross
                    && (e.Time is null || entry.Time is null || e.Time == entry.Time));
                if (duplicate is not null)
                {
                    warnings.Add(new("duplicate", entry.VehicleId is null
                        ? $"Möglicher Doppelbeleg: {duplicate.Number} hat denselben Betrag am selben Tag für diese Person."
                        : $"Möglicher Doppelbeleg: {duplicate.Number} hat denselben Betrag am selben Tag für dieses Fahrzeug."));
                }

                if (entry.IsFuel && tank is { } capacity && entry.Liters > capacity)
                {
                    warnings.Add(new("exceeds_tank", $"{Number(entry.Liters)} l sind mehr, als in den Tank passt ({Number(capacity)} l)."));
                }

                if (entry.ImageFileId is null && entry.Source != "import")
                {
                    warnings.Add(new("missing_image", "Kein Belegfoto vorhanden."));
                }

                result[entry.Id] = new FuelEvaluation(hasSegment ? segment.Distance : null, hasSegment ? segment.Consumption : null, warnings);
            }
        }

        return result;
    }

    /// <summary>
    /// Hinweise zu den Positionen: Literpreis außerhalb des üblichen Bereichs, Abweichung vom Literpreis laut Beleg (mehr als
    /// 2 Cent), Kraftstoff ohne Menge.
    /// </summary>
    internal static IEnumerable<FuelWarning> ItemWarnings(IReadOnlyList<FuelReceiptItem> items)
    {
        foreach (var item in items)
        {
            var label = items.Count > 1 ? $"Position {item.Position}: " : string.Empty;
            if (item.Kind is FuelItemKind.Diesel or FuelItemKind.Petrol or FuelItemKind.AdBlue && item.Liters is null)
            {
                yield return new("missing_liters", $"{label}Menge in Litern fehlt, der Literpreis lässt sich nicht prüfen.");
                continue;
            }

            if (item.PricePerLiter is not { } price)
            {
                continue;
            }

            if (item.StatedPricePerLiter is { } stated && Math.Abs(stated - price) > 0.02m)
            {
                yield return new("price_mismatch",
                    $"{label}Literpreis laut Beleg {Price(stated)}, aus Menge und Betrag ergeben sich {Price(price)}. Bitte Menge und Betrag prüfen.");
            }
            else if (IsUnusualPrice(item.Kind, price))
            {
                yield return new("price_unusual", $"{label}Literpreis {Price(price)} ist ungewöhnlich. Bitte Menge und Betrag prüfen.");
            }
        }
    }

    /// <summary>Kraftstoff außerhalb 1,00 bis 3,50 €/l, AdBlue außerhalb 0,30 bis 4,00 €/l.</summary>
    internal static bool IsUnusualPrice(FuelItemKind kind, decimal price) => kind switch
    {
        FuelItemKind.Diesel or FuelItemKind.Petrol => price is < FuelPriceMin or > FuelPriceMax,
        FuelItemKind.AdBlue => price is < AdBluePriceMin or > AdBluePriceMax,
        _ => false,
    };

    internal static string Price(decimal value) => value.ToString("0.000", German) + " €/l";

    /// <summary>Auffällig: unter der Hälfte bzw. über dem 1,6-Fachen des üblichen Werts (ab drei Vergleichswerten), sonst außerhalb 3–45 l/100 km.</summary>
    internal static bool IsUnusual(decimal consumption, decimal? typical, int comparisons) =>
        typical is { } t && comparisons >= 3
            ? consumption < t * 0.5m || consumption > t * 1.6m
            : consumption is < PlausibleMin or > PlausibleMax;

    public static IReadOnlyList<FuelVehicleStatistics> Statistics(IReadOnlyCollection<FuelEntry> entries, IReadOnlyDictionary<Guid, FuelEvaluation> evaluations,
        IReadOnlyDictionary<Guid, (string Name, string? Identifier)> vehicles, DateOnly from, DateOnly to)
    {
        var inRange = entries.Where(e => e.Counts && e.VehicleId != null && e.Date >= from && e.Date <= to).ToList();
        return inRange.GroupBy(e => e.VehicleId!.Value).Select(group =>
        {
            var months = group.GroupBy(e => e.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture)).OrderBy(m => m.Key)
                .Select(m => Summarize(m.Key, m.ToList(), evaluations)).ToList();
            var total = Summarize("", group.ToList(), evaluations);
            var name = vehicles.TryGetValue(group.Key, out var v) ? v : ("Unbekanntes Fahrzeug", null);
            var lastKm = entries.Where(e => e.VehicleId == group.Key && e.Counts && e.OdometerKm is not null).Select(e => e.OdometerKm).Max();
            return new FuelVehicleStatistics(group.Key, name.Name, name.Identifier, total.Receipts, total.Liters, total.AdBlueLiters, total.Cost,
                total.DistanceKm, total.AverageConsumption, lastKm, months);
        }).OrderByDescending(s => s.Cost).ThenBy(s => s.VehicleName, StringComparer.CurrentCulture).ToList();
    }

    private static FuelMonthStatistics Summarize(string month, List<FuelEntry> entries, IReadOnlyDictionary<Guid, FuelEvaluation> evaluations)
    {
        var fuel = entries.Where(e => e.IsFuel).ToList();
        var measured = fuel.Where(e => evaluations.TryGetValue(e.Id, out var ev) && ev.DistanceKm is not null).ToList();
        var distance = measured.Sum(e => evaluations[e.Id].DistanceKm!.Value);
        decimal? average = distance > 0 ? Math.Round(measured.Sum(e => e.Liters) / distance * 100m, 1) : null;
        return new FuelMonthStatistics(month, entries.Count, fuel.Sum(e => e.Liters), entries.Sum(e => e.AdBlueLiters),
            entries.Sum(e => e.AmountGross), distance, average);
    }

    private static decimal? Median(List<decimal> values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : Math.Round((values[middle - 1] + values[middle]) / 2m, 1);
    }

    internal static string Number(decimal value) => value.ToString("#,##0.##", German);

    internal static string Km(int value) => value.ToString("#,##0", German) + " km";

    internal static string Day(DateOnly day) => day.ToString("dd.MM.yyyy", German);
}
