using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Modules.Planning.Exports;
using EstrichOne.Api.Modules.Timesheets;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Timesheets;

/// <summary>
/// Stundenzettel: Vorbelegung aus Feiertagen, Abwesenheiten und Planung, Stundenlohn mit „gültig ab“, Ablauf Büro → Akkordpflege
/// (nur Akkordspalten) → Büro → Abschluss, PDF und Excel, Steuerberater per E-Mail, eigene Stundenzettel, Modulschalter.
/// </summary>
public sealed class TimesheetTests(PostgresFixture postgres) : IAsyncLifetime
{
    // Mai 2027 (NRW): Feiertage Do 06.05. Christi Himmelfahrt, Mo 17.05. Pfingstmontag, Do 27.05. Fronleichnam.
    private const int Year = 2027;
    private const int Month = 5;
    private ApiFactory _factory = null!;
    private Guid _vacationId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request, Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static async Task<ProblemResponse> FailAsync(HttpClient client, HttpMethod method, string path, object? body, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadProblemAsync();
    }

    private static async Task EnableAsync(HttpClient admin, bool on = true) =>
        (await admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["timesheets"] = on } }, Ct)).EnsureSuccessStatusCode();

    /// <summary>Stundenzettel-PDF: genau zwei Seiten, Text je Seite (Seite 1 Tage mit Summenzeile, Seite 2 der Rest).</summary>
    private static (string Days, string Others) TwoPages(byte[] pdf, string sample)
    {
        var text = PdfText.Of(pdf, sample);
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(2, text);
        string Page(int n) => string.Join(' ', document.GetPage(n).GetWords().Select(w => w.Text));
        return (Page(1), Page(2));
    }

    private static object Save(TimesheetResponse sheet, Func<TimesheetDayView, TimesheetDayView>? change = null, TimesheetHeader? header = null) => new
    {
        header = header ?? sheet.Header,
        days = sheet.Days.Select(d => change?.Invoke(d) ?? d).Select(d => new
        {
            d.Date, d.Start, d.End, d.BreakMinutes, d.Kind, kindFraction = d.KindFraction, d.PieceAmount, d.Workers, d.Area, d.BauakteId,
            site = d.BauakteId is null ? d.Site : null, d.Away, d.Note,
        }),
        version = sheet.Version,
    };

    private async Task<(HttpClient Admin, HttpClient Office, Guid AnnaUser, Guid EmployeeId, Guid Bauakte)> ArrangeAsync()
    {
        var admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
        var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        await EnableAsync(admin);
        var anna = await _factory.CreateUserAsync("anna", roleIds: StandardRoles.SiteWorkerId);
        var employee = await SendAsync<EmployeeDetail>(admin, HttpMethod.Put, $"/api/v1/staff/employees/{Guid.CreateVersion7()}", new
        {
            firstName = "Anna", lastName = "Beispiel", userId = anna.Id, vacationDaysPerYear = 30m, entryDate = $"{Year}-01-01", weeklyHours = 40m,
            hourlyRate = 15m,
        });

        // Abwesenheiten: Urlaub Mo 10.05. bis Mi 12.05., Krankheit Do 20.05. bis Fr 21.05.
        _vacationId = Guid.CreateVersion7();
        await SendAsync<JsonNode>(office, HttpMethod.Put, $"/api/v1/planning/absences/{_vacationId}", new
        {
            userId = anna.Id, from = $"{Year}-05-10", to = $"{Year}-05-12", kind = "vacation",
        });
        await SendAsync<JsonNode>(admin, HttpMethod.Put, $"/api/v1/hr/sick-notes/{Guid.CreateVersion7()}", new
        {
            userId = anna.Id, from = $"{Year}-05-20", to = $"{Year}-05-21", typeId = StandardAbsenceTypes.Sick,
        });

        // Geplant: Mo 03.05. 07:00 bis 16:00 auf der Baustelle.
        using var created = await office.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "Halle Nord", city = "Landshut" }, Ct);
        var bauakte = (await created.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
        await SendAsync<JsonNode>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte.Id, day = $"{Year}-05-03", startTime = "07:00:00", endTime = "16:00:00", activity = "Estrich einbringen", userIds = new[] { anna.Id },
        });

        // Stundenlohn ab 01.04. (gilt im Mai) und ab 01.06. (gilt im Mai noch nicht).
        await SendAsync<TimesheetRateView>(office, HttpMethod.Put, $"/api/v1/timesheets/rates/{Guid.CreateVersion7()}", new
        {
            employeeId = employee.Id, validFrom = $"{Year}-04-01", hourlyRate = 20m, supplement = 0.5m,
        });
        await SendAsync<TimesheetRateView>(office, HttpMethod.Put, $"/api/v1/timesheets/rates/{Guid.CreateVersion7()}", new
        {
            employeeId = employee.Id, validFrom = $"{Year}-06-01", hourlyRate = 21m,
        });
        return (admin, office, anna.Id, employee.Id, bauakte.Id);
    }

    [Fact]
    public async Task Create_PrefillsSiteFromDailyStaffing_NotFromCrewMembership()
    {
        var (admin, office, anna, employeeId, bauakte) = await ArrangeAsync();
        using var _a = admin;
        using var _o = office;

        // Kolonne ohne feste Personen; Anna ist nur am Di 04.05. im Einsatz eingeteilt, am Mi 05.05. ist sie nicht dabei.
        var crew = Guid.CreateVersion7();
        await SendAsync<CrewResponse>(office, HttpMethod.Put, $"/api/v1/planning/crews/{crew}", new { name = "Sprinter Tagwerk" });
        await SendAsync<JsonNode>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte, day = $"{Year}-05-04", startTime = "07:00:00", endTime = "12:00:00", activity = "Estrich einbringen", crewId = crew,
            staffUserIds = new[] { anna },
        });
        await SendAsync<JsonNode>(office, HttpMethod.Put, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte, day = $"{Year}-05-05", startTime = "07:00:00", endTime = "12:00:00", activity = "Estrich einbringen", crewId = crew,
            staffUserIds = Array.Empty<Guid>(),
        });

        var sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month });
        DayOf(sheet, 4).BauakteId.ShouldBe(bauakte);
        DayOf(sheet, 4).Start.ShouldBe(new TimeOnly(7, 0));
        DayOf(sheet, 5).BauakteId.ShouldBeNull();
        DayOf(sheet, 5).Start.ShouldBeNull();
    }

    [Fact]
    public async Task Create_PrefillsHolidaysAbsencesAndPlanning_AndCalculatesLikeTheTemplate()
    {
        var (admin, office, _, employeeId, bauakte) = await ArrangeAsync();
        using var _a = admin;
        using var _o = office;

        var sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month });
        sheet.Days.Count.ShouldBe(31);
        sheet.MonthTitle.ShouldBe("Mai 2027");
        sheet.Status.ShouldBe(TimesheetStatus.Draft);
        sheet.HourlyRateEffective.ShouldBe(20m);
        sheet.SupplementEffective.ShouldBe(0.5m);
        sheet.RateSource.ShouldBe("Stundenlohn ab 01.04.2027");
        sheet.DailyHoursEffective.ShouldBe(8m);

        DayOf(sheet, 1).Weekend.ShouldBeTrue();
        DayOf(sheet, 6).Kind.ShouldBe(TimesheetDayKind.Holiday);
        DayOf(sheet, 6).HolidayName.ShouldBe("Christi Himmelfahrt");
        DayOf(sheet, 17).Kind.ShouldBe(TimesheetDayKind.Holiday);
        DayOf(sheet, 27).Kind.ShouldBe(TimesheetDayKind.Holiday);
        DayOf(sheet, 10).Kind.ShouldBe(TimesheetDayKind.Vacation);
        DayOf(sheet, 12).Kind.ShouldBe(TimesheetDayKind.Vacation);
        DayOf(sheet, 20).Kind.ShouldBe(TimesheetDayKind.Sick);
        var planned = DayOf(sheet, 3);
        planned.Start.ShouldBe(new TimeOnly(7, 0));
        planned.End.ShouldBe(new TimeOnly(16, 0));
        planned.BreakMinutes.ShouldBe(30);
        planned.BauakteId.ShouldBe(bauakte);
        planned.Site!.ShouldContain("Halle Nord");
        planned.Away.ShouldBeTrue();
        planned.Hours.ShouldBe(8.5m);
        planned.Wage.ShouldBe(170m);
        planned.Supplement.ShouldBe(4.25m);
        planned.Total.ShouldBe(174.25m);

        // Lohnarten: 3 Feiertage × 8 h, 3 Urlaubstage × 8 h, 2 Krankheitstage × 8 h, je × 20 €.
        var lines = sheet.Wages.Lines.ToDictionary(l => l.Key);
        lines["holiday"].Quantity.ShouldBe(24);
        lines["holiday"].Amount.ShouldBe(480);
        lines["vacation"].Amount.ShouldBe(480);
        lines["sickPay"].Quantity.ShouldBe(16);
        sheet.Wages.Gross.ShouldBe(480 + 480 + 320);

        // Jahresübersicht: Anspruch 30, Urlaub 10.05. bis 12.05., Rest 27; Krankheit 2 Tage.
        sheet.YearSummary.Entitlement.ShouldBe(30);
        sheet.YearSummary.Vacation.ShouldHaveSingleItem().Text.ShouldBe("10.05. bis 12.05.2027");
        sheet.YearSummary.VacationRemaining.ShouldBe(27);
        sheet.YearSummary.SickTotal.ShouldBe(2);
        sheet.YearSummary.MealDays[4].ShouldBe(1);
        sheet.History.ShouldHaveSingleItem().Action.ShouldBe("created");

        // Erneutes Anlegen liefert denselben Stundenzettel; die Monatsübersicht zeigt ihn.
        (await SendAsync<TimesheetResponse>(office, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month })).Id.ShouldBe(sheet.Id);
        var list = await SendAsync<List<TimesheetListItem>>(office, HttpMethod.Get, $"/api/v1/timesheets?year={Year}&month={Month}");
        var row = list.Single(r => r.EmployeeId == employeeId);
        row.TimesheetId.ShouldBe(sheet.Id);
        row.StatusText.ShouldBe("In Bearbeitung");
        row.Hours.ShouldBe(8.5m);

        // Büro trägt nach: Di 04.05. 07:00 bis 15:30, freie Baustelle, Abschlag und Weihnachtsgeld.
        var saved = await SendAsync<TimesheetResponse>(office, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(sheet,
            d => d.Date.Day == 4 ? d with { Start = new TimeOnly(7, 0), End = new TimeOnly(15, 30), BreakMinutes = 30, Site = "Lager Hof" } : d,
            sheet.Header with { AdvancePayment = 800, ChristmasBonus = 100 }));
        DayOf(saved, 4).Hours.ShouldBe(8);
        DayOf(saved, 4).Site.ShouldBe("Lager Hof");
        saved.Totals.Hours.ShouldBe(16.5m);
        saved.Wages.Gross.ShouldBe(480 + 480 + 320 + 100);
        saved.Wages.Advance.ShouldBe(800);
        saved.Wages.TimeWageHours.ShouldBe(16.5m);
        saved.Wages.PaidHours.ShouldBe(16.5m + 24 + 24 + 16);

        // Veraltete Version: Konflikt.
        await FailAsync(office, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(sheet), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SickWithCertificate_ComesFromAbsences_RefillSyncsOnlyAdoptedDays_AndCountsAsSickness()
    {
        var (admin, office, anna, employeeId, _) = await ArrangeAsync();
        using var _a = admin;
        using var _o = office;

        // Die Standardart „Krank mit AU“ gibt es auch in bestehenden Datenbanken (Migration).
        var types = await SendAsync<List<JsonNode>>(admin, HttpMethod.Get, "/api/v1/hr/absence-types");
        types.ShouldContain(t => (string?)t["key"] == StandardAbsenceTypes.SickCertifiedKey && (string?)t["name"] == "Krank mit AU");

        var sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month });
        DayOf(sheet, 10).Kind.ShouldBe(TimesheetDayKind.Vacation);
        DayOf(sheet, 10).FromAbsence.ShouldBeTrue();
        DayOf(sheet, 20).FromAbsence.ShouldBeTrue();
        DayOf(sheet, 6).FromAbsence.ShouldBeFalse();

        // Von Hand: Di 11.05. gearbeitet statt Urlaub, Mo 31.05. Krank mit AU, Fr 28.05. Krank (ohne Abwesenheit).
        sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(sheet, d => d.Date.Day switch
        {
            11 => d with { Kind = TimesheetDayKind.None, Start = new TimeOnly(7, 0), End = new TimeOnly(12, 0) },
            18 or 19 => d with
            {
                Kind = TimesheetDayKind.None, Start = new TimeOnly(6, 45), End = new TimeOnly(16, 15), BreakMinutes = 45,
                Site = "Neubau Mehrfamilienhaus mit Tiefgarage Lindenstraße 5, Bauabschnitt 2",
            },
            31 => d with { Kind = TimesheetDayKind.SickCertified },
            28 => d with { Kind = TimesheetDayKind.Sick },
            _ => d,
        }));
        DayOf(sheet, 11).FromAbsence.ShouldBeFalse();
        DayOf(sheet, 11).AbsenceHint!.ShouldContain("Urlaub");
        DayOf(sheet, 12).FromAbsence.ShouldBeTrue();
        DayOf(sheet, 31).Kind.ShouldBe(TimesheetDayKind.SickCertified);
        DayOf(sheet, 31).FromAbsence.ShouldBeFalse();

        // Danach im System gepflegt: Krank mit AU Mo 24.05. bis Di 25.05., Krank mit AU auch am Fr 28.05., Urlaub gelöscht.
        await SendAsync<JsonNode>(admin, HttpMethod.Put, $"/api/v1/hr/sick-notes/{Guid.CreateVersion7()}", new
        {
            userId = anna, from = $"{Year}-05-24", to = $"{Year}-05-25", typeId = StandardAbsenceTypes.SickCertified,
        });
        await SendAsync<JsonNode>(admin, HttpMethod.Put, $"/api/v1/hr/sick-notes/{Guid.CreateVersion7()}", new
        {
            userId = anna, from = $"{Year}-05-28", to = $"{Year}-05-28", typeId = StandardAbsenceTypes.SickCertified,
        });
        (await office.DeleteAsync($"/api/v1/planning/absences/{_vacationId}", Ct)).EnsureSuccessStatusCode();

        // Mit der Art „Krank mit AU“ gilt die AU als vorhanden (keine Warnung „AU fehlt“), „Krankheit“ ohne Nachweis nicht.
        var notes = await SendAsync<List<JsonNode>>(admin, HttpMethod.Get, $"/api/v1/hr/sick-notes?year={Year}");
        notes.Where(n => (string?)n["typeId"] == StandardAbsenceTypes.SickCertified.ToString()).ShouldAllBe(n => (string?)n["certificateStatus"] == "attached");
        notes.Single(n => (string?)n["from"] == $"{Year}-05-20")["certificateStatus"]!.GetValue<string>().ShouldNotBe("attached");

        sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/refill");
        DayOf(sheet, 24).Kind.ShouldBe(TimesheetDayKind.SickCertified);
        DayOf(sheet, 25).Kind.ShouldBe(TimesheetDayKind.SickCertified);
        DayOf(sheet, 24).FromAbsence.ShouldBeTrue();
        // Übernommene Urlaubstage folgen der gelöschten Abwesenheit, der von Hand geänderte Tag bleibt.
        DayOf(sheet, 10).Kind.ShouldBe(TimesheetDayKind.None);
        DayOf(sheet, 12).Kind.ShouldBe(TimesheetDayKind.None);
        DayOf(sheet, 10).FromAbsence.ShouldBeFalse();
        DayOf(sheet, 11).Start.ShouldBe(new TimeOnly(7, 0));
        DayOf(sheet, 11).AbsenceHint.ShouldBeNull();
        // Von Hand gesetzte Tagesart wird nicht überschrieben, die Tabelle weist auf die Abweichung hin.
        DayOf(sheet, 28).Kind.ShouldBe(TimesheetDayKind.Sick);
        DayOf(sheet, 28).AbsenceHint!.ShouldContain("Krank mit AU");
        DayOf(sheet, 31).Kind.ShouldBe(TimesheetDayKind.SickCertified);
        DayOf(sheet, 3).Start.ShouldBe(new TimeOnly(7, 0));
        sheet.History[0].Action.ShouldBe("refilled");

        // Summen: 20., 21. (Krank), 24., 25., 31. (Krank mit AU), 28. (Krank) = 6 Krankheitstage, davon 3 mit AU.
        sheet.Totals.SickDays.ShouldBe(6);
        sheet.Totals.SickCertifiedDays.ShouldBe(3);
        sheet.Wages.Lines.Single(l => l.Key == "sickPay").Quantity.ShouldBe(48);
        sheet.YearSummary.SickTotal.ShouldBe(6);
        sheet.YearSummary.SickCertifiedTotal.ShouldBe(3);
        sheet.YearSummary.Sick.Select(p => p.Text).ShouldBe(["20.05. bis 25.05.2027 (davon 2 mit AU)", "28.05. bis 31.05.2027 (davon 1 mit AU)"]);
        var list = await SendAsync<List<TimesheetListItem>>(office, HttpMethod.Get, $"/api/v1/timesheets?year={Year}&month={Month}");
        list.Single(r => r.EmployeeId == employeeId).SickDays.ShouldBe(6);

        // Excel für den Steuerberater: Tagesart in der Baustellenspalte, Zeiträume mit AU.
        using var excel = await office.GetAsync($"/api/v1/timesheets/{sheet.Id}/xlsx", Ct);
        excel.EnsureSuccessStatusCode();
        using var zip = new ZipArchive(await excel.Content.ReadAsStreamAsync(Ct));
        var xml = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("xl/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal))
            .Select(e => new StreamReader(e.Open(), Encoding.UTF8).ReadToEnd()));
        xml.ShouldContain("Krank mit AU");
        xml.ShouldContain("(davon 2 mit AU)");

        // PDF: Monat mit 31 Tagen, Wochenenden, Feiertagen, Krank mit AU und langen Baustellennamen. Seite 1 alle Tage samt Summenzeile,
        // Baustelle in einer Zeile; Seite 2 Lohnarten, Jahresübersicht und Unterschriften.
        using var pdf = await office.GetAsync($"/api/v1/timesheets/{sheet.Id}/pdf", Ct);
        pdf.EnsureSuccessStatusCode();
        var bytes = await pdf.Content.ReadAsByteArrayAsync(Ct);
        bytes.Length.ShouldBeGreaterThan(1000);
        var (days, rest) = TwoPages(bytes, "stundenzettel-31-tage");
        foreach (var expected in new[] { "01.05.2027", "31.05.2027", "Summe", "Krank mit AU", "Feiertag: Christi Himmelfahrt", "Neubau Mehrfamilienhaus mit Tiefgarage" })
        {
            days.ShouldContain(expected);
        }

        foreach (var expected in new[] { "Lohn / Gehalt", "Krankentage 2027", "(davon 2 mit AU)", "Firmenstempel" })
        {
            rest.ShouldContain(expected);
        }
    }

    [Fact]
    public async Task Pdf_ShowsEverythingFromTheExcelTemplate_DaysWithSumOnPageOne_RestOnPageTwo()
    {
        var (admin, office, anna, employeeId, _) = await ArrangeAsync();
        using var _a = admin;
        using var _o = office;

        // Sechs weitere Urlaubszeiträume und eine Krankheit mit AU vor Mai: die Jahresübersicht wird lang.
        foreach (var (from, to) in new[] { ("01-04", "01-08"), ("01-25", "01-25"), ("02-15", "02-19"), ("03-08", "03-08"), ("03-22", "03-26"), ("04-12", "04-12") })
        {
            await SendAsync<JsonNode>(office, HttpMethod.Put, $"/api/v1/planning/absences/{Guid.CreateVersion7()}", new
            {
                userId = anna, from = $"{Year}-{from}", to = $"{Year}-{to}", kind = "vacation",
            });
        }

        await SendAsync<JsonNode>(admin, HttpMethod.Put, $"/api/v1/hr/sick-notes/{Guid.CreateVersion7()}", new
        {
            userId = anna, from = $"{Year}-02-01", to = $"{Year}-02-02", typeId = StandardAbsenceTypes.SickCertified,
        });

        var sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month });
        sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(sheet, d => d.Date.Day switch
        {
            4 => d with { Start = new TimeOnly(7, 0), End = new TimeOnly(15, 30), BreakMinutes = 30, PieceAmount = 120, Workers = 2, Area = 85, Site = "Halle Nord", Away = true },
            26 => d with { Kind = TimesheetDayKind.BadWeather },
            _ => d,
        }, sheet.Header with { AdvancePayment = 800, ChristmasBonus = 100, BadWeatherFactor = 12, Notes = "Akkord laut Aufmaß" }));
        sheet.YearSummary.Vacation.Count.ShouldBe(7);

        using var pdf = await office.GetAsync($"/api/v1/timesheets/{sheet.Id}/pdf", Ct);
        pdf.EnsureSuccessStatusCode();
        var bytes = await pdf.Content.ReadAsByteArrayAsync(Ct);
        var (days, rest) = TwoPages(bytes, "stundenzettel-wie-excel");

        // Seite 1: Kopf und Spalten A bis M der Vorlage mit Summenzeile.
        foreach (var expected in new[]
        {
            "Arbeitszeitnachweis Mai 2027", "Mitarbeiter", "Personalnummer", "Stundenlohn", "Zuschlag je Stunde",
            "Datum", "Tag", "Uhrzeit", "Anfang", "Ende", "Pause", "Arbeits-", "Dauer", "Akkord", "Anzahl", "Arbeiter", "m²", "Lohn", "Zuschlag", "Baustelle",
            "01.05.2027", "31.05.2027", "Halle Nord", "Schlechtwetter", "Summe",
        })
        {
            days.ShouldContain(expected);
        }

        // Seite 2: Lohnarten (Zeilen 40 bis 48), Jahresübersichten (P bis W), Stundenlohn und Unterschriften wie in der Vorlage.
        foreach (var expected in new[]
        {
            "Lohnart", "Einheit", "Menge", "Faktor", "Betrag", "Zeitlohn Std", "Bez. Std",
            "Akkordlohn", "Urlaub", "unbezahlter Urlaub", "Feiertag", "Lohnfortzahlung", "Weihnachtsgeld", "schlecht Wetter", "Abschlag", "Lohn / Gehalt",
            "Urlaub 2027", "Urlaubsanspruch", "Anspruch Vorjahr", "Gesamtanspruch", "Anzahl Tage", "Resturlaub", "04.01. bis 08.01.2027",
            "Krankentage 2027", "Insgesamt", "mit AU", "Verpflegungsaufwand 2027", "von seinem Wohnort abwesend war", "Januar", "Dezember", "Gesamt-Anzahl",
            "Stundenlohn", "Unterschrift Mitarbeiter", "Firmenstempel", "Akkord laut Aufmaß",
        })
        {
            rest.ShouldContain(expected);
        }
    }

    [Fact]
    public void SickWithCertificate_Category_FromTypeOrUploadedCertificate()
    {
        var all = StandardAbsenceTypes.Create().ToDictionary(t => t.Id);
        TimesheetStaff.Categorize(AbsenceKind.Sick, all[StandardAbsenceTypes.Sick]).ShouldBe(StaffAbsenceCategory.Sick);
        TimesheetStaff.Categorize(AbsenceKind.Sick, all[StandardAbsenceTypes.Sick], hasCertificate: true).ShouldBe(StaffAbsenceCategory.SickCertified);
        TimesheetStaff.Categorize(AbsenceKind.Sick, all[StandardAbsenceTypes.SickCertified]).ShouldBe(StaffAbsenceCategory.SickCertified);
        TimesheetStaff.Categorize(AbsenceKind.Sick, all[StandardAbsenceTypes.ChildSick], hasCertificate: true).ShouldBe(StaffAbsenceCategory.Unpaid);
        TimesheetService.KindOf(StaffAbsenceCategory.SickCertified).ShouldBe(TimesheetDayKind.SickCertified);
        all[StandardAbsenceTypes.SickCertified].SortOrder.ShouldBe(25);
    }

    [Fact]
    public async Task Workflow_OfficeToPieceworkAndBack_PieceworkMayOnlyChangePieceColumns_ThenCloseAndExport()
    {
        var (admin, office, annaUser, employeeId, _) = await ArrangeAsync();
        using var _a = admin;
        using var _o = office;
        using var piece = await _factory.CreateClientAsAsync("akkord", StandardRoles.PieceworkId);
        var pieceUser = (await piece.GetFromJsonAsync<JsonObject>("/api/v1/auth/me", TestJson.Options, Ct))!["id"]!.GetValue<Guid>();
        var sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month });

        // Akkordpflege sieht nichts, solange der Stundenzettel beim Büro ist.
        (await SendAsync<List<TimesheetListItem>>(piece, HttpMethod.Get, $"/api/v1/timesheets?year={Year}&month={Month}")).ShouldBeEmpty();
        await FailAsync(piece, HttpMethod.Get, $"/api/v1/timesheets/{sheet.Id}", null, HttpStatusCode.NotFound);
        await FailAsync(piece, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month }, HttpStatusCode.Forbidden);

        var users = await SendAsync<List<PieceworkUserOption>>(office, HttpMethod.Get, "/api/v1/timesheets/piecework-users");
        users.Select(u => u.Id).ShouldContain(pieceUser);
        await FailAsync(office, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow", new { action = "handOver", userId = annaUser }, HttpStatusCode.UnprocessableEntity);
        var handed = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow",
            new { action = "handOver", userId = pieceUser, comment = "Bitte bis Freitag" });
        handed.Status.ShouldBe(TimesheetStatus.Piecework);
        handed.StatusText.ShouldBe("Zur Akkordpflege übergeben");
        handed.Can.EditAll.ShouldBeFalse();
        var inbox = (await piece.GetFromJsonAsync<JsonNode>("/api/v1/notifications", TestJson.Options, Ct))!.ToJsonString();
        inbox.ShouldContain("Stundenzettel zur Akkordpflege");

        // Büro darf jetzt nicht ändern.
        (await FailAsync(office, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(handed), HttpStatusCode.Forbidden)).Code.ShouldBe("TIMESHEET_LOCKED");

        // Akkordpflege: Zeiten ändern ist verboten, Akkordspalten erlaubt.
        var mine = await SendAsync<TimesheetResponse>(piece, HttpMethod.Get, $"/api/v1/timesheets/{sheet.Id}");
        mine.Can.EditPiecework.ShouldBeTrue();
        mine.Can.EditAll.ShouldBeFalse();
        var forbidden = await FailAsync(piece, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}",
            Save(mine, d => d.Date.Day == 3 ? d with { End = new TimeOnly(18, 0) } : d), HttpStatusCode.Forbidden);
        forbidden.Detail!.ShouldContain("nur die Spalten Akkord, Anzahl Arbeiter und m²");
        await FailAsync(piece, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(mine, header: mine.Header with { HourlyRate = 99 }), HttpStatusCode.Forbidden);
        var pieced = await SendAsync<TimesheetResponse>(piece, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}",
            Save(mine, d => d.Date.Day == 3 ? d with { PieceAmount = 150m, Workers = 2, Area = 60m } : d, mine.Header with { PieceRate = 5m }));
        DayOf(pieced, 3).PieceAmount.ShouldBe(150m);
        DayOf(pieced, 3).PieceSuggestion.ShouldBe(150m);
        pieced.Totals.Piece.ShouldBe(150m);
        pieced.Wages.Lines.Single(l => l.Key == "piecework").Amount.ShouldBe(150m);
        (await SendAsync<List<TimesheetListItem>>(piece, HttpMethod.Get, $"/api/v1/timesheets?year={Year}&month={Month}")).ShouldHaveSingleItem();

        // Akkordpflege darf weder abschließen noch zurückholen; gibt zurück ans Büro.
        await FailAsync(piece, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow", new { action = "close" }, HttpStatusCode.Forbidden);
        var returned = await SendAsync<TimesheetResponse>(piece, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow", new { action = "return" });
        returned.Status.ShouldBe(TimesheetStatus.PieceworkDone);
        (await office.GetFromJsonAsync<JsonNode>("/api/v1/notifications", TestJson.Options, Ct))!.ToJsonString().ShouldContain("Akkord gepflegt");
        await FailAsync(piece, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(returned), HttpStatusCode.Forbidden);

        // Büro schließt ab: Stundenlohn wird festgeschrieben, danach gesperrt.
        var closed = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow", new { action = "close" });
        closed.Status.ShouldBe(TimesheetStatus.Closed);
        closed.Header.HourlyRate.ShouldBe(20m);
        closed.RateSource.ShouldBe("Beim Abschluss festgeschrieben");
        await FailAsync(office, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(closed), HttpStatusCode.Forbidden);
        closed.History.Select(h => h.Action).ShouldBe(["closed", "returned", "piecework_saved", "handed_over", "created"]);
        closed.History.Single(h => h.Action == "handed_over").Comment.ShouldBe("An Max Huber: Bitte bis Freitag");

        // PDF (einzeln und Sammel-PDF) und Excel mit den Formeln der Vorlage.
        using var pdf = await office.GetAsync(new Uri($"/api/v1/timesheets/{sheet.Id}/pdf", UriKind.Relative), Ct);
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        var sheetPdf = await pdf.Content.ReadAsByteArrayAsync(Ct);
        Encoding.ASCII.GetString(sheetPdf, 0, 5).ShouldBe("%PDF-");
        PdfText.Of(sheetPdf, "stundenzettel").ShouldContain("Arbeitszeitnachweis");
        using var advisor = await office.GetAsync(new Uri($"/api/v1/timesheets/advisor.pdf?year={Year}&month={Month}", UriKind.Relative), Ct);
        advisor.StatusCode.ShouldBe(HttpStatusCode.OK);
        advisor.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        PdfText.Of(await advisor.Content.ReadAsByteArrayAsync(Ct), "lohnunterlagen").ShouldContain("Lohnunterlagen");
        using var xlsx = await office.GetAsync(new Uri($"/api/v1/timesheets/advisor.xlsx?year={Year}&month={Month}", UriKind.Relative), Ct);
        xlsx.StatusCode.ShouldBe(HttpStatusCode.OK);
        using (var zip = new ZipArchive(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync(Ct))))
        {
            using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            var xml = await reader.ReadToEndAsync(Ct);
            xml.ShouldContain("MOD(D11-C11-E11,1)");
            xml.ShouldContain("<f>F11*24*$M$6</f>");
            xml.ShouldContain("<f>P10+Q10</f>");
            xml.ShouldContain("<f>R10-Q13</f>");
            xml.ShouldContain("Lohn / Gehalt");
        }

        // Wieder öffnen nur mit Grund.
        await FailAsync(office, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow", new { action = "reopen" }, HttpStatusCode.UnprocessableEntity);
        var reopened = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow",
            new { action = "reopen", comment = "Korrektur Urlaub" });
        reopened.Status.ShouldBe(TimesheetStatus.Draft);

        // Mitarbeiterin sieht nur den eigenen Stundenzettel.
        using var anna = _factory.CreateClient();
        anna.WithToken((await anna.LoginOkAsync("anna")).AccessToken);
        var own = await SendAsync<List<MyTimesheetItem>>(anna, HttpMethod.Get, "/api/v1/timesheets/mine");
        own.ShouldHaveSingleItem().MonthTitle.ShouldBe("Mai 2027");
        using var ownPdf = await anna.GetAsync(new Uri($"/api/v1/timesheets/{sheet.Id}/pdf", UriKind.Relative), Ct);
        ownPdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        await FailAsync(anna, HttpMethod.Get, $"/api/v1/timesheets?year={Year}&month={Month}", null, HttpStatusCode.Forbidden);
        await FailAsync(anna, HttpMethod.Put, $"/api/v1/timesheets/{sheet.Id}", Save(reopened), HttpStatusCode.Forbidden);
        (await SendAsync<List<MyTimesheetItem>>(piece, HttpMethod.Get, "/api/v1/timesheets/mine")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Advisor_GetsTheMonthByMail_AndTheModuleCanBeSwitchedOff()
    {
        var (admin, office, _, employeeId, _) = await ArrangeAsync();
        using var _a = admin;
        using var _o = office;
        var sheet = await SendAsync<TimesheetResponse>(office, HttpMethod.Post, "/api/v1/timesheets", new { employeeId, year = Year, month = Month });

        // Noch nichts abgeschlossen bzw. keine Adresse.
        await FailAsync(office, HttpMethod.Get, $"/api/v1/timesheets/advisor.pdf?year={Year}&month={Month}", null, HttpStatusCode.NotFound);
        using (var open = await office.GetAsync(new Uri($"/api/v1/timesheets/advisor.pdf?year={Year}&month={Month}&includeOpen=true", UriKind.Relative), Ct))
        {
            open.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await FailAsync(office, HttpMethod.Post, "/api/v1/timesheets/advisor/send", new { year = Year, month = Month }, HttpStatusCode.UnprocessableEntity))
            .Code.ShouldBe("TIMESHEET_ADVISOR_MISSING");
        await FailAsync(office, HttpMethod.Put, "/api/v1/timesheets/settings", new { advisorEmail = "kein-mail", defaultBreakMinutes = 30 },
            HttpStatusCode.UnprocessableEntity);
        var settings = await SendAsync<TimesheetSettingsView>(office, HttpMethod.Put, "/api/v1/timesheets/settings",
            new { advisorName = "Kanzlei Muster", advisorEmail = "lohn@kanzlei.example", defaultBreakMinutes = 30 });
        settings.MailConfigured.ShouldBeFalse();
        (await FailAsync(office, HttpMethod.Post, "/api/v1/timesheets/advisor/send", new { year = Year, month = Month }, HttpStatusCode.Conflict))
            .Code.ShouldBe("MAIL_NOT_CONFIGURED");

        await using var smtp = new SmtpSink("buero@firma.de", "geheim-smtp-123");
        (await admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = smtp.Port, security = "none", userName = "buero@firma.de", password = "geheim-smtp-123",
            clearPassword = false, fromAddress = "buero@firma.de", fromName = "Estrichbau Test", replyTo = (string?)null,
        }, Ct)).EnsureSuccessStatusCode();
        await SendAsync<TimesheetResponse>(office, HttpMethod.Post, $"/api/v1/timesheets/{sheet.Id}/workflow", new { action = "close" });
        var sent = await SendAsync<SendToAdvisorResponse>(office, HttpMethod.Post, "/api/v1/timesheets/advisor/send",
            new { year = Year, month = Month, message = "Bitte wie besprochen." });
        sent.To.ShouldBe("lohn@kanzlei.example");
        sent.Timesheets.ShouldBe(1);
        (await smtp.WaitForAsync(1, TimeSpan.FromSeconds(20))).ShouldBe(1);
        smtp.Messages.Single().To.ShouldBe(["lohn@kanzlei.example"]);
        smtp.Messages.Single().Data.ShouldContain("Lohnunterlagen_2027-05.pdf");
        var after = await SendAsync<TimesheetResponse>(office, HttpMethod.Get, $"/api/v1/timesheets/{sheet.Id}");
        after.SentToAdvisorAt.ShouldNotBeNull();
        after.History[0].Action.ShouldBe("sent");

        // Modul aus: alle Endpunkte melden MODULE_DISABLED.
        await EnableAsync(admin, false);
        (await FailAsync(office, HttpMethod.Get, $"/api/v1/timesheets/{sheet.Id}", null, HttpStatusCode.Conflict)).Code.ShouldBe("MODULE_DISABLED");
    }

    private static TimesheetDayView DayOf(TimesheetResponse sheet, int day) => sheet.Days.Single(d => d.Date.Day == day);
}
