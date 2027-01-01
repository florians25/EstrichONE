using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetVips;

namespace EstrichOne.Api.Tests.Bauakten;

/// <summary>
/// Wunschtermin und Baustellenbedingungen der Bauakte: Zugang zum Gebäude, Mischplatz mit Fotos, Anlieferung mit Sattelzug, Wasser und
/// Strom mit Ort, Restsand. Eingebaute Felder des Formulars „bauakte“, Werte in <c>project</c>, Übernahme in gespeicherte Formulare
/// (Migration) und Ausgabe im Bauakte-PDF.
/// </summary>
public sealed class SiteConditionsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private static object Conditions(object? photoIds = null, bool water = true) => new
    {
        floors = "KG, EG, Garage", desiredDate = "2027-03-15", buildingAccess = "Schlüssel beim Nachbarn", mixingSite = "Hofeinfahrt links",
        mixingSitePhotoIds = photoIds, semiTrailerAccess = false, semiTrailerNote = "Zufahrt nur bis 7,5 t", waterOnSite = water,
        waterOnSiteLocation = "Außenhahn Garage", powerOnSite = true, powerOnSiteLocation = "Baustromverteiler Einfahrt", residualSand = "bigPack",
    };

    private async Task<BauakteDetail> CreateAsync(object project, string title = "EFH Beispiel, Neubau")
    {
        using var response = await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title, project }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
    }

    [Fact]
    public async Task NewFields_AreStored_AndReturned_WithoutExecutionPeriod()
    {
        var created = await CreateAsync(Conditions());
        var p = created.Project.ShouldNotBeNull();
        p.DesiredDate.ShouldBe(new DateOnly(2027, 3, 15));
        p.BuildingAccess.ShouldBe("Schlüssel beim Nachbarn");
        p.MixingSite.ShouldBe("Hofeinfahrt links");
        p.SemiTrailerAccess.ShouldBe(false);
        p.SemiTrailerNote.ShouldBe("Zufahrt nur bis 7,5 t");
        p.WaterOnSiteLocation.ShouldBe("Außenhahn Garage");
        p.PowerOnSiteLocation.ShouldBe("Baustromverteiler Einfahrt");
        p.ResidualSand.ShouldBe("bigPack");
        p.Floors.ShouldBe("KG, EG, Garage");
        created.PlannedStart.ShouldBeNull();
        created.PlannedEnd.ShouldBeNull();
    }

    [Fact]
    public async Task LocationIsDropped_WhenWaterOrPowerIsNo_AndUnknownResidualSandIsRejected()
    {
        var created = await CreateAsync(Conditions(water: false));
        created.Project!.WaterOnSiteLocation.ShouldBeNull();
        created.Project.PowerOnSiteLocation.ShouldBe("Baustromverteiler Einfahrt");

        using var unknown = await _admin.PostAsJsonAsync("/api/v1/bauakten",
            new { id = Guid.CreateVersion7(), title = "Restsand unbekannt", project = new { residualSand = "silo" } }, Ct);
        unknown.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        using var many = await _admin.PostAsJsonAsync("/api/v1/bauakten", new
        {
            id = Guid.CreateVersion7(), title = "Zu viele Fotos",
            project = new { mixingSitePhotoIds = Enumerable.Range(0, 21).Select(_ => Guid.CreateVersion7()).ToArray() },
        }, Ct);
        many.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task FormSchema_OffersTheNewFields_InTheirGroups_AndAsKeyFields()
    {
        var schema = (await _admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct))!;
        var site = schema.Groups.Single(g => g.Key == "baustelle").Fields.Select(f => f.Key).ToList();
        site.ShouldBe(["buildingAccess", "mixingSite", "semiTrailerAccess", "semiTrailerNote", "waterOnSite", "waterOnSiteLocation", "powerOnSite",
            "powerOnSiteLocation", "residualSand"]);
        var project = schema.Groups.Single(g => g.Key == "bauvorhaben").Fields.Select(f => f.Key).ToList();
        project.IndexOf("desiredDate").ShouldBe(project.IndexOf("plannedStart") - 1);
        var fields = schema.Groups.SelectMany(g => g.Fields).ToDictionary(f => f.Key);
        fields["mixingSite"].Photos.ShouldBeTrue();
        fields["waterOnSiteLocation"].ShowIf.ShouldBe("waterOnSite");
        fields["powerOnSiteLocation"].ShowIf.ShouldBe("powerOnSite");
        schema.Lists!["residualSand"].Select(o => o.Label).ShouldBe(["Container", "BigPack", "Bleibt vor Ort"]);

        // Alle neuen Felder sind als Wichtigste Angaben wählbar.
        string[] chosen = ["desiredDate", "mixingSite", "semiTrailerAccess", "waterOnSiteLocation", "residualSand"];
        using var saved = await _admin.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields", new { keyFields = chosen }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        (await saved.Content.ReadFromJsonAsync<BauakteKeyFieldsResponse>(TestJson.Options, Ct))!.KeyFields.ShouldBe(chosen);
    }

    [Fact]
    public async Task FormDesigner_KeepsPhotosAndShowIf_OfBuiltinFields()
    {
        var schema = (await _admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct))!;
        // Der Designer schickt die Felder ohne Fotos und Bedingung zurück (ältere Web-Oberfläche): Der Server behält sie.
        var groups = schema.Groups.Select(g => new
        {
            g.Key, g.Label,
            fields = g.Fields.Select(f => new { f.Key, f.Label, f.Type, f.Required, f.Help, f.Badge, photos = false, showIf = (string?)null }),
        });
        using var response = await _admin.PutAsJsonAsync("/api/v1/forms/bauakte", new { groups }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var saved = (await response.Content.ReadFromJsonAsync<FormSchemaResponse>(TestJson.Options, Ct))!.Groups.SelectMany(g => g.Fields).ToDictionary(f => f.Key);
        saved["mixingSite"].Photos.ShouldBeTrue();
        saved["waterOnSiteLocation"].ShowIf.ShouldBe("waterOnSite");
    }

    [Fact]
    public void UpgradeFields_MatchTheBuiltinDefinitions()
    {
        foreach (var (key, json) in BauakteFormUpgrade.Fields.Concat(BauakteFormUpgrade.ProjectTypeFields).Concat(BauakteFormUpgrade.BaseLevelingFields))
        {
            var expected = JsonSerializer.SerializeToNode(BauakteFormFields.Builtin[key], FormSchemaEndpoints.Json);
            JsonNode.DeepEquals(JsonNode.Parse(json), expected).ShouldBeTrue($"{key}: {json} statt {expected!.ToJsonString()}");
        }

        BauakteFormUpgrade.Fields.Keys.Order().ShouldBe(BauakteFormFields.Builtin.Keys
            .Except(["projectType", "objectType", "floors", "totalArea", "priority", "plannedStart", "plannedEnd", "screedType", "baseLeveling", "construction", "nominalThicknessMm",
                "strengthClass", "underfloorHeating", "heatingType", "insulation", "insulationThicknessMm", "waterOnSite", "powerOnSite"]).Order());
    }

    /// <summary>Wie in der Migration (ohne Platzhalter): Die Feld-Definitionen enthalten geschweifte Klammern.</summary>
    private static readonly string Upgrade = BauakteFormUpgrade.Sql.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);

    [Fact]
    public async Task Upgrade_AddsTheFieldsNextToTheirNeighbours_KeepsCustomOrder_AndIsRepeatable()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        // Gespeichertes Formular wie vor der Umstellung: eigene Reihenfolge, Strom vor Wasser, eigenes Feld dazwischen.
        const string Old = """
            [{"key":"bauvorhaben","label":"Bauvorhaben","fields":[
              {"key":"objectType","label":"Objektart","type":"select","path":"project.objectType","list":"objectType","builtin":true},
              {"key":"plannedStart","label":"Ausführung von","type":"date","path":"plannedStart","builtin":true},
              {"key":"plannedEnd","label":"Ausführung bis","type":"date","path":"plannedEnd","builtin":true}]},
             {"key":"vorort","label":"Vor Ort","fields":[
              {"key":"powerOnSite","label":"Strom","type":"boolean","path":"project.powerOnSite","builtin":true},
              {"key":"kran","label":"Kran","type":"boolean","path":"project.custom.kran"},
              {"key":"waterOnSite","label":"Wasser","type":"boolean","path":"project.waterOnSite","builtin":true}]}]
            """;
        await db.Database.ExecuteSqlRawAsync("UPDATE form_schemas SET definition = {0}::jsonb, version = 1 WHERE key = 'bauakte'", [Old], Ct);

        await db.Database.ExecuteSqlRawAsync(Upgrade, Ct);
        var (keys, version) = await ReadAsync();
        keys.ShouldBe(
        [
            "bauvorhaben:objectType", "bauvorhaben:desiredDate", "bauvorhaben:plannedStart", "bauvorhaben:plannedEnd",
            "vorort:powerOnSite", "vorort:powerOnSiteLocation", "vorort:residualSand", "vorort:kran", "vorort:buildingAccess", "vorort:mixingSite",
            "vorort:semiTrailerAccess", "vorort:semiTrailerNote", "vorort:waterOnSite", "vorort:waterOnSiteLocation",
        ]);
        version.ShouldBe(2);

        // Projektart steht vor der Objektart; ein zweiter Lauf ändert nichts.
        var projectType = BauakteFormUpgrade.ProjectTypeSql.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);
        await db.Database.ExecuteSqlRawAsync(projectType, Ct);
        await db.Database.ExecuteSqlRawAsync(projectType, Ct);
        (keys, version) = await ReadAsync();
        keys.Take(2).ShouldBe(["bauvorhaben:projectType", "bauvorhaben:objectType"]);
        version.ShouldBe(3);

        // Zweiter Lauf: nichts mehr zu tun.
        await db.Database.ExecuteSqlRawAsync(Upgrade, Ct);
        var again = await ReadAsync();
        again.Keys.ShouldBe(keys);
        again.Version.ShouldBe(3);

        // Ohne Nachbarn und Gruppen: neue Gruppe „Baustelle“.
        await db.Database.ExecuteSqlRawAsync("UPDATE form_schemas SET definition = {0}::jsonb WHERE key = 'bauakte'", ["""[{"key":"x","label":"X","fields":[]}]"""], Ct);
        await db.Database.ExecuteSqlRawAsync(Upgrade, Ct);
        (await ReadAsync()).Keys.ShouldBe(
        [
            "bauvorhaben:desiredDate", "baustelle:buildingAccess", "baustelle:mixingSite", "baustelle:semiTrailerAccess", "baustelle:semiTrailerNote",
            "baustelle:waterOnSiteLocation", "baustelle:powerOnSiteLocation", "baustelle:residualSand",
        ]);

        async Task<(List<string> Keys, long Version)> ReadAsync()
        {
            var schema = await db.Set<FormSchema>().AsNoTracking().SingleAsync(s => s.Key == "bauakte", Ct);
            return ([.. FormSchemaEndpoints.Groups(schema).SelectMany(g => g.Fields.Select(f => $"{g.Key}:{f.Key}"))], schema.Version);
        }
    }

    [Fact]
    public async Task BaseLeveling_IsAddedBelowTheScreedType_AndStandsNextToItInTheBauakte()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var upgrade = BauakteFormUpgrade.BaseLevelingSql.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);
        const string Old = """
            [{"key":"belag","label":"Belag","fields":[
              {"key":"screedType","label":"Estrichart","type":"select","path":"project.screedType","list":"screedType","builtin":true},
              {"key":"nominalThicknessMm","label":"Nenndicke","type":"integer","path":"project.nominalThicknessMm","builtin":true}]}]
            """;
        await db.Database.ExecuteSqlRawAsync("UPDATE form_schemas SET definition = {0}::jsonb, version = 1 WHERE key = 'bauakte'", [Old], Ct);
        await db.Database.ExecuteSqlRawAsync(upgrade, Ct);
        await db.Database.ExecuteSqlRawAsync(upgrade, Ct);
        var schema = await db.Set<FormSchema>().AsNoTracking().SingleAsync(s => s.Key == "bauakte", Ct);
        FormSchemaEndpoints.Groups(schema).SelectMany(g => g.Fields.Select(f => $"{g.Key}:{f.Key}"))
            .ShouldBe(["belag:screedType", "belag:baseLeveling", "belag:nominalThicknessMm"]);
        schema.Version.ShouldBe(2);

        // Estrichart und Ausgleich gelten zusammen; unbekannte Werte lehnt die Werteliste ab.
        foreach (var leveling in new[] { "eps075", "eps038", "cement" })
        {
            var created = await CreateAsync(new { screedType = "ct", baseLeveling = leveling }, $"EFH Ausgleich {leveling}");
            created.Project!.ScreedType.ShouldBe("ct");
            created.Project.BaseLeveling.ShouldBe(leveling);
        }

        using var rejected = await _admin.PostAsJsonAsync("/api/v1/bauakten",
            new { id = Guid.CreateVersion7(), title = "EFH", project = new { screedType = "ct", baseLeveling = "gibtEsNicht" } }, Ct);
        rejected.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Report_ShowsConditionsBlock_WithMixingSitePhotos_AndDesiredDateWithTheDates()
    {
        var created = await CreateAsync(Conditions(), "EFH Bedingungen");
        var photo = await UploadAsync(created.Id);
        using (var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{created.Id}")
               {
                   Content = JsonContent.Create(new { title = created.Title, status = created.Status.ToString(), project = Conditions(new[] { photo }) }),
               })
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{created.Version}\""));
            using var put = await _admin.SendAsync(request, Ct);
            put.StatusCode.ShouldBe(HttpStatusCode.OK, await put.Content.ReadAsStringAsync(Ct));
        }

        using var response = await _admin.GetAsync(new Uri($"/api/v1/bauakten/{created.Id}/report.pdf?parts=uebersicht", UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pdf = await response.Content.ReadAsByteArrayAsync(Ct);
        PdfText.Of(pdf, "bedingungen-bauakte");
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var text = PdfText.Flow(pdf);
        foreach (var value in new[]
                 {
                     "Baustellenbedingungen", "Zugang zum Gebäude Schlüssel beim Nachbarn", "Mischplatz Hofeinfahrt links",
                     "Anlieferung kein Sattelzug, Zufahrt nur bis 7,5 t", "Wasser vor Ort ja, Außenhahn Garage", "Strom vor Ort ja, Baustromverteiler Einfahrt",
                     "Restsand BigPack", "Wunschtermin 15.03.2027", "Geschosse KG, EG, Garage", "Fotos zum Mischplatz",
                 })
        {
            text.ShouldContain(value, customMessage: $"„{value}“ fehlt im Bauakte-PDF");
        }

        // Jede Angabe nur einmal: nicht zusätzlich unter „Baustelle“ als einzelne Formularfelder.
        foreach (var label in new[] { "Hinweise zur Anlieferung", "Ort Wasseranschluss", "Anlieferung mit Sattelzug möglich" })
        {
            text.ShouldNotContain(label);
        }

        document.GetPage(1).GetImages().Count().ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Lines_AreReadable_InFixedOrder_AndMarkMissingWaterAndPowerOnlyWhenSomethingIsRecorded()
    {
        var lines = SiteConditions.Of(new BauakteProject(BuildingAccess: " Schlüssel beim Nachbarn ", SemiTrailerAccess: true, SemiTrailerNote: "Wendeplatz am Hof",
            MixingSitePhotoIds: [Guid.CreateVersion7(), Guid.CreateVersion7()], WaterOnSite: true, WaterOnSiteLocation: "Außenhahn Garage", ResidualSand: "container"),
            key => key == "container" ? "Container" : key);
        lines.Select(l => $"{l.Label}: {l.Value}").ShouldBe(
        [
            "Zugang zum Gebäude: Schlüssel beim Nachbarn", "Anlieferung: Sattelzug möglich, Wendeplatz am Hof", "Mischplatz: 2 Fotos",
            "Wasser vor Ort: ja, Außenhahn Garage", "Strom vor Ort: nicht erfasst", "Restsand: Container",
        ]);

        SiteConditions.Of(new BauakteProject(PowerOnSite: false), k => k).Select(l => $"{l.Label}: {l.Value}")
            .ShouldBe(["Wasser vor Ort: nicht erfasst", "Strom vor Ort: nein"]);
        SiteConditions.Of(new BauakteProject(ScreedType: "ct"), k => k).ShouldBeEmpty();
        SiteConditions.Of(null, k => k).ShouldBeEmpty();
    }

    [Fact]
    public async Task CrewAndDeliveryPrintouts_ShowTheConditions_AndTheDispatchBoardCarriesThem()
    {
        var created = await CreateAsync(Conditions(), "EFH Sonnenhang");
        var crewId = Guid.CreateVersion7();
        using (var crew = await _admin.PutAsJsonAsync($"/api/v1/planning/crews/{crewId}", new { name = "Kolonne Süd", memberUserIds = Array.Empty<Guid>() }, Ct))
        {
            crew.StatusCode.ShouldBe(HttpStatusCode.OK, await crew.Content.ReadAsStringAsync(Ct));
        }

        using (var assignment = await _admin.PutAsJsonAsync($"/api/v1/planning/assignments/{Guid.CreateVersion7()}",
                   new { bauakteId = created.Id, day = "2027-03-16", startTime = "07:00:00", activity = "Estrich einbringen EG", crewId }, Ct))
        {
            assignment.StatusCode.ShouldBe(HttpStatusCode.OK, await assignment.Content.ReadAsStringAsync(Ct));
        }

        var board = (await _admin.GetFromJsonAsync<EstrichOne.Api.Modules.Planning.DispatchBoard>("/api/v1/planning/dispatch/2027-03-16", TestJson.Options, Ct))!;
        board.Sites.ShouldHaveSingleItem().Conditions.ShouldNotBeNull().Select(c => c.Key)
            .ShouldBe(["buildingAccess", "delivery", "mixingSite", "water", "power", "residualSand"]);

        string[] crewFacts = ["Zugang zum Gebäude: Schlüssel beim Nachbarn", "Wasser vor Ort: ja, Außenhahn Garage", "Strom vor Ort: ja, Baustromverteiler Einfahrt",
            "Restsand: BigPack", "Anlieferung: kein Sattelzug, Zufahrt nur bis 7,5 t"];
        foreach (var (url, sample) in new[]
                 {
                     ("/api/v1/planning/dispatch/2027-03-16/print.pdf", "bedingungen-wer-faehrt-wohin"),
                     ("/api/v1/planning/work-plan.pdf?from=2027-03-16&days=1", "bedingungen-arbeitsplan"),
                 })
        {
            var text = Flat(PdfText.Of(await _admin.GetByteArrayAsync(new Uri(url, UriKind.Relative), Ct), sample));
            foreach (var fact in crewFacts)
            {
                text.ShouldContain(fact, customMessage: $"„{fact}“ fehlt in {sample}");
            }
        }

        // Material- und Kommissionierliste: was für die Anlieferung zählt, ohne Wasser und Strom.
        using (var modules = await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["orders"] = true } }, Ct))
        {
            modules.StatusCode.ShouldBe(HttpStatusCode.OK, await modules.Content.ReadAsStringAsync(Ct));
        }

        using (var line = await _admin.PutAsJsonAsync($"/api/v1/material-requests/lines/{Guid.CreateVersion7()}",
                   new { bauakteId = created.Id, description = "Randdämmstreifen 8 mm", quantity = 10, unit = "Rolle" }, Ct))
        {
            line.StatusCode.ShouldBe(HttpStatusCode.OK, await line.Content.ReadAsStringAsync(Ct));
        }

        foreach (var (url, sample) in new[]
                 {
                     ($"/api/v1/material-requests/list.pdf?bauakteId={created.Id}", "bedingungen-materialliste"),
                     ("/api/v1/material-requests/list.pdf", "bedingungen-kommissionierliste"),
                 })
        {
            var text = Flat(PdfText.Of(await _admin.GetByteArrayAsync(new Uri(url, UriKind.Relative), Ct), sample));
            foreach (var fact in new[] { "ANLIEFERUNG UND BAUSTELLE", "Anlieferung: kein Sattelzug, Zufahrt nur bis 7,5 t", "Zugang zum Gebäude: Schlüssel beim",
                         "Mischplatz: Hofeinfahrt links", "Restsand: BigPack" })
            {
                text.ShouldContain(fact, customMessage: $"„{fact}“ fehlt in {sample}");
            }

            text.ShouldNotContain("Wasser vor Ort");
        }

        static string Flat(string text) => System.Text.RegularExpressions.Regex.Replace(text.Replace("\u00AD", string.Empty, StringComparison.Ordinal), @"\s+", " ");
    }

    private async Task<Guid> UploadAsync(Guid bauakte)
    {
        using var image = (Image.Black(800, 600, bands: 3) + new[] { 120.0, 110.0, 90.0 }).Cast(Enums.BandFormat.Uchar);
        var jpeg = image.JpegsaveBuffer(q: 80);
        var id = Guid.CreateVersion7();
        using (var announce = await _admin.PostAsJsonAsync("/api/v1/files", new
               {
                   id, bauakteId = bauakte, kind = "photo", originalName = "mischplatz.jpg", contentType = "image/jpeg", sizeBytes = (long)jpeg.Length,
                   sha256 = Convert.ToHexStringLower(SHA256.HashData(jpeg)), capturedAt = DateTimeOffset.UtcNow, caption = "Mischplatz",
               }, Ct))
        {
            announce.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using var body = new ByteArrayContent(jpeg);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        (await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        return id;
    }
}
