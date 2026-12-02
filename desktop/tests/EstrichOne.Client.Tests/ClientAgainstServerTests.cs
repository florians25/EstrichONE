using System.Net;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Client.Tests;

/// <summary>Der Desktop-Client gegen die echte API (im Speicher) und PostgreSQL: Anmeldung, Erneuern, Bauakten, Planung, Helpdesk.</summary>
public sealed class ClientAgainstServerTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private EstrichOneClient NewClient(ITokenStore? tokens = null) =>
        new(new Uri("http://localhost"), tokens ?? new MemoryTokenStore(), _factory.Server.CreateHandler(), "Testrechner");

    [Fact]
    public async Task SignIn_AsDesktop_LoadsUserAndPermissions_WithoutDeviceApproval()
    {
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        using var client = NewClient();

        var info = await client.GetServerInfoAsync(TestContext.Current.CancellationToken);
        await client.SignInAsync("buero", AuthClient.DefaultPassword, TestContext.Current.CancellationToken);

        info.ServerName.ShouldBe("Estrichbau Test GmbH");
        client.User!.DisplayName.ShouldBe("Max Huber");
        client.Has("bauakten.edit").ShouldBeTrue();
        client.Has("users.manage").ShouldBeFalse();
        (await client.ListBauaktenAsync(cancellationToken: TestContext.Current.CancellationToken)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task WrongPassword_IsReadableError()
    {
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        using var client = NewClient();

        var error = await Should.ThrowAsync<ApiException>(() => client.SignInAsync("buero", "falsch-falsch", TestContext.Current.CancellationToken));

        error.Status.ShouldBe(HttpStatusCode.Unauthorized);
        error.Message.ShouldBe("Anmeldename oder Passwort ist nicht korrekt.");
    }

    [Fact]
    public async Task Restore_UsesStoredRefreshToken_AndExpiredAccessTokenIsRenewedTransparently()
    {
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        var store = new MemoryTokenStore();
        using (var first = NewClient(store))
        {
            await first.SignInAsync("buero", AuthClient.DefaultPassword, TestContext.Current.CancellationToken);
        }

        using var client = NewClient(store);
        (await client.RestoreAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        client.User!.UserName.ShouldBe("buero");
        var rotated = store.LoadRefreshToken();

        // Zugriffstoken läuft ab (15 Minuten); der nächste Aufruf erneuert einmal und gelingt.
        _factory.Clock.Advance(TimeSpan.FromHours(1));
        var page = await client.ListBauaktenAsync(cancellationToken: TestContext.Current.CancellationToken);

        page.Items.ShouldBeEmpty();
        store.LoadRefreshToken().ShouldNotBe(rotated);
    }

    [Fact]
    public async Task SignOut_EndsSession_AndForgetsToken()
    {
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        var store = new MemoryTokenStore();
        using var client = NewClient(store);
        await client.SignInAsync("buero", AuthClient.DefaultPassword, TestContext.Current.CancellationToken);

        await client.SignOutAsync(TestContext.Current.CancellationToken);

        store.LoadRefreshToken().ShouldBeNull();
        client.User.ShouldBeNull();
        using var again = NewClient(store);
        (await again.RestoreAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task Bauakte_CreateEditWithVersion_WorkItemsNotesAndHistory()
    {
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        using var client = NewClient();
        await client.SignInAsync("buero", AuthClient.DefaultPassword, TestContext.Current.CancellationToken);
        var ct = TestContext.Current.CancellationToken;

        var created = await client.CreateBauakteAsync(new CreateBauakteRequest(Guid.CreateVersion7(), "EFH Müller", City: "Landshut"), ct);
        var updated = await client.UpdateBauakteAsync(created.Id, created.Version,
            UpdateBauakteRequest.From(created) with { Status = BauakteStatus.InProgress, Street = "Musterstr. 1", SiteNotes = "Hund im Garten" }, ct);
        var conflict = await Should.ThrowAsync<ApiException>(() =>
            client.UpdateBauakteAsync(created.Id, created.Version, UpdateBauakteRequest.From(created) with { Title = "Alt" }, ct));
        var task = await client.CreateWorkItemAsync(new CreateWorkItemRequest(Guid.CreateVersion7(), created.Id, WorkItemKind.Defect, "Riss im Flur"), ct);
        await client.SetWorkItemStatusAsync(task.Id, WorkItemStatus.Done, ct);
        await client.AddNoteAsync(created.Id, "Zugang über Garage", ct);

        updated.Status.ShouldBe(BauakteStatus.InProgress);
        updated.SiteNotes.ShouldBe("Hund im Garten");
        (await client.GetHintsAsync(created.Id, ct)).ShouldNotContain(h => h.Kind == "site_notes");
        (await client.GetMembersAsync(created.Id, ct)).Single().Role.ShouldBe(BauakteMemberRole.Responsible);
        updated.Number.ShouldNotBeNull();
        conflict.Status.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await client.GetWorkItemsAsync(created.Id, ct)).Single().Status.ShouldBe(WorkItemStatus.Done);
        (await client.GetNotesAsync(created.Id, ct)).Single().Text.ShouldBe("Zugang über Garage");
        (await client.GetRoomsAsync(created.Id, ct)).Rooms.ShouldBeEmpty();
        var history = await client.GetHistoryAsync(created.Id, ct);
        history.Select(h => h.Text).ShouldContain("Max Huber hat die Bauakte angelegt.");
        history.Select(h => h.Text).ShouldContain("Max Huber hat einen Mangel als behoben markiert.");
        (await client.ListBauaktenAsync(status: BauakteStatus.InProgress, cancellationToken: ct)).Items.Single().Id.ShouldBe(created.Id);
        (await client.ListBauaktenAsync(search: "Müller", cancellationToken: ct)).Items.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Planning_And_Helpdesk()
    {
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        using var client = NewClient();
        var ct = TestContext.Current.CancellationToken;
        await client.SignInAsync("buero", AuthClient.DefaultPassword, ct);
        var today = DateOnly.FromDateTime(_factory.Clock.GetUtcNow().UtcDateTime);

        var range = await client.GetPlanningAsync(today, today.AddDays(6), ct);
        var ticket = await client.ReportProblemAsync(new CreateTicketRequest(Guid.CreateVersion7(), "Drucker druckt nicht", "Seit heute früh",
            TicketCategory.OfficeIt, TicketSource.Desktop, ReporterBlocked: false, Diagnostics: new Dictionary<string, object?> { ["appVersion"] = "0.1.0" }), ct);

        range.Assignments.ShouldBeEmpty();
        (await client.GetCrewsAsync(ct)).ShouldBeEmpty();
        ticket.Summary.Number.ShouldStartWith("T-");
        ticket.Summary.Source.ShouldBe(TicketSource.Desktop);
        (await client.GetMyTicketsAsync(ct)).Single().Title.ShouldBe("Drucker druckt nicht");
    }

    [Fact]
    public async Task Phase_ReadAndWritten_OlderStatusWriteKeepsPhase()
    {
        await _factory.CreateUserAsync("buero", roleIds: StandardRoles.OfficeId);
        using var client = NewClient();
        var ct = TestContext.Current.CancellationToken;
        await client.SignInAsync("buero", AuthClient.DefaultPassword, ct);

        var created = await client.CreateBauakteAsync(new CreateBauakteRequest(Guid.CreateVersion7(), "EFH Phase", City: "Landshut"), ct);
        created.Phase.ShouldBe(BauaktePhase.Ordered);
        created.Status.ShouldBe(BauakteStatus.Planned);
        var paused = await client.UpdateBauakteAsync(created.Id, created.Version, UpdateBauakteRequest.From(created) with { Phase = BauaktePhase.Paused }, ct);
        paused.Phase.ShouldBe(BauaktePhase.Paused);
        paused.Status.ShouldBe(BauakteStatus.Planned);

        // Wie ein älterer Desktop-Client: ganzer Stand ohne Phase, gleicher Status. Die Phase bleibt.
        var renamed = await client.UpdateBauakteAsync(created.Id, paused.Version, UpdateBauakteRequest.From(paused) with { Title = "EFH Phase neu" }, ct);
        renamed.Phase.ShouldBe(BauaktePhase.Paused);
        // Älterer Client setzt einen anderen Status: passende Phase.
        var started = await client.UpdateBauakteAsync(created.Id, renamed.Version, UpdateBauakteRequest.From(renamed) with { Status = BauakteStatus.InProgress }, ct);
        started.Phase.ShouldBe(BauaktePhase.InProgress);

        (await client.ListBauaktenAsync(phase: BauaktePhase.InProgress, cancellationToken: ct)).Items.ShouldHaveSingleItem().CurrentPhase
            .ShouldBe(BauaktePhase.InProgress);
        (await client.ListBauaktenAsync(phase: BauaktePhase.Paused, cancellationToken: ct)).Items.ShouldBeEmpty();
        client.MaterialMasterHidden.ShouldBeFalse();
    }

    [Fact]
    public void MaterialMaster_HiddenWithLexwareArticlesOrSales_UnlessShownAgain()
    {
        static System.Text.Json.JsonElement Settings(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement;
        EstrichOneClient.HidesMaterialMaster(Settings("""{"modules":{"lexware":true,"sales":true}}""")).ShouldBeTrue();
        EstrichOneClient.HidesMaterialMaster(Settings("""{"modules":{"lexware":true,"lexwareArticles":true}}""")).ShouldBeTrue();
        EstrichOneClient.HidesMaterialMaster(Settings("""{"modules":{"lexware":true}}""")).ShouldBeFalse();
        EstrichOneClient.HidesMaterialMaster(Settings("""{"modules":{"lexware":true,"sales":true},"materials":{"showMaterialMasterWithLexware":true}}"""))
            .ShouldBeFalse();
        EstrichOneClient.HidesMaterialMaster(Settings("{}")).ShouldBeFalse();
        // Belege in Lexware Office: Der Server meldet Verkauf als aus, es zählt nur der Artikelabgleich.
        EstrichOneClient.HidesMaterialMaster(Settings("""{"modules":{"lexware":true,"sales":false,"lexwareArticles":false}}""")).ShouldBeFalse();
        // Material ausschließlich aus Lexware Office: immer ausgeblendet, aber nur mit Artikelabgleich.
        EstrichOneClient.HidesMaterialMaster(Settings(
            """{"modules":{"lexware":true,"lexwareArticles":true},"materials":{"showMaterialMasterWithLexware":true,"ordersFromLexwareOnly":true}}""")).ShouldBeTrue();
        EstrichOneClient.HidesMaterialMaster(Settings("""{"modules":{"lexware":true,"sales":true},"materials":{"ordersFromLexwareOnly":true,"showMaterialMasterWithLexware":true}}"""))
            .ShouldBeFalse();
    }

    [Fact]
    public void StatusConfiguration_EnabledPhasesFromSettings_RequiredAlwaysOn()
    {
        static System.Text.Json.JsonElement Settings(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement;
        Labels.EnabledPhasesOf(Settings("""{"bauakte":{}}""")).ShouldBeNull();
        var enabled = Labels.EnabledPhasesOf(Settings("""{"bauakte":{"enabledPhases":["inquiry","readyForCovering","inProgress"]}}""")).ShouldNotBeNull();
        enabled.ShouldContain(BauaktePhase.ReadyForCovering);
        Labels.IsEnabled(BauaktePhase.Drying, enabled).ShouldBeFalse();
        Labels.IsEnabled(BauaktePhase.Ordered, enabled).ShouldBeTrue();
        Labels.IsEnabled(BauaktePhase.Drying, null).ShouldBeTrue();
    }

    [Fact]
    public async Task Labels_AreGerman()
    {
        Labels.Of(BauakteStatus.Drying).ShouldBe("Belegreif / Trocknung");
        Labels.Of(BauaktePhase.ReadyForCovering).ShouldBe("Belegreif");
        Labels.Of(BauaktePhase.Review).ShouldBe("Zur Abschlussprüfung");
        Enum.GetValues<BauaktePhase>().ShouldAllBe(p => Labels.Of(p).Length > 3);
        Labels.Of(TicketStatus.WaitingForReporter).ShouldBe("Rückfrage");
        Labels.Area(42.5m).ShouldBe("42,50 m²");
        await Task.CompletedTask;
    }
}
