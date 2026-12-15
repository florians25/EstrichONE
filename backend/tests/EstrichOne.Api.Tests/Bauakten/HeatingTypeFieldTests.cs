using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Bauakten;

/// <summary>
/// „Art der Fußbodenheizung“ direkt unter „Fußbodenheizung“ und nur bei „ja“: eingebautes Feld der Bauakte und Angabe der Erstbegehung,
/// Übernahme in gespeicherte Formulare (Migration), Werteliste ab Werk und Ausgabe im Bauakte-PDF (der Wert bleibt bei „nein“ gespeichert).
/// </summary>
public sealed class HeatingTypeFieldTests(PostgresFixture postgres) : IAsyncLifetime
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

    private static List<string> Keys(FormSchemaResponse schema) => [.. schema.Groups.SelectMany(g => g.Fields).Select(f => f.Key)];

    [Fact]
    public async Task Schemas_ShowTheTypeDirectlyBelowUnderfloorHeating_OnlyWhenYes()
    {
        var bauakte = (await _admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct))!;
        var keys = Keys(bauakte);
        keys.IndexOf("heatingType").ShouldBe(keys.IndexOf("underfloorHeating") + 1);
        var field = bauakte.Groups.SelectMany(g => g.Fields).Single(f => f.Key == "heatingType");
        field.Label.ShouldBe("Art der Fußbodenheizung");
        field.ShowIf.ShouldBe("underfloorHeating");
        bauakte.Lists!["heatingType"].Select(o => o.Label)
            .ShouldBe(["Warmwasser-Fußbodenheizung", "Elektrische Fußbodenheizung", "Trockensystem", "Kapillarrohrsystem", "Sonstige"]);

        var inspection = (await _admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/erstbegehung", TestJson.Options, Ct))!;
        var inspectionKeys = Keys(inspection);
        inspectionKeys.IndexOf("heatingType").ShouldBe(inspectionKeys.IndexOf("underfloorHeating") + 1);
        var type = inspection.Groups.SelectMany(g => g.Fields).Single(f => f.Key == "heatingType");
        (type.Label, type.Type, type.List, type.Target, type.ShowIf)
            .ShouldBe(("Art der Fußbodenheizung", "select", "heatingType", "project.heatingType", "underfloorHeating"));

        // Der Designer behält die Bedingung: eingebaut fest, in der Erstbegehung wie übergeben.
        using var saved = await _admin.PutAsJsonAsync("/api/v1/forms/erstbegehung", new { groups = inspection.Groups }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        (await saved.Content.ReadFromJsonAsync<FormSchemaResponse>(TestJson.Options, Ct))!.Groups.SelectMany(g => g.Fields)
            .Single(f => f.Key == "heatingType").ShowIf.ShouldBe("underfloorHeating");
    }

    [Fact]
    public void UpgradeField_MatchesTheInspectionDefault()
    {
        var expected = JsonSerializer.SerializeToNode(InspectionFormFields.Default().SelectMany(g => g.Fields).Single(f => f.Key == "heatingType"),
            FormSchemaEndpoints.Json);
        JsonNode.DeepEquals(JsonNode.Parse(HeatingTypeFormUpgrade.InspectionField), expected).ShouldBeTrue(expected!.ToJsonString());
        BauakteFormFields.Builtin["heatingType"].Label.ShouldBe(HeatingTypeFormUpgrade.Label);
    }

    /// <summary>Wie in der Migration (ohne Platzhalter): Die Feld-Definitionen enthalten geschweifte Klammern.</summary>
    private static readonly string Upgrade = HeatingTypeFormUpgrade.Sql.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);

    [Fact]
    public async Task Upgrade_MovesAndRelabels_KeepsOwnLabels_AddsTheInspectionField_AndIsRepeatable()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        // Formulare wie vor der Umstellung: Art der Heizung weiter unten und ohne Bedingung; Erstbegehung ohne Art.
        const string OldBauakte = """
            [{"key":"estrich","label":"Estrich","fields":[
              {"key":"underfloorHeating","label":"Fußbodenheizung","type":"boolean","path":"project.underfloorHeating","builtin":true},
              {"key":"insulation","label":"Dämmung","type":"text","path":"project.insulation","builtin":true}]},
             {"key":"mehr","label":"Mehr","fields":[
              {"key":"heatingType","label":"Art der Heizung","type":"select","path":"project.heatingType","list":"heatingType","builtin":true,"showIf":null}]}]
            """;
        const string OldInspection = """
            [{"key":"messwerte","label":"Messwerte","fields":[
              {"key":"fbh","label":"Heizung","type":"boolean","target":"project.underfloorHeating"},
              {"key":"water","label":"Wasser vor Ort","type":"boolean","target":"project.waterOnSite"}]}]
            """;
        await SetAsync("bauakte", OldBauakte);
        await SetAsync("erstbegehung", OldInspection);

        await db.Database.ExecuteSqlRawAsync(Upgrade, Ct);
        var (bauakte, bauakteVersion) = await ReadAsync("bauakte");
        bauakte.Select(f => $"{f.Group}:{f.Field.Key}").ShouldBe(["estrich:underfloorHeating", "estrich:heatingType", "estrich:insulation"]);
        var heating = bauakte.Single(f => f.Field.Key == "heatingType").Field;
        (heating.Label, heating.ShowIf, heating.List).ShouldBe(("Art der Fußbodenheizung", "underfloorHeating", "heatingType"));
        bauakteVersion.ShouldBe(2);

        var (inspection, inspectionVersion) = await ReadAsync("erstbegehung");
        inspection.Select(f => f.Field.Key).ShouldBe(["fbh", "heatingType", "water"]);
        var type = inspection.Single(f => f.Field.Key == "heatingType").Field;
        (type.Target, type.ShowIf, type.List).ShouldBe(("project.heatingType", "fbh", "heatingType"));
        inspectionVersion.ShouldBe(2);

        // Zweiter Lauf: nichts mehr zu tun.
        await db.Database.ExecuteSqlRawAsync(Upgrade, Ct);
        (await ReadAsync("bauakte")).Version.ShouldBe(2);
        (await ReadAsync("erstbegehung")).Version.ShouldBe(2);

        // Eigene Beschriftung bleibt; die Bedingung kommt trotzdem dazu. Ohne Fußbodenheizung in der Erstbegehung kein neues Feld.
        await SetAsync("bauakte", OldBauakte.Replace("Art der Heizung", "Heizsystem", StringComparison.Ordinal));
        await SetAsync("erstbegehung", """[{"key":"x","label":"X","fields":[{"key":"water","label":"Wasser","type":"boolean","target":"project.waterOnSite"}]}]""");
        await db.Database.ExecuteSqlRawAsync(Upgrade, Ct);
        var own = (await ReadAsync("bauakte")).Fields.Single(f => f.Field.Key == "heatingType").Field;
        (own.Label, own.ShowIf).ShouldBe(("Heizsystem", "underfloorHeating"));
        (await ReadAsync("erstbegehung")).Fields.Select(f => f.Field.Key).ShouldBe(["water"]);

        async Task SetAsync(string key, string definition) =>
            await db.Database.ExecuteSqlRawAsync("UPDATE form_schemas SET definition = {0}::jsonb, version = 1 WHERE key = {1}", [definition, key], Ct);

        async Task<(List<(string Group, FormSchemaField Field)> Fields, long Version)> ReadAsync(string key)
        {
            var schema = await db.Set<FormSchema>().AsNoTracking().SingleAsync(s => s.Key == key, Ct);
            return ([.. FormSchemaEndpoints.Groups(schema).SelectMany(g => g.Fields.Select(f => (g.Key, f)))], schema.Version);
        }
    }

    [Fact]
    public async Task Report_PrintsTheType_OnlyWhenUnderfloorHeatingIsYes_AndTheValueIsKeptOnNo()
    {
        var id = Guid.CreateVersion7();
        using (var created = await _admin.PostAsJsonAsync("/api/v1/bauakten",
                   new { id, title = "EFH Heizung", project = new { underfloorHeating = true, heatingType = "dry" } }, Ct))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        }

        (await TextAsync()).ShouldContain("Art der Fußbodenheizung Trockensystem");

        // Auf „nein“ umgestellt: Der Wert bleibt gespeichert, erscheint aber nicht mehr.
        var bauakte = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;
        using (var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{id}")
               {
                   Content = JsonContent.Create(new
                   {
                       title = bauakte.Title, status = bauakte.Status.ToString(), project = new { underfloorHeating = false, heatingType = "dry" },
                   }),
               })
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{bauakte.Version}\""));
            using var put = await _admin.SendAsync(request, Ct);
            put.StatusCode.ShouldBe(HttpStatusCode.OK, await put.Content.ReadAsStringAsync(Ct));
        }

        (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!.Project!.HeatingType.ShouldBe("dry");
        var text = await TextAsync();
        text.ShouldContain("Fußbodenheizung nein");
        text.ShouldNotContain("Art der Fußbodenheizung");
        text.ShouldNotContain("Trockensystem");

        async Task<string> TextAsync()
        {
            using var response = await _admin.GetAsync(new Uri($"/api/v1/bauakten/{id}/report.pdf?parts=uebersicht", UriKind.Relative), Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            return PdfText.Flow(await response.Content.ReadAsByteArrayAsync(Ct));
        }
    }

    [Fact]
    public async Task InitialInspection_TakesTheType_OnlyWithUnderfloorHeatingYes()
    {
        var schema = (await _admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/erstbegehung", TestJson.Options, Ct))!;
        var yes = Guid.CreateVersion7();
        var no = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id = yes, title = "EFH mit Heizung" }, Ct)).EnsureSuccessStatusCode();
        (await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id = no, title = "Garage ohne Heizung" }, Ct)).EnsureSuccessStatusCode();
        foreach (var (bauakteId, heated) in new[] { (yes, true), (no, false) })
        {
            var result = await _admin.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
            {
                bauakteId, kind = "initialInspection", checks = new { substrate = "ok" },
                values = new { underfloorHeating = heated, heatingType = "electric" }, schemaVersion = schema.Version,
            }));
            result.Results[0].Status.ShouldBe(SyncOperationStatus.Applied);
        }

        var withHeating = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{yes}", TestJson.Options, Ct))!.Project!;
        (withHeating.UnderfloorHeating, withHeating.HeatingType).ShouldBe((true, "electric"));
        var without = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{no}", TestJson.Options, Ct))!.Project!;
        (without.UnderfloorHeating, without.HeatingType).ShouldBe((false, null));

        // Im Protokoll der Erstbegehung nur bei „ja“.
        using var response = await _admin.GetAsync(new Uri($"/api/v1/bauakten/{no}/report.pdf?parts=pruefungen", UriKind.Relative), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = PdfText.Flow(await response.Content.ReadAsByteArrayAsync(Ct));
        text.ShouldContain("Fußbodenheizung nein");
        text.ShouldNotContain("Elektrische Fußbodenheizung");
    }
}
