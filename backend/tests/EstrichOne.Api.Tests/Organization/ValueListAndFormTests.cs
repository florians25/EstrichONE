using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;

namespace EstrichOne.Api.Tests.Organization;

public sealed class ValueListAndFormTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task NewScreedType_IsAcceptedForBauakte_AndCustomFieldsLandInTheSchema()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var lists = await admin.GetFromJsonAsync<List<ValueListItemResponse>>("/api/v1/value-lists", TestJson.Options, Ct);
        lists!.ShouldContain(i => i.List == "screedType" && i.Key == "ct");
        lists!.Where(i => i.List == "materialGroup").OrderBy(i => i.SortOrder).Select(i => i.Label).ShouldBe(["Sand", "Zement", "Dämmung", "Sonstiges"]);

        var id = Guid.CreateVersion7();
        using var rejected = await admin.PostAsJsonAsync("/api/v1/bauakten", new { id, title = "Halle", project = new { screedType = "mgf" } }, Ct);
        rejected.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        using var added = await admin.PutAsJsonAsync($"/api/v1/value-lists/{Guid.CreateVersion7()}",
            new { list = "screedType", key = "mgf", label = "Magnesiaestrich (MA)", sortOrder = 60 }, Ct);
        added.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var created = await admin.PostAsJsonAsync("/api/v1/bauakten",
            new { id, title = "Halle", project = new { screedType = "mgf", custom = new { zufahrt = 3.5 } } }, Ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await created.Content.ReadAsStringAsync(Ct)).ShouldContain("\"zufahrt\":3.5");

        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct);
        schema!.Lists!["screedType"].ShouldContain(o => o.Key == "mgf");
        var groups = schema.Groups.Append(new FormSchemaGroup("zugang", "Zugang",
            [new FormSchemaField("zufahrt", "Zufahrtsbreite", "number", Unit: "m", Required: true)])).ToList();
        using var saved = await admin.PutAsJsonAsync("/api/v1/forms/bauakte", new { groups }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await saved.Content.ReadFromJsonAsync<FormSchemaResponse>(TestJson.Options, Ct);
        body!.Groups[^1].Fields[0].Path.ShouldBe("project.custom.zufahrt");
        body.Groups[0].Fields[0].Builtin.ShouldBeTrue();
    }

    [Fact]
    public async Task InitialInspection_FillsBasisdaten_FromSchemaTargets()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/erstbegehung", TestJson.Options, Ct);
        schema!.Groups.SelectMany(g => g.Fields).ShouldContain(f => f.Key == "measuredArea" && f.Target == "project.totalArea");

        var id = Guid.CreateVersion7();
        (await admin.PostAsJsonAsync("/api/v1/bauakten", new { id, title = "EFH Messung" }, Ct)).EnsureSuccessStatusCode();
        var result = await admin.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
        {
            bauakteId = id, kind = "initialInspection", checks = new { substrate = "ok" },
            values = new { measuredArea = 87.5, screedType = "caf" }, checkRemarks = new { substrate = "eben" }, schemaVersion = schema.Version,
        }));
        result.Results[0].Status.ShouldBe(SyncOperationStatus.Applied);
        var body = await admin.GetStringAsync($"/api/v1/bauakten/{id}", Ct);
        body.ShouldContain("\"totalArea\":87.5");
        body.ShouldContain("\"screedType\":\"caf\"");
    }

    private static async Task<Guid> AddAsync(HttpClient admin, string list, string key, string label)
    {
        var id = Guid.CreateVersion7();
        using var added = await admin.PutAsJsonAsync($"/api/v1/value-lists/{id}", new { list, key, label, sortOrder = 90 }, Ct);
        added.StatusCode.ShouldBe(HttpStatusCode.OK, await added.Content.ReadAsStringAsync(Ct));
        return id;
    }

    [Fact]
    public async Task Delete_UnusedEntry_IsRemoved_KeyCanBeCreatedAgain()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var id = await AddAsync(admin, "construction", "gefaelle", "Gefälleestrich");

        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        (await office.DeleteAsync($"/api/v1/value-lists/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await admin.DeleteAsync($"/api/v1/value-lists/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var lists = await admin.GetFromJsonAsync<List<ValueListItemResponse>>("/api/v1/value-lists", TestJson.Options, Ct);
        lists!.ShouldNotContain(i => i.Id == id || i.Key == "gefaelle");
        (await admin.DeleteAsync($"/api/v1/value-lists/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Gelöschter Schlüssel ist wieder frei; ein Bauakte-Wert damit wäre jetzt unbekannt.
        await AddAsync(admin, "construction", "gefaelle", "Gefälleestrich");
    }

    [Fact]
    public async Task Delete_EntryInUse_ByBauakte_CustomField_OrDocument_IsRefused_DeactivateStillWorks()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);

        // Kennwert der Bauakte (eingebautes Feld Estrichart).
        var screed = await AddAsync(admin, "screedType", "ma", "Magnesiaestrich (MA)");
        var bauakteId = Guid.CreateVersion7();
        (await admin.PostAsJsonAsync("/api/v1/bauakten", new { id = bauakteId, title = "Halle Nord", project = new { screedType = "ma" } }, Ct)).EnsureSuccessStatusCode();
        using (var refused = await admin.DeleteAsync($"/api/v1/value-lists/{screed}", Ct))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            var problem = await refused.ReadProblemAsync();
            problem.Code.ShouldBe("IN_USE");
            problem.Detail!.ShouldContain("„Magnesiaestrich (MA)“ wird noch in 1 Bauakte verwendet");
            problem.Detail!.ShouldContain("inaktiv");
        }

        // Deaktivieren bleibt möglich, die Bauakte behält den Wert.
        using (var inactive = await admin.PutAsJsonAsync($"/api/v1/value-lists/{screed}", new { list = "screedType", key = "ma", label = "Magnesiaestrich (MA)", isActive = false }, Ct))
        {
            inactive.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await admin.GetStringAsync($"/api/v1/bauakten/{bauakteId}", Ct)).ShouldContain("\"screedType\":\"ma\"");

        // Eigene Liste in einem eigenen Auswahlfeld der Basisdaten (project.custom.*).
        var lift = await AddAsync(admin, "anlieferung", "kran", "Kran");
        var schema = await admin.GetFromJsonAsync<FormSchemaResponse>("/api/v1/forms/bauakte", TestJson.Options, Ct);
        var groups = schema!.Groups.Append(new FormSchemaGroup("lieferung", "Lieferung",
            [new FormSchemaField("anlieferung", "Anlieferung", "select", List: "anlieferung")])).ToList();
        (await admin.PutAsJsonAsync("/api/v1/forms/bauakte", new { groups }, Ct)).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "MFH Süd", project = new { custom = new { anlieferung = "kran" } } }, Ct))
            .EnsureSuccessStatusCode();
        using (var refused = await admin.DeleteAsync($"/api/v1/value-lists/{lift}", Ct))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await refused.ReadProblemAsync()).Detail!.ShouldContain("1 Bauakte");
        }

        // Dokumentart an einer Datei.
        var category = await AddAsync(admin, "documentCategory", "statik", "Statik");
        var content = "%PDF-1.4\n%%EOF\n"u8.ToArray();
        using (var announced = await admin.PostAsJsonAsync("/api/v1/files", new
        {
            id = Guid.CreateVersion7(), bauakteId, kind = "document", originalName = "Statik.pdf", contentType = "application/pdf",
            sizeBytes = (long)content.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), category = "statik",
        }, Ct))
        {
            announced.StatusCode.ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        }

        using (var refused = await admin.DeleteAsync($"/api/v1/value-lists/{category}", Ct))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await refused.ReadProblemAsync()).Detail!.ShouldContain("1 Dokument");
        }
    }
}
