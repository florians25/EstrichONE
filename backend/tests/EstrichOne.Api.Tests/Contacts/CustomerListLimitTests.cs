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

    /// <summary>Filter „Firmen“/„Privat“ der Kundenliste: kind=company|person (klein geschrieben) darf keinen 400er liefern.</summary>
    [Theory]
    [InlineData("company", "Filtertest Bau GmbH")]
    [InlineData("person", "Filtertest Erika")]
    [InlineData("Company", "Filtertest Bau GmbH")]
    public async Task List_FiltersByKind_CaseInsensitive(string kind, string expected)
    {
        foreach (var (k, name) in new[] { ("company", "Filtertest Bau GmbH"), ("person", "Filtertest Erika") })
        {
            using var response = await _office.PostAsJsonAsync("/api/v1/contacts",
                new { id = Guid.CreateVersion7(), kind = k, name }, TestJson.Options, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        }

        foreach (var status in new[] { "active", "archived", "all" })
        {
            foreach (var sort in new[] { "name", "number", "city", "recent" })
            {
                using var response = await _office.GetAsync($"/api/v1/contacts?limit=10000&kind={kind}&sort={sort}&status={status}&search=Filtertest", Ct);
                response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
                var items = (await response.Content.ReadFromJsonAsync<List<ContactResponse>>(TestJson.Options, Ct))!;
                if (status == "archived") items.ShouldBeEmpty();
                else items.ShouldHaveSingleItem().Name.ShouldBe(expected);
            }
        }
    }

    [Fact]
    public async Task List_UnknownKind_IsRejectedWithClearMessage()
    {
        using var response = await _office.GetAsync("/api/v1/contacts?kind=firma", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("kind");
    }
}
