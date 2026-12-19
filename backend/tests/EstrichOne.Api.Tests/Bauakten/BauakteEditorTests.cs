using System.Net.Http.Headers;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Bauakten;

/// <summary>Wer hat die Bauakte angelegt und zuletzt geändert: Name und Zeitpunkt im DTO.</summary>
public sealed class BauakteEditorTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task CreateAndUpdate_RecordCreatorAndLastEditor_BackgroundChangesKeepEditor()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        using var admin = await _factory.CreateClientAsAsync("chef", StandardRoles.AdministratorId);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var chef = await db.Set<User>().SingleAsync(u => u.UserName == "chef", Ct);
            chef.Rename("Anna Admin");
            await db.SaveChangesAsync(Ct);
        }

        using var created = await office.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "Garage Becker" }, Ct);
        created.EnsureSuccessStatusCode();
        var bauakte = (await created.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
        bauakte.CreatedByName.ShouldBe("Max Huber");
        bauakte.UpdatedByName.ShouldBe("Max Huber");
        bauakte.UpdatedByUserId.ShouldBe(bauakte.CreatedByUserId);

        _factory.Clock.Advance(TimeSpan.FromMinutes(5));
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{bauakte.Id}")
        {
            Content = JsonContent.Create(new
            {
                title = "Garage Becker, Anbau", status = "planned", street = (string?)null, postalCode = (string?)null, city = (string?)null,
                latitude = (double?)null, longitude = (double?)null, description = (string?)null, customerId = (Guid?)null,
                responsibleUserId = bauakte.ResponsibleUserId,
            }),
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{bauakte.Version}\""));
        using var updated = await admin.SendAsync(request, Ct);
        updated.EnsureSuccessStatusCode();
        var detail = (await updated.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
        detail.CreatedByName.ShouldBe("Max Huber");
        (detail.CreatedAt - bauakte.CreatedAt).Duration().ShouldBeLessThan(TimeSpan.FromMilliseconds(1));
        detail.UpdatedByName.ShouldBe("Anna Admin");
        detail.UpdatedByUserId.ShouldNotBe(bauakte.CreatedByUserId);
        (detail.UpdatedAt - bauakte.CreatedAt).ShouldBeGreaterThan(TimeSpan.FromMinutes(4));

        // Hintergrundauftrag ohne angemeldeten Benutzer: letzter Bearbeiter bleibt stehen.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var entity = await db.Set<Bauakte>().SingleAsync(b => b.Id == bauakte.Id, Ct);
            entity.Rename("Garage Becker, Anbau Nord");
            await db.SaveChangesAsync(Ct);
        }

        var reloaded = await office.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{bauakte.Id}", TestJson.Options, Ct);
        reloaded!.Title.ShouldBe("Garage Becker, Anbau Nord");
        reloaded.UpdatedByName.ShouldBe("Anna Admin");
    }
}
