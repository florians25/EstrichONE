using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Audit;
using EstrichOne.Api.Modules.Lexware;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Lexware;

/// <summary>
/// Materialabgleich mit Lexware Office: Grundeinstellung (aus, alle 2 Stunden, sofort bei Änderungen), Zuordnung der Felder,
/// Konfliktregel, Übernahme mit Vorschau ohne Dubletten, Anlegen in Lexware Office, nie löschen, „Jetzt abgleichen“ (höchstens
/// einer zugleich), lokale Artikelliste und das Recht „Material mit Lexware abgleichen“.
/// </summary>
public sealed class LexwareMaterialSyncTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Settings = "/api/v1/settings/integrations/lexware";
    private const string Status = Settings + "/material-sync";
    private const string Materials = "/api/v1/lexware/materials";

    private readonly FakeLexware _lexware = new();
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;
    private int _logins;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:Lexware:MinRequestInterval"] = "00:00:00", ["EstrichOne:Lexware:RetryDelay"] = "00:00:00.020",
            ["EstrichOne:Lexware:BackgroundChangeSync"] = "false",
        }, services => services.AddHttpClient(LexwareClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _lexware));
        // Feste Tageszeit außerhalb des nächtlichen Kundenabgleichs (läuft im Hintergrunddienst mit, unabhängig von „Aus“).
        _factory.Clock.AdvanceToUtc(new TimeOnly(11, 0));
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        await SendAsync<JsonObject>(HttpMethod.Put, "/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["lexware"] = true } });
        await SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { apiKey = FakeLexware.Key, customerSync = "off" });
    }

    public async ValueTask DisposeAsync()
    {
        _lexware.HoldArticleList?.TrySetResult();
        _admin.Dispose();
        await _factory.DisposeAsync();
        _lexware.Dispose();
    }

    private Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK) =>
        SendAsync<T>(_admin, method, path, body, expected);

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestJson.Options) };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
        return expected == HttpStatusCode.NoContent ? default! : (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private async Task<T> DbAsync<T>(Func<EstrichOneDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>());
    }

    private Task<LexwareSettingsResponse> ConfigureAsync(string materialSync, bool? createInLexware = null) =>
        SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { materialSync, materialCreateInLexware = createInLexware });

    private Task<LexwareChangeSyncRun?> TickAsync() => _factory.Services.GetRequiredService<LexwareChangeSyncJob>().RunOnceAsync(Ct);

    private async Task<LexwareMaterialSyncResult> SyncAsync() =>
        (await _factory.Services.GetRequiredService<LexwareMaterialSyncRunner>().RunAsync(true, true, null, Ct)).ShouldNotBeNull();

    private async Task AdvanceAsync(TimeSpan by)
    {
        _factory.Clock.Advance(by);
        _admin.Dispose();
        _admin = await _factory.CreateClientAsAsync("admin" + ++_logins, StandardRoles.AdministratorId);
    }

    private int ArticleCalls => _lexware.Calls.Count(c => c.Path.StartsWith("/v1/articles", StringComparison.Ordinal));

    private async Task<MaterialResponse> SaveMaterialAsync(Guid id, string name, string unit = "Sack", decimal? salesPrice = null,
        decimal taxRate = 19m, string? description = null, decimal? price = null)
    {
        return await SendAsync<MaterialResponse>(HttpMethod.Put, $"/api/v1/materials/{id}", new
        {
            id, name, category = "screed", unit, price, sales = new { description, salesPrice, taxRate },
        });
    }

    private async Task<MaterialResponse> MaterialAsync(Guid id) =>
        (await SendAsync<List<MaterialResponse>>(HttpMethod.Get, "/api/v1/materials")).Single(m => m.Id == id);

    private async Task<(Guid Material, string Article)> LinkedPairAsync()
    {
        var article = _lexware.AddArticle("Zementestrich CT-C25 Sackware", "PRODUCT", "M-100", 7.90m, 19m, "Sack");
        var material = Guid.CreateVersion7();
        await SaveMaterialAsync(material, "Zementestrich CT-C25 Sackware", "Sack", 7.90m, price: 4.10m);
        (await SendAsync<LexwareMaterialState>(HttpMethod.Post, $"{Materials}/{material}/link", new { lexwareArticleId = article })).State.ShouldBe("synced");
        return (material, article);
    }

    private decimal NetPrice(string article) => _lexware.Articles[article]["price"]!["netPrice"]!.GetValue<decimal>();

    [Fact]
    public async Task Settings_DefaultOff_StoreModeAndCreateSwitch()
    {
        var initial = await SendAsync<LexwareSettingsResponse>(HttpMethod.Get, Settings);
        (initial.MaterialSync, initial.MaterialCreateInLexware).ShouldBe((LexwareMaterialSync.Off, false));
        initial.MaterialSyncStatus!.NextAt.ShouldBeNull();

        var saved = await ConfigureAsync("interval", createInLexware: true);
        (saved.MaterialSync, saved.MaterialCreateInLexware).ShouldBe((LexwareMaterialSync.Interval, true));
        var status = await SendAsync<LexwareMaterialSyncStatus>(HttpMethod.Get, Status);
        (status.Mode, status.CreateInLexware, status.Running, status.LastAt).ShouldBe((LexwareMaterialSync.Interval, true, false, null));
        status.NextAt.ShouldNotBeNull();

        (await SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { autoAssign = true })).MaterialSync.ShouldBe(LexwareMaterialSync.Interval);
        await SendAsync<JsonObject>(HttpMethod.Put, Settings, new { materialSync = "sometimes" }, HttpStatusCode.BadRequest);
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().Where(e => e.Action == "lexware.settings_changed").ToListAsync(Ct)))
            .ShouldContain(e => e.Details != null && e.Details.Contains("materialSync", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Off_DoesNothingAutomatically_ButManualRunWorks()
    {
        var (material, article) = await LinkedPairAsync();
        await SaveMaterialAsync(material, "Zementestrich CT-C25 Sackware", "Sack", 8.40m);
        var calls = ArticleCalls;
        await TickAsync();
        ArticleCalls.ShouldBe(calls);
        NetPrice(article).ShouldBe(7.90m);

        var result = await SyncAsync();
        (result.Active, result.Updated).ShouldBe((true, 1));
        NetPrice(article).ShouldBe(8.40m);
        (await SendAsync<LexwareMaterialSyncStatus>(HttpMethod.Get, Status)).LastResult.ShouldBe("1 Artikel aktualisiert");
    }

    [Fact]
    public async Task Interval_RunsEveryTwoHours_AndNotInBetween()
    {
        await ConfigureAsync("interval");
        var (material, article) = await LinkedPairAsync();
        await TickAsync();
        (await SendAsync<LexwareMaterialSyncStatus>(HttpMethod.Get, Status)).LastAt.ShouldNotBeNull();

        await SaveMaterialAsync(material, "Zementestrich CT-C25 Sackware", "Sack", 8.40m);
        await AdvanceAsync(TimeSpan.FromMinutes(90));
        await TickAsync();
        NetPrice(article).ShouldBe(7.90m);

        await AdvanceAsync(TimeSpan.FromMinutes(31));
        await TickAsync();
        NetPrice(article).ShouldBe(8.40m);
    }

    [Fact]
    public async Task Immediate_PushesSavedMaterial_WithoutLoadingTheList()
    {
        await ConfigureAsync("immediate");
        var (material, article) = await LinkedPairAsync();
        await TickAsync(); // erster vollständiger Lauf

        var wake = _factory.Services.GetRequiredService<LexwareWake>();
        while (await wake.WaitAsync(TimeSpan.Zero, Ct))
        {
            // vorherige Signale verbrauchen
        }

        await AdvanceAsync(TimeSpan.FromMinutes(1));
        await SaveMaterialAsync(material, "Zementestrich CT-C25 Sackware 25 kg", "Sack", 7.90m, description: "25 kg Sack");
        (await wake.WaitAsync(TimeSpan.Zero, Ct)).ShouldBeTrue(); // Speichern weckt den Abgleich
        var lists = _lexware.Calls.Count(c => c.Method == "GET" && c.Path == "/v1/articles");
        await TickAsync();
        _lexware.Calls.Count(c => c.Method == "GET" && c.Path == "/v1/articles").ShouldBe(lists);
        _lexware.Articles[article]["title"]!.GetValue<string>().ShouldBe("Zementestrich CT-C25 Sackware 25 kg");
        _lexware.Articles[article]["description"]!.GetValue<string>().ShouldBe("25 kg Sack");
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(e => e.Action == "lexware.material_synced", Ct))).ShouldBeGreaterThan(0);

        // Änderungen in Lexware Office holt der nächste vollständige Lauf.
        _lexware.EditArticle(article, a => a["price"]!["netPrice"] = 9.20m);
        await AdvanceAsync(TimeSpan.FromMinutes(16));
        await TickAsync();
        (await MaterialAsync(material)).SalesPrice.ShouldBe(9.20m);
    }

    [Fact]
    public async Task ConflictRule_BothChanged_StaysOpen_AndResolveDecides()
    {
        var (material, article) = await LinkedPairAsync();
        await SaveMaterialAsync(material, "Zementestrich CT-C25 Sackware", "Sack", 8.40m, description: "neu in EstrichONE", price: 4.10m);
        _lexware.EditArticle(article, a =>
        {
            a["price"]!["netPrice"] = 8.10m;
            a["unitName"] = "Stk";
        });

        await SyncAsync();
        NetPrice(article).ShouldBe(8.10m);
        _lexware.Articles[article]["description"]!.GetValue<string>().ShouldBe("neu in EstrichONE"); // nur hier geändert
        var mine = await MaterialAsync(material);
        (mine.SalesPrice, mine.Unit).ShouldBe((8.40m, "Stk")); // Einheit nur dort geändert
        mine.Price.ShouldBe(4.10m); // Einkaufspreis bleibt unberührt
        var state = await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{material}");
        state.State.ShouldBe("deviations");
        state.Deviations.ShouldHaveSingleItem().Field.ShouldBe("netPrice");

        var resolved = await SendAsync<LexwareMaterialState>(HttpMethod.Post, $"{Materials}/{material}/resolve",
            new { fields = new Dictionary<string, string> { ["netPrice"] = "estrichOne" } });
        resolved.State.ShouldBe("synced");
        NetPrice(article).ShouldBe(8.40m);
        await SendAsync<JsonObject>(HttpMethod.Post, $"{Materials}/{material}/resolve", new { source = "beide" });
    }

    [Fact]
    public async Task Preview_ShowsNewDuplicateAndLinked_ImportCreatesAndLinks_Idempotent()
    {
        var (_, linkedArticle) = await LinkedPairAsync();
        var fresh = _lexware.AddArticle("Randdämmstreifen 8 mm", "PRODUCT", "RD-8", 0.85m, 19m, "m", description: "Rolle 50 m");
        var byName = _lexware.AddArticle("Fließestrich CA-C30", "PRODUCT", null, 12m, 19m, "t");
        _lexware.AddArticle("Estrich verlegen", "SERVICE", "L-1", 18m, 19m, "m²");
        _lexware.AddArticle("Alter Artikel", "PRODUCT", "OLD", 1m, 19m, "Stk", archived: true);
        var existing = Guid.CreateVersion7();
        var existingNumber = (await SaveMaterialAsync(existing, "Fließestrich CA C30", "t")).Number;

        var preview = await SendAsync<LexwareMaterialPreview>(HttpMethod.Get, $"{Materials}/import/preview?refresh=true");
        (preview.Total, preview.New, preview.Linked, preview.Duplicates, preview.Services).ShouldBe((3, 1, 1, 1, 1));
        preview.Items.Single(i => i.Article.Id == linkedArticle).State.ShouldBe("linked");
        var duplicate = preview.Items.Single(i => i.Article.Id == byName);
        (duplicate.State, duplicate.Match!.MaterialId).ShouldBe(("duplicate", existing));
        duplicate.Match.Reasons.ShouldBe(["gleiche Bezeichnung"]);

        // „Alle übernehmen“: create für alle; die Dublette bleibt stehen.
        var import = await SendAsync<LexwareMaterialImportResult>(HttpMethod.Post, $"{Materials}/import", new
        {
            items = preview.Items.Where(i => i.State != "linked").Select(i => new { lexwareArticleId = i.Article.Id, action = "create" }),
        });
        (import.Created, import.Linked, import.Skipped).ShouldBe((1, 0, 1));
        var created = (await SendAsync<List<MaterialResponse>>(HttpMethod.Get, "/api/v1/materials")).Single(m => m.Name == "Randdämmstreifen 8 mm");
        (created.Unit, created.SalesPrice, created.Description, created.Price).ShouldBe(("m", 0.85m, "Rolle 50 m", null));
        created.Number.ShouldNotBeNullOrEmpty();
        created.Number.ShouldNotBe("RD-8"); // Materialnummer immer aus dem Nummernkreis
        created.ArticleNumber.ShouldBe("RD-8"); // Artikelnummer aus Lexware Office

        // Nochmals übernehmen legt nichts doppelt an; die Dublette wird verknüpft.
        var again = await SendAsync<LexwareMaterialImportResult>(HttpMethod.Post, $"{Materials}/import", new
        {
            items = new object[]
            {
                new { lexwareArticleId = fresh, action = "createAnyway" },
                new { lexwareArticleId = byName, action = "link", materialId = existing },
            },
        });
        (again.Created, again.Linked, again.Skipped).ShouldBe((0, 1, 1));
        again.Issues.ShouldHaveSingleItem().Reason.ShouldBe("bereits verknüpft");

        // Verknüpfen füllt leere Felder: Verkaufspreis aus Lexware Office, Materialnummer nach Lexware Office.
        await SyncAsync();
        (await MaterialAsync(existing)).SalesPrice.ShouldBe(12m);
        _lexware.Articles[byName]["articleNumber"]!.GetValue<string>().ShouldBe(existingNumber);
        var state = await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{existing}");
        (state.State, state.Origin).ShouldBe(("deviations", "linked")); // Bezeichnung unterscheidet sich: Entscheidung
        state.Deviations.ShouldHaveSingleItem().Field.ShouldBe("title");

        var states = await SendAsync<List<LexwareMaterialState>>(HttpMethod.Get, $"{Materials}/states");
        states.Count.ShouldBe(3);
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(e => e.Action == "lexware.materials_imported", Ct))).ShouldBe(2);
    }

    [Fact]
    public async Task NeverDeletes_AndArchivedOrMissingIsShown()
    {
        var (material, article) = await LinkedPairAsync();
        _lexware.EditArticle(article, a => a["archived"] = true);
        await SyncAsync();
        (await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{material}")).State.ShouldBe("archived");
        (await MaterialAsync(material)).IsActive.ShouldBeTrue();

        _lexware.Articles.TryRemove(article, out _);
        await SyncAsync();
        (await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{material}")).State.ShouldBe("missing");
        (await MaterialAsync(material)).Name.ShouldBe("Zementestrich CT-C25 Sackware");

        await SendAsync<object>(HttpMethod.Delete, $"{Materials}/{material}/link", expected: HttpStatusCode.NoContent);
        (await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{material}")).State.ShouldBe("none");
        _lexware.Calls.ShouldNotContain(c => c.Method == "DELETE");
    }

    [Fact]
    public async Task ArticleNumber_SyncsBothWays_MaterialNumberStaysFromNumberRange()
    {
        var (material, article) = await LinkedPairAsync();
        var number = (await MaterialAsync(material)).Number;
        await SyncAsync();
        // Die Artikelnummer aus Lexware Office steht im Materialstamm als Artikelnummer; die Materialnummer bleibt.
        (await MaterialAsync(material)).ArticleNumber.ShouldBe("M-100");
        (await MaterialAsync(material)).Number.ShouldBe(number);

        _lexware.EditArticle(article, a => a["articleNumber"] = "Z-9");
        await SyncAsync();
        (await MaterialAsync(material)).ArticleNumber.ShouldBe("Z-9");
        (await MaterialAsync(material)).Number.ShouldBe(number);
        (await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{material}")).State.ShouldBe("synced");

        // Änderung in EstrichONE geht nach Lexware Office.
        await SendAsync<MaterialResponse>(HttpMethod.Put, $"/api/v1/materials/{material}", new
        {
            id = material, name = "Zementestrich CT-C25 Sackware", articleNumber = "Z-10", category = "screed", unit = "Sack", price = 4.10m,
            sales = new { salesPrice = 7.90m, taxRate = 19m },
        });
        await SyncAsync();
        _lexware.Articles[article]["articleNumber"]!.GetValue<string>().ShouldBe("Z-10");

        // Auf beiden Seiten leer: Die Materialnummer wird eingetragen.
        _lexware.EditArticle(article, a => a["articleNumber"] = null);
        await SyncAsync();
        _lexware.Articles[article]["articleNumber"]!.GetValue<string>().ShouldBe(number);
        (await MaterialAsync(material)).ArticleNumber.ShouldBe(number);
    }

    [Fact]
    public async Task Description_KeepsLineBreaks_FromHtmlAndCrLf()
    {
        var article = _lexware.AddArticle("Dämmplatte EPS 040", "PRODUCT", "D-40", 9.50m, 19m, "m²",
            description: "Format 100 x 50 cm\r\nStärke 40 mm<br/>WLG 040\r\n\r\n\r\nNur trocken lagern  ");
        var preview = await SendAsync<LexwareMaterialPreview>(HttpMethod.Get, $"{Materials}/import/preview?refresh=true");
        preview.Items.ShouldContain(i => i.Article.Id == article);
        var import = await SendAsync<LexwareMaterialImportResult>(HttpMethod.Post, $"{Materials}/import", new
        {
            items = new[] { new { lexwareArticleId = article, action = "create" } },
        });
        import.Created.ShouldBe(1);
        var created = (await SendAsync<List<MaterialResponse>>(HttpMethod.Get, "/api/v1/materials")).Single(m => m.Name == "Dämmplatte EPS 040");
        created.Description.ShouldBe("Format 100 x 50 cm\nStärke 40 mm\nWLG 040\n\nNur trocken lagern");
        created.ArticleNumber.ShouldBe("D-40");

        // Gleicher Text mit anderen Zeilenenden gilt als gleich: keine Abweichung, nichts wird geschrieben.
        _lexware.EditArticle(article, a => a["description"] = "Format 100 x 50 cm\nStärke 40 mm\nWLG 040\n\nNur trocken lagern");
        var calls = _lexware.Calls.Count(c => c.Method == "PUT");
        await SyncAsync();
        _lexware.Calls.Count(c => c.Method == "PUT").ShouldBe(calls);
        (await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{created.Id}")).State.ShouldBe("synced");

        // Mehrzeilige Änderung in Lexware Office kommt mit Zeilenumbrüchen an.
        _lexware.EditArticle(article, a => a["description"] = "Zeile eins\nZeile zwei");
        await SyncAsync();
        (await MaterialAsync(created.Id)).Description.ShouldBe("Zeile eins\nZeile zwei");

        // Und umgekehrt: Zeilenumbrüche aus EstrichONE gehen unverändert nach Lexware Office.
        await SendAsync<MaterialResponse>(HttpMethod.Put, $"/api/v1/materials/{created.Id}", new
        {
            id = created.Id, name = "Dämmplatte EPS 040", articleNumber = "D-40", category = "other", unit = "m²",
            sales = new { description = "Zeile eins\nZeile zwei\nZeile drei", salesPrice = 9.50m, taxRate = 19m },
        });
        await SyncAsync();
        _lexware.Articles[article]["description"]!.GetValue<string>().ShouldBe("Zeile eins\nZeile zwei\nZeile drei");
    }

    [Fact]
    public async Task CreateInLexware_OnlyNewMaterialsAfterSwitch_DuplicatesWait()
    {
        var old = Guid.CreateVersion7();
        await SaveMaterialAsync(old, "Bestandsmaterial", "Stk", 3m);
        await AdvanceAsync(TimeSpan.FromMinutes(1));
        await ConfigureAsync("interval", createInLexware: true);
        await AdvanceAsync(TimeSpan.FromMinutes(1));
        var fresh = Guid.CreateVersion7();
        var freshNumber = (await SaveMaterialAsync(fresh, "Trittschalldämmung 30 mm", "m²", 4.60m, 7m)).Number;
        _lexware.AddArticle("Haftbrücke", "PRODUCT", "HB-1", 5m);
        var twin = Guid.CreateVersion7();
        await SaveMaterialAsync(twin, "Haftbrücke", "Eimer", 5m);

        var result = await SyncAsync();
        (result.CreatedInLexware, result.Duplicates).ShouldBe((1, 1));
        var created = _lexware.Articles.Values.Single(a => a["title"]!.GetValue<string>() == "Trittschalldämmung 30 mm");
        (created["type"]!.GetValue<string>(), created["articleNumber"]!.GetValue<string>(), created["unitName"]!.GetValue<string>())
            .ShouldBe(("PRODUCT", freshNumber, "m²"));
        (created["price"]!["netPrice"]!.GetValue<decimal>(), created["price"]!["taxRate"]!.GetValue<decimal>()).ShouldBe((4.60m, 7m));
        _lexware.Articles.Values.ShouldNotContain(a => a["title"]!.GetValue<string>() == "Bestandsmaterial");
        (await SendAsync<LexwareMaterialState>(HttpMethod.Get, $"{Materials}/{fresh}")).Origin.ShouldBe("created");

        // Einzeln: bei Treffer 409 mit Kandidaten, „trotzdem anlegen“ legt an.
        using (var response = await _admin.PostAsJsonAsync($"{Materials}/{twin}/create", new { }, TestJson.Options, Ct))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            var problem = (await response.Content.ReadFromJsonAsync<JsonObject>(TestJson.Options, Ct))!;
            problem["code"]!.GetValue<string>().ShouldBe("LEXWARE_ARTICLE_EXISTS");
            problem["candidates"]!.AsArray().Count.ShouldBe(1);
        }

        (await SendAsync<LexwareMaterialState>(HttpMethod.Post, $"{Materials}/{twin}/create", new { createAnyway = true })).State.ShouldBe("synced");
        await SendAsync<JsonObject>(HttpMethod.Post, $"{Materials}/{twin}/create", new { createAnyway = true }, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task LinkRejectsServices()
    {
        var service = _lexware.AddArticle("Estrich verlegen", "SERVICE", "L-1", 18m);
        var material = Guid.CreateVersion7();
        await SaveMaterialAsync(material, "Estrich verlegen");
        await SendAsync<JsonObject>(HttpMethod.Post, $"{Materials}/{material}/link", new { lexwareArticleId = service }, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ArticleList_IsMirroredLocally_WhileSyncIsOn()
    {
        await ConfigureAsync("interval");
        _lexware.AddArticle("Randdämmstreifen 8 mm", "PRODUCT", "RD-8", 0.85m);
        await SyncAsync();
        var lists = _lexware.Calls.Count(c => c.Method == "GET" && c.Path == "/v1/articles");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // Neuer Dienst wie nach einem Neustart: liest die lokale Liste statt Lexware Office.
            var lexware = scope.ServiceProvider.GetRequiredService<LexwareService>();
            var (articles, _) = await lexware.ArticlesAsync(await lexware.SettingsAsync(Ct), false, Ct);
            articles.ShouldContain(a => a.Title == "Randdämmstreifen 8 mm");
        }

        _lexware.Calls.Count(c => c.Method == "GET" && c.Path == "/v1/articles").ShouldBe(lists);
        (await SendAsync<LexwareMaterialSyncStatus>(HttpMethod.Get, Status)).ArticlesCount.ShouldBe(1);
        (await DbAsync(db => db.Set<LexwareArticleMirror>().CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task RunNow_OnlyOneAtATime_InBackground()
    {
        var runner = _factory.Services.GetRequiredService<LexwareMaterialSyncRunner>();
        _lexware.AddArticle("Randdämmstreifen 8 mm", "PRODUCT", "RD-8", 0.85m);
        _lexware.HoldArticleList = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        (await SendAsync<LexwareMaterialSyncStatus>(HttpMethod.Post, Status + "/run", expected: HttpStatusCode.Accepted)).Running.ShouldBeTrue();
        for (var i = 0; i < 200 && !runner.Running; i++)
        {
            await Task.Delay(25, Ct);
        }

        await SendAsync<JsonObject>(HttpMethod.Post, Status + "/run", expected: HttpStatusCode.Conflict);
        (await runner.RunAsync(false, true, null, Ct)).ShouldBeNull();
        (await SendAsync<LexwareMaterialSyncStatus>(HttpMethod.Get, Status)).Running.ShouldBeTrue();

        _lexware.HoldArticleList.TrySetResult();
        for (var i = 0; i < 200 && runner.Running; i++)
        {
            await Task.Delay(25, Ct);
        }

        var status = await SendAsync<LexwareMaterialSyncStatus>(HttpMethod.Get, Status);
        (status.Running, status.LastResult).ShouldBe((false, "0 Artikel aktualisiert"));
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(e => e.Action == "lexware.materials_synced", Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Permission_IsRequired()
    {
        var (material, _) = await LinkedPairAsync();
        HttpClient Client(string name, params string[] permissions)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var role = Role.Create(Guid.CreateVersion7(), "Rolle " + name, "", isSystem: false, permissions);
            db.Add(role);
            db.SaveChanges();
            return _factory.CreateClientAsAsync(name, role.Id).GetAwaiter().GetResult();
        }

        using var without = Client("ohne", "materials.read", "materials.manage", "lexware.contacts");
        (await without.GetAsync(new Uri($"{Materials}/import/preview", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await without.DeleteAsync(new Uri($"{Materials}/{material}/link", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await without.GetAsync(new Uri($"{Materials}/{material}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var with = Client("mit", "materials.read", "materials.manage", "lexware.articles");
        (await with.GetAsync(new Uri($"{Materials}/import/preview", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await with.GetAsync(new Uri(Status, UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Migration_GrantsRightToOfficeRoles()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var office = Role.Create(Guid.CreateVersion7(), "Büro alt", "", false, ["materials.read", "materials.manage", "lexware.contacts"]);
        var store = Role.Create(Guid.CreateVersion7(), "Lager", "", false, ["materials.read", "materials.manage"]);
        db.AddRange(office, store);
        await db.SaveChangesAsync(Ct);
        await db.Database.ExecuteSqlRawAsync(Infrastructure.Persistence.Migrations.LexwareMaterialSync.GrantSql, Ct);
        await db.Database.ExecuteSqlRawAsync(Infrastructure.Persistence.Migrations.LexwareMaterialSync.GrantSql, Ct);

        async Task<List<string>> Of(Guid id) => await db.Set<RoleGrant>().AsNoTracking().Where(g => g.RoleId == id).Select(g => g.Permission).ToListAsync(Ct);
        (await Of(office.Id)).ShouldContain("lexware.articles");
        (await Of(store.Id)).ShouldNotContain("lexware.articles");
        (await Of(StandardRoles.OfficeId)).ShouldContain("lexware.articles");
    }
}
