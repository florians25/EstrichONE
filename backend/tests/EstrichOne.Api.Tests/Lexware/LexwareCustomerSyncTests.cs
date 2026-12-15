using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Audit;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Lexware;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Lexware;

/// <summary>
/// Kundenabgleich als Grundeinstellung: Zeitplan (aus, alle 2 Stunden, sofort bei Änderungen), sofortiges Übertragen einer
/// Änderung, Konfliktregel, Übernahme neuer Kontakte ohne Dubletten und ohne doppeltes Anlegen, in Lexware Office nie löschen, der nächtliche Abgleich zu jeder Tageszeit, Fehler mit
/// erneutem Versuch, „Jetzt abgleichen“ (höchstens einer zugleich) und die lokale Kontaktliste statt Live-Abfragen.
/// </summary>
public sealed class LexwareCustomerSyncTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Settings = "/api/v1/settings/integrations/lexware";
    private const string Status = Settings + "/customer-sync";

    /// <summary>11:00 UTC: mittags in Deutschland, im Winter wie im Sommer weit weg vom nächtlichen Abgleich.</summary>
    private static readonly TimeOnly Midday = new(11, 0);

    private readonly FakeLexware _lexware = new();
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:Lexware:MinRequestInterval"] = "00:00:00", ["EstrichOne:Lexware:RetryDelay"] = "00:00:00.020",
            ["EstrichOne:Lexware:BackgroundChangeSync"] = "false",
        }, services => services.AddHttpClient(LexwareClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _lexware));
        // Feste Tageszeit außerhalb des nächtlichen Abgleichs (02:30 Europe/Berlin plus drei Stunden Nachholzeit): Die Testuhr
        // startet sonst mit der echten Zeit, und ein Lauf in der Nacht träfe in den Zeitplan-Tests auf den nächtlichen Abgleich.
        _factory.Clock.AdvanceToUtc(Midday);
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        await SendAsync<JsonObject>(HttpMethod.Put, "/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["lexware"] = true } });
        await SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { apiKey = FakeLexware.Key });
    }

    public async ValueTask DisposeAsync()
    {
        _lexware.HoldContactList?.TrySetResult();
        _admin.Dispose();
        await _factory.DisposeAsync();
        _lexware.Dispose();
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestJson.Options) };
        using var response = await _admin.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private async Task<T> DbAsync<T>(Func<EstrichOneDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>());
    }

    private Task<LexwareSettingsResponse> ConfigureAsync(string customerSync, bool importNewContacts = false, bool? nightlyReconcile = null) =>
        nightlyReconcile is { } nightly
            ? SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { customerSync, importNewContacts, nightlyReconcile = nightly })
            : SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { customerSync, importNewContacts });

    /// <summary>Ein Lauf des Hintergrunddienstes (in den Tests von Hand angestoßen).</summary>
    private Task<LexwareChangeSyncRun?> TickAsync() => _factory.Services.GetRequiredService<LexwareChangeSyncJob>().RunOnceAsync(Ct);

    /// <summary>Vollständiger Kundenabgleich wie „Jetzt abgleichen“, aber im Test abgewartet.</summary>
    private async Task<LexwareCustomerSyncResult> SyncAsync() =>
        (await _factory.Services.GetRequiredService<LexwareCustomerSyncRunner>().RunAsync(true, null, Ct)).ShouldNotBeNull();

    /// <summary>Zeit vorstellen und neu anmelden (die Anmeldung im Test läuft sonst ab).</summary>
    private async Task AdvanceAsync(TimeSpan by)
    {
        _factory.Clock.Advance(by);
        _admin.Dispose();
        _admin = await _factory.CreateClientAsAsync("admin" + ++_logins, StandardRoles.AdministratorId);
    }

    private int _logins;

    /// <summary>Uhr auf eine feste Tageszeit (UTC) vorstellen, wie ein Testlauf zu dieser Uhrzeit.</summary>
    private async Task StartAtAsync(string utc)
    {
        _factory.Clock.AdvanceToUtc(ClockExtensions.Utc(utc));
        await AdvanceAsync(TimeSpan.Zero); // neu anmelden
    }

    /// <summary>Alle Aufrufe an Kontakte (Artikel und Belege laufen unabhängig vom Kundenabgleich).</summary>
    private int ContactCalls => _lexware.Calls.Count(c => c.Path.StartsWith("/v1/contacts", StringComparison.Ordinal));

    private int ContactListCalls => _lexware.Calls.Count(c => c.Method == "GET" && c.Path == "/v1/contacts");

    private async Task<Guid> CustomerAsync(string name, string? email = null, string? street = null, string? postalCode = null, string? city = null)
    {
        var id = Guid.CreateVersion7();
        await SendAsync<JsonObject>(HttpMethod.Post, "/api/v1/contacts",
            new { lexwareCreateAnyway = true, id, kind = "company", name, email, street, postalCode, city }, HttpStatusCode.Created);
        return id;
    }

    private async Task EditCustomerAsync(Guid id, Action<JsonObject> change)
    {
        var customer = await SendAsync<JsonObject>(HttpMethod.Get, $"/api/v1/contacts/{id}");
        change(customer);
        if (customer["email"]?.GetValue<string>() is { } email)
        {
            customer["emails"] = new JsonArray(new JsonObject { ["address"] = email });
        }

        await SendAsync<JsonObject>(HttpMethod.Put, $"/api/v1/contacts/{id}", customer);
    }

    private async Task<(Guid Customer, string Lexware)> LinkedPairAsync()
    {
        var lexware = _lexware.AddContact("Huber Bau GmbH", email: "info@huber.example", street: "Altweg 1", zip: "83022", city: "Rosenheim");
        var customer = await CustomerAsync("Huber Bau GmbH", "info@huber.example", "Altweg 1", "83022", "Rosenheim");
        (await SendAsync<CustomerLexwareResponse>(HttpMethod.Post, $"/api/v1/lexware/customers/{customer}/link", new { lexwareContactId = lexware }))
            .Sync!.State.ShouldBe("synced");
        return (customer, lexware);
    }

    private JsonObject Billing(string id) => _lexware.Contacts[id]["addresses"]!["billing"]![0]!.AsObject();

    [Fact]
    public async Task Settings_StoreModeAndImportSwitch_AndShowStatus()
    {
        var initial = await SendAsync<LexwareSettingsResponse>(HttpMethod.Get, Settings);
        (initial.CustomerSync, initial.ImportNewContacts).ShouldBe((LexwareCustomerSync.Immediate, false));
        initial.CustomerSyncStatus!.LastAt.ShouldBeNull();

        var saved = await ConfigureAsync("interval", importNewContacts: true);
        (saved.CustomerSync, saved.ImportNewContacts).ShouldBe((LexwareCustomerSync.Interval, true));
        var status = await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Get, Status);
        (status.Mode, status.ImportNewContacts, status.Running, status.LastAt).ShouldBe((LexwareCustomerSync.Interval, true, false, null));
        status.NextAt.ShouldNotBeNull(); // noch nie abgeglichen: sofort fällig

        // Andere Einstellungen speichern lässt den Kundenabgleich unverändert.
        (await SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { autoAssign = true })).CustomerSync.ShouldBe(LexwareCustomerSync.Interval);
        (await ConfigureAsync("off")).CustomerSyncStatus!.NextAt.ShouldBeNull();
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().Where(e => e.Action == "lexware.settings_changed").ToListAsync(Ct)))
            .ShouldContain(e => e.Details != null && e.Details.Contains("Interval", StringComparison.Ordinal));
    }

    // Uhrzeiten eines Testlaufs (UTC): vor, in und nach dem nächtlichen Fenster sowie mittags. Der Zeitplan hängt nicht davon
    // ab; der nächtliche Abgleich ist hier aus und hat einen eigenen Test (Nightly_RunsOncePerNight_InItsWindowOnly_AlsoWithSyncOff).
    [Theory]
    [InlineData("00:28")]
    [InlineData("02:31")]
    [InlineData("05:45")]
    [InlineData("12:00")]
    public async Task Interval_RunsFullSyncEveryTwoHours_AndNothingInBetween(string start)
    {
        await StartAtAsync(start);
        await ConfigureAsync("interval", nightlyReconcile: false);
        var (customer, lexware) = await LinkedPairAsync();

        var first = (await TickAsync()).ShouldNotBeNull();
        (first.Active, first.Full).ShouldBe((true, true));
        var status = await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Get, Status);
        status.LastAt!.Value.ShouldBe(_factory.Clock.GetUtcNow(), TimeSpan.FromMilliseconds(1));
        status.LastResult.ShouldStartWith("0 Kunden übernommen, ");
        status.NextAt!.Value.ShouldBe(_factory.Clock.GetUtcNow() + TimeSpan.FromHours(2), TimeSpan.FromMilliseconds(1));
        status.ContactsCount.ShouldBe(1);

        // Eine Änderung in EstrichONE wartet bis zum nächsten Abgleich; dazwischen fragt EstrichONE Lexware Office nicht.
        await EditCustomerAsync(customer, c => c["street"] = "Neuweg 2");
        var calls = ContactCalls;
        await AdvanceAsync(TimeSpan.FromMinutes(90));
        (await TickAsync()).ShouldNotBeNull().Full.ShouldBeFalse();
        ContactCalls.ShouldBe(calls);
        Billing(lexware)["street"]!.GetValue<string>().ShouldBe("Altweg 1");

        await AdvanceAsync(TimeSpan.FromMinutes(31));
        (await TickAsync()).ShouldNotBeNull().Full.ShouldBeTrue();
        Billing(lexware)["street"]!.GetValue<string>().ShouldBe("Neuweg 2");
    }

    [Theory]
    [InlineData("00:28")]
    [InlineData("02:31")]
    [InlineData("05:45")]
    [InlineData("12:00")]
    public async Task Off_DoesNotSync_ButManualRunStillWorks(string start)
    {
        await StartAtAsync(start);
        await ConfigureAsync("off", nightlyReconcile: false);
        var (customer, lexware) = await LinkedPairAsync();
        await EditCustomerAsync(customer, c => c["street"] = "Neuweg 2");
        var calls = ContactCalls;

        (await TickAsync()).ShouldNotBeNull().Active.ShouldBeFalse();
        await AdvanceAsync(TimeSpan.FromHours(3));
        (await TickAsync()).ShouldNotBeNull().Active.ShouldBeFalse();
        ContactCalls.ShouldBe(calls);
        (await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Get, Status)).LastAt.ShouldBeNull();

        (await SyncAsync()).Active.ShouldBeTrue();
        Billing(lexware)["street"]!.GetValue<string>().ShouldBe("Neuweg 2");
    }

    /// <summary>
    /// Der nächtliche Abgleich hat einen eigenen Schalter und läuft gewollt auch bei „Aus“, aber nur in seinem Fenster
    /// (02:30 Europe/Berlin, bis drei Stunden nachgeholt) und genau einmal je Nacht, gleich zu welcher Uhrzeit der Server startet.
    /// </summary>
    [Theory]
    [InlineData("00:28")]
    [InlineData("02:31")]
    [InlineData("05:45")]
    [InlineData("12:00")]
    public async Task Nightly_RunsOncePerNight_InItsWindowOnly_AlsoWithSyncOff(string start)
    {
        await StartAtAsync(start);
        await ConfigureAsync("off");
        var (customer, lexware) = await LinkedPairAsync();
        await EditCustomerAsync(customer, c => c["street"] = "Neuweg 2");

        // 24 Stunden in Schritten von 30 Minuten (start bis start + 21 h; mit drei Stunden Nachholzeit genau eine geplante Zeit).
        var runs = new List<DateTimeOffset>();
        var calls = ContactCalls;
        for (var step = 0; step <= 42; step++)
        {
            (await TickAsync()).ShouldNotBeNull().Active.ShouldBeFalse();
            if (ContactCalls != calls)
            {
                runs.Add(_factory.Clock.GetUtcNow());
                calls = ContactCalls;
            }

            _factory.Clock.Advance(TimeSpan.FromMinutes(30));
        }

        var berlin = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(runs.ShouldHaveSingleItem(), LexwareNightly.Berlin).DateTime);
        berlin.IsBetween(new TimeOnly(2, 30), new TimeOnly(5, 30)).ShouldBeTrue($"Nächtlicher Lauf um {berlin} (Europe/Berlin)");
        // Nur in EstrichONE geänderte Werte gehen in der eingestellten Richtung nach Lexware Office (siehe Handbuch).
        Billing(lexware)["street"]!.GetValue<string>().ShouldBe("Neuweg 2");
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(e => e.Action == "lexware.customers_reconciled", Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Immediate_PushesAnEditRightAway_WithoutFullReload()
    {
        var (customer, lexware) = await LinkedPairAsync();
        (await TickAsync()).ShouldNotBeNull().Full.ShouldBeTrue();
        var runner = _factory.Services.GetRequiredService<LexwareCustomerSyncRunner>();
        await runner.WaitAsync(TimeSpan.Zero, Ct); // Signal aus dem Anlegen verbrauchen
        (await runner.WaitAsync(TimeSpan.Zero, Ct)).ShouldBeFalse();

        await EditCustomerAsync(customer, c => c["street"] = "Neuweg 2");
        // Das Speichern weckt den Hintergrunddienst sofort.
        (await runner.WaitAsync(TimeSpan.Zero, Ct)).ShouldBeTrue();
        var lists = ContactListCalls;
        var run = (await TickAsync()).ShouldNotBeNull();
        (run.Full, run.Checked).ShouldBe((false, 1));
        Billing(lexware)["street"]!.GetValue<string>().ShouldBe("Neuweg 2");
        ContactListCalls.ShouldBe(lists, "Nur der geänderte Kunde, ohne die ganze Kontaktliste neu zu laden.");

        // Spätestens nach 15 Minuten folgt zur Sicherheit ein vollständiger Abgleich.
        await AdvanceAsync(TimeSpan.FromMinutes(16));
        (await TickAsync()).ShouldNotBeNull().Full.ShouldBeTrue();
    }

    [Fact]
    public async Task ConflictRule_OneSidedChangesWin_BothSidedChangesWaitForDecision()
    {
        // Konfliktregel „Abweichung zur Entscheidung“: beidseitige Änderungen bleiben offen.
        await SendAsync<LexwareSettingsResponse>(HttpMethod.Put, Settings, new { conflictRule = "decide" });
        var (customer, lexware) = await LinkedPairAsync();
        await SyncAsync();

        // Nur in Lexware Office geändert: EstrichONE übernimmt. In beiden Systemen verschieden geändert: niemand gewinnt.
        _lexware.Edit(lexware, c => c["addresses"]!["billing"]![0]!["city"] = "Kolbermoor");
        _lexware.Edit(lexware, c => c["addresses"]!["billing"]![0]!["street"] = "Lexweg 5");
        await EditCustomerAsync(customer, c => c["street"] = "Estrichweg 7");

        await SyncAsync();
        var local = await SendAsync<JsonObject>(HttpMethod.Get, $"/api/v1/contacts/{customer}");
        local["city"]!.GetValue<string>().ShouldBe("Kolbermoor");
        local["street"]!.GetValue<string>().ShouldBe("Estrichweg 7");
        Billing(lexware)["street"]!.GetValue<string>().ShouldBe("Lexweg 5");
        var state = await SendAsync<CustomerLexwareResponse>(HttpMethod.Get, $"/api/v1/lexware/customers/{customer}");
        state.Sync!.State.ShouldBe("deviations");
        state.Sync.Deviations.ShouldHaveSingleItem().Field.ShouldBe("street");
    }

    [Fact]
    public async Task NewContacts_AreImportedOnce_DuplicatesStayOpen_NothingIsDeletedInLexware()
    {
        await ConfigureAsync("immediate", importNewContacts: true);
        var existing = await CustomerAsync("Schmid Estrich GmbH", "info@schmid.example");
        var (linkedCustomer, linkedLexware) = await LinkedPairAsync();
        _lexware.AddContact("Neubau Weber KG", email: "info@weber.example", zip: "83022", city: "Rosenheim");
        _lexware.AddContact("Fliesen Brandl", email: "post@brandl.example");
        _lexware.AddContact("Schmid Estrich GmbH", email: "info@schmid.example"); // mögliche Dublette
        var archived = _lexware.AddContact("Alt und Archiviert GmbH");
        _lexware.Edit(archived, c => c["archived"] = true);
        var before = await DbAsync(db => db.Set<Contact>().CountAsync(Ct));

        var first = await SyncAsync();
        (first.Imported, first.Duplicates, first.Failed, first.Error).ShouldBe((2, 1, 0, null));
        (await DbAsync(db => db.Set<Contact>().CountAsync(Ct))).ShouldBe(before + 2);
        var weber = await DbAsync(db => db.Set<Contact>().AsNoTracking().SingleAsync(c => c.Name == "Neubau Weber KG", Ct));
        (await DbAsync(db => db.Set<LexwareContactLink>().AnyAsync(l => l.ContactId == weber.Id, Ct))).ShouldBeTrue();
        var text = (await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Get, Status)).LastResult!;
        text.ShouldStartWith("2 Kunden übernommen, ");
        text.ShouldEndWith(", 1 mögliche Dublette offen");

        // Ein zweiter Lauf legt nichts doppelt an.
        var second = await SyncAsync();
        (second.Imported, second.Duplicates).ShouldBe((0, 1));
        (await DbAsync(db => db.Set<Contact>().CountAsync(Ct))).ShouldBe(before + 2);

        // Verschwindet ein Kontakt in Lexware Office, wird nur der verknüpfte Kunde ohne Bauakte in EstrichONE gelöscht;
        // in Lexware Office wird nie etwas gelöscht oder archiviert, nicht verknüpfte Kunden bleiben.
        _lexware.Contacts.TryRemove(linkedLexware, out _);
        await AdvanceAsync(TimeSpan.FromMinutes(16));
        await TickAsync();
        await SyncAsync();
        (await DbAsync(db => db.Set<Contact>().IgnoreQueryFilters().AnyAsync(c => c.Id == linkedCustomer && c.DeletedAt != null, Ct))).ShouldBeTrue();
        (await DbAsync(db => db.Set<Contact>().IgnoreQueryFilters().AnyAsync(c => c.Id == existing && c.DeletedAt == null, Ct))).ShouldBeTrue();
        _lexware.Calls.ShouldNotContain(c => c.Method == "DELETE");
        _lexware.Contacts.Where(c => c.Key != archived).ShouldAllBe(c => !c.Value["archived"]!.GetValue<bool>());
        (await DbAsync(db => db.Set<Contact>().AnyAsync(c => c.Name == "Alt und Archiviert GmbH", Ct))).ShouldBeFalse();
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(e => e.Action == "lexware.customers_synced", Ct))).ShouldBeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task ImportSwitchOff_ImportsNothing()
    {
        _lexware.AddContact("Neubau Weber KG", email: "info@weber.example");
        var before = await DbAsync(db => db.Set<Contact>().CountAsync(Ct));
        (await SyncAsync()).Imported.ShouldBe(0);
        (await DbAsync(db => db.Set<Contact>().CountAsync(Ct))).ShouldBe(before);
    }

    [Fact]
    public async Task Errors_AreStoredAndShown_AndClearedByTheNextRun()
    {
        await ConfigureAsync("interval");
        _lexware.Raw["/v1/contacts"] = (503, "");
        var run = (await TickAsync()).ShouldNotBeNull();
        run.Error.ShouldNotBeNull();
        var failed = await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Get, Status);
        failed.LastError.ShouldNotBeNull();
        failed.LastAt.ShouldNotBeNull();
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(e => e.Action == "lexware.customers_synced", Ct))).ShouldBe(1);

        // Nach der Pause und dem Abstand versucht es der nächste Lauf erneut.
        _lexware.Raw.Clear();
        await AdvanceAsync(TimeSpan.FromHours(2) + TimeSpan.FromMinutes(1));
        (await TickAsync()).ShouldNotBeNull().Error.ShouldBeNull();
        (await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Get, Status)).LastError.ShouldBeNull();
    }

    [Fact]
    public async Task RunNow_StartsInBackground_OnlyOneAtATime()
    {
        _lexware.HoldContactList = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Post, Status + "/run", expected: HttpStatusCode.Accepted);
        started.Running.ShouldBeTrue();
        var runner = _factory.Services.GetRequiredService<LexwareCustomerSyncRunner>();
        for (var i = 0; i < 200 && !runner.Running; i++)
        {
            await Task.Delay(10, Ct);
        }

        runner.Running.ShouldBeTrue();
        using (var second = await _admin.PostAsync(Status + "/run", null, Ct))
        {
            second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await second.Content.ReadAsStringAsync(Ct)).ShouldContain("SYNC_RUNNING");
        }

        (await TickAsync()).ShouldBeNull(); // der Hintergrunddienst wartet, statt doppelt zu laufen
        _lexware.HoldContactList.SetResult();
        for (var i = 0; i < 500 && runner.Running; i++)
        {
            await Task.Delay(10, Ct);
        }

        var status = await SendAsync<LexwareCustomerSyncStatus>(HttpMethod.Get, Status);
        (status.Running, status.LastError).ShouldBe((false, null));
        status.LastAt.ShouldNotBeNull();
        (await DbAsync(db => db.Set<AuditEvent>().AsNoTracking().CountAsync(e => e.Action == "lexware.customers_synced", Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task RunNow_NeedsSettingsPermission()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var role = Role.Create(Guid.CreateVersion7(), "Rolle Büro", "", isSystem: false, [EstrichOne.Api.Modules.Access.Exports.Permissions.LexwareContacts]);
        db.Add(role);
        await db.SaveChangesAsync(Ct);
        using var office = await _factory.CreateClientAsAsync("buero", role.Id);
        using var response = await office.PostAsync(Status + "/run", null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var read = await office.GetAsync(Status, Ct);
        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task LocalContactList_ReplacesLiveReloads_WhileSyncIsOn()
    {
        _lexware.AddContact("Neubau Weber KG");
        await SyncAsync();
        var lists = ContactListCalls;

        // Nach Ablauf des kurzen Zwischenspeichers liest EstrichONE die lokale Kontaktliste, statt sie seitenweise neu zu laden.
        await AdvanceAsync(TimeSpan.FromMinutes(6));
        await SendAsync<LexwareReconciliationResponse>(HttpMethod.Get, Settings + "/reconciliation");
        ContactListCalls.ShouldBe(lists);

        // Ohne Kundenabgleich wie bisher live.
        await ConfigureAsync("off");
        await AdvanceAsync(TimeSpan.FromMinutes(6));
        await SendAsync<LexwareReconciliationResponse>(HttpMethod.Get, Settings + "/reconciliation");
        ContactListCalls.ShouldBe(lists + 1);
    }
}
