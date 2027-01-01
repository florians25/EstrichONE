using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Organization;

/// <summary>Wichtigste Angaben der Bauakte: Vorgabe, Auswahl in der Verwaltung (bis 5, geordnet), Prüfung, Lieferung an Apps und Ausdrucke.</summary>
public sealed class BauakteKeyFieldsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] Chosen = ["priority", "objectType", "totalArea"];
    private static readonly string[] Multiline = ["anfahrt"];
    private static readonly string[] Priority = ["priority"];

    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task WithoutSelection_DefaultIsDelivered_InSettingsAndSchema()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var settings = await admin.GetFromJsonAsync<BauakteKeyFieldsResponse>("/api/v1/forms/bauakte/key-fields", TestJson.Options, Ct);
        settings!.IsDefault.ShouldBeTrue();
        settings.MaxCount.ShouldBe(10);
        settings.KeyFields.ShouldBe(["projectType", "screedType", "baseLeveling", "construction", "nominalThicknessMm", "totalArea", "underfloorHeating", "heatingType", "strengthClass", "desiredDate"]);
        settings.DefaultKeyFields.ShouldBe(settings.KeyFields);
        settings.Available.ShouldContain(f => f.Key == "objectType" && f.Label == "Objektart" && f.Group == "Bauvorhaben");

        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct);
        schema!.KeyFields.ShouldBe(settings.KeyFields);
        var inspection = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/erstbegehung", TestJson.Options, Ct);
        inspection!.KeyFields.ShouldBeNull();
    }

    [Fact]
    public async Task Selection_IsSavedInOrder_AndReachesSchemaAndReport()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var before = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct);

        using var saved = await admin.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields",
            new { keyFields = Chosen }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await saved.Content.ReadFromJsonAsync<BauakteKeyFieldsResponse>(TestJson.Options, Ct);
        body!.IsDefault.ShouldBeFalse();
        body.KeyFields.ShouldBe(["priority", "objectType", "totalArea"]);

        // Apps laden das Schema (auch per Abgleich): neue Version mit der Auswahl.
        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct);
        schema!.KeyFields.ShouldBe(["priority", "objectType", "totalArea"]);
        schema.Version.ShouldBeGreaterThan(before!.Version);

        // Ausdrucke (Bauakte-PDF) lesen die Reihenfolge über IFormSchemas.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var fields = await scope.ServiceProvider.GetRequiredService<IFormSchemas>().KeyFieldsAsync(Ct);
            fields.Select(f => f.Key).ShouldBe(["priority", "objectType", "totalArea"]);
            fields[0].Label.ShouldBe("Priorität");
            fields[2].Path.ShouldBe("project.totalArea");
        }

        // Feld aus dem Formular entfernt: fällt aus der Auswahl, die übrigen behalten ihre Reihenfolge.
        var groups = schema.Groups.Select(g => g with { Fields = [.. g.Fields.Where(f => f.Key != "objectType")] }).ToList();
        (await admin.PutAsJsonAsync("/api/v1/forms/bauakte", new { groups }, Ct)).EnsureSuccessStatusCode();
        var after = await admin.GetFromJsonAsync<BauakteKeyFieldsResponse>("/api/v1/forms/bauakte/key-fields", TestJson.Options, Ct);
        after!.KeyFields.ShouldBe(["priority", "totalArea"]);
        after.Available.ShouldNotContain(f => f.Key == "objectType");

        // Leere Auswahl ist erlaubt (alles unter „Alle Basisdaten“), null stellt die Vorgabe wieder her.
        using var empty = await admin.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields", new { keyFields = Array.Empty<string>() }, Ct);
        (await empty.Content.ReadFromJsonAsync<BauakteKeyFieldsResponse>(TestJson.Options, Ct))!.KeyFields.ShouldBeEmpty();
        using var reset = await admin.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields", new { keyFields = (string[]?)null }, Ct);
        var restored = await reset.Content.ReadFromJsonAsync<BauakteKeyFieldsResponse>(TestJson.Options, Ct);
        restored!.IsDefault.ShouldBeTrue();
        restored.KeyFields.ShouldBe(["projectType", "screedType", "baseLeveling", "construction", "nominalThicknessMm", "totalArea", "underfloorHeating", "heatingType", "strengthClass", "desiredDate"]);
    }

    [Theory]
    [InlineData("""["screedType","totalArea","priority","objectType","floors","plannedEnd","plannedStart","insulation","residualSand","strengthClass","heatingType"]""", "TOO_MANY_KEY_FIELDS")]
    [InlineData("""["screedType","totalArea","screedType"]""", "DUPLICATE_KEY_FIELD")]
    [InlineData("""["gibtEsNicht"]""", "UNKNOWN_KEY_FIELD")]
    [InlineData("""["remarks"]""", "UNKNOWN_KEY_FIELD")]
    public async Task InvalidSelection_IsRejected(string keys, string code)
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        using var response = await admin.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields",
            new { keyFields = JsonSerializer.Deserialize<string[]>(keys) }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(code);
        var settings = await admin.GetFromJsonAsync<BauakteKeyFieldsResponse>("/api/v1/forms/bauakte/key-fields", TestJson.Options, Ct);
        settings!.IsDefault.ShouldBeTrue();
    }

    [Fact]
    public async Task MultilineTextField_IsNotSelectable()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct);
        var groups = schema!.Groups.Append(new FormSchemaGroup("notizen", "Notizen", [new FormSchemaField("anfahrt", "Anfahrt", "textarea")])).ToList();
        (await admin.PutAsJsonAsync("/api/v1/forms/bauakte", new { groups }, Ct)).EnsureSuccessStatusCode();

        using var response = await admin.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields", new { keyFields = Multiline }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var settings = await admin.GetFromJsonAsync<BauakteKeyFieldsResponse>("/api/v1/forms/bauakte/key-fields", TestJson.Options, Ct);
        settings!.Available.ShouldNotContain(f => f.Key == "anfahrt");
    }

    [Fact]
    public async Task SiteWorker_CanRead_ButNotChange()
    {
        using var worker = await _factory.CreateClientAsAsync("kolonne", TestRoles.FieldLeadId);
        using var read = await worker.GetAsync("/api/v1/forms/bauakte/key-fields", Ct);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var write = await worker.PutAsJsonAsync("/api/v1/forms/bauakte/key-fields", new { keyFields = Priority }, Ct);
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
