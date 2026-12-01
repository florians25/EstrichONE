using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Bauakten;

/// <summary>
/// Phase der Bauakte: Abbildung auf den groben Status für ältere Clients, Schreiben alter Status, Filter, automatische
/// Statuswechsel ohne Lexware Office (Planung, Räume, CM-Messung) und die Migration der Bestandsdaten.
/// </summary>
public sealed class BauaktePhaseTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private ApiFactory _factory = null!;
    private HttpClient _office = null!;
    private HttpClient _site = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        _site = await _factory.CreateClientAsAsync("baustelle", StandardRoles.SiteWorkerId);
    }

    public async ValueTask DisposeAsync()
    {
        _office.Dispose();
        _site.Dispose();
        await _factory.DisposeAsync();
    }

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), Berlin).DateTime);

    private async Task<BauakteDetail> CreateAsync(object? extra = null, string title = "EFH Phase")
    {
        var id = Guid.CreateVersion7();
        var body = new JsonObject { ["id"] = id, ["title"] = title };
        if (extra is not null)
        {
            foreach (var (key, value) in JsonSerializerNode(extra))
            {
                body[key] = value?.DeepClone();
            }
        }

        using var response = await _office.PostAsJsonAsync("/api/v1/bauakten", body, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
    }

    private static JsonObject JsonSerializerNode(object value) => (JsonObject)System.Text.Json.JsonSerializer.SerializeToNode(value, TestJson.Options)!;

    private async Task<BauakteDetail> GetAsync(Guid id) => (await _office.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{id}", TestJson.Options, Ct))!;

    private async Task<BauakteDetail> PutAsync(BauakteDetail current, object changes)
    {
        var body = new JsonObject
        {
            ["title"] = current.Title, ["status"] = System.Text.Json.JsonSerializer.SerializeToNode(current.Status, TestJson.Options),
            ["customerId"] = null, ["responsibleUserId"] = current.ResponsibleUserId,
        };
        foreach (var (key, value) in JsonSerializerNode(changes))
        {
            body[key] = value?.DeepClone();
        }

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{current.Id}") { Content = JsonContent.Create(body) };
        request.Headers.IfMatch.Add(new System.Net.Http.Headers.EntityTagHeaderValue($"\"{current.Version}\""));
        using var response = await _office.SendAsync(request, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options, Ct))!;
    }

    private async Task<List<string>> HistoryAsync(Guid id) =>
        (await _office.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{id}/history", TestJson.Options, Ct))!.Select(h => h.Text).ToList();

    // ---------- Modell ----------

    [Theory]
    [InlineData(BauaktePhase.Inquiry, BauakteStatus.Inquiry)]
    [InlineData(BauaktePhase.Quoted, BauakteStatus.Inquiry)]
    [InlineData(BauaktePhase.Ordered, BauakteStatus.Planned)]
    [InlineData(BauaktePhase.Planned, BauakteStatus.Planned)]
    [InlineData(BauaktePhase.Paused, BauakteStatus.Planned)]
    [InlineData(BauaktePhase.InProgress, BauakteStatus.InProgress)]
    [InlineData(BauaktePhase.Drying, BauakteStatus.Drying)]
    [InlineData(BauaktePhase.ReadyForCovering, BauakteStatus.Drying)]
    [InlineData(BauaktePhase.Accepted, BauakteStatus.InProgress)]
    [InlineData(BauaktePhase.Invoiced, BauakteStatus.InProgress)]
    [InlineData(BauaktePhase.Review, BauakteStatus.InProgress)]
    [InlineData(BauaktePhase.Completed, BauakteStatus.Completed)]
    [InlineData(BauaktePhase.Declined, BauakteStatus.Cancelled)]
    [InlineData(BauaktePhase.Cancelled, BauakteStatus.Cancelled)]
    public void EveryPhase_HasCoarseStatusForOlderClients(BauaktePhase phase, BauakteStatus status)
    {
        BauaktePhases.ToStatus(phase).ShouldBe(status);
        var bauakte = Bauakte.Create(Guid.CreateVersion7(), "Phase", Guid.CreateVersion7());
        bauakte.ChangePhase(phase);
        bauakte.Status.ShouldBe(status);
        BauaktePhases.Name(phase).ShouldNotBeNullOrWhiteSpace();

        // Ein älterer Client schreibt den unveränderten Status zurück: Die Phase bleibt.
        bauakte.ChangeStatus(status);
        bauakte.Phase.ShouldBe(phase);
    }

    [Fact]
    public void OldClientWritesDifferentStatus_SetsMatchingPhase()
    {
        var bauakte = Bauakte.Create(Guid.CreateVersion7(), "Phase", Guid.CreateVersion7());
        bauakte.Phase.ShouldBe(BauaktePhase.Ordered);
        bauakte.Status.ShouldBe(BauakteStatus.Planned);
        bauakte.ChangePhase(BauaktePhase.ReadyForCovering);
        bauakte.ChangeStatus(BauakteStatus.InProgress);
        bauakte.Phase.ShouldBe(BauaktePhase.InProgress);
        bauakte.ChangeStatus(BauakteStatus.Completed);
        bauakte.Phase.ShouldBe(BauaktePhase.Completed);
    }

    [Fact]
    public void AutoRules_OnlyForward_SpecialPhasesUntouched_CompletingNeverAutomatic()
    {
        BauakteAutoRules.Allowed(BauakteAutoRule.Ordered, BauaktePhase.Quoted).ShouldBeTrue();
        BauakteAutoRules.Allowed(BauakteAutoRule.Ordered, BauaktePhase.Declined).ShouldBeTrue();
        BauakteAutoRules.Allowed(BauakteAutoRule.Ordered, BauaktePhase.InProgress).ShouldBeFalse();
        BauakteAutoRules.Allowed(BauakteAutoRule.Scheduled, BauaktePhase.Ordered).ShouldBeTrue();
        BauakteAutoRules.Allowed(BauakteAutoRule.Scheduled, BauaktePhase.Inquiry).ShouldBeFalse();
        BauakteAutoRules.Allowed(BauakteAutoRule.Scheduled, BauaktePhase.Inquiry, scheduledFromInquiry: true).ShouldBeTrue();
        BauakteAutoRules.Allowed(BauakteAutoRule.Started, BauaktePhase.Drying).ShouldBeFalse();
        BauakteAutoRules.Allowed(BauakteAutoRule.ReadyForCovering, BauaktePhase.Planned).ShouldBeTrue();
        BauakteAutoRules.Allowed(BauakteAutoRule.ReadyForCovering, BauaktePhase.Accepted).ShouldBeFalse();
        BauakteAutoRules.Allowed(BauakteAutoRule.Accepted, BauaktePhase.Invoiced).ShouldBeFalse();
        BauakteAutoRules.Allowed(BauakteAutoRule.Invoiced, BauaktePhase.Ordered).ShouldBeTrue();
        BauakteAutoRules.Allowed(BauakteAutoRule.Invoiced, BauaktePhase.Ordered, minimum: BauaktePhase.InProgress).ShouldBeFalse();
        BauakteAutoRules.Allowed(BauakteAutoRule.Paid, BauaktePhase.Planned).ShouldBeFalse();
        BauakteAutoRules.Allowed(BauakteAutoRule.Paid, BauaktePhase.Invoiced).ShouldBeTrue();
        foreach (var rule in Enum.GetValues<BauakteAutoRule>())
        {
            BauakteAutoRules.Target(rule).ShouldNotBe(BauaktePhase.Completed);
            foreach (var special in new[] { BauaktePhase.Paused, BauaktePhase.Cancelled, BauaktePhase.Completed })
            {
                BauakteAutoRules.Allowed(rule, special).ShouldBeFalse();
            }
        }
    }

    // ---------- API und ältere Clients ----------

    [Fact]
    public async Task Api_PhaseIsReadAndWritten_OldClientsKeepWorkingWithStatus()
    {
        var created = await CreateAsync(new { phase = "quoted" });
        created.Phase.ShouldBe(BauaktePhase.Quoted);
        created.Status.ShouldBe(BauakteStatus.Inquiry);
        (await CreateAsync()).Phase.ShouldBe(BauaktePhase.Ordered);
        (await CreateAsync(new { status = "inquiry" })).Phase.ShouldBe(BauaktePhase.Inquiry);

        var ready = await PutAsync(created, new { phase = "readyForCovering" });
        ready.Phase.ShouldBe(BauaktePhase.ReadyForCovering);
        ready.Status.ShouldBe(BauakteStatus.Drying);

        // Älterer Client: sendet den gelesenen Status zurück (ohne Phase) und ändert nur die Bezeichnung.
        var renamed = await PutAsync(ready, new { title = "EFH Phase neu", status = "drying" });
        renamed.Phase.ShouldBe(BauaktePhase.ReadyForCovering);
        // Älterer Client setzt einen anderen Status: passende Phase.
        var started = await PutAsync(renamed, new { status = "inProgress" });
        started.Phase.ShouldBe(BauaktePhase.InProgress);

        var paused = await PutAsync(started, new { phase = "paused" });
        paused.Status.ShouldBe(BauakteStatus.Planned);
        (await HistoryAsync(paused.Id)).ShouldContain(h => h.Contains("„In Ausführung“ auf „Pausiert“", StringComparison.Ordinal));

        var list = await _office.GetFromJsonAsync<JsonObject>("/api/v1/bauakten?phase=paused", Ct);
        list!["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).ShouldBe([paused.Id]);
        list["items"]![0]!["phase"]!.GetValue<string>().ShouldBe("paused");
        (await _office.GetAsync(new Uri("/api/v1/bauakten?phase=unbekannt", UriKind.Relative), Ct)).StatusCode.ShouldBe(System.Net.HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Sync_NewAppsSetPhase_OldAppsSetStatus_PullCarriesBoth()
    {
        var id = Guid.CreateVersion7();
        (await _site.PushAsync(SyncClient.Op("bauakte.create", id, new { title = "Sync Phase" }))).Results.Single().Status.ShouldBe(SyncOperationStatus.Applied);

        var phased = (await _site.PushAsync(SyncClient.Op("bauakte.setStatus", id, new { phase = "readyForCovering", basePhase = "ordered", status = "drying" })))
            .Results.Single();
        phased.Status.ShouldBe(SyncOperationStatus.Applied);
        phased.Entity!["phase"]!.GetValue<string>().ShouldBe("readyForCovering");
        phased.Entity["status"]!.GetValue<string>().ShouldBe("drying");

        // Veralteter Stand des Geräts: abgelehnt statt überschrieben.
        var outdated = (await _site.PushAsync(SyncClient.Op("bauakte.setStatus", id, new { phase = "inProgress", basePhase = "planned" }))).Results.Single();
        outdated.Code.ShouldBe("STATUS_CHANGED");

        // Ältere App: gleicher grober Status, Phase bleibt; anderer Status setzt die passende Phase.
        (await _site.PushAsync(SyncClient.Op("bauakte.setStatus", id, new { status = "drying", baseStatus = "drying" }))).Results.Single()
            .Entity!["phase"]!.GetValue<string>().ShouldBe("readyForCovering");
        var update = (await _site.PushAsync(SyncClient.Op("bauakte.update", id, new
        {
            changes = new { title = "Sync Phase 2", status = "drying" }, @base = new { title = "Sync Phase", status = "drying" },
        }))).Results.Single();
        update.Entity!["phase"]!.GetValue<string>().ShouldBe("readyForCovering");
        var old = (await _site.PushAsync(SyncClient.Op("bauakte.setStatus", id, new { status = "inProgress", baseStatus = "drying" }))).Results.Single();
        old.Entity!["phase"]!.GetValue<string>().ShouldBe("inProgress");

        // Neue App über bauakte.update mit Phase.
        var viaUpdate = (await _site.PushAsync(SyncClient.Op("bauakte.update", id, new
        {
            changes = new { phase = "paused" }, @base = new { phase = "inProgress" },
        }))).Results.Single();
        viaUpdate.Entity!["phase"]!.GetValue<string>().ShouldBe("paused");
        viaUpdate.Entity["status"]!.GetValue<string>().ShouldBe("planned");

        var pulled = (await _site.PullUntilAsync(null, changes => changes.Any(c => c.Id == id))).Changes.Last(c => c.Id == id);
        pulled.Data!["phase"]!.GetValue<string>().ShouldBe("paused");
        pulled.Data["status"]!.GetValue<string>().ShouldBe("planned");
    }

    // ---------- Automatische Statuswechsel ohne Lexware Office ----------

    [Fact]
    public async Task Planning_FirstAssignmentSchedules_AssignmentDayStarts_RuleOnlyOnce()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var worker = await _factory.CreateUserAsync("kolonne", roleIds: StandardRoles.SiteWorkerId);
        var bauakte = await CreateAsync();
        using (var saved = await admin.PutAsJsonAsync($"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = bauakte.Id, day = Today.AddDays(1), activity = "Estrich", startTime = "07:00:00", userIds = new[] { worker.Id },
        }, Ct))
        {
            saved.IsSuccessStatusCode.ShouldBeTrue(await saved.Content.ReadAsStringAsync(Ct));
        }

        var planned = await GetAsync(bauakte.Id);
        planned.Phase.ShouldBe(BauaktePhase.Planned);
        (await HistoryAsync(bauakte.Id)).ShouldContain("Automatisch: Erster Einsatz eingeplant. Status von „Beauftragt“ auf „Geplant“ gesetzt.");

        var job = _factory.Services.GetRequiredService<BauakteAutoStartJob>();
        (await job.RunOnceAsync(Ct)).ShouldBe(0);
        // Einsatztag: Der Lauf im Hintergrund kann mit der vorgestellten Uhr schon zuvorkommen; das Ergebnis zählt.
        _factory.Clock.Advance(TimeSpan.FromDays(1));
        // Nach einem Tag ist die Sitzung abgelaufen: neu anmelden.
        _office.Dispose();
        _office = await _factory.CreateClientAsAsync("buero2", StandardRoles.OfficeId);
        try
        {
            await job.RunOnceAsync(Ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Gleichzeitig mit dem Lauf im Hintergrund geändert: Der hat gewonnen.
        }

        var started = await GetAsync(bauakte.Id);
        started.Phase.ShouldBe(BauaktePhase.InProgress);
        (await HistoryAsync(bauakte.Id)).ShouldContain("Automatisch: Erster Einsatztag erreicht. Status von „Geplant“ auf „In Ausführung“ gesetzt.");

        // Von Hand zurück: Die Regel greift nicht erneut.
        await PutAsync(started, new { phase = "planned" });
        (await job.RunOnceAsync(Ct)).ShouldBe(0);
        (await GetAsync(bauakte.Id)).Phase.ShouldBe(BauaktePhase.Planned);

        // Eine Anfrage wird durch Einplanen nur mit der Einstellung „auch aus Anfrage“ geplant.
        var inquiry = await CreateAsync(new { status = "inquiry" });
        using var planner = await _factory.CreateClientAsAsync("admin2", StandardRoles.AdministratorId);
        (await planner.PutAsJsonAsync($"/api/v1/planning/assignments/{Guid.CreateVersion7()}", new
        {
            bauakteId = inquiry.Id, day = Today.AddDays(3), activity = "Erstbegehung", startTime = "08:00:00", userIds = new[] { worker.Id },
        }, Ct)).EnsureSuccessStatusCode();
        (await GetAsync(inquiry.Id)).Phase.ShouldBe(BauaktePhase.Inquiry);
    }

    [Fact]
    public async Task RoomsAndCmMeasurement_AdvanceToDryingAndReadyForCovering()
    {
        var bauakte = await CreateAsync();
        await PutAsync(bauakte, new { phase = "inProgress" });
        var rooms = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };
        async Task Room(Guid roomId, string name, string status) =>
            (await _office.PutAsJsonAsync($"/api/v1/bauakten/{bauakte.Id}/rooms/{roomId}", new { id = roomId, name, areaSquareMeters = 20m, status }, Ct))
                .EnsureSuccessStatusCode();
        await Room(rooms[0], "Wohnen", "planned");
        await Room(rooms[1], "Bad", "planned");
        await Room(rooms[0], "Wohnen", "laid");
        (await GetAsync(bauakte.Id)).Phase.ShouldBe(BauaktePhase.InProgress);
        await Room(rooms[1], "Bad", "laid");
        (await GetAsync(bauakte.Id)).Phase.ShouldBe(BauaktePhase.Drying);
        (await HistoryAsync(bauakte.Id)).ShouldContain("Automatisch: Estrich in allen Räumen eingebracht. Status von „In Ausführung“ auf „Trocknung“ gesetzt.");

        var cm = (await _office.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
        {
            bauakteId = bauakte.Id, kind = "cmMeasurement", location = "Wohnen", binder = "cement", heated = false, thicknessMm = 65, measuredCmPercent = 1.5,
        }))).Results.Single();
        cm.Status.ShouldBe(SyncOperationStatus.Applied, cm.Message);
        (await GetAsync(bauakte.Id)).Phase.ShouldBe(BauaktePhase.ReadyForCovering);
        (await HistoryAsync(bauakte.Id)).ShouldContain(h => h.StartsWith("Automatisch: CM-Messung belegreif", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Settings_HaveAllRules_DefaultsOn_ExceptUnclearOnes()
    {
        var settings = (await _office.GetFromJsonAsync<SystemSettingsResponse>("/api/v1/settings", TestJson.Options, Ct))!.Settings;
        var rules = settings.Bauakte.AutoPhase.ShouldNotBeNull();
        rules.QuoteSent.ShouldBeTrue();
        rules.Ordered.ShouldBeTrue();
        rules.Scheduled.ShouldBeTrue();
        rules.Started.ShouldBeTrue();
        rules.Accepted.ShouldBeTrue();
        rules.Paid.ShouldBeTrue();
        rules.SiteActivity.ShouldBeFalse();
        rules.ScheduledFromInquiry.ShouldBeFalse();
        settings.Bauakte.AutoCompleteAfterAcceptance.ShouldBeFalse();
        settings.Materials.ShowMaterialMasterWithLexware.ShouldBeFalse();
    }

    [Fact]
    public void PhaseKeys_MatchTheEnum_InFlowOrder()
    {
        Enum.GetValues<BauaktePhase>().Select(BauakteAutoStatus.PhaseKey).ShouldBe(BauaktePhaseKeys.All);
        BauaktePhaseKeys.Required.ShouldBe(["ordered", "inProgress", "completed", "cancelled"]);
    }

    [Fact]
    public async Task StatusConfiguration_DefaultAllEnabled_RequiredStay_DisabledTargetsDoNotSwitch_ExistingPhaseKept()
    {
        using var admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        var response = (await admin.GetFromJsonAsync<SystemSettingsResponse>("/api/v1/settings", TestJson.Options, Ct))!;
        response.Settings.Bauakte.EnabledPhases.ShouldBe(BauaktePhaseKeys.All);

        // Schon in „Trocknung“: Die Bauakte behält den Status, auch wenn er danach deaktiviert wird.
        var drying = await CreateAsync(title: "EFH Trocknung");
        drying = await PutAsync(drying, new { phase = "drying" });

        // Deaktivieren: Pflichtstatus und unbekannte Schlüssel werden ignoriert.
        var changed = response.Settings with
        {
            Bauakte = response.Settings.Bauakte with { DisabledPhases = ["drying", "readyForCovering", "ordered", "completed", "unbekannt"] },
        };
        using (var saved = await admin.PutAsJsonAsync("/api/v1/settings", new { settings = changed, version = response.Version }, Ct))
        {
            saved.IsSuccessStatusCode.ShouldBeTrue(await saved.Content.ReadAsStringAsync(Ct));
        }

        var read = (await _office.GetFromJsonAsync<JsonObject>("/api/v1/settings", TestJson.Options, Ct))!["settings"]!["bauakte"]!;
        read["disabledPhases"]!.AsArray().Select(n => n!.GetValue<string>()).ShouldBe(["drying", "readyForCovering"]);
        var enabled = read["enabledPhases"]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
        enabled.ShouldNotContain("drying");
        enabled.ShouldContain("ordered");
        enabled.ShouldContain("completed");
        (await GetAsync(drying.Id)).Phase.ShouldBe(BauaktePhase.Drying);

        // Regel „Trocknung“ (alle Räume eingebracht) hat ein deaktiviertes Ziel: kein Wechsel, auch kein Sprung weiter.
        var bauakte = await CreateAsync();
        await PutAsync(bauakte, new { phase = "inProgress" });
        var room = Guid.CreateVersion7();
        (await _office.PutAsJsonAsync($"/api/v1/bauakten/{bauakte.Id}/rooms/{room}", new { id = room, name = "Wohnen", areaSquareMeters = 20m, status = "laid" }, Ct))
            .EnsureSuccessStatusCode();
        (await GetAsync(bauakte.Id)).Phase.ShouldBe(BauaktePhase.InProgress);
    }

    // ---------- Migration ----------

    [Fact]
    public async Task Migration_DerivesPhaseFromStatusAndReviewMark()
    {
        await using var factory = new ApiFactory(await postgres.CreateDatabaseAsync());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        var all = db.Database.GetMigrations().ToList();
        var target = all.Single(m => m.EndsWith("_BauaktePhasen", StringComparison.Ordinal));
        await migrator.MigrateAsync(all[all.IndexOf(target) - 1], Ct);

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO users (id, user_name, normalized_user_name, display_name, is_active, version, created_at, updated_at)
            VALUES ('01900000-0000-7000-8000-0000000000aa', 'phase', 'PHASE', 'Phase', true, 1, now(), now());
            INSERT INTO bauakten (id, title, status, created_by_user_id, version, created_at, updated_at, project, initial_inspection_waived, review_requested_at)
            VALUES ('01900000-0000-7000-8000-000000000001', 'Anfrage', 'Inquiry', '01900000-0000-7000-8000-0000000000aa', 1, now(), now(), '{{}}', false, NULL),
                   ('01900000-0000-7000-8000-000000000002', 'Läuft', 'InProgress', '01900000-0000-7000-8000-0000000000aa', 1, now(), now(), '{{}}', false, NULL),
                   ('01900000-0000-7000-8000-000000000003', 'Bezahlt', 'Drying', '01900000-0000-7000-8000-0000000000aa', 1, now(), now(), '{{}}', false, now()),
                   ('01900000-0000-7000-8000-000000000004', 'Fertig', 'Completed', '01900000-0000-7000-8000-0000000000aa', 1, now(), now(), '{{}}', false, NULL);
            """, Ct);

        await migrator.MigrateAsync(target, Ct);

        var rows = await db.Database.SqlQueryRaw<string>("SELECT title || '=' || phase || '/' || status AS \"Value\" FROM bauakten ORDER BY id").ToListAsync(Ct);
        rows.ShouldBe(["Anfrage=Inquiry/Inquiry", "Läuft=InProgress/InProgress", "Bezahlt=Review/InProgress", "Fertig=Completed/Completed"]);
    }
}
