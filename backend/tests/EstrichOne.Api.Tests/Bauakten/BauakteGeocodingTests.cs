using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Sync;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Bauakten;

/// <summary>Standort aus der Baustellenadresse: Hintergrundauftrag, von Hand gesetzte Standorte, Fehler und Nachlauf.</summary>
public sealed class BauakteGeocodingTests(PostgresFixture postgres) : IAsyncLifetime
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

    private FakeGeocoder Geocoder => _factory.Geocoder;

    private BauakteGeocodingJob Job => _factory.Services.GetRequiredService<BauakteGeocodingJob>();

    [Fact]
    public async Task Create_WithAddress_IsGeocodedInBackground_WithoutMovingUpdatedAt()
    {
        Geocoder.Found("Ahornweg 3", 48.5372, 12.1521);
        var id = await CreateAsync(new { title = "EFH Ahornweg", street = "Ahornweg 3", postalCode = "84028", city = "Landshut" });

        var pending = await DetailAsync(id);
        pending.Latitude.ShouldBeNull();
        pending.GeocodeState.ShouldBe(BauakteGeocodeState.Pending);
        pending.LocationSource.ShouldBe(BauakteLocationSource.None);

        (await Job.RunOnceAsync(Ct)).ShouldBe(1);

        var located = await DetailAsync(id);
        located.ShouldSatisfyAllConditions(
            b => b.Latitude.ShouldBe(48.5372), b => b.Longitude.ShouldBe(12.1521),
            b => b.LocationSource.ShouldBe(BauakteLocationSource.Address), b => b.GeocodeState.ShouldBe(BauakteGeocodeState.None),
            b => b.Version.ShouldBe(pending.Version + 1), b => b.UpdatedAt.ShouldBe(pending.UpdatedAt));
        Geocoder.Calls.Single().ShouldBe(new GeocodeQuery("Ahornweg 3", "84028", "Landshut", "de,at,ch"));
        Geocoder.LastServiceUrl.ShouldBe("https://nominatim.openstreetmap.org");

        // Karte und Apps (Synchronisation) sehen den Standort.
        var points = await _office.GetFromJsonAsync<List<BauakteMapPoint>>("/api/v1/bauakten/map", TestJson.Options, Ct);
        points!.ShouldContain(p => p.Id == id && p.Latitude == 48.5372);
        var pulled = (await _office.PullUntilAsync(null, changes => changes.Any(c => c.Id == id && c.Data!["latitude"] != null)))
            .Changes.Last(c => c.Id == id);
        pulled.Data!["locationSource"]!.GetValue<string>().ShouldBe("address");

        // Nichts mehr offen: kein weiterer Aufruf.
        (await Job.RunOnceAsync(Ct)).ShouldBe(0);
        Geocoder.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AddressChange_ReplacesLocationFromAddress()
    {
        Geocoder.Found("Ahornweg 3", 48.5372, 12.1521);
        Geocoder.Found("Lindenstraße 8", 48.4521, 12.3561);
        var id = await CreateAsync(new { title = "Anbau", street = "Ahornweg 3", postalCode = "84028", city = "Landshut" });
        await Job.RunOnceAsync(Ct);

        // Web: alle Felder per PUT, Koordinaten unverändert mitgesendet.
        var changed = await PutAsync(id, d => d with { Street = "Lindenstraße 8", PostalCode = "84137", City = "Vilsbiburg" });
        changed.Latitude.ShouldBeNull();
        changed.GeocodeState.ShouldBe(BauakteGeocodeState.Pending);

        await Job.RunOnceAsync(Ct);
        var moved = await DetailAsync(id);
        moved.Latitude.ShouldBe(48.4521);
        moved.Longitude.ShouldBe(12.3561);
        moved.LocationSource.ShouldBe(BauakteLocationSource.Address);

        // App: nur die Straße per Synchronisation; Schreibweise und Leerraum ändern nichts.
        Applied(await _office.PushAsync(SyncClient.Op("bauakte.update", id, new
        {
            changes = new { street = "lindenstraße  8" }, @base = new { street = "Lindenstraße 8" },
        })));
        (await DetailAsync(id)).ShouldSatisfyAllConditions(b => b.Latitude.ShouldBe(48.4521), b => b.GeocodeState.ShouldBe(BauakteGeocodeState.None));
    }

    [Fact]
    public async Task ManualLocation_IsKeptOnAddressChange_AndCanBeReplacedOnRequest()
    {
        Geocoder.Found("Gewerbering 3", 48.5555, 12.2222);
        var id = await CreateAsync(new { title = "Halle", street = "Ahornweg 3", postalCode = "84028", city = "Landshut", latitude = 48.5, longitude = 12.1 });
        var created = await DetailAsync(id);
        created.LocationSource.ShouldBe(BauakteLocationSource.Manual);
        created.GeocodeState.ShouldBe(BauakteGeocodeState.None);

        var changed = await PutAsync(id, d => d with { Street = "Gewerbering 3", PostalCode = "84030", City = "Ergolding" });
        changed.ShouldSatisfyAllConditions(b => b.Latitude.ShouldBe(48.5), b => b.Longitude.ShouldBe(12.1),
            b => b.LocationSource.ShouldBe(BauakteLocationSource.Manual), b => b.GeocodeState.ShouldBe(BauakteGeocodeState.None));
        (await Job.RunOnceAsync(Ct)).ShouldBe(0);
        Geocoder.Calls.ShouldBeEmpty();

        // „Standort aus Adresse übernehmen“
        using var response = await _office.PostAsync(new Uri($"/api/v1/bauakten/{id}/location/from-address", UriKind.Relative), null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var fromAddress = await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct);
        fromAddress!.ShouldSatisfyAllConditions(b => b.Latitude.ShouldBe(48.5555), b => b.Longitude.ShouldBe(12.2222),
            b => b.LocationSource.ShouldBe(BauakteLocationSource.Address));

        // Von Hand per Karte setzen (neue Koordinaten im PUT): wieder „von Hand“.
        var picked = await PutAsync(id, d => d with { Latitude = 48.6, Longitude = 12.3 });
        picked.LocationSource.ShouldBe(BauakteLocationSource.Manual);

        // Standort entfernen: wieder aus der Adresse.
        var removed = await PutAsync(id, d => d with { Latitude = null, Longitude = null });
        removed.GeocodeState.ShouldBe(BauakteGeocodeState.Pending);
        await Job.RunOnceAsync(Ct);
        (await DetailAsync(id)).Latitude.ShouldBe(48.5555);
    }

    [Fact]
    public async Task SyncLocation_LatitudeAndLongitudeTogether_IsManual()
    {
        var id = await CreateAsync(new { title = "Ohne Adresse" });
        Applied(await _office.PushAsync(SyncClient.Op("bauakte.update", id, new
        {
            changes = new { latitude = 48.1, longitude = 11.5 }, @base = new { latitude = (double?)null, longitude = (double?)null },
        })));

        var detail = await DetailAsync(id);
        detail.Latitude.ShouldBe(48.1);
        detail.Longitude.ShouldBe(11.5);
        detail.LocationSource.ShouldBe(BauakteLocationSource.Manual);
    }

    [Fact]
    public async Task Failure_IsRetriedLater_WithGrowingWait()
    {
        Geocoder.Fail("Ahornweg 3");
        var id = await CreateAsync(new { title = "EFH", street = "Ahornweg 3", postalCode = "84028", city = "Landshut" });
        var other = await CreateAsync(new { title = "Zweite", street = "Ahornweg 5", postalCode = "84028", city = "Landshut" });

        await Job.RunOnceAsync(Ct);
        var failed = await DetailAsync(id);
        failed.GeocodeState.ShouldBe(BauakteGeocodeState.Failed);
        failed.Latitude.ShouldBeNull();
        // Dienst nicht erreichbar: den Rest des Durchlaufs nicht mehr anfragen.
        Geocoder.Calls.Count.ShouldBe(1);
        (await DetailAsync(other)).GeocodeState.ShouldBe(BauakteGeocodeState.Pending);

        // Vor Ablauf der Wartezeit kein neuer Versuch für die fehlgeschlagene Bauakte.
        Geocoder.Found("Ahornweg 5", 48.53, 12.15);
        await Job.RunOnceAsync(Ct);
        Geocoder.Calls.Select(c => c.Street).ShouldBe(["Ahornweg 3", "Ahornweg 5"]);
        using (var scope = _factory.Services.CreateScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<Bauakte>().SingleAsync(b => b.Id == id, Ct);
            row.GeocodeAttempts.ShouldBe(1);
            row.GeocodeRetryAt!.Value.ShouldBe(_factory.Clock.GetUtcNow() + TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1));
        }

        _factory.Clock.Advance(TimeSpan.FromMinutes(6));
        Geocoder.Found("Ahornweg 3", 48.5372, 12.1521);
        await Job.RunOnceAsync(Ct);
        var retried = await DetailAsync(id);
        retried.Latitude.ShouldBe(48.5372);
        retried.GeocodeState.ShouldBe(BauakteGeocodeState.None);

        BauakteGeocodingJob.Backoff(1).ShouldBe(TimeSpan.FromMinutes(5));
        BauakteGeocodingJob.Backoff(2).ShouldBe(TimeSpan.FromMinutes(10));
        BauakteGeocodingJob.Backoff(30).ShouldBe(TimeSpan.FromDays(1));
    }

    [Fact]
    public async Task UnknownAddress_ShowsNotFound_AndFromAddressExplains()
    {
        Geocoder.Unknown("Nirgendwo 1");
        var id = await CreateAsync(new { title = "Unbekannt", street = "Nirgendwo 1", city = "Landshut" });
        await Job.RunOnceAsync(Ct);
        (await DetailAsync(id)).GeocodeState.ShouldBe(BauakteGeocodeState.NotFound);

        using var response = await _office.PostAsync(new Uri($"/api/v1/bauakten/{id}/location/from-address", UriKind.Relative), null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ReadProblemAsync()).Code.ShouldBe("ADDRESS_NOT_FOUND");

        Geocoder.Fail("Ahornweg 9");
        var down = await CreateAsync(new { title = "Dienst aus", street = "Ahornweg 9", city = "Landshut" });
        using var unavailable = await _office.PostAsync(new Uri($"/api/v1/bauakten/{down}/location/from-address", UriKind.Relative), null, Ct);
        unavailable.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await unavailable.ReadProblemAsync()).Code.ShouldBe("GEOCODER_UNAVAILABLE");

        var incomplete = await CreateAsync(new { title = "Nur Ort", city = "Landshut" });
        (await DetailAsync(incomplete)).GeocodeState.ShouldBe(BauakteGeocodeState.None);
        using var noAddress = await _office.PostAsync(new Uri($"/api/v1/bauakten/{incomplete}/location/from-address", UriKind.Relative), null, Ct);
        (await noAddress.ReadProblemAsync()).Code.ShouldBe("ADDRESS_INCOMPLETE");
    }

    [Fact]
    public async Task SameAddress_IsLookedUpOnce_Cache()
    {
        Geocoder.Found("Ahornweg 3", 48.5372, 12.1521);
        var first = await CreateAsync(new { title = "Haus A", street = "Ahornweg 3", postalCode = "84028", city = "Landshut" });
        var second = await CreateAsync(new { title = "Haus A, Nachtrag", street = "AHORNWEG 3", postalCode = "84028", city = "Landshut" });

        await Job.RunOnceAsync(Ct);

        (await DetailAsync(first)).Latitude.ShouldBe(48.5372);
        (await DetailAsync(second)).Latitude.ShouldBe(48.5372);
        Geocoder.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Backfill_QueuesExistingSitesWithAddressWithoutLocation()
    {
        Geocoder.Found("Ahornweg 3", 48.5372, 12.1521);
        var old = await CreateAsync(new { title = "Altbestand", street = "Ahornweg 3", postalCode = "84028", city = "Landshut" });
        var manual = await CreateAsync(new { title = "Mit Standort", latitude = 48.4, longitude = 12.0 });
        var noAddress = await CreateAsync(new { title = "Ohne Adresse" });
        // Stand vor der Migration: keine Herkunft, nichts vorgemerkt.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE bauakten SET location_source = 'None', geocode_state = 'None'", Ct);
            await db.Database.ExecuteSqlRawAsync(BauakteLocationBackfill.Sql, Ct);
            // Wiederholbar.
            await db.Database.ExecuteSqlRawAsync(BauakteLocationBackfill.Sql, Ct);
        }

        (await DetailAsync(old)).GeocodeState.ShouldBe(BauakteGeocodeState.Pending);
        (await DetailAsync(manual)).LocationSource.ShouldBe(BauakteLocationSource.Manual);
        (await DetailAsync(noAddress)).GeocodeState.ShouldBe(BauakteGeocodeState.None);

        await Job.RunOnceAsync(Ct);
        (await DetailAsync(old)).ShouldSatisfyAllConditions(b => b.Latitude.ShouldBe(48.5372), b => b.LocationSource.ShouldBe(BauakteLocationSource.Address));
        (await DetailAsync(manual)).Latitude.ShouldBe(48.4);
    }

    [Fact]
    public async Task SwitchedOff_MarksDisabled_AndCatchesUpWhenSwitchedOn()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var settings = await admin.GetFromJsonAsync<SystemSettingsResponse>("/api/v1/settings", TestJson.Options, Ct);
        var off = settings!.Settings with { Map = settings.Settings.Map with { GeocodingEnabled = false } };
        var saved = await (await admin.PutAsJsonAsync("/api/v1/settings", new { settings = off, version = settings.Version }, Ct))
            .Content.ReadFromJsonAsync<SystemSettingsResponse>(TestJson.Options, Ct);
        Geocoder.Found("Ahornweg 3", 48.5372, 12.1521);
        var id = await CreateAsync(new { title = "EFH", street = "Ahornweg 3", postalCode = "84028", city = "Landshut" });

        await Job.RunOnceAsync(Ct);
        (await DetailAsync(id)).GeocodeState.ShouldBe(BauakteGeocodeState.Disabled);
        Geocoder.Calls.ShouldBeEmpty();
        using (var disabled = await _office.PostAsync(new Uri($"/api/v1/bauakten/{id}/location/from-address", UriKind.Relative), null, Ct))
        {
            (await disabled.ReadProblemAsync()).Code.ShouldBe("GEOCODING_DISABLED");
        }

        // Eigener Nominatim-Server.
        var on = saved!.Settings with { Map = saved.Settings.Map with { GeocodingEnabled = true, GeocoderUrl = "https://nominatim.example.org/", GeocoderCountries = "DE" } };
        (await admin.PutAsJsonAsync("/api/v1/settings", new { settings = on, version = saved.Version }, Ct)).EnsureSuccessStatusCode();
        await Job.RunOnceAsync(Ct);
        (await DetailAsync(id)).Latitude.ShouldBe(48.5372);
        Geocoder.LastServiceUrl.ShouldBe("https://nominatim.example.org");
        Geocoder.Calls.Single().Countries.ShouldBe("de");
    }

    private async Task<Guid> CreateAsync(object payload)
    {
        var id = Guid.CreateVersion7();
        Applied(await _office.PushAsync(SyncClient.Op("bauakte.create", id, payload)));
        return id;
    }

    private async Task<BauakteDetail> DetailAsync(Guid id) =>
        (await _office.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;

    private async Task<BauakteDetail> PutAsync(Guid id, Func<BauakteDetail, BauakteDetail> change)
    {
        var d = change(await DetailAsync(id));
        var version = (await DetailAsync(id)).Version;
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{id}")
        {
            Content = JsonContent.Create(new
            {
                title = d.Title, status = d.Status, phase = d.Phase, street = d.Street, postalCode = d.PostalCode, city = d.City,
                latitude = d.Latitude, longitude = d.Longitude, description = d.Description, customerId = d.CustomerId,
                responsibleUserId = d.ResponsibleUserId,
            }, options: TestJson.Options),
        };
        request.Headers.IfMatch.Add(new System.Net.Http.Headers.EntityTagHeaderValue($"\"{version}\""));
        using var response = await _office.SendAsync(request, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
    }

    private static void Applied(PushResponse response) =>
        response.Results.ShouldAllBe(r => r.Status == SyncOperationStatus.Applied);
}
