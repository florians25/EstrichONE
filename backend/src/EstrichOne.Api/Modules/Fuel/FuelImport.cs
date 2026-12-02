using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Infrastructure.Spreadsheets;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Planning.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Fuel;

/// <summary>Position einer gelesenen Excel-Zeile.</summary>
public sealed record FuelImportItem(FuelItemKind Kind, FuelItemUse Use, decimal? Liters, decimal? Amount, decimal? StatedPricePerLiter);

/// <summary>Gelesene Zeile der Excel-Tankliste mit Fehlern (Zeile wird nicht übernommen) und Hinweisen.</summary>
/// <param name="Row">Zeilennummer in Excel.</param>
/// <param name="ImportKey">Kennung der Zeile: Ein erneuter Import derselben Liste legt nichts doppelt an.</param>
/// <param name="VehicleHint">Fahrzeugangabe aus der Liste (z. B. Kennzeichen in der Spalte Kilometerstand).</param>
/// <param name="VehicleId">Zugeordnetes Fahrzeug aus „Geräte &amp; Fahrzeuge“.</param>
/// <param name="SheetTotal">Summe laut Liste (zum Vergleich mit der Summe der Positionen).</param>
/// <param name="AlreadyImported">Diese Zeile wurde bereits übernommen und wird übersprungen.</param>
public sealed record FuelImportRow(int Row, string ImportKey, DateOnly? Date, TimeOnly? Time, string Name, string? Station, int? OdometerKm,
    string? VehicleHint, Guid? VehicleId, IReadOnlyList<FuelImportItem> Items, decimal Total, decimal? SheetTotal, IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings, bool AlreadyImported);

/// <summary>Name aus der Liste mit Vorschlag für den Benutzer.</summary>
public sealed record FuelImportName(string Name, int Rows, Guid? SuggestedUserId, string? SuggestedUserName);

/// <summary>Abweichung zwischen „Einzeln berechnet“ der Liste und den Zeilen (z. B. vergessene Zeile in einer Formel).</summary>
public sealed record FuelImportCheck(string Name, string Month, decimal SheetAmount, decimal RowsAmount);

/// <summary>Vorschau einer Excel-Tankliste vor der Übernahme.</summary>
/// <param name="Title">Kopf der Liste, z. B. „Tanken ab 01.03.2026“.</param>
public sealed record FuelImportPreview(string? Title, string SheetName, int HeaderRow, IReadOnlyList<string> Columns, IReadOnlyList<FuelImportRow> Rows,
    IReadOnlyList<FuelImportName> Names, int Valid, int WithErrors, int AlreadyImported, IReadOnlyList<FuelImportCheck> Checks);

/// <summary>Zuordnung eines Namens aus der Liste: Benutzer (leer: Zeilen nicht übernehmen) und optional sein Fahrzeug.</summary>
public sealed record FuelImportMapping([property: Required, MaxLength(200)] string Name, Guid? UserId, Guid? VehicleId = null);

/// <summary>Zu übernehmende Zeile (aus der Vorschau).</summary>
public sealed record FuelImportCommitRow(int Row, [property: Required, MaxLength(80)] string ImportKey, DateOnly Date, TimeOnly? Time,
    [property: Required, MaxLength(200)] string Name, [property: MaxLength(FuelReceipt.MaxStationLength)] string? Station, int? OdometerKm, Guid? VehicleId,
    [property: Required, MinLength(1), MaxLength(FuelReceipt.MaxItems)] IReadOnlyList<FuelReceiptItemRequest> Items,
    [property: MaxLength(FuelReceipt.MaxNotesLength)] string? Notes = null);

/// <param name="MarkChecked">Übernommene Belege gleich als geprüft markieren (Altdaten).</param>
public sealed record FuelImportCommitRequest(
    [property: Required, MaxLength(5000)] IReadOnlyList<FuelImportCommitRow> Rows,
    [property: Required, MaxLength(500)] IReadOnlyList<FuelImportMapping> Mappings,
    FuelPaymentMethod PaymentMethod = FuelPaymentMethod.FuelCard, bool MarkChecked = true);

public sealed record FuelImportFailure(int Row, string Message);

/// <param name="Skipped">Zeilen ohne zugeordneten Benutzer.</param>
/// <param name="AlreadyImported">Bereits früher übernommene Zeilen.</param>
public sealed record FuelImportResult(int Created, int Skipped, int AlreadyImported, IReadOnlyList<FuelImportFailure> Failed);

/// <summary>Einstellungen der Vorschau.</summary>
/// <param name="SecondUse">Wofür die zweite Menge/Preis-Spalte steht (Standard: Kanister bzw. Maschine).</param>
/// <param name="Kind">Kraftstoff der Mengen (Standard: Diesel).</param>
internal sealed record FuelImportOptions(FuelItemUse SecondUse, FuelItemKind Kind, DateOnly Today);

/// <summary>
/// Liest die bisherige Excel-Tankliste: Kopf „Tanken ab …“, Spalten Datum, Name, Menge, Preis, Menge, Preis, Ort, „Zeit u. Preis /L“,
/// Summe, Kilometerstand (Reihenfolge beliebig, erkannt an den Überschriften) und rechts „Einzeln berechnet“ (nur zum Abgleich).
/// Mengen als Text („41,20 L“), „Wäsche“ statt Menge, Uhrzeit und Literpreis als Text („7.15 Uhr / 2,03 €“), Kilometerstände mit
/// Punkten oder „km“, Folgezeilen ohne Datum und Name (weitere Positionen desselben Belegs) werden verstanden.
/// </summary>
internal static partial class FuelImportParser
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly string[] MonthNames = ["januar", "februar", "märz", "april", "mai", "juni", "juli", "august", "september", "oktober", "november", "dezember"];

    private sealed class Columns
    {
        public int Date, Name, Station, TimePrice, Total, Odometer, Vehicle, Positions;
        public List<int> Quantities { get; } = [];
        public List<int> Prices { get; } = [];
    }

    private sealed class Draft
    {
        public int Row;
        public DateOnly? Date;
        public TimeOnly? Time;
        public string Name = string.Empty;
        public string? Station;
        public int? Odometer;
        public string? VehicleHint;
        public decimal? SheetTotal;
        public List<decimal> Prices = [];
        public bool AdBlueHint;
        public string? PositionsText;
        public List<(string? Quantity, decimal? Liters, decimal? Amount, bool Wash, bool AdBlue)> Pairs = [];
        public List<string> Errors = [];
        public List<string> Warnings = [];
    }

    public static (FuelImportPreview Preview, IReadOnlyList<FuelImportRow> Rows) Parse(XlsxSheet sheet, FuelImportOptions options,
        IReadOnlyList<VehicleInfo> vehicles, IReadOnlyList<(Guid Id, string Name)> users)
    {
        var (headerRow, columns, columnNames) = FindHeader(sheet);
        string? title = null;
        for (var r = 1; r < headerRow && title is null; r++)
        {
            for (var c = 1; c <= Math.Min(sheet.MaxColumn, 12) && title is null; c++)
            {
                if (sheet[r, c]?.Text?.Trim() is { Length: > 0 } text && text.StartsWith("Tanken", StringComparison.OrdinalIgnoreCase))
                {
                    title = text;
                }
            }
        }

        var drafts = new List<Draft>();
        Draft? previous = null;
        for (var r = headerRow + 1; r <= sheet.MaxRow; r++)
        {
            var dateCell = sheet[r, columns.Date];
            var name = Clean(sheet[r, columns.Name]?.Display);
            var quantities = columns.Quantities.Select(c => sheet[r, c]).ToList();
            var prices = columns.Prices.Select(c => sheet[r, c]).ToList();
            var station = columns.Station > 0 ? Clean(sheet[r, columns.Station]?.Display) : null;
            var timePrice = columns.TimePrice > 0 ? sheet[r, columns.TimePrice] : null;
            var total = columns.Total > 0 ? sheet[r, columns.Total] : null;
            var hasPairs = quantities.Any(c => c is { IsEmpty: false }) || prices.Any(c => c is { IsEmpty: false });
            var hasContent = hasPairs || !string.IsNullOrEmpty(name) || !string.IsNullOrEmpty(station) || total is { IsEmpty: false };
            if (!hasContent)
            {
                // Leere Zeilen und Monatstrenner (nur ein Datum in der Spalte Kilometerstand) überspringen.
                continue;
            }

            var dateEmpty = dateCell is null || dateCell.IsEmpty;
            if (dateEmpty && string.IsNullOrEmpty(name) && previous is not null && (hasPairs || total is { IsEmpty: false }))
            {
                // Folgezeile: weitere Mengen und Preise desselben Belegs (mehr als zwei Vorgänge auf einem Beleg).
                ReadPairs(previous, quantities, prices);
                previous.Station ??= station;
                if (timePrice is not null)
                {
                    ReadTimePrice(previous, timePrice);
                }

                if (Amount(total) is { } continuedTotal)
                {
                    previous.SheetTotal = continuedTotal;
                }

                if (columns.Odometer > 0 && previous.Odometer is null && previous.VehicleHint is null)
                {
                    ReadOdometer(previous, sheet[r, columns.Odometer]);
                }

                continue;
            }

            var draft = new Draft { Row = r, Name = name ?? string.Empty, Station = station };
            if (!dateEmpty)
            {
                draft.Date = ReadDate(dateCell!);
                if (draft.Date is null)
                {
                    draft.Errors.Add($"Datum „{dateCell!.Display}“ ist nicht lesbar.");
                }
            }
            else if (previous?.Date is { } inherited)
            {
                draft.Date = inherited;
                draft.Warnings.Add($"Kein Datum: übernommen aus der Zeile darüber ({inherited.ToString("dd.MM.yyyy", German)}).");
            }
            else
            {
                draft.Errors.Add("Datum fehlt.");
            }

            if (draft.Date is { } day && (day > options.Today.AddDays(1) || day < options.Today.AddYears(-3)))
            {
                draft.Errors.Add("Das Datum liegt in der Zukunft oder mehr als drei Jahre zurück.");
            }

            if (string.IsNullOrEmpty(draft.Name))
            {
                draft.Errors.Add("Name fehlt.");
            }

            ReadPairs(draft, quantities, prices);
            if (timePrice is not null)
            {
                ReadTimePrice(draft, timePrice);
            }

            draft.SheetTotal = Amount(total);
            if (total is { IsEmpty: false } && draft.SheetTotal is null)
            {
                draft.Warnings.Add($"Summe „{total.Display}“ ist nicht lesbar.");
            }

            if (columns.Odometer > 0)
            {
                ReadOdometer(draft, sheet[r, columns.Odometer]);
            }

            if (columns.Vehicle > 0 && Clean(sheet[r, columns.Vehicle]?.Display) is { } vehicleText)
            {
                draft.VehicleHint = vehicleText;
            }

            if (columns.Positions > 0)
            {
                draft.PositionsText = Clean(sheet[r, columns.Positions]?.Display);
            }

            drafts.Add(draft);
            previous = draft;
        }

        var rows = new List<FuelImportRow>();
        var occurrences = new Dictionary<string, int>();
        foreach (var draft in drafts)
        {
            var items = BuildItems(draft, options);
            var vehicleId = MatchVehicle(draft.VehicleHint, vehicles);
            if (draft.VehicleHint is { } hint && vehicleId is null)
            {
                draft.Warnings.Add($"Fahrzeugangabe „{hint}“ passt zu keinem Fahrzeug aus „Geräte & Fahrzeuge“. Sie wird als Notiz übernommen.");
            }

            var totalOfItems = items.Sum(i => i.Amount ?? 0);
            if (draft.SheetTotal is { } sheetTotal && items.Count > 0 && Math.Abs(sheetTotal - totalOfItems) > 0.01m)
            {
                draft.Warnings.Add($"Summe laut Liste {Money(sheetTotal)}, die Positionen ergeben {Money(totalOfItems)}. Übernommen werden die Positionen.");
            }

            var key = Key(draft, items, occurrences);
            rows.Add(new FuelImportRow(draft.Row, key, draft.Date, draft.Time, draft.Name, draft.Station, draft.Odometer, draft.VehicleHint, vehicleId, items,
                totalOfItems, draft.SheetTotal, draft.Errors, draft.Warnings, false));
        }

        var names = rows.Where(r => r.Name.Length > 0).GroupBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g =>
            {
                var user = SuggestUser(g.Key, users);
                return new FuelImportName(g.First().Name, g.Count(), user?.Id, user?.Name);
            }).OrderBy(n => n.Name, StringComparer.CurrentCulture).ToList();
        var checks = Checks(sheet, rows, title);
        var preview = new FuelImportPreview(title, sheet.Name, headerRow, columnNames, rows, names, rows.Count(r => r.Errors.Count == 0),
            rows.Count(r => r.Errors.Count > 0), 0, checks);
        return (preview, rows);
    }

    private static (int Row, Columns Columns, IReadOnlyList<string> Names) FindHeader(XlsxSheet sheet)
    {
        for (var r = 1; r <= Math.Min(sheet.MaxRow, 40); r++)
        {
            var dateColumn = 0;
            for (var c = 1; c <= sheet.MaxColumn; c++)
            {
                if (Normalize(sheet[r, c]?.Text) == "datum")
                {
                    dateColumn = c;
                    break;
                }
            }

            if (dateColumn == 0)
            {
                continue;
            }

            var columns = new Columns { Date = dateColumn };
            var names = new List<string>();
            // Bis zur ersten leeren Überschrift lesen: rechts daneben folgt oft „Einzeln berechnet“ mit eigenen Überschriften.
            for (var c = dateColumn; c <= sheet.MaxColumn; c++)
            {
                var raw = sheet[r, c]?.Text?.Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    break;
                }

                var text = Normalize(raw);
                names.Add($"{XlsxSheet.ColumnName(c)}: {raw}");
                switch (text)
                {
                    case "datum": break;
                    case "name" or "mitarbeiter" or "fahrer": columns.Name = columns.Name == 0 ? c : columns.Name; break;
                    case "menge" or "liter" or "menge (l)": columns.Quantities.Add(c); break;
                    case "preis" or "betrag" or "preis (€)": columns.Prices.Add(c); break;
                    case "ort" or "tankstelle": columns.Station = c; break;
                    case "summe" or "gesamt": columns.Total = c; break;
                    case "fahrzeug" or "kennzeichen": columns.Vehicle = c; break;
                    case "positionen": columns.Positions = c; break;
                    default:
                        if (text.Contains("zeit", StringComparison.Ordinal))
                        {
                            columns.TimePrice = c;
                        }
                        else if (text.Contains("kilometer", StringComparison.Ordinal) || text is "km" or "km-stand")
                        {
                            columns.Odometer = c;
                        }

                        break;
                }
            }

            if (columns.Name == 0 || (columns.Quantities.Count == 0 && columns.Prices.Count == 0 && columns.Total == 0))
            {
                throw new XlsxFormatException("Die Überschriften „Datum“, „Name“ und „Menge“ bzw. „Preis“ wurden nicht gefunden. Bitte die Tankliste im bisherigen Aufbau hochladen.");
            }

            return (r, columns, names);
        }

        throw new XlsxFormatException("In den ersten 40 Zeilen steht keine Überschrift „Datum“. Bitte die Tankliste im bisherigen Aufbau hochladen.");
    }

    private static void ReadPairs(Draft draft, List<XlsxCell?> quantities, List<XlsxCell?> prices)
    {
        var count = Math.Max(quantities.Count, prices.Count);
        for (var i = 0; i < count; i++)
        {
            var quantity = i < quantities.Count ? quantities[i] : null;
            var price = i < prices.Count ? prices[i] : null;
            if ((quantity is null || quantity.IsEmpty) && (price is null || price.IsEmpty))
            {
                continue;
            }

            var text = quantity?.Text?.Trim();
            var lowered = text?.ToLowerInvariant() ?? string.Empty;
            var wash = lowered.Contains("wäsch", StringComparison.Ordinal) || lowered.Contains("wasch", StringComparison.Ordinal);
            var adBlue = lowered.Replace(" ", string.Empty, StringComparison.Ordinal).Contains("adblue", StringComparison.Ordinal);
            decimal? liters = quantity?.Number is { } n ? (decimal)Math.Round(n, 2) : wash ? null : Decimal(text);
            if (!wash && liters is null && !string.IsNullOrEmpty(text) && !adBlue)
            {
                draft.Warnings.Add($"Menge „{text}“ ist nicht lesbar.");
            }

            var amount = Amount(price);
            if (price is { IsEmpty: false } && amount is null)
            {
                draft.Warnings.Add($"Preis „{price.Display}“ ist nicht lesbar.");
            }

            draft.Pairs.Add((text, liters, amount, wash, adBlue));
        }
    }

    private static void ReadTimePrice(Draft draft, XlsxCell cell)
    {
        if (cell.Number is { } number)
        {
            // Nur ein Literpreis als Zahl (z. B. 1,89).
            if (number is > 0.2 and < 10)
            {
                draft.Prices.Add(Math.Round((decimal)number, 3));
            }

            return;
        }

        var text = cell.Text ?? string.Empty;
        var rest = text;
        var match = TimeWithUhr().Match(text);
        if (!match.Success)
        {
            match = TimeAtStart().Match(text);
        }

        if (match.Success && int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) is var hour and <= 23
            && int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) is var minute and <= 59)
        {
            draft.Time ??= new TimeOnly(hour, minute);
            rest = text.Remove(match.Index, match.Length);
        }
        else if (!string.IsNullOrWhiteSpace(text))
        {
            draft.Warnings.Add($"Uhrzeit in „{text.Trim()}“ ist nicht lesbar.");
        }

        if (rest.Replace(" ", string.Empty, StringComparison.Ordinal).Contains("adblue", StringComparison.OrdinalIgnoreCase))
        {
            draft.AdBlueHint = true;
        }

        foreach (Match price in PriceNumber().Matches(rest))
        {
            if (Decimal(price.Value) is { } value and > 0.2m and < 10m)
            {
                draft.Prices.Add(value);
            }
        }
    }

    private static void ReadOdometer(Draft draft, XlsxCell? cell)
    {
        if (cell is null || cell.IsEmpty)
        {
            return;
        }

        if (cell.IsDate)
        {
            draft.Warnings.Add("In der Spalte Kilometerstand steht ein Datum; es wird nicht übernommen.");
            return;
        }

        if (cell.Number is { } number)
        {
            if (number is >= 0 and <= 5_000_000)
            {
                draft.Odometer = (int)Math.Round(number);
            }

            return;
        }

        var text = cell.Text!.Trim();
        var withoutUnit = KmWords().Replace(text, string.Empty).Trim();
        var digits = withoutUnit.Replace(".", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (digits.Length is > 0 and <= 7 && digits.All(char.IsAsciiDigit))
        {
            draft.Odometer = int.Parse(digits, CultureInfo.InvariantCulture);
        }
        else
        {
            // Text wie „AB-1400“: eher eine Fahrzeugangabe als ein Kilometerstand.
            draft.VehicleHint ??= text;
        }
    }

    private static List<FuelImportItem> BuildItems(Draft draft, FuelImportOptions options)
    {
        var pairs = draft.Pairs.ToList();
        if (pairs.Count == 0 && draft.SheetTotal is { } onlyTotal and > 0)
        {
            draft.Warnings.Add("Nur die Summe ist angegeben, die Menge fehlt.");
            pairs.Add((null, null, onlyTotal, false, draft.AdBlueHint));
        }

        if (pairs.Count == 0)
        {
            draft.Errors.Add("Weder Menge noch Preis angegeben.");
            return [];
        }

        // Positionen aus einer früheren Ausgabe von EstrichONE („Diesel Fahrzeug, Diesel Kanister, Wäsche“).
        var described = (draft.PositionsText ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var literIndex = 0;
        var items = new List<FuelImportItem>();
        for (var i = 0; i < pairs.Count; i++)
        {
            var (_, liters, amount, wash, adBlue) = pairs[i];
            var kind = wash ? FuelItemKind.CarWash : adBlue || (draft.AdBlueHint && pairs.Count == 1) ? FuelItemKind.AdBlue : options.Kind;
            var use = i == 0 ? FuelItemUse.Vehicle : options.SecondUse;
            if (i < described.Length)
            {
                var word = described[i].Split(' ')[0].ToLowerInvariant();
                kind = word switch
                {
                    "diesel" => FuelItemKind.Diesel,
                    "benzin" => FuelItemKind.Petrol,
                    "adblue" => FuelItemKind.AdBlue,
                    "wäsche" => FuelItemKind.CarWash,
                    "sonstiges" => FuelItemKind.Other,
                    _ => kind,
                };
                use = described[i].Contains("Kanister", StringComparison.OrdinalIgnoreCase) ? FuelItemUse.Canister : FuelItemUse.Vehicle;
            }

            decimal? stated = null;
            if (kind != FuelItemKind.CarWash && draft.Prices.Count > 0)
            {
                stated = draft.Prices.Count == 1 ? draft.Prices[0] : literIndex < draft.Prices.Count ? draft.Prices[literIndex] : null;
                literIndex++;
            }

            if (amount is null && liters is { } l && stated is { } p)
            {
                amount = Math.Round(l * p, 2);
                draft.Warnings.Add($"Position {i + 1}: Preis fehlt, aus Menge und Literpreis errechnet ({Money(amount.Value)}).");
            }

            if (liters is null && kind is FuelItemKind.Diesel or FuelItemKind.Petrol && amount is { } a && stated is { } sp && sp > 0)
            {
                liters = Math.Round(a / sp, 2);
                draft.Warnings.Add($"Position {i + 1}: Menge fehlt, aus Preis und Literpreis errechnet ({liters.Value.ToString("0.00", German)} l).");
            }

            if (kind == FuelItemKind.CarWash)
            {
                stated = null;
                liters = null;
            }

            items.Add(new FuelImportItem(kind, kind == FuelItemKind.CarWash ? FuelItemUse.Vehicle : use, liters, amount, stated));
        }

        var missing = items.Select((item, index) => (item, index)).Where(x => x.item.Amount is null).ToList();
        if (missing.Count == 1 && draft.SheetTotal is { } total && total - items.Sum(i => i.Amount ?? 0) is var rest and > 0)
        {
            var (item, index) = missing[0];
            items[index] = item with { Amount = rest };
            draft.Warnings.Add($"Position {index + 1}: Preis fehlt, aus der Summe errechnet ({Money(rest)}).");
        }
        else if (missing.Count > 0)
        {
            draft.Errors.Add(missing.Count == 1 ? $"Position {missing[0].index + 1}: Preis fehlt." : "Preise fehlen.");
        }

        foreach (var (item, index) in items.Select((item, index) => (item, index)))
        {
            if (item.Amount is <= 0 or > 50_000)
            {
                draft.Errors.Add($"Position {index + 1}: Der Preis ist nicht plausibel.");
            }

            if (item.Liters is <= 0 or > 5000)
            {
                draft.Errors.Add($"Position {index + 1}: Die Menge ist nicht plausibel.");
            }

            if (item.Liters is null && item.Kind is FuelItemKind.Diesel or FuelItemKind.Petrol)
            {
                draft.Warnings.Add($"Position {index + 1}: Menge fehlt.");
            }
        }

        if (items.Count > FuelReceipt.MaxItems)
        {
            draft.Errors.Add($"Mehr als {FuelReceipt.MaxItems} Positionen.");
        }

        return items;
    }

    /// <summary>Kennung: Datum, Name, Uhrzeit, Positionen, Tankstelle und Kilometerstand (nicht die Zeilennummer: die Liste wächst weiter).</summary>
    private static string Key(Draft draft, IReadOnlyList<FuelImportItem> items, Dictionary<string, int> occurrences)
    {
        var text = string.Join('|', draft.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), draft.Name.ToLowerInvariant(),
            draft.Time?.ToString("HH:mm", CultureInfo.InvariantCulture), string.Join(';', items.Select(i =>
                $"{i.Liters?.ToString(CultureInfo.InvariantCulture)}/{i.Amount?.ToString(CultureInfo.InvariantCulture)}")),
            draft.Station?.ToLowerInvariant(), draft.Odometer?.ToString(CultureInfo.InvariantCulture));
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
        var count = occurrences.GetValueOrDefault(hash) + 1;
        occurrences[hash] = count;
        return count == 1 ? $"xl-{hash}" : $"xl-{hash}-{count}";
    }

    internal static Guid? MatchVehicle(string? hint, IReadOnlyList<VehicleInfo> vehicles)
    {
        var token = Compact(hint);
        if (token.Length < 2)
        {
            return null;
        }

        var exact = vehicles.Where(v => Compact(v.Identifier) == token || Compact(v.Name) == token || Compact(v.InventoryNumber) == token).ToList();
        if (exact.Count == 1)
        {
            return exact[0].Id;
        }

        var partial = vehicles.Where(v => token.Length >= 3 && (Compact(v.Identifier).EndsWith(token, StringComparison.Ordinal)
            || Compact(v.Name).Contains(token, StringComparison.Ordinal))).ToList();
        return partial.Count == 1 ? partial[0].Id : null;
    }

    internal static (Guid Id, string Name)? SuggestUser(string name, IReadOnlyList<(Guid Id, string Name)> users)
    {
        var wanted = name.Trim();
        var exact = users.Where(u => string.Equals(u.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1)
        {
            return exact[0];
        }

        var words = users.Where(u => u.Name.Split([' ', '-', ','], StringSplitOptions.RemoveEmptyEntries)
            .Any(w => string.Equals(w, wanted, StringComparison.OrdinalIgnoreCase))).ToList();
        if (words.Count == 1)
        {
            return words[0];
        }

        var first = users.Where(u => u.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() is { } f
            && wanted.Length >= 3 && f.StartsWith(wanted, StringComparison.CurrentCultureIgnoreCase)).ToList();
        return first.Count == 1 ? first[0] : null;
    }

    /// <summary>Abgleich mit „Einzeln berechnet“: Name in einer Spalte mit Überschrift „Name:“, rechts daneben „Summe &lt;Monat&gt;“.</summary>
    private static List<FuelImportCheck> Checks(XlsxSheet sheet, IReadOnlyList<FuelImportRow> rows, string? title)
    {
        var result = new List<FuelImportCheck>();
        var valid = rows.Where(r => r.Errors.Count == 0 && r.Date is not null).ToList();
        var titleYear = title is not null && YearPattern().Match(title) is { Success: true } y ? int.Parse(y.Value, CultureInfo.InvariantCulture) : (int?)null;
        for (var r = 1; r <= sheet.MaxRow; r++)
        {
            for (var c = 1; c <= sheet.MaxColumn; c++)
            {
                if (Normalize(sheet[r, c]?.Text) != "name:")
                {
                    continue;
                }

                var months = new List<(int Column, string Month)>();
                for (var mc = c + 1; mc <= sheet.MaxColumn; mc++)
                {
                    var header = Normalize(sheet[r, mc]?.Text);
                    if (!header.StartsWith("summe ", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var parts = header[6..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    var month = Array.IndexOf(MonthNames, parts.FirstOrDefault() ?? string.Empty) + 1;
                    if (month == 0)
                    {
                        continue;
                    }

                    var year = parts.Length > 1 && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var explicitYear) ? explicitYear
                        : valid.Where(v => v.Date!.Value.Month == month).GroupBy(v => v.Date!.Value.Year).OrderByDescending(g => g.Count()).Select(g => (int?)g.Key).FirstOrDefault()
                        ?? titleYear;
                    if (year is { } known)
                    {
                        months.Add((mc, $"{known:0000}-{month:00}"));
                    }
                }

                for (var pr = r + 1; pr <= Math.Min(sheet.MaxRow, r + 60); pr++)
                {
                    var person = Clean(sheet[pr, c]?.Text);
                    if (person is null)
                    {
                        continue;
                    }

                    if (Normalize(person) is "name:" or "summe")
                    {
                        break;
                    }

                    foreach (var (column, month) in months)
                    {
                        if (sheet[pr, column]?.Number is not { } sheetAmount)
                        {
                            continue;
                        }

                        var computed = valid.Where(v => string.Equals(v.Name, person, StringComparison.OrdinalIgnoreCase)
                            && v.Date!.Value.ToString("yyyy-MM", CultureInfo.InvariantCulture) == month).Sum(v => v.Total);
                        var amount = Math.Round((decimal)sheetAmount, 2);
                        if (Math.Abs(amount - computed) > 0.01m)
                        {
                            result.Add(new FuelImportCheck(person, month, amount, computed));
                        }
                    }
                }
            }
        }

        return result;
    }

    internal static DateOnly? ReadDate(XlsxCell cell)
    {
        if (cell.Date is { } date)
        {
            return DateOnly.FromDateTime(date);
        }

        if (cell.Number is { } serial && serial is > 30000 and < 80000)
        {
            return DateOnly.FromDateTime(DateTime.FromOADate(serial));
        }

        var text = cell.Text?.Trim();
        return DateOnly.TryParseExact(text, ["d.M.yyyy", "dd.MM.yyyy", "d.M.yy", "dd.MM.yy", "yyyy-MM-dd"], German, DateTimeStyles.None, out var parsed)
            ? parsed
            : null;
    }

    private static decimal? Amount(XlsxCell? cell) =>
        cell?.Number is { } number ? Math.Round((decimal)number, 2) : Decimal(cell?.Text?.Replace("€", string.Empty, StringComparison.Ordinal));

    /// <summary>„41,20 L“, „1.234,56“, „30 L“ → Zahl.</summary>
    internal static decimal? Decimal(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var match = NumberPattern().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var value = match.Value.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (value.Contains(',', StringComparison.Ordinal))
        {
            value = value.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.');
        }
        else if (value.Count(c => c == '.') == 1 && value.Split('.')[1].Length == 3 && value.Split('.')[0].Length <= 3 && value.Length > 4)
        {
            // „1.234“ (Tausenderpunkt) statt Dezimalpunkt.
            value = value.Replace(".", string.Empty, StringComparison.Ordinal);
        }

        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result) ? Math.Round(result, 3) : null;
    }

    private static string? Clean(string? text)
    {
        var cleaned = text is null ? null : Whitespace().Replace(text, " ").Trim();
        return string.IsNullOrEmpty(cleaned) ? null : cleaned;
    }

    private static string Normalize(string? text) => Whitespace().Replace(text ?? string.Empty, " ").Trim().ToLowerInvariant();

    private static string Compact(string? text) => new((text ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string Money(decimal value) => value.ToString("N2", German) + " €";

    [GeneratedRegex(@"(\d{1,2})\s*[.:]\s*(\d{2})\s*uhr", RegexOptions.IgnoreCase)]
    private static partial Regex TimeWithUhr();

    [GeneratedRegex(@"^\s*(\d{1,2})[.:](\d{2})(?!\d)")]
    private static partial Regex TimeAtStart();

    [GeneratedRegex(@"\d{1,2}[,.]\d{1,3}")]
    private static partial Regex PriceNumber();

    [GeneratedRegex(@"\d{1,3}(?:[. ]\d{3})*(?:,\d+)?|\d+(?:[.,]\d+)?")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"(?i)\bkm\b\s*:?")]
    private static partial Regex KmWords();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\b(19|20)\d{2}\b")]
    private static partial Regex YearPattern();
}

/// <summary>
/// Übernahme der bisherigen Excel-Tankliste: hochladen, Vorschau mit Fehlerliste und Namenszuordnung, dann übernehmen. Jede Zeile
/// wird ein Tankbeleg (Nummer aus dem Nummernkreis, Herkunft „Import“); bereits übernommene Zeilen werden übersprungen.
/// </summary>
internal static class FuelImportEndpoints
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public static void Map(RouteGroupBuilder fuel)
    {
        fuel.MapPost("/import/preview", PreviewAsync).WithName("PreviewFuelImport")
            .WithSummary("Excel-Tankliste (.xlsx) lesen: Zeilen mit Fehlern und Hinweisen, Namen mit Vorschlag für den Benutzer, Abgleich mit „Einzeln berechnet“")
            .Accepts<Stream>("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/octet-stream", "*/*")
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.FuelManage);
        fuel.MapPost("/import", CommitAsync).WithName("ImportFuelReceipts")
            .WithSummary("Zeilen der Vorschau als Tankbelege übernehmen (Namen auf Benutzer zugeordnet; bereits übernommene Zeilen werden übersprungen)")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.FuelManage);
    }

    private static async Task<Results<Ok<FuelImportPreview>, ProblemHttpResult>> PreviewAsync(
        HttpRequest request, EstrichOneDbContext db, FuelService service, IVehicleDirectory vehicles, CancellationToken cancellationToken,
        [FromQuery] string? secondUse = null, [FromQuery] string? kind = null)
    {
        // Zweite Menge/Preis-Spalte: Kanister bzw. Maschine (Standard) oder ein weiteres Fahrzeug; Kraftstoff Diesel (Standard) oder Benzin.
        var second = Enum.TryParse<FuelItemUse>(secondUse, ignoreCase: true, out var parsedUse) ? parsedUse : FuelItemUse.Canister;
        var fuelKind = string.Equals(kind, "petrol", StringComparison.OrdinalIgnoreCase) ? FuelItemKind.Petrol : FuelItemKind.Diesel;
        using var buffer = new MemoryStream();
        var read = new byte[81920];
        int count;
        while ((count = await request.Body.ReadAsync(read, cancellationToken)) > 0)
        {
            buffer.Write(read, 0, count);
            if (buffer.Length > MaxBytes)
            {
                return FuelEndpoints.Problem(StatusCodes.Status413PayloadTooLarge, "FILE_TOO_LARGE", "Die Excel-Datei darf höchstens 10 MB groß sein.");
            }
        }

        XlsxSheet sheet;
        try
        {
            sheet = XlsxReader.ReadFirstSheet(buffer.ToArray());
        }
        catch (XlsxFormatException exception)
        {
            return FuelEndpoints.Problem(StatusCodes.Status422UnprocessableEntity, "INVALID_SPREADSHEET", exception.Message);
        }

        var vehicleList = await vehicles.ListAsync(includeInactive: true, cancellationToken);
        var users = (await db.Set<User>().AsNoTracking().Where(u => u.IsActive).Select(u => new { u.Id, u.DisplayName }).ToListAsync(cancellationToken))
            .Select(u => (u.Id, u.DisplayName)).ToList();
        FuelImportPreview preview;
        IReadOnlyList<FuelImportRow> rows;
        try
        {
            (preview, rows) = FuelImportParser.Parse(sheet, new FuelImportOptions(second, fuelKind, service.Today), vehicleList, users);
        }
        catch (XlsxFormatException exception)
        {
            return FuelEndpoints.Problem(StatusCodes.Status422UnprocessableEntity, "INVALID_SPREADSHEET", exception.Message);
        }

        var keys = rows.Select(r => r.ImportKey).ToList();
        var existing = (await db.Set<FuelReceipt>().IgnoreQueryFilters([QueryFilters.NotDeleted]).AsNoTracking()
            .Where(r => r.ImportKey != null && keys.Contains(r.ImportKey)).Select(r => r.ImportKey!).ToListAsync(cancellationToken)).ToHashSet();
        var marked = rows.Select(r => existing.Contains(r.ImportKey) ? r with { AlreadyImported = true } : r).ToList();
        return TypedResults.Ok(preview with
        {
            Rows = marked,
            Valid = marked.Count(r => r.Errors.Count == 0 && !r.AlreadyImported),
            AlreadyImported = marked.Count(r => r.AlreadyImported),
        });
    }

    private static async Task<Results<Ok<FuelImportResult>, ProblemHttpResult>> CommitAsync(
        FuelImportCommitRequest request, EstrichOneDbContext db, FuelService service, IAuditLog audit, ICurrentUser currentUser, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var mappings = request.Mappings.GroupBy(m => m.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.CurrentCultureIgnoreCase);
        var keys = request.Rows.Select(r => r.ImportKey).ToList();
        var existing = (await db.Set<FuelReceipt>().IgnoreQueryFilters([QueryFilters.NotDeleted]).AsNoTracking()
            .Where(r => r.ImportKey != null && keys.Contains(r.ImportKey)).Select(r => r.ImportKey!).ToListAsync(cancellationToken)).ToHashSet();
        int created = 0, skipped = 0, already = 0;
        var failed = new List<FuelImportFailure>();
        foreach (var row in request.Rows.OrderBy(r => r.Date).ThenBy(r => r.Time).ThenBy(r => r.Row))
        {
            if (!existing.Add(row.ImportKey))
            {
                already++;
                continue;
            }

            if (!mappings.TryGetValue(row.Name.Trim(), out var mapping) || mapping.UserId is null)
            {
                skipped++;
                continue;
            }

            FuelResult result;
            try
            {
                var notes = string.Join(". ", new[] { $"Übernommen aus der Excel-Tankliste, Zeile {row.Row}", row.Notes?.Trim() }.Where(t => !string.IsNullOrEmpty(t)));
                var input = new FuelReceiptInput(row.VehicleId ?? mapping.VehicleId, row.Date, row.Time, row.OdometerKm, row.Items.Select(i => i.ToInput()).ToList(),
                    request.PaymentMethod, row.Station, notes.Length > FuelReceipt.MaxNotesLength ? notes[..FuelReceipt.MaxNotesLength] : notes, null,
                    mapping.UserId, "import", row.ImportKey);
                result = await service.SaveAsync(Guid.CreateVersion7(), input, null, cancellationToken);
            }
            catch (Exception exception) when (exception is ArgumentException or NumberRangeExhaustedException)
            {
                db.ChangeTracker.Clear();
                failed.Add(new FuelImportFailure(row.Row, exception.Message));
                continue;
            }

            if (result.Receipt is not { } receipt)
            {
                db.ChangeTracker.Clear();
                failed.Add(new FuelImportFailure(row.Row, result.Message ?? "Die Zeile konnte nicht übernommen werden."));
                continue;
            }

            if (request.MarkChecked)
            {
                receipt.Check(currentUser.UserId, clock.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
            }

            db.ChangeTracker.Clear();
            created++;
        }

        audit.Record("fuel.receipts_imported", currentUser.UserId, "fuel_receipt", null,
            new Dictionary<string, string?> { ["created"] = created.ToString(CultureInfo.InvariantCulture), ["failed"] = failed.Count.ToString(CultureInfo.InvariantCulture) });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new FuelImportResult(created, skipped, already, failed));
    }
}
