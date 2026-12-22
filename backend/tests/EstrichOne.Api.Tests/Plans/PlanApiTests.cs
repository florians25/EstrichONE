using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Plans;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Plans;

/// <summary>Digitale Baupläne über die Schnittstelle: speichern mit Version, prüfen, Rechte und Modul.</summary>
public sealed class PlanApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly double[][] Square = [[0, 0], [100, 0], [100, 50], [0, 50]];
    private static readonly double[][] TwoPoints = [[0, 0], [100, 0]];

    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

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

    private async Task<(Guid Bauakte, Guid File)> PlanAsync()
    {
        var bauakte = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id = bauakte, title = "Halle Nord", street = "Hauptstraße 1", postalCode = "84028", city = "Landshut" }, Ct))
            .EnsureSuccessStatusCode();
        var content = "%PDF-1.4\nBauplan\n%%EOF"u8.ToArray();
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id, bauakteId = bauakte, kind = "document", originalName = "Grundriss EG.pdf", contentType = "application/pdf", sizeBytes = (long)content.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), category = "plan",
        }, Ct)).EnsureSuccessStatusCode();
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new("application/octet-stream");
        (await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body, Ct)).EnsureSuccessStatusCode();
        return (bauakte, id);
    }

    private static PlanData Data(params PlanShape[] shapes) => new([new PlanScale(1, 0.0353, "1:100")], shapes);

    private static PlanShape Area(string name) => new(Guid.CreateVersion7(), 1, PlanShapeKind.Area, Square, name, "EG");

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, Guid file, long version, PlanData data) =>
        client.PutAsJsonAsync($"/api/v1/plans/{file}", new SavePlanMarkupRequest(version, data), TestJson.Options, Ct);

    private static async Task<PlanMarkupDto> ReadAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PlanMarkupDto>(TestJson.Options, Ct))!;
    }

    [Fact]
    public async Task Markup_SavesWithVersion_AndRejectsStaleAndInvalidData()
    {
        var (bauakte, file) = await PlanAsync();
        var empty = await ReadAsync(await _admin.GetAsync(new Uri($"/api/v1/plans/{file}", UriKind.Relative), Ct));
        empty.Version.ShouldBe(0);
        empty.Data.Shapes.ShouldBeEmpty();

        var first = await ReadAsync(await SaveAsync(_admin, file, 0, Data(Area("Wohnen"))));
        var second = await ReadAsync(await SaveAsync(_admin, file, first.Version, Data(Area("Wohnen"), Area("Küche"))));
        second.Version.ShouldBeGreaterThan(first.Version);

        // Zwei Personen am selben Plan: Die ältere Fassung überschreibt nichts.
        using var stale = await SaveAsync(_admin, file, first.Version, Data());
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await stale.ReadProblemAsync()).Code.ShouldBe("VERSION_CONFLICT");

        using var invalid = await SaveAsync(_admin, file, second.Version, Data(Area("Bad") with { Points = TwoPoints }));
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        var loaded = await ReadAsync(await _admin.GetAsync(new Uri($"/api/v1/plans/{file}", UriKind.Relative), Ct));
        loaded.Data.Shapes.Select(s => s.Name).ShouldBe(["Wohnen", "Küche"]);
        loaded.Data.Shapes[0].Points[2].ShouldBe(Square[2]);

        var list = await _admin.GetFromJsonAsync<List<PlanSummaryDto>>($"/api/v1/bauakten/{bauakte}/plans", TestJson.Options, Ct);
        list!.ShouldHaveSingleItem().Shapes.ShouldBe(2);
    }

    [Fact]
    public async Task Markup_WithoutRightUnknownFileOrModule_IsDenied()
    {
        var (_, file) = await PlanAsync();
        using var worker = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
        using var denied = await SaveAsync(worker, file, 0, Data(Area("Wohnen")));
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var unknown = await SaveAsync(_admin, Guid.CreateVersion7(), 0, Data());
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await _admin.PutAsJsonAsync("/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["plans"] = false } }, Ct)).EnsureSuccessStatusCode();
        using var off = await SaveAsync(_admin, file, 0, Data());
        off.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await off.ReadProblemAsync()).Code.ShouldBe("MODULE_DISABLED");
    }
}
