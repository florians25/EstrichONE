using System.Globalization;
using System.Text;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Infrastructure.Spreadsheets;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Planning.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MigraDoc.DocumentObjectModel;

namespace EstrichOne.Api.Modules.Fuel;

/// <summary>Summen je Mitarbeiter und Monat (wie „Einzeln berechnet“ in der Excel-Tankliste).</summary>
/// <param name="Months">Monate im Zeitraum („JJJJ-MM“), Spalten der Tabelle.</param>
/// <param name="MonthTotals">Summe aller Mitarbeiter je Monat.</param>
public sealed record FuelSummaryResponse(DateOnly From, DateOnly To, IReadOnlyList<string> Months, IReadOnlyList<FuelSummaryRow> Rows,
    IReadOnlyList<decimal> MonthTotals, decimal Total, decimal Liters, int Receipts);

/// <param name="Months">Betrag brutto je Monat (gleiche Reihenfolge wie die Monate der Antwort).</param>
public sealed record FuelSummaryRow(Guid UserId, string UserName, IReadOnlyList<decimal> Months, decimal Total, decimal Liters, int Receipts);

/// <summary>
/// Auswertung und Ausgabe wie die Excel-Tankliste des Betriebs: Summen je Mitarbeiter und Monat, Excel-Datei im gleichen Aufbau
/// (Datum, Name, Menge, Preis, Menge, Preis, Ort, Zeit u. Preis /L, Summe, Kilometerstand und rechts „Einzeln berechnet“ mit Formeln),
/// CSV in derselben Spaltenfolge und PDF zum Ablegen oder Ausdrucken. Ohne Statusfilter zählen abgelehnte Belege nicht mit.
/// </summary>
internal static class FuelReports
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly string[] MonthNames = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    /// <summary>Spalten der Kundenliste (A bis J), danach Fahrzeug, Belegnummer und Positionen.</summary>
    internal static readonly string[] ListHeader =
        ["Datum", "Name", "Menge", "Preis", "Menge", "Preis", "Ort", "Zeit u. Preis /L", "Summe", "Kilometerstand", "Fahrzeug", "Beleg", "Positionen"];

    public static void Map(RouteGroupBuilder fuel)
    {
        fuel.MapGet("/summary", SummaryAsync).WithName("GetFuelSummary")
            .WithSummary("Summen je Mitarbeiter und Monat (Pivot wie „Einzeln berechnet“ der Excel-Tankliste); Filter wie die Liste")
            .ProducesProblem(StatusCodes.Status400BadRequest).RequirePermission(Permissions.FuelManage);
        fuel.MapGet("/list.xlsx", ExcelAsync).WithName("ExportFuelListExcel")
            .WithSummary("Tankliste als Excel im Aufbau der bisherigen Liste, mit Summen je Mitarbeiter und Monat (Formeln)")
            .Produces(StatusCodes.Status200OK, contentType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
            .ProducesProblem(StatusCodes.Status400BadRequest).RequirePermission(Permissions.FuelExport);
        fuel.MapGet("/list.csv", CsvAsync).WithName("ExportFuelListCsv")
            .WithSummary("Tankliste als CSV in der Spaltenfolge der bisherigen Liste (Semikolon, Komma als Dezimalzeichen)")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv").ProducesProblem(StatusCodes.Status400BadRequest)
            .RequirePermission(Permissions.FuelExport);
        fuel.MapGet("/list.pdf", PdfAsync).WithName("ExportFuelListPdf")
            .WithSummary("Tankliste als PDF mit Summen je Mitarbeiter und Monat")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf").ProducesProblem(StatusCodes.Status400BadRequest)
            .RequirePermission(Permissions.FuelExport);
    }

    /// <summary>Gefilterte Belege mit Namen und Fahrzeugen, älteste zuerst.</summary>
    internal sealed record ListData(IReadOnlyList<FuelReceipt> Rows, IReadOnlyDictionary<Guid, string> Names, IReadOnlyDictionary<Guid, VehicleInfo> Vehicles,
        DateOnly From, DateOnly To, IReadOnlyList<string> Months);

    internal sealed record ListFilter(DateOnly? From, DateOnly? To, Guid? VehicleId, Guid? UserId, string? Status, string? PaymentMethod, string? Station);

    private static async Task<(ListData? Data, ProblemHttpResult? Problem)> LoadAsync(EstrichOneDbContext db, FuelService service, IVehicleDirectory vehicles,
        ListFilter filter, CancellationToken cancellationToken)
    {
        if (filter.From is { } f && filter.To is { } t && t < f)
        {
            return (null, FuelEndpoints.Problem(StatusCodes.Status400BadRequest, "BAD_REQUEST", "Das Ende des Zeitraums liegt vor dem Anfang."));
        }

        var query = FuelEndpoints.Filter(db.Set<FuelReceipt>().AsNoTracking(), filter.From, filter.To, filter.VehicleId, filter.UserId, filter.Status,
            filter.PaymentMethod, filter.Station);
        if (string.IsNullOrWhiteSpace(filter.Status))
        {
            query = query.Where(r => r.Status != FuelReceiptStatus.Rejected);
        }

        var rows = await query.OrderBy(r => r.Date).ThenBy(r => r.Time).ThenBy(r => r.Number).Take(20_000).ToListAsync(cancellationToken);
        var from = filter.From ?? rows.FirstOrDefault()?.Date ?? new DateOnly(service.Today.Year, service.Today.Month, 1);
        var to = filter.To ?? (rows.Count > 0 ? rows.Max(r => r.Date) : service.Today);
        var months = MonthsBetween(from, to);
        if (months.Count > 60)
        {
            return (null, FuelEndpoints.Problem(StatusCodes.Status400BadRequest, "BAD_REQUEST", "Bitte einen Zeitraum von höchstens fünf Jahren wählen."));
        }

        var userIds = rows.Select(r => r.UserId).Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var list = (await vehicles.ListAsync(includeInactive: true, cancellationToken)).ToDictionary(v => v.Id);
        return (new ListData(rows, names, list, from, to, months), null);
    }

    internal static List<string> MonthsBetween(DateOnly from, DateOnly to)
    {
        var result = new List<string>();
        for (var month = new DateOnly(from.Year, from.Month, 1); month <= to && result.Count <= 61; month = month.AddMonths(1))
        {
            result.Add(month.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        }

        return result;
    }

    internal static string MonthName(string month) => MonthNames[int.Parse(month[5..], CultureInfo.InvariantCulture) - 1];

    /// <summary>Pivot: Mitarbeiter (alphabetisch) mal Monat.</summary>
    internal static FuelSummaryResponse Summarize(ListData data)
    {
        var index = data.Months.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => x.i);
        var rows = data.Rows.GroupBy(r => r.UserId).Select(g =>
        {
            var months = new decimal[data.Months.Count];
            foreach (var r in g)
            {
                if (index.TryGetValue(r.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture), out var i))
                {
                    months[i] += r.AmountGross;
                }
            }

            return new FuelSummaryRow(g.Key, data.Names.GetValueOrDefault(g.Key) ?? "Unbekannt", months, g.Sum(r => r.AmountGross), g.Sum(r => r.Liters), g.Count());
        }).OrderBy(r => r.UserName, StringComparer.CurrentCulture).ToList();
        var totals = data.Months.Select((_, i) => rows.Sum(r => r.Months[i])).ToList();
        return new FuelSummaryResponse(data.From, data.To, data.Months, rows, totals, rows.Sum(r => r.Total), rows.Sum(r => r.Liters), rows.Sum(r => r.Receipts));
    }

    private static async Task<Results<Ok<FuelSummaryResponse>, ProblemHttpResult>> SummaryAsync(
        EstrichOneDbContext db, FuelService service, IVehicleDirectory vehicles, CancellationToken cancellationToken,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, [FromQuery] Guid? vehicleId = null, [FromQuery] Guid? userId = null,
        [FromQuery] string? status = null, [FromQuery] string? paymentMethod = null, [FromQuery] string? station = null)
    {
        var (data, problem) = await LoadAsync(db, service, vehicles, new(from, to, vehicleId, userId, status, paymentMethod, station), cancellationToken);
        return problem ?? (Results<Ok<FuelSummaryResponse>, ProblemHttpResult>)TypedResults.Ok(Summarize(data!));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> ExcelAsync(
        EstrichOneDbContext db, FuelService service, IVehicleDirectory vehicles, CancellationToken cancellationToken,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, [FromQuery] Guid? vehicleId = null, [FromQuery] Guid? userId = null,
        [FromQuery] string? status = null, [FromQuery] string? paymentMethod = null, [FromQuery] string? station = null)
    {
        var (data, problem) = await LoadAsync(db, service, vehicles, new(from, to, vehicleId, userId, status, paymentMethod, station), cancellationToken);
        if (problem is not null)
        {
            return problem;
        }

        return TypedResults.File(BuildExcel(data!), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", FileName(data!, "xlsx"));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> CsvAsync(
        EstrichOneDbContext db, FuelService service, IVehicleDirectory vehicles, CancellationToken cancellationToken,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, [FromQuery] Guid? vehicleId = null, [FromQuery] Guid? userId = null,
        [FromQuery] string? status = null, [FromQuery] string? paymentMethod = null, [FromQuery] string? station = null)
    {
        var (data, problem) = await LoadAsync(db, service, vehicles, new(from, to, vehicleId, userId, status, paymentMethod, station), cancellationToken);
        if (problem is not null)
        {
            return problem;
        }

        return TypedResults.File(BuildCsv(data!), "text/csv; charset=utf-8", FileName(data!, "csv"));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> PdfAsync(
        EstrichOneDbContext db, FuelService service, IVehicleDirectory vehicles, IPdfBranding branding, CancellationToken cancellationToken,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, [FromQuery] Guid? vehicleId = null, [FromQuery] Guid? userId = null,
        [FromQuery] string? status = null, [FromQuery] string? paymentMethod = null, [FromQuery] string? station = null)
    {
        var (data, problem) = await LoadAsync(db, service, vehicles, new(from, to, vehicleId, userId, status, paymentMethod, station), cancellationToken);
        if (problem is not null)
        {
            return problem;
        }

        return TypedResults.File(BuildPdf(data!, await branding.GetAsync(cancellationToken)), "application/pdf", FileName(data!, "pdf"));
    }

    private static string FileName(ListData data, string extension) =>
        $"Tankliste {data.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} bis {data.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.{extension}";

    /// <summary>Zeile der Liste: Werte je Spalte A bis M; weitere Positionen ab der dritten stehen in Folgezeilen (nur Menge und Preis).</summary>
    internal sealed record ListLine(FuelReceipt Receipt, string Name, string Vehicle, IReadOnlyList<FuelReceiptItem> Items, string TimeAndPrice, string Positions);

    internal static IEnumerable<ListLine> Lines(ListData data) => data.Rows.Select(r =>
    {
        var vehicle = r.VehicleId is { } id && data.Vehicles.TryGetValue(id, out var v) ? (v.Identifier is { Length: > 0 } plate ? $"{v.Name} ({plate})" : v.Name) : string.Empty;
        var items = r.Items.OrderBy(i => i.Position).ToList();
        return new ListLine(r, data.Names.GetValueOrDefault(r.UserId) ?? "Unbekannt", vehicle, items, TimeAndPrice(r.Time, items), Positions(items));
    });

    /// <summary>„07:15 Uhr / 2,03 €“ wie in der Liste; bei verschiedenen Preisen alle, AdBlue benannt.</summary>
    internal static string TimeAndPrice(TimeOnly? time, IReadOnlyList<FuelReceiptItem> items)
    {
        var prices = items.Where(i => i.Liters is > 0).Select(i =>
        {
            var price = (i.StatedPricePerLiter ?? i.PricePerLiter!.Value).ToString("0.00#", German) + " €";
            return i.Kind is FuelItemKind.Diesel ? price : $"{FuelTexts.Kind(i.Kind)} {price}";
        }).Distinct().ToList();
        var parts = new List<string>();
        if (time is { } t)
        {
            parts.Add(t.ToString("HH:mm", CultureInfo.InvariantCulture) + " Uhr");
        }

        parts.AddRange(prices);
        return string.Join(" / ", parts);
    }

    internal static string Positions(IReadOnlyList<FuelReceiptItem> items) => string.Join(", ", items.Select(i =>
        i.Kind == FuelItemKind.CarWash ? "Wäsche" : $"{FuelTexts.Kind(i.Kind)} {(i.Use == FuelItemUse.Canister ? "Kanister" : "Fahrzeug")}"));

    internal static byte[] BuildExcel(ListData data)
    {
        var writer = new XlsxWriter();
        var sheet = writer.AddSheet("Tankliste");
        sheet.Set(1, 1, $"Tanken ab {data.From.ToString("dd.MM.yyyy", German)}", XlsxStyle.Title).Merge(1, 1, 1, 4);
        for (var c = 0; c < ListHeader.Length; c++)
        {
            sheet.Set(2, c + 1, ListHeader[c], XlsxStyle.Header);
        }

        double[] widths = [12, 22, 12, 12, 12, 12, 22, 24, 13, 15, 24, 14, 30];
        for (var c = 0; c < widths.Length; c++)
        {
            sheet.Width(c + 1, widths[c]);
        }

        sheet.Freeze(2);
        var row = 3;
        foreach (var line in Lines(data))
        {
            var r = line.Receipt;
            var first = row;
            sheet.Set(row, 1, r.Date, XlsxStyle.Date).Set(row, 2, line.Name).Set(row, 7, r.Station).Set(row, 8, line.TimeAndPrice)
                .Set(row, 10, r.OdometerKm, XlsxStyle.WholeNumber).Set(row, 11, line.Vehicle).Set(row, 12, r.Number).Set(row, 13, line.Positions);
            for (var i = 0; i < line.Items.Count; i++)
            {
                var item = line.Items[i];
                var at = first + i / 2;
                var column = i % 2 == 0 ? 3 : 5;
                if (item.Kind == FuelItemKind.CarWash)
                {
                    sheet.Set(at, column, "Wäsche");
                }
                else if (item.Liters is { } liters)
                {
                    sheet.Set(at, column, liters, XlsxStyle.Liters);
                }

                sheet.Set(at, column + 1, item.Amount, XlsxStyle.Money);
                row = Math.Max(row, at);
            }

            var last = row;
            var formula = first == last ? $"D{first}+F{first}" : $"SUM(D{first}:D{last},F{first}:F{last})";
            sheet.Formula(first, 9, formula, (double)r.AmountGross, XlsxStyle.Money);
            row++;
        }

        // Rechts daneben „Einzeln berechnet“: je Mitarbeiter und Monat, mit SUMIFS-Formeln über Name und Datum der Liste.
        var lastDataRow = Math.Max(3, row - 1);
        var summary = Summarize(data);
        const int left = 15;
        sheet.Set(1, left, "Einzeln berechnet:", XlsxStyle.Title);
        sheet.Set(2, left, "Name:", XlsxStyle.Header).Width(left, 22).Width(left - 1, 3);
        for (var m = 0; m < data.Months.Count; m++)
        {
            var month = data.Months[m];
            var label = $"Summe {MonthName(month)}" + (data.Months.Select(x => x[..4]).Distinct().Count() > 1 ? $" {month[..4]}" : string.Empty);
            sheet.Set(2, left + 1 + m, label, XlsxStyle.Header).Width(left + 1 + m, 16);
        }

        var totalColumn = left + 1 + data.Months.Count;
        sheet.Set(2, totalColumn, "Gesamt", XlsxStyle.Header).Width(totalColumn, 16);
        var personRow = 3;
        foreach (var person in summary.Rows)
        {
            sheet.Set(personRow, left, person.UserName, XlsxStyle.Bold);
            for (var m = 0; m < data.Months.Count; m++)
            {
                var start = DateOnly.ParseExact(data.Months[m] + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var end = start.AddMonths(1);
                var nameCell = $"${XlsxSheet.ColumnName(left)}{personRow}";
                sheet.Formula(personRow, left + 1 + m,
                    $"SUMIFS($I$3:$I${lastDataRow},$B$3:$B${lastDataRow},{nameCell},$A$3:$A${lastDataRow},\">=\"&DATE({start.Year},{start.Month},1),$A$3:$A${lastDataRow},\"<\"&DATE({end.Year},{end.Month},1))",
                    (double)person.Months[m], XlsxStyle.Money);
            }

            sheet.Formula(personRow, totalColumn, $"SUM({XlsxSheet.ColumnName(left + 1)}{personRow}:{XlsxSheet.ColumnName(totalColumn - 1)}{personRow})",
                (double)person.Total, XlsxStyle.MoneyBold);
            personRow++;
        }

        sheet.Set(personRow, left, "Summe", XlsxStyle.Bold);
        for (var m = 0; m <= data.Months.Count; m++)
        {
            var column = XlsxSheet.ColumnName(left + 1 + m);
            var cached = m < data.Months.Count ? summary.MonthTotals[m] : summary.Total;
            sheet.Formula(personRow, left + 1 + m, summary.Rows.Count == 0 ? "0" : $"SUM({column}3:{column}{personRow - 1})", (double)cached, XlsxStyle.MoneyBold);
        }

        return writer.Build();
    }

    internal static byte[] BuildCsv(ListData data)
    {
        var text = new StringBuilder();
        text.AppendLine(string.Join(';', ListHeader.Select(FuelCsv.Field)));
        foreach (var line in Lines(data))
        {
            var r = line.Receipt;
            var pairs = line.Items.Chunk(2).ToList();
            for (var p = 0; p < pairs.Count; p++)
            {
                var pair = pairs[p];
                string Liters(FuelReceiptItem? i) => i is null ? string.Empty : i.Kind == FuelItemKind.CarWash ? "Wäsche" : i.Liters?.ToString("0.00", German) ?? string.Empty;
                string Amount(FuelReceiptItem? i) => i?.Amount.ToString("0.00", German) ?? string.Empty;
                var second = pair.Length > 1 ? pair[1] : null;
                string[] values = p == 0
                    ?
                    [
                        r.Date.ToString("dd.MM.yyyy", German), line.Name, Liters(pair[0]), Amount(pair[0]), Liters(second), Amount(second), r.Station ?? string.Empty,
                        line.TimeAndPrice, r.AmountGross.ToString("0.00", German), r.OdometerKm?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                        line.Vehicle, r.Number, line.Positions,
                    ]
                    : [string.Empty, string.Empty, Liters(pair[0]), Amount(pair[0]), Liters(second), Amount(second), "", "", "", "", "", r.Number, ""];
                text.AppendLine(string.Join(';', values.Select(FuelCsv.Field)));
            }
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    /// <summary>
    /// Tankliste als PDF im ERP-Formularstil (<see cref="PdfErp"/>, Querformat): Belegkopf mit Zeitraum und Summen, Kasten „Summen je
    /// Mitarbeiter und Monat“ (höchstens acht Monate je Tabelle) und Kasten „Belege“, Fußzeile mit den Firmendaten.
    /// </summary>
    internal static byte[] BuildPdf(ListData data, PdfCompany company)
    {
        var (document, section) = PdfErp.Create("Tankliste", "Tankbelege", company, landscape: true);
        var summary = Summarize(data);
        PdfErp.Head(section, company, "Tankliste",
        [
            new("Zeitraum", $"{PdfReport.Date(data.From)} bis {PdfReport.Date(data.To)}"), new("Erstellt am", PdfReport.DateTime(DateTimeOffset.UtcNow)),
        ],
        [
            new("Summe", $"{PdfReport.Number(summary.Total)} €", Highlight: true), new("Belege", summary.Receipts.ToString(German)),
            new("Liter", $"{PdfReport.Number(summary.Liters)} l"),
        ]);

        var sheet = new PdfErpSheet(section);
        sheet.Block("Summen je Mitarbeiter und Monat");
        // Höchstens acht Monate je Tabelle, damit die Tabelle auf die Seite passt.
        foreach (var chunk in data.Months.Select((m, i) => (m, i)).Chunk(8))
        {
            var columns = new List<(string, double, ParagraphAlignment)> { ("Name", 4.6, ParagraphAlignment.Left) };
            columns.AddRange(chunk.Select(c => ($"{MonthName(c.m)} {c.m[..4]}", 2.45, ParagraphAlignment.Right)));
            var isLast = chunk[^1].i == data.Months.Count - 1;
            if (isLast)
            {
                columns.Add(("Gesamt", 2.6, ParagraphAlignment.Right));
            }

            var table = sheet.Table(sheet.Columns([.. columns]));
            foreach (var person in summary.Rows)
            {
                var values = new List<string?> { person.UserName };
                values.AddRange(chunk.Select(c => Money(person.Months[c.i])));
                if (isLast)
                {
                    values.Add(Money(person.Total));
                }

                PdfErp.Line(table, [.. values]);
            }

            var totals = new List<string?> { "Summe" };
            totals.AddRange(chunk.Select(c => Money(summary.MonthTotals[c.i])));
            if (isLast)
            {
                totals.Add(Money(summary.Total));
            }

            PdfErp.Total(table, [.. totals]);
            sheet.Close(table);
        }

        sheet.Block("Belege");
        var list = sheet.Table(sheet.Columns(("Datum", 2.0, ParagraphAlignment.Left), ("Zeit", 1.2, ParagraphAlignment.Left), ("Name", 3.4, ParagraphAlignment.Left),
            ("Positionen", 6.8, ParagraphAlignment.Left), ("Ort", 3.8, ParagraphAlignment.Left), ("Kilometerstand", 2.4, ParagraphAlignment.Right),
            ("Fahrzeug", 3.6, ParagraphAlignment.Left), ("Summe", 2.4, ParagraphAlignment.Right)));
        foreach (var line in Lines(data))
        {
            var r = line.Receipt;
            var positions = string.Join("\n", line.Items.Select(i => i.Kind == FuelItemKind.CarWash
                ? $"Wäsche {Money(i.Amount)}"
                : $"{(i.Liters is { } l ? l.ToString("0.00", German) + " l " : string.Empty)}{FuelTexts.Kind(i.Kind)}{(i.Use == FuelItemUse.Canister ? " (Kanister)" : string.Empty)} {Money(i.Amount)}"
                    + (i.PricePerLiter is { } p ? $", {p.ToString("0.000", German)} €/l" : string.Empty)));
            PdfErp.Line(list, PdfReport.Date(r.Date), r.Time?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty, line.Name, positions,
                r.Station ?? string.Empty, r.OdometerKm?.ToString("N0", German) ?? string.Empty, line.Vehicle, Money(r.AmountGross));
        }

        sheet.Close(list);
        sheet.End();
        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    private static string Money(decimal value) => value.ToString("N2", German) + " €";
}
