using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Sync;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Web-Bautagebuch: Büro und Bauleitung ergänzen fremde Tagesberichte (Personal, Leistungen, Behinderungen) und vermerken sie als geprüft;
/// der Bericht zeigt beides. Tagesbericht-Einstellungen in den Stammdaten erreichen über das Formular-Schema die Apps.
/// </summary>
public sealed class DiaryOfficeTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] Phrases = ["Estrich eingebracht", "Fugen geschnitten"];
    private static readonly string[] WebSections = ["staff", "hindrances"];
    private static readonly string[] RawPhrases = [" Estrich eingebracht ", "Fugen geschnitten", ""];
    private static readonly string[] DuplicatePhrases = ["Folie", "folie"];

    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static SyncOperationResult Single(PushResponse response) => response.Results.ShouldHaveSingleItem();

    [Fact]
    public async Task Office_CompletesAndReviewsForeignEntry_ReportShowsIt()
    {
        using var site = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var bauakte = Guid.CreateVersion7();
        Single(await site.PushAsync(SyncClient.Op("bauakte.create", bauakte, new { title = "EFH Sonnenhang" }))).Status.ShouldBe(SyncOperationStatus.Applied);
        var entry = Guid.CreateVersion7();
        Single(await site.PushAsync(SyncClient.Op("diary.create", entry, new { bauakteId = bauakte, day = "2026-12-14", text = "Estrich im EG eingebracht." })))
            .Status.ShouldBe(SyncOperationStatus.Applied);

        // Baustelle darf nicht als geprüft vermerken.
        var siteReview = Single(await site.PushAsync(SyncClient.Op("diary.update", entry, new { changes = new { reviewed = true }, @base = new { } })));
        siteReview.Status.ShouldBe(SyncOperationStatus.Rejected);

        var completed = Single(await office.PushAsync(SyncClient.Op("diary.update", entry, new
        {
            changes = new
            {
                staff = new[] { new { name = "Max Huber", hours = 8.5 }, new { name = "Aushilfe Fremdfirma", hours = 4.0 } },
                work = new[] { new { room = "Wohnen EG", areaSquareMeters = 42.5, thicknessMm = 65 } },
                hindrances = "Zufahrt bis 9 Uhr gesperrt.", instructions = "Bauherr wünscht Fugen im Flur.",
            },
            @base = new { },
        })));
        completed.Status.ShouldBe(SyncOperationStatus.Applied, completed.Message);

        var item = (await office.GetFromJsonAsync<List<DiaryEntryDto>>($"/api/v1/bauakten/{bauakte}/diary", TestJson.Options, Ct))!.ShouldHaveSingleItem();
        item.Text.ShouldBe("Estrich im EG eingebracht.");
        item.Staff!.Sum(s => s.Hours).ShouldBe(12.5m);
        item.EditedByUserId.ShouldNotBeNull();
        item.EditedByUserId.ShouldNotBe(item.AuthorUserId);
        item.ReviewedAt.ShouldBeNull();

        var reviewed = Single(await office.PushAsync(SyncClient.Op("diary.update", entry, new { changes = new { reviewed = true }, @base = new { } })));
        reviewed.Status.ShouldBe(SyncOperationStatus.Applied);
        item = (await office.GetFromJsonAsync<List<DiaryEntryDto>>($"/api/v1/bauakten/{bauakte}/diary", TestJson.Options, Ct))!.Single();
        item.ReviewedAt.ShouldNotBeNull();
        item.ReviewedByUserId.ShouldBe(item.EditedByUserId);

        // Der Verfasser ändert weiter; Löschen bleibt dem Verfasser vorbehalten.
        Single(await site.PushAsync(SyncClient.Op("diary.update", entry, new { changes = new { remarks = "Nachtrag" }, @base = new { } })))
            .Status.ShouldBe(SyncOperationStatus.Applied);
        Single(await office.PushAsync(SyncClient.Op("diary.delete", entry, new { }))).Code.ShouldBe("NOT_AUTHOR");

        using var report = await office.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/diary/report.pdf?from=2026-12-14&to=2026-12-14", UriKind.Relative), Ct);
        report.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = PdfText.Of(await report.Content.ReadAsByteArrayAsync(Ct), "bautagebuch-buero");
        text.ShouldContain("Ergänzt von");
        text.ShouldContain("Geprüft");
        text.ShouldContain("Aushilfe Fremdfirma");
        text.ShouldContain("Wohnen EG");
        text.ShouldContain("Zufahrt bis 9 Uhr gesperrt.");
        text.ShouldContain("Bauherr wünscht Fugen im Flur.");
    }

    [Fact]
    public async Task DailyReport_DefaultsToTodaysForm_IsSavedAndReachesTheSchema()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        using var site = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);

        var initial = await site.GetFromJsonAsync<DailyReportConfig>("/api/v1/forms/bautagebuch/daily-report", TestJson.Options, Ct);
        initial!.IsDefault.ShouldBeTrue();
        initial.Fields.Where(f => f.Visible).Select(f => f.Key).ShouldBe(["text", "media", "openTasks", "remarks"]);
        initial.Fields.Single(f => f.Key == "weather").Visible.ShouldBeFalse();
        initial.Phrases.ShouldContain("Folie verlegt");
        var before = await site.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct);
        before!.DailyReport!.IsDefault.ShouldBeTrue();

        // Baustelle darf nicht einstellen.
        (await site.PutAsJsonAsync("/api/v1/forms/bautagebuch/daily-report", new { phrases = Phrases }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var saved = await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/daily-report", new
        {
            fields = new object[]
            {
                new { key = "text", visible = false, required = false, label = "Was ist heute passiert?", placeholder = "Kurz und knapp" },
                new { key = "staff", visible = true, required = true, label = "Wer war da?" },
                new { key = "remarks", visible = false, required = true, label = "Sonstige Anmerkungen" },
            },
            phrases = RawPhrases,
            webSections = WebSections,
        }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var config = (await saved.Content.ReadFromJsonAsync<DailyReportConfig>(TestJson.Options, Ct))!;
        config.IsDefault.ShouldBeFalse();
        var text = config.Fields.Single(f => f.Key == "text");
        (text.Visible, text.Required, text.Label, text.Placeholder).ShouldBe((true, true, "Was ist heute passiert?", "Kurz und knapp"));
        config.Fields.Single(f => f.Key == "staff").ShouldBe(new DailyReportField("staff", true, true, "Wer war da?"));
        config.Fields.Single(f => f.Key == "remarks").Required.ShouldBeFalse();
        config.Fields.Single(f => f.Key == "openTasks").Visible.ShouldBeTrue();
        config.Phrases.ShouldBe(Phrases);
        config.WebSections.ShouldBe(WebSections);

        var schema = await site.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bautagebuch", TestJson.Options, Ct);
        schema!.Version.ShouldBeGreaterThan(before.Version);
        schema.DailyReport!.Phrases.ShouldBe(Phrases);
        (await site.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct))!.DailyReport.ShouldBeNull();

        var invalid = await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/daily-report", new { phrases = DuplicatePhrases }, Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/daily-report", new { fields = new[] { new { key = "unbekannt", visible = true, required = false, label = "x" } } }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        using var reset = await admin.PutAsJsonAsync("/api/v1/forms/bautagebuch/daily-report", new { }, Ct);
        (await reset.Content.ReadFromJsonAsync<DailyReportConfig>(TestJson.Options, Ct))!.IsDefault.ShouldBeTrue();
    }
}
