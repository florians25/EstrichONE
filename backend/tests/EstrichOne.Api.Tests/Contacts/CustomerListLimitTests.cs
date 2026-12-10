using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Contacts;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Contacts;

/// <summary>Die Kundenliste liefert mehr als 500 Kunden, wenn die Oberfläche den ganzen Bestand anfordert.</summary>
public sealed class CustomerListLimitTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private HttpClient _office = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
    }

    public async ValueTask DisposeAsync()
    {
        _office.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task List_ReturnsMoreThan500Customers()
    {
        for (var i = 0; i < 520; i++)
        {
            using var response = await _office.PostAsJsonAsync("/api/v1/contacts",
                new { id = Guid.CreateVersion7(), kind = "company", name = $"Mengentest {i:D4} GmbH" }, TestJson.Options, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        }

        var all = await _office.GetFromJsonAsync<List<ContactResponse>>("/api/v1/contacts?limit=10000&search=Mengentest", TestJson.Options, Ct);
        all!.Count.ShouldBe(520);
        var capped = await _office.GetFromJsonAsync<List<ContactResponse>>("/api/v1/contacts?limit=99999&search=Mengentest", TestJson.Options, Ct);
        capped!.Count.ShouldBe(520);
    }
}
