using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Infrastructure.Spreadsheets;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Fuel;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Fuel;

/// <summary>
/// Tankliste wie im Betrieb geführt: mehrere Positionen je Beleg (Fahrzeug und Kanister, AdBlue, Wäsche), Uhrzeit, Belege ohne
/// Fahrzeug, Literpreis und Kilometerstand mit Plausibilität, Tankstellen als Vorschläge, Summen je Mitarbeiter und Monat,
/// Ausgabe als Excel, CSV und PDF sowie die Übernahme einer Excel-Tankliste (nur synthetische Daten).
/// </summary>
public sealed class FuelListTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly string[] Months = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), Berlin).DateTime);

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static async Task<T> PutAsync<T>(HttpClient client, string path, object body)
    {
        using var response = await client.PutAsJsonAsync(path, body, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static Task<FuelReceiptResponse> SaveAsync(HttpClient client, object body) =>
        PutAsync<FuelReceiptResponse>(client, $"/api/v1/fuel-receipts/{Guid.CreateVersion7()}", body);

    private static object Item(string kind, decimal amount, decimal? liters = null, string use = "vehicle", decimal? stated = null) =>
        new { kind, amount, liters, use, statedPricePerLiter = stated };

    private static object Receipt(DateOnly date, object[] items, Guid? vehicleId = null, string? time = null, int? km = null, string? station = null,
        Guid? userId = null) =>
        new { vehicleId, date, time, odometerKm = km, items, paymentMethod = "fuelCard", station, userId };

    private async Task<Guid> UserAsync(string displayName, string login)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<IUserAccounts>()
            .CreateLocalUserAsync(displayName, login, $"{login}@example.org", AuthClient.DefaultPassword, false, CancellationToken.None);
        return user.Id;
    }

    private static async Task<Guid> VehicleAsync(HttpClient office, string name, string plate)
    {
        var id = Guid.CreateVersion7();
        await PutAsync<ResourceResponse>(office, $"/api/v1/planning/resources/{id}", new { kind = "vehicle", name, identifier = plate });
        return id;
    }

    [Fact]
    public async Task Receipt_WithVehicleAndCanister_TimeAndNoVehicle_IsStored_AndPricesAreChecked()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using var worker = await _factory.CreateClientAsAsync("lukas", StandardRoles.SiteWorkerId);
        var day = Today.AddDays(-3);

        var both = await SaveAsync(worker, Receipt(day, [Item("diesel", 81.20m, 40.00m, stated: 2.03m), Item("diesel", 50.75m, 25.00m, "canister")],
            time: "07:15:00", km: 52_400, station: "Tankstelle Nord"));
        both.VehicleId.ShouldBeNull();
        both.VehicleName.ShouldBe("Ohne Fahrzeug");
        both.Time.ShouldBe(new TimeOnly(7, 15));
        both.AmountGross.ShouldBe(131.95m);
        both.Liters.ShouldBe(65.00m);
        both.FuelType.ShouldBe(FuelType.Diesel);
        both.Items.Count.ShouldBe(2);
        both.Items[1].Use.ShouldBe(FuelItemUse.Canister);
        both.Items[1].UseText.ShouldBe("Kanister bzw. Maschine");
        both.Items[0].PricePerLiter.ShouldBe(2.03m);
        both.Warnings.Select(w => w.Code).ShouldBe(["missing_image"]);

        // Wäsche ohne Liter, AdBlue, Preis laut Beleg weicht ab, Literpreis unplausibel.
        var wash = await SaveAsync(worker, Receipt(day, [Item("diesel", 61.00m, 30.00m), Item("carWash", 12m)], station: "Tankstelle Nord"));
        wash.AmountGross.ShouldBe(73.00m);
        wash.Items[1].KindText.ShouldBe("Wäsche");
        wash.Items[1].Liters.ShouldBeNull();
        var mismatch = await SaveAsync(worker, Receipt(day.AddDays(1), [Item("diesel", 30.00m, 60.00m, stated: 1.95m)], station: "Tankstelle Süd"));
        mismatch.Warnings.ShouldContain(w => w.Code == "price_mismatch" && w.Text.Contains("1,950 €/l", StringComparison.Ordinal));
        var unusual = await SaveAsync(worker, Receipt(day.AddDays(1), [Item("petrol", 30.00m, 60.00m)]));
        unusual.Warnings.ShouldContain(w => w.Code == "price_unusual");
        var adBlue = await SaveAsync(worker, Receipt(day.AddDays(2), [Item("adBlue", 19.90m)]));
        adBlue.FuelType.ShouldBe(FuelType.AdBlue);
        adBlue.Warnings.ShouldContain(w => w.Code == "missing_liters");

        using var washWithLiters = await worker.PutAsJsonAsync($"/api/v1/fuel-receipts/{Guid.CreateVersion7()}",
            Receipt(day, [Item("carWash", 10m, 5m)]), Ct);
        washWithLiters.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var noAmount = await worker.PutAsJsonAsync($"/api/v1/fuel-receipts/{Guid.CreateVersion7()}", Receipt(day, [Item("diesel", 0m, 10m)]), Ct);
        noAmount.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Ältere Apps erwarten ein Fahrzeug: Belege ohne Fahrzeug nur auf ausdrücklichen Wunsch.
        (await worker.GetFromJsonAsync<List<FuelReceiptResponse>>("/api/v1/fuel-receipts/mine", TestJson.Options, Ct))!.ShouldBeEmpty();
        (await worker.GetFromJsonAsync<List<FuelReceiptResponse>>("/api/v1/fuel-receipts/mine?withoutVehicle=true", TestJson.Options, Ct))!.Count.ShouldBe(5);

        // Ändern: Positionen ersetzen (aus zwei wird eine).
        var changed = await PutAsync<FuelReceiptResponse>(worker, $"/api/v1/fuel-receipts/{both.Id}",
            Receipt(day, [Item("diesel", 81.20m, 40.00m)], time: "07:16:00", km: 52_400, station: "Tankstelle Nord"));
        changed.Items.ShouldHaveSingleItem().Amount.ShouldBe(81.20m);
        changed.AmountGross.ShouldBe(81.20m);

        // Vorschläge: Tankstellen nach Häufigkeit, letzter eigener Kilometerstand ohne Fahrzeug, Uhrzeit jetzt.
        var options = (await worker.GetFromJsonAsync<FuelOptionsResponse>("/api/v1/fuel-receipts/options", TestJson.Options, Ct))!;
        options.Stations.ShouldBe(["Tankstelle Nord", "Tankstelle Süd"]);
        options.LastOwnOdometerKm.ShouldBe(52_400);
        var list = (await office.GetFromJsonAsync<List<FuelReceiptResponse>>("/api/v1/fuel-receipts?station=s%C3%BCd", TestJson.Options, Ct))!;
        list.ShouldHaveSingleItem().Id.ShouldBe(mismatch.Id);
    }

    [Fact]
    public async Task Odometer_IsComparedPerVehicle_OrPerPersonWithoutVehicle()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using var worker = await _factory.CreateClientAsAsync("lukas", StandardRoles.SiteWorkerId);
        var day = Today.AddDays(-10);
        await SaveAsync(worker, Receipt(day, [Item("diesel", 100m, 50m)], km: 10_000));
        var backwards = await SaveAsync(worker, Receipt(day.AddDays(2), [Item("diesel", 100m, 50m)], km: 9_000));
        var jump = await SaveAsync(worker, Receipt(day.AddDays(4), [Item("diesel", 102m, 51m)], km: 15_000));
        backwards.Warnings.ShouldContain(w => w.Code == "odometer_backwards");
        var reloaded = (await office.GetFromJsonAsync<FuelReceiptResponse>($"/api/v1/fuel-receipts/{jump.Id}", TestJson.Options, Ct))!;
        reloaded.Warnings.ShouldContain(w => w.Code == "odometer_jump" && w.Text.Contains("5.000 km", StringComparison.Ordinal));

        // Ein Fahrzeug hat seine eigene Reihe: kein Vergleich mit den Belegen ohne Fahrzeug.
        var van = await VehicleAsync(office, "Transporter 2", "XY-AB 12");
        var withVehicle = await SaveAsync(worker, Receipt(day.AddDays(5), [Item("diesel", 100m, 50m)], van, km: 500));
        withVehicle.Warnings.ShouldNotContain(w => w.Code.StartsWith("odometer", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Summary_AndExports_FollowTheCustomerList()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var anton = await UserAsync("Anton Beispiel", "anton");
        var berta = await UserAsync("Berta Muster", "berta");
        var van = await VehicleAsync(office, "Transporter 2", "XY-AB 12");
        var thisMonth = new DateOnly(Today.Year, Today.Month, 1);
        var lastMonth = thisMonth.AddMonths(-1);
        await SaveAsync(office, Receipt(lastMonth.AddDays(2), [Item("diesel", 81.20m, 40.00m), Item("diesel", 50.75m, 25.00m, "canister")], van,
            "07:15:00", 52_400, "Tankstelle Nord", anton));
        await SaveAsync(office, Receipt(lastMonth.AddDays(3), [Item("diesel", 90.40m, 45.00m)], null, "06:50:00", null, "Tankstelle Süd", berta));
        await SaveAsync(office, Receipt(thisMonth, [Item("diesel", 120.60m, 60.00m), Item("diesel", 41.00m, 20.00m, "canister"),
            Item("diesel", 30.75m, 15.00m, "canister"), Item("carWash", 12m)], van, "06:55:00", 53_100, "Tankstelle Nord", anton));

        var range = $"from={lastMonth:yyyy-MM-dd}&to={Today:yyyy-MM-dd}";
        var summary = (await office.GetFromJsonAsync<FuelSummaryResponse>($"/api/v1/fuel-receipts/summary?{range}", TestJson.Options, Ct))!;
        summary.Months.ShouldBe([lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture), thisMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture)]);
        summary.Rows.Select(r => r.UserName).ShouldBe(["Anton Beispiel", "Berta Muster"]);
        summary.Rows[0].Months.ShouldBe([131.95m, 204.35m]);
        summary.Rows[1].Months.ShouldBe([90.40m, 0m]);
        summary.MonthTotals.ShouldBe([222.35m, 204.35m]);
        summary.Total.ShouldBe(426.70m);
        var onlyBerta = (await office.GetFromJsonAsync<FuelSummaryResponse>($"/api/v1/fuel-receipts/summary?{range}&station=S%C3%BCd", TestJson.Options, Ct))!;
        onlyBerta.Rows.ShouldHaveSingleItem().UserName.ShouldBe("Berta Muster");

        // Excel im Aufbau der Liste: Kopf, Spalten A bis J, Folgezeile für weitere Positionen, rechts „Einzeln berechnet“ mit Formeln.
        using var excel = await office.GetAsync(new Uri($"/api/v1/fuel-receipts/list.xlsx?{range}", UriKind.Relative), Ct);
        excel.StatusCode.ShouldBe(HttpStatusCode.OK);
        var sheet = XlsxReader.ReadFirstSheet(await excel.Content.ReadAsByteArrayAsync(Ct));
        sheet[1, 1]!.Text.ShouldBe($"Tanken ab {lastMonth:dd.MM.yyyy}");
        Enumerable.Range(1, 10).Select(c => sheet[2, c]!.Text).ShouldBe(
            ["Datum", "Name", "Menge", "Preis", "Menge", "Preis", "Ort", "Zeit u. Preis /L", "Summe", "Kilometerstand"]);
        sheet[3, 1]!.Date.ShouldBe(lastMonth.AddDays(2).ToDateTime(TimeOnly.MinValue));
        sheet[3, 2]!.Text.ShouldBe("Anton Beispiel");
        sheet[3, 3]!.Number.ShouldBe(40.0);
        sheet[3, 6]!.Number.ShouldBe(50.75);
        sheet[3, 8]!.Text.ShouldBe("07:15 Uhr / 2,03 €");
        sheet[3, 9]!.Formula.ShouldBe("D3+F3");
        sheet[3, 10]!.Number.ShouldBe(52_400);
        sheet[5, 2]!.Text.ShouldBe("Anton Beispiel");
        sheet[6, 1].ShouldBeNull(); // Folgezeile: dritte und vierte Position
        sheet[6, 3]!.Number.ShouldBe(15.0);
        sheet[6, 5]!.Text.ShouldBe("Wäsche");
        sheet[5, 9]!.Formula.ShouldBe("SUM(D5:D6,F5:F6)");
        sheet[5, 9]!.Number.ShouldBe(204.35);
        sheet[1, 15]!.Text.ShouldBe("Einzeln berechnet:");
        sheet[2, 15]!.Text.ShouldBe("Name:");
        sheet[2, 16]!.Text.ShouldBe($"Summe {Months[lastMonth.Month - 1]}" + (lastMonth.Year != thisMonth.Year ? $" {lastMonth.Year}" : string.Empty));
        sheet[3, 15]!.Text.ShouldBe("Anton Beispiel");
        sheet[3, 16]!.Formula!.ShouldStartWith("SUMIFS($I$3:$I$6,$B$3:$B$6,$O3,");
        sheet[3, 16]!.Number.ShouldBe(131.95);
        sheet[5, 18]!.Number.ShouldBe(426.70);

        // CSV in derselben Spaltenfolge, PDF zum Ablegen.
        using var csv = await office.GetAsync(new Uri($"/api/v1/fuel-receipts/list.csv?{range}", UriKind.Relative), Ct);
        var lines = Encoding.UTF8.GetString((await csv.Content.ReadAsByteArrayAsync(Ct))[3..]).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldStartWith("Datum;Name;Menge;Preis;Menge;Preis;Ort;Zeit u. Preis /L;Summe;Kilometerstand;Fahrzeug;Beleg;Positionen");
        lines.Length.ShouldBe(5);
        lines[1].ShouldStartWith($"{lastMonth.AddDays(2):dd.MM.yyyy};Anton Beispiel;40,00;81,20;25,00;50,75;Tankstelle Nord;07:15 Uhr / 2,03 €;131,95;52400;Transporter 2 (XY-AB 12)");
        lines[4].Split(';')[2..6].ShouldBe(["15,00", "30,75", "Wäsche", "12,00"]);
        using var pdf = await office.GetAsync(new Uri($"/api/v1/fuel-receipts/list.pdf?{range}", UriKind.Relative), Ct);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var fuelPdf = await pdf.Content.ReadAsByteArrayAsync(Ct);
        Encoding.ASCII.GetString(fuelPdf[..5]).ShouldBe("%PDF-");
        PdfText.Of(fuelPdf, "tankliste").ShouldContain("Tankliste");

        // Rechte: Baustelle sieht weder Auswertung noch Ausgabe.
        using var worker = await _factory.CreateClientAsAsync("lukas", StandardRoles.SiteWorkerId);
        (await worker.GetAsync(new Uri("/api/v1/fuel-receipts/summary", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await worker.GetAsync(new Uri("/api/v1/fuel-receipts/list.xlsx", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    /// <summary>Synthetische Tankliste im Aufbau der Kundenliste (Namen, Orte und Beträge frei erfunden).</summary>
    private static byte[] CustomerList(DateOnly month)
    {
        var writer = new XlsxWriter();
        var s = writer.AddSheet("Tabelle1");
        s.Set(1, 1, $"Tanken ab {month:dd.MM.yyyy}").Set(1, 12, "Einzeln berechnet:");
        string[] header = ["Datum", "Name", "Menge", "Preis", "Menge", "Preis", "Ort", "Zeit u. Preis /L", "Summe", "Kilometerstand"];
        for (var c = 0; c < header.Length; c++)
        {
            s.Set(2, c + 1, header[c]);
        }

        var next = month.AddMonths(1);
        s.Set(4, 12, "Name:").Set(4, 13, $"Summe {Months[month.Month - 1]}").Set(4, 14, $"Summe {Months[next.Month - 1]}");
        // Fahrzeug und Kanister, Literpreis als Text, Formel für die Summe.
        s.Set(5, 1, month, XlsxStyle.Date).Set(5, 2, "Anton").Set(5, 3, "40,00 L").Set(5, 4, 81.20).Set(5, 5, "25,00 L").Set(5, 6, 50.75)
            .Set(5, 7, "Tankstelle Nord").Set(5, 8, "7.15 Uhr /2,03 €").Formula(5, 9, "SUM(F5+D5)", 131.95).Set(5, 10, 52400);
        // Wäsche statt Menge, Kilometerstand als Text.
        s.Set(6, 1, month.AddDays(1), XlsxStyle.Date).Set(6, 2, "Berta ").Set(6, 3, "30,00 L").Set(6, 4, 61.00).Set(6, 5, "Wäsche").Set(6, 6, 12)
            .Set(6, 7, "Tankstelle Süd").Set(6, 8, "17:45 Uhr / 2,03 €").Set(6, 9, 73.00).Set(6, 10, "8.150 km");
        // Drei Mengen auf einem Beleg: Folgezeile ohne Datum und Name, Summe in der Folgezeile.
        s.Set(7, 1, month.AddDays(2), XlsxStyle.Date).Set(7, 2, "Anton").Set(7, 3, "60,00 L").Set(7, 4, 123.00);
        s.Set(8, 3, "20,00 L").Set(8, 4, 41.00).Set(8, 5, "15,00 L").Set(8, 6, 30.75).Set(8, 7, "Tankstelle Nord").Set(8, 8, "06.55 Uhr / 2,05 €")
            .Set(8, 9, 194.75).Set(8, 10, "KM: 53.100");
        // Summe weicht von den Positionen ab, Fahrzeugangabe statt Kilometerstand.
        s.Set(9, 1, month.AddDays(3), XlsxStyle.Date).Set(9, 2, "Claus").Set(9, 3, "50,00 L").Set(9, 4, 101.50).Set(9, 7, "Tankstelle Ost")
            .Set(9, 8, "11:05 Uhr / 2,03 €").Set(9, 9, 101.00).Set(9, 10, "AB-1400");
        // Kein Datum: aus der Zeile darüber.
        s.Set(10, 2, "Anton").Set(10, 3, "30 L").Set(10, 4, 63.0).Set(10, 9, 63.0);
        // Nur AdBlue mit Summe.
        s.Set(11, 1, month.AddDays(4), XlsxStyle.Date).Set(11, 2, "Berta").Set(11, 7, "Tankstelle Süd").Set(11, 8, "06:20 Uhr / Ad Blue").Set(11, 9, 19.90);
        // Monatstrenner (nur Datum in der Spalte Kilometerstand) und Zeile mit unlesbarem Datum.
        s.Set(13, 10, next, XlsxStyle.Date);
        s.Set(14, 1, "30.02.20266").Set(14, 2, "Claus").Set(14, 3, "10,00 L").Set(14, 4, 20.0).Set(14, 9, 20.0);
        s.Set(15, 1, next, XlsxStyle.Date).Set(15, 2, "Anton").Set(15, 3, "50,00 L").Set(15, 4, 100.0).Set(15, 7, "Tankstelle Nord")
            .Set(15, 8, "07:05 Uhr / 2,00").Set(15, 9, 100.0);
        // „Einzeln berechnet“: Anton im ersten Monat bewusst falsch (eine Zeile in der Formel vergessen).
        s.Set(5, 12, "Anton").Formula(5, 13, "SUM(I5+I7)", 326.70).Formula(5, 14, "SUM(I15)", 100);
        s.Set(7, 12, "Berta").Formula(7, 13, "SUM(I6+I11)", 92.90);
        return writer.Build();
    }

    private static async Task<FuelImportPreview> PreviewAsync(HttpClient client, byte[] bytes, string query = "")
    {
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        using var response = await client.PostAsync(new Uri("/api/v1/fuel-receipts/import/preview" + query, UriKind.Relative), content, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<FuelImportPreview>(TestJson.Options, Ct))!;
    }

    private static List<object> CommitRows(FuelImportPreview preview) => preview.Rows.Where(r => r.Errors.Count == 0 && !r.AlreadyImported).Select(r => new
    {
        row = r.Row, importKey = r.ImportKey, date = r.Date, time = r.Time, name = r.Name, station = r.Station, odometerKm = r.OdometerKm,
        vehicleId = r.VehicleId, notes = r.VehicleId is null ? r.VehicleHint : null,
        items = r.Items.Select(i => new { kind = i.Kind, use = i.Use, liters = i.Liters, amount = i.Amount, statedPricePerLiter = i.StatedPricePerLiter }),
    }).ToList<object>();

    [Fact]
    public async Task Import_ReadsTheCustomerList_MapsNames_AndSkipsRowsAlreadyImported()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var anton = await UserAsync("Anton Beispiel", "anton");
        var berta = await UserAsync("Berta Muster", "berta");
        var truck = await VehicleAsync(office, "Pritsche 4", "XY-AB 1400");
        var month = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-2);
        var preview = await PreviewAsync(office, CustomerList(month));

        preview.Title.ShouldBe($"Tanken ab {month:dd.MM.yyyy}");
        preview.HeaderRow.ShouldBe(2);
        preview.Rows.Count.ShouldBe(8);
        var rows = preview.Rows.ToDictionary(r => r.Row);
        rows[5].Items.Select(i => (i.Use, i.Liters, i.Amount)).ShouldBe([(FuelItemUse.Vehicle, 40.00m, 81.20m), (FuelItemUse.Canister, 25.00m, 50.75m)]);
        rows[5].Time.ShouldBe(new TimeOnly(7, 15));
        rows[5].Items[0].StatedPricePerLiter.ShouldBe(2.03m);
        rows[5].OdometerKm.ShouldBe(52_400);
        rows[6].Name.ShouldBe("Berta");
        rows[6].Items[1].Kind.ShouldBe(FuelItemKind.CarWash);
        rows[6].OdometerKm.ShouldBe(8_150);
        rows[7].Items.Count.ShouldBe(3);
        rows[7].Total.ShouldBe(194.75m);
        rows[7].OdometerKm.ShouldBe(53_100);
        rows[7].Station.ShouldBe("Tankstelle Nord");
        rows[9].Warnings.ShouldContain(w => w.Contains("Summe laut Liste 101,00 €", StringComparison.Ordinal));
        rows[9].VehicleId.ShouldBe(truck);
        rows[10].Date.ShouldBe(month.AddDays(3));
        rows[10].Warnings.ShouldContain(w => w.StartsWith("Kein Datum", StringComparison.Ordinal));
        rows[11].Items.ShouldHaveSingleItem().Kind.ShouldBe(FuelItemKind.AdBlue);
        rows[11].Total.ShouldBe(19.90m);
        rows[14].Errors.ShouldContain("Datum „30.02.20266“ ist nicht lesbar.");
        rows[15].Items.Single().StatedPricePerLiter.ShouldBe(2.00m);
        preview.WithErrors.ShouldBe(1);
        preview.Names.Select(n => (n.Name, n.SuggestedUserId)).ShouldBe([("Anton", anton), ("Berta", berta), ("Claus", (Guid?)null)]);
        // Abgleich mit „Einzeln berechnet“: Anton fehlt im ersten Monat eine Zeile (63,00 €).
        var check = preview.Checks.ShouldHaveSingleItem();
        (check.Name, check.Month, check.SheetAmount, check.RowsAmount).ShouldBe(("Anton", month.ToString("yyyy-MM", CultureInfo.InvariantCulture), 326.70m, 389.70m));

        // Zweite Spalte als Fahrzeug statt Kanister.
        var asVehicle = await PreviewAsync(office, CustomerList(month), "?secondUse=vehicle");
        asVehicle.Rows.Single(r => r.Row == 5).Items[1].Use.ShouldBe(FuelItemUse.Vehicle);

        // Übernehmen: Claus wird nicht zugeordnet (übersprungen), Anton bekommt sein Fahrzeug.
        var mappings = new object[] { new { name = "Anton", userId = anton, vehicleId = truck }, new { name = "Berta", userId = berta }, new { name = "Claus", userId = (Guid?)null } };
        using var commit = await office.PostAsJsonAsync("/api/v1/fuel-receipts/import",
            new { rows = CommitRows(preview), mappings, paymentMethod = "fuelCard", markChecked = true }, Ct);
        commit.StatusCode.ShouldBe(HttpStatusCode.OK, await commit.Content.ReadAsStringAsync(Ct));
        var result = (await commit.Content.ReadFromJsonAsync<FuelImportResult>(TestJson.Options, Ct))!;
        result.Created.ShouldBe(6);
        result.Skipped.ShouldBe(1);
        result.Failed.ShouldBeEmpty();

        var imported = (await office.GetFromJsonAsync<List<FuelReceiptResponse>>($"/api/v1/fuel-receipts?from={month.AddDays(-1):yyyy-MM-dd}", TestJson.Options, Ct))!;
        imported.Count.ShouldBe(6);
        imported.ShouldAllBe(r => r.Source == "import" && r.Status == FuelReceiptStatus.Checked);
        imported.ShouldAllBe(r => r.Warnings.All(w => w.Code != "missing_image"));
        var three = imported.Single(r => r.AmountGross == 194.75m);
        three.VehicleId.ShouldBe(truck);
        three.UserId.ShouldBe(anton);
        three.Items.Select(i => i.Use).ShouldBe([FuelItemUse.Vehicle, FuelItemUse.Canister, FuelItemUse.Canister]);
        three.Notes!.ShouldContain("Zeile 7");
        imported.Single(r => r.AmountGross == 73.00m).VehicleId.ShouldBeNull();

        // Erneut hochladen (die Liste wächst weiter): nichts doppelt.
        var again = await PreviewAsync(office, CustomerList(month));
        again.AlreadyImported.ShouldBe(6);
        using var second = await office.PostAsJsonAsync("/api/v1/fuel-receipts/import",
            new { rows = CommitRows(preview), mappings, paymentMethod = "fuelCard", markChecked = true }, Ct);
        (await second.Content.ReadFromJsonAsync<FuelImportResult>(TestJson.Options, Ct))!.AlreadyImported.ShouldBe(6);

        // Keine Excel-Datei: verständlicher Fehler.
        using var junk = new ByteArrayContent(Encoding.UTF8.GetBytes("Datum;Name"));
        using var invalid = await office.PostAsync(new Uri("/api/v1/fuel-receipts/import/preview", UriKind.Relative), junk, Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var worker = await _factory.CreateClientAsAsync("lukas", StandardRoles.SiteWorkerId);
        using var forbidden = new ByteArrayContent(CustomerList(month));
        (await worker.PostAsync(new Uri("/api/v1/fuel-receipts/import/preview", UriKind.Relative), forbidden, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AppSync_AcceptsPositionsTimeAndNoVehicle_AndOldPayloadsStillWork()
    {
        using var worker = await _factory.CreateClientAsAsync("lukas", StandardRoles.SiteWorkerId);
        var result = await worker.PushAsync(SyncClient.Op("fuelReceipt.create", Guid.CreateVersion7(), new
        {
            date = Today, time = "07:12:00", odometerKm = 48_210, paymentMethod = "fuelCard", station = "Tankstelle Nord", source = "android",
            items = new object[] { new { kind = "diesel", use = "vehicle", liters = 61.37m, amount = 104.27m }, new { kind = "diesel", use = "canister", liters = 20m, amount = 34m } },
        }));
        var applied = result.Results.ShouldHaveSingleItem();
        applied.Status.ShouldBe(SyncOperationStatus.Applied, applied.Message);
        applied.Entity!["amountGross"]!.GetValue<decimal>().ShouldBe(138.27m);
        applied.Entity!["time"]!.GetValue<string>().ShouldBe("07:12:00");
        applied.Entity!["items"]!.AsArray().Count.ShouldBe(2);

        var invalid = await worker.PushAsync(SyncClient.Op("fuelReceipt.create", Guid.CreateVersion7(), new
        {
            date = Today, paymentMethod = "fuelCard", items = new object[] { new { kind = "carWash", liters = 3m, amount = 10m } },
        }));
        invalid.Results.ShouldHaveSingleItem().Code.ShouldBe("VALIDATION_FAILED");
    }

    [Fact]
    public async Task Migration_GivesExistingReceiptsOnePosition()
    {
        await using var factory = new ApiFactory(await postgres.CreateDatabaseAsync());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        var all = db.Database.GetMigrations().ToList();
        var target = all.Single(m => m.EndsWith("_FuelReceiptItems", StringComparison.Ordinal));
        await migrator.MigrateAsync(all[all.IndexOf(target) - 1], Ct);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO fuel_receipts (id, number, vehicle_id, user_id, created_by_user_id, date, liters, amount_gross, fuel_type, payment_method, status, source,
                                       version, created_at, updated_at)
            VALUES ('01900000-0000-7000-8000-000000000001', 'TB-2026-0001', '01900000-0000-7000-8000-0000000000aa', '01900000-0000-7000-8000-0000000000bb',
                    '01900000-0000-7000-8000-0000000000bb', '2026-11-18', 61.37, 104.27, 'Diesel', 'FuelCard', 'New', 'ios', 1, now(), now()),
                   ('01900000-0000-7000-8000-000000000002', 'TB-2026-0002', '01900000-0000-7000-8000-0000000000aa', '01900000-0000-7000-8000-0000000000bb',
                    '01900000-0000-7000-8000-0000000000bb', '2026-11-19', 1.5, 2.85, 'AdBlue', 'Private', 'Checked', 'web', 1, now(), now());
            """, Ct);
        await migrator.MigrateAsync(target, Ct);

        var items = await db.Database.SqlQueryRaw<string>(
            "SELECT number || '=' || i.kind || '/' || i.use || '/' || i.liters || '/' || i.amount AS \"Value\" FROM fuel_receipt_items i JOIN fuel_receipts r ON r.id = i.receipt_id ORDER BY number")
            .ToListAsync(Ct);
        items.ShouldBe(["TB-2026-0001=Diesel/Vehicle/61.37/104.27", "TB-2026-0002=AdBlue/Vehicle/1.50/2.85"]);
    }

    [Fact]
    public void Reader_UnderstandsSharedStrings_DateFormats_AndCachedFormulaResults()
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string path, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(xml);
            }

            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            Add("xl/workbook.xml", $"""<workbook xmlns="{main}" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Tabelle1" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Add("xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="x" Target="worksheets/sheet1.xml"/></Relationships>""");
            Add("xl/sharedStrings.xml", $"""<sst xmlns="{main}"><si><t>Datum</t></si><si><r><t>41,20</t></r><r><t xml:space="preserve"> L</t></r></si></sst>""");
            Add("xl/styles.xml", $"""<styleSheet xmlns="{main}"><numFmts><numFmt numFmtId="164" formatCode="mm-dd-yy"/><numFmt numFmtId="165" formatCode="#,##0.00\ &quot;€&quot;"/></numFmts><cellXfs><xf numFmtId="0"/><xf numFmtId="164"/><xf numFmtId="165"/></cellXfs></styleSheet>""");
            Add("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="{main}"><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c></row><row r="2"><c r="A2" s="1"><v>46120</v></c><c r="B2" s="2"><f>SUM(F5+D5)</f><v>99.99</v></c></row></sheetData></worksheet>""");
        }

        var sheet = XlsxReader.ReadFirstSheet(memory.ToArray());
        sheet.Name.ShouldBe("Tabelle1");
        sheet[1, 1]!.Text.ShouldBe("Datum");
        sheet[1, 2]!.Text.ShouldBe("41,20 L");
        sheet[2, 1]!.Date.ShouldBe(new DateTime(2026, 4, 8));
        sheet[2, 2]!.IsDate.ShouldBeFalse();
        sheet[2, 2]!.Number.ShouldBe(99.99);
        sheet[2, 2]!.Formula.ShouldBe("SUM(F5+D5)");
        FuelImportParser.Decimal("55,55 L ").ShouldBe(55.55m);
        FuelImportParser.Decimal("123.456 km").ShouldBe(123_456m);
        Should.Throw<XlsxFormatException>(() => XlsxReader.ReadFirstSheet([1, 2, 3]));
    }
}
