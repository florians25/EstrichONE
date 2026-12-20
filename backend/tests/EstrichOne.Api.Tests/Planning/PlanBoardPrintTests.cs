using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Plantafel als PDF (Kolonnenplan, Mitarbeiteransicht, Tageseinteilung, Arbeitsplan): ein gemeinsames Raster mit Kolonnen oder Mitarbeitern
/// als Zeilen und Tagen als Spalten. Geprüft mit erfundenen Daten (volle Woche mit acht Kolonnen, dünne Woche, Mitarbeiteransicht, zwei Wochen):
/// keine Wörter überlagern sich, der Rasterkopf steht auf jeder Seite, kein Wort ragt über eine Spaltenlinie. Mit ESTRICHONE_PDF_SAMPLES werden
/// die Beispiele zur Sichtprüfung abgelegt.
/// </summary>
public sealed class PlanBoardPrintTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static readonly string[] Names =
    [
        "Anton Ahorn", "Bruno Birke", "Carla Eiche", "Dieter Esche", "Emil Fichte", "Franz Linde", "Gerd Pappel", "Hanna Ulme", "Ida Weide",
        "Jonas Buche", "Karl Erle", "Lena Kiefer", "Max Lärche", "Nina Tanne", "Otto Zeder", "Paul Eibe", "Rita Hasel", "Stefan Mehlbeere",
        "Tom Robinie", "Uwe Platane", "Vera Holunder", "Willi Kastanie", "Xaver Akazie", "Yvonne Wacholder",
    ];

    private static readonly (string Title, string Street, string Place)[] Sites =
    [
        ("Neubau Wohnanlage Beispielpark Haus B mit Tiefgarage", "Parkallee 12", "84028 Landshut"),
        ("EFH Muster", "Am Anger 3", "84030 Ergolding"),
        ("Gewerbehalle Beispielweg", "Beispielweg 40", "84137 Vilsbiburg"),
        ("Kita Sonnenschein Anbau", "Schulstraße 1", "85368 Moosburg an der Isar"),
        ("MFH Lindenhof", "Lindenhof 7", "84130 Dingolfing"),
        ("Praxis Beispiel Umbau", "Marktplatz 2", "84032 Altdorf"),
        ("DHH Nord", "Nordring 15", "84051 Essenbach"),
        ("Reihenhäuser Am Bach 1 bis 6", "Am Bach 1", "84056 Rottenburg an der Laaber"),
        ("Bürogebäude Musterstraße", "Musterstraße 99", "84028 Landshut"),
        ("Schule Beispielstadt Turnhalle", "Turnerweg 4", "84034 Landshut"),
        ("EFH Beispiel", "Gartenweg 8", "84079 Bruckberg"),
        ("Seniorenwohnen Am Park", "Parkstraße 21", "84144 Geisenhausen"),
    ];

    private static readonly string[] OfficeDays = ["2026-12-07", "2026-12-09"];

    private static readonly string[] Kinds = ["screed", "screed", "screed", "cmMeasurement", "screed", "acceptance", "survey", "delivery", "customerAppointment", "secondInspection"];

    private static readonly string[] Activities =
    [
        "Zementestrich EG einbringen", "Fließestrich OG", "Randdämmstreifen und Folie", "Heizestrich 2. OG", "Trittschalldämmung verlegen",
        "Estrich schleifen", "Nacharbeit Treppenhaus",
    ];

    private async Task<Guid> UserAsync(string name)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var login = name.ToLowerInvariant().Replace(' ', '.').Replace("ä", "ae", StringComparison.Ordinal);
        var user = await scope.ServiceProvider.GetRequiredService<IUserAccounts>()
            .CreateLocalUserAsync(name, login, $"{login}@beispiel.example", AuthClient.DefaultPassword, false, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<IRoleAssignments>().SetRolesAsync(user.Id, [StandardRoles.SiteWorkerId], CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<EstrichOne.Api.Infrastructure.Persistence.EstrichOneDbContext>().SaveChangesAsync(CancellationToken.None);
        return user.Id;
    }

    private static async Task PutAsync(HttpClient client, string url, object body)
    {
        using var response = await client.PutAsJsonAsync(url, body, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Volle Woche (07.12. bis 12.12.2026, Samstag mit Einsatz) mit acht Kolonnen und eine dünne Woche (14.12.2026).</summary>
    private async Task<HttpClient> SeedAsync()
    {
        var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var people = new List<Guid>();
        foreach (var name in Names)
        {
            people.Add(await UserAsync(name));
        }

        var sites = new List<Guid>();
        foreach (var (title, street, place) in Sites)
        {
            var id = Guid.CreateVersion7();
            using var response = await office.PostAsJsonAsync("/api/v1/bauakten",
                new { id, title, street, postalCode = place[..5], city = place[6..] }, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            sites.Add(id);
        }

        var crews = new List<Guid>();
        string[] crewNames = ["Kolonne 1 Nord", "Kolonne 2 Süd", "Kolonne 3 Fließestrich", "Kolonne 4", "Kolonne 5 Heizestrich", "Kolonne 6", "Kolonne 7 Schleifen", "Kolonne 8 Service"];
        string[] colors = ["#0062CC", "#2E7D32", "#C62828", "#6A1B9A", "#EF6C00", "#00838F", "#5D4037", "#455A64"];
        for (var c = 0; c < crewNames.Length; c++)
        {
            var id = Guid.CreateVersion7();
            await PutAsync(office, $"/api/v1/planning/crews/{id}", new
            {
                name = crewNames[c], leaderUserId = people[c * 3], memberUserIds = new[] { people[(c * 3) + 1], people[(c * 3) + 2] }, color = colors[c],
            });
            crews.Add(id);
        }

        var monday = new DateOnly(2026, 12, 7);
        var n = 0;
        for (var d = 0; d < 5; d++)
        {
            for (var c = 0; c < crews.Count; c++)
            {
                // Kolonne 4 hat dienstags frei (nur Vorbesetzung), Kolonne 8 fährt bis zu vier Baustellen am Tag.
                if (c == 3 && d == 1)
                {
                    await PutAsync(office, $"/api/v1/planning/crews/{crews[c]}/days/{monday.AddDays(d):yyyy-MM-dd}/roster",
                        new { memberUserIds = new[] { people[9], people[10] }, resourceIds = Array.Empty<Guid>(), note = (string?)null });
                    continue;
                }

                var jobs = c == 7 ? 2 + (d % 3) : 1 + ((c + d) % 3 == 0 ? 1 : 0);
                for (var j = 0; j < jobs; j++)
                {
                    n++;
                    var staff = new List<Guid> { people[c * 3], people[(c * 3) + 1] };
                    if ((n % 3) != 0)
                    {
                        staff.Add(people[(c * 3) + 2]);
                    }

                    if (c == 0 && d == 2)
                    {
                        // Aushilfe aus Kolonne 2 (doppelt eingeteilt, Hinweis im Ausdruck).
                        staff.Add(people[4]);
                    }

                    await PutAsync(office, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
                    {
                        bauakteId = sites[(n * 5) % sites.Count], day = monday.AddDays(d).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                        startTime = j == 0 ? "07:00:00" : $"{10 + (j * 2):00}:30:00", activity = Activities[n % Activities.Length], crewId = crews[c],
                        kind = c == 7 ? Kinds[3 + (n % 7)] : Kinds[n % 3], staffUserIds = staff,
                    });
                }
            }
        }

        // Samstag: eine Kolonne, ein Einsatz ohne Kolonne (einzeln eingeplant).
        await PutAsync(office, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = sites[0], day = "2026-12-12", startTime = "06:30:00", activity = "Estrich schleifen Tiefgarage", crewId = crews[6],
            kind = "screed", staffUserIds = new[] { people[18], people[19] },
        });
        await PutAsync(office, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = sites[1], day = "2026-12-09", startTime = "15:00:00", activity = "Übergabe an den Bauherrn", kind = "customerAppointment",
            staffUserIds = new[] { people[23] },
        });

        await PutAsync(office, $"/api/v1/planning/absences/{Guid.CreateVersion7()}", new { userId = people[2], from = "2026-12-07", to = "2026-12-11", kind = "vacation" });
        await PutAsync(office, $"/api/v1/planning/absences/{Guid.CreateVersion7()}", new { userId = people[13], from = "2026-12-09", to = "2026-12-10", kind = "sick" });
        await PutAsync(office, $"/api/v1/planning/absences/{Guid.CreateVersion7()}", new { userId = people[21], from = "2026-12-10", to = "2026-12-10", kind = "school" });

        // Bürozeit auf dem internen Bereich VERW: erscheint im Wochenplan als eigener Balken mit Kürzel und Uhrzeit.
        using (var verw = await office.PostAsJsonAsync("/api/v1/planning/internal", new
        {
            areaId = StandardInternalAreas.Administration, userIds = new[] { people[5] }, days = OfficeDays,
            startTime = "07:00:00", endTime = "12:00:00",
        }, Ct))
        {
            verw.EnsureSuccessStatusCode();
        }

        // Dünne Woche: drei Einsätze.
        foreach (var (day, crew, site) in new[] { ("2026-12-14", 0, 2), ("2026-12-16", 4, 5), ("2026-12-16", 0, 7) })
        {
            await PutAsync(office, $"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
            {
                bauakteId = sites[site], day, startTime = "07:30:00", activity = "Zementestrich EG einbringen", crewId = crews[crew], kind = "screed",
                staffUserIds = new[] { people[crew * 3], people[(crew * 3) + 1] },
            });
        }

        return office;
    }

    private static async Task<byte[]> PdfAsync(HttpClient client, string url, string sample)
    {
        using var response = await client.GetAsync(new Uri(url, UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, url);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var pdf = await response.Content.ReadAsByteArrayAsync(Ct);
        PdfText.Of(pdf, sample);
        return pdf;
    }

    [Fact]
    public async Task PlanBoard_Samples_HaveCleanGrid()
    {
        using var office = await SeedAsync();

        var busy = await PdfAsync(office, "/api/v1/planning/print.pdf?mode=week&from=2026-12-09&rows=crews", "r117-plantafel-woche-voll");
        var text = PdfText.Of(busy);
        text.ShouldContain("Plantafel KW 50");
        text.ShouldContain("07.12. bis 11.12.2026");
        text.ShouldContain("Kolonne 8 Service");
        text.ShouldContain("Sa 12.12.");
        text.ShouldNotContain("So 13.12.");
        text.ShouldContain("Stand");
        text.ShouldContain("Legende");
        PlanBoardAssert.Grid(busy, "r117-plantafel-woche-voll", "Kolonne", ["Mo", "07.12.", "Fr", "11.12."]);

        var sparse = await PdfAsync(office, "/api/v1/planning/print.pdf?mode=week&from=2026-12-14&rows=crews", "r117-plantafel-woche-duenn");
        PdfText.Of(sparse).ShouldNotContain("Sa 19.12.");
        PlanBoardAssert.Grid(sparse, "r117-plantafel-woche-duenn", "Kolonne", ["Mo", "14.12."]);

        var persons = await PdfAsync(office, "/api/v1/planning/print.pdf?mode=week&from=2026-12-07&rows=people", "r117-plantafel-personen");
        var personText = PdfText.Of(persons);
        // Das Büro hat „Abwesenheitsgründe sehen“ nicht: Abwesenheiten erscheinen nur neutral.
        personText.ShouldContain("Abwesend");
        personText.ShouldNotContain("Urlaub");
        personText.ShouldNotContain("Berufsschule");
        personText.ShouldContain("Tanne, Nina");
        PlanBoardAssert.Grid(persons, "r117-plantafel-personen", "Mitarbeiter", ["Mo", "07.12."]);

        var twoWeeks = await PdfAsync(office, "/api/v1/planning/work-plan.pdf?from=2026-12-07&days=14", "r117-arbeitsplan-zwei-wochen");
        using (var document = PdfDocument.Open(twoWeeks))
        {
            document.NumberOfPages.ShouldBeGreaterThan(1);
        }

        // MigraDoc setzt Wörter einzeln; der schmale Wortabstand im kräftigen Schnitt lässt PdfPig Wörter zusammenziehen.
        System.Text.RegularExpressions.Regex.Replace(PdfText.Of(twoWeeks), @"\s+", string.Empty).ShouldContain("KW51:");
        PlanBoardAssert.Grid(twoWeeks, "r117-arbeitsplan-zwei-wochen", "Kolonne", []);

        var day = await PdfAsync(office, "/api/v1/planning/print.pdf?mode=day&from=2026-12-09&rows=crews", "r117-tageseinteilung");
        // Tageseinteilung als Formular: genau fünf Spalten, eine Zeile je Einsatz.
        var dayText = PdfText.Of(day);
        foreach (var expected in new[] { "Tageseinteilung", "Mittwoch, 09.12.2026", "Bauvorhaben", "Adresse", "Zeit", "Personen", "Was wird gemacht" })
        {
            dayText.ShouldContain(expected);
        }

        dayText.ShouldNotContain("Legende");

        // Wochenplan als Zeitstrahl: je Tag eine Seite (A4 hoch), dreistellige Seitenzahlen; ungültige Tage und Stunden werden abgewiesen.
        var timeline = await PdfAsync(office, "/api/v1/planning/timeline.pdf?from=2026-12-09&days=5&group=crews", "r137-wochenplan-api");
        using (var document = PdfDocument.Open(timeline))
        {
            // Viele Personen: ein Tag darf auf eine Folgeseite laufen (der Tabellenkopf wiederholt sich).
            document.NumberOfPages.ShouldBeGreaterThanOrEqualTo(5);
            document.GetPage(1).Height.ShouldBeGreaterThan(document.GetPage(1).Width);
            var first = string.Join(' ', document.GetPage(1).GetWords().Select(w => w.Text));
            first.ShouldContain("Wochenplan");
            first.ShouldContain($"Seite 001 von {document.NumberOfPages:000}");
            first.ShouldContain("Gesamtbetrieb");
            first.ShouldContain("Mo 07.12.2026");
            string.Join(' ', document.GetPage(document.NumberOfPages).GetWords().Select(w => w.Text)).ShouldContain("Plan-Std./Woche");
        }

        using (var invalid = await office.GetAsync(new Uri("/api/v1/planning/timeline.pdf?days=3", UriKind.Relative), Ct))
        {
            invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var hours = await office.GetAsync(new Uri("/api/v1/planning/timeline.pdf?hours=10-12", UriKind.Relative), Ct))
        {
            hours.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        var a3 = await PdfAsync(office, "/api/v1/planning/print.pdf?mode=week&from=2026-12-07&rows=crews&format=a3", "r117-plantafel-a3");
        using (var document = PdfDocument.Open(a3))
        {
            document.GetPage(1).Width.ShouldBe(1190.55, 1.0);
        }

        PlanBoardAssert.Grid(a3, "r117-plantafel-a3", "Kolonne", ["Mo", "07.12."]);
    }
}
