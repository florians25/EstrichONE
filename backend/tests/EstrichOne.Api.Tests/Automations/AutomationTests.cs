// Integrationstests laufen unter Linux (CI); kurze Aufrufe ohne Abbruch-Token.
#pragma warning disable xUnit1051, CA1416
using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Automations;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Modules.Work;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Automations;

/// <summary>Automatisierungen: jede Regel greift je Anlass genau einmal, holt nichts Altes nach, löst sich nicht selbst aus und sendet Kundenmails nur mit Freigabe.</summary>
public sealed class AutomationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] AutomationTypes = ["automations"];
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

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options))!;
    }

    private async Task<Guid> BauakteAsync(DateOnly? start = null, Guid? customerId = null)
    {
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id, title = "Halle Nord", street = "Hauptstraße 1", postalCode = "84028", city = "Landshut", plannedStart = start, customerId },
            TestJson.Options)).EnsureSuccessStatusCode();
        return id;
    }

    private async Task<Guid> RuleAsync(AutomationTrigger trigger, AutomationAction[] actions, int? days = null, BauaktePhase[]? phases = null, bool enabled = true)
    {
        var id = Guid.CreateVersion7();
        await ReadAsync<AutomationRuleDto>(await _admin.PutAsJsonAsync($"/api/v1/automations/{id}",
            new SaveAutomationRuleRequest("Testregel", enabled, trigger, days, phases, actions), TestJson.Options));
        return id;
    }

    /// <summary>Tage vergehen lassen; danach neu anmelden, die alte Sitzung ist abgelaufen.</summary>
    private async Task AdvanceDaysAsync(int days)
    {
        _factory.Clock.Advance(TimeSpan.FromDays(days));
        _admin.Dispose();
        _admin = await _factory.CreateClientAsAsync($"chefin{days}", StandardRoles.AdministratorId);
    }

    private async Task<int> RunAsync(bool timed = false)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AutomationEngine>().RunAsync(timed, CancellationToken.None);
    }

    private async Task<T> DbAsync<T>(Func<EstrichOneDbContext, Task<T>> read)
    {
        using var scope = _factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>());
    }

    private async Task<List<AutomationRunDto>> RunsAsync() => await ReadAsync<List<AutomationRunDto>>(await _admin.GetAsync(new Uri("/api/v1/automations/runs", UriKind.Relative)));

    [Fact]
    public async Task Event_CreatesTaskOnce_AndIgnoresEarlierBauakten()
    {
        await BauakteAsync();
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await RuleAsync(AutomationTrigger.BauakteCreated, [new(AutomationActionKind.CreateTask, "Unterlagen {Nummer} anfordern", "Baustelle {Baustelle}", DueInDays: 3)]);
        (await RunAsync()).ShouldBe(0);

        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var bauakte = await BauakteAsync();
        (await RunAsync()).ShouldBe(1);
        (await RunAsync()).ShouldBe(0);
        var task = await DbAsync(db => db.Set<WorkItem>().AsNoTracking().SingleAsync(w => w.BauakteId == bauakte));
        task.Title.ShouldNotContain("{");
        task.Description!.ShouldContain("Hauptstraße 1");
        task.DueDate.ShouldNotBeNull();
        task.Number.ShouldNotBeNull();
        (await RunsAsync()).Single().ShouldSatisfyAllConditions(r => r.Outcome.ShouldBe(AutomationOutcome.Done), r => r.BauakteId.ShouldBe(bauakte));
    }

    [Fact]
    public async Task StatusChange_OnlyForward_AndDoesNotTriggerItself()
    {
        await RuleAsync(AutomationTrigger.BauakteCreated, [new(AutomationActionKind.ChangeStatus, Phase: BauaktePhase.Planned)]);
        await RuleAsync(AutomationTrigger.StatusChanged, [new(AutomationActionKind.ChangeStatus, Phase: BauaktePhase.InProgress)]);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var bauakte = await BauakteAsync();
        (await RunAsync()).ShouldBe(1);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        (await RunAsync()).ShouldBe(0);
        (await DbAsync(db => db.Set<Bauakte>().Where(b => b.Id == bauakte).Select(b => b.Phase).SingleAsync())).ShouldBe(BauaktePhase.Planned);
    }

    [Fact]
    public async Task Timed_BeforeStart_OncePerDate_AndPreviewDoesNothing()
    {
        var today = DateOnly.FromDateTime(_factory.Clock.GetUtcNow().UtcDateTime);
        var soon = await BauakteAsync(today.AddDays(2));
        await BauakteAsync(today.AddDays(30));
        AutomationAction[] actions = [new(AutomationActionKind.CreateTask, "Mischplatz klären")];
        var preview = await ReadAsync<AutomationPreview>(await _admin.PostAsJsonAsync("/api/v1/automations/preview",
            new SaveAutomationRuleRequest("Probe", false, AutomationTrigger.DaysBeforeStart, 5, null, actions), TestJson.Options));
        preview.Items.Single().BauakteId.ShouldBe(soon);
        (await DbAsync(db => db.Set<WorkItem>().CountAsync())).ShouldBe(0);

        await RuleAsync(AutomationTrigger.DaysBeforeStart, actions, 5);
        (await RunAsync()).ShouldBe(0);
        (await RunAsync(timed: true)).ShouldBe(1);
        (await RunAsync(timed: true)).ShouldBe(0);
    }

    [Fact]
    public async Task Timed_DaysInStatus_StartsCountingAfterActivation()
    {
        var old = await BauakteAsync();
        await AdvanceDaysAsync(20);
        await RuleAsync(AutomationTrigger.DaysInStatus, [new(AutomationActionKind.CreateTask, "Nachfassen")], 10);
        var fresh = await BauakteAsync();
        (await RunAsync(timed: true)).ShouldBe(0);
        await AdvanceDaysAsync(11);
        (await RunAsync(timed: true)).ShouldBe(1);
        (await DbAsync(db => db.Set<WorkItem>().Select(w => w.BauakteId).ToListAsync())).ShouldBe([fresh]);
        old.ShouldNotBe(fresh);
    }

    [Fact]
    public async Task CustomerMail_OnlyWithRelease()
    {
        var customer = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/contacts", new { id = customer, kind = "person", name = "Erika Muster", salutation = "Frau", email = "erika@example.org" }, TestJson.Options))
            .EnsureSuccessStatusCode();
        (await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = 9, security = "none", userName = (string?)null, password = (string?)null, clearPassword = false,
            fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
        })).EnsureSuccessStatusCode();
        await RuleAsync(AutomationTrigger.BauakteCreated, [new(AutomationActionKind.MailCustomer, "Ihr Auftrag {Nummer}", "{Anrede}\n\nvielen Dank.")]);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await BauakteAsync(customerId: customer);
        (await RunAsync()).ShouldBe(1);
        (await RunsAsync()).Single().Outcome.ShouldBe(AutomationOutcome.Skipped);
        (await DbAsync(db => db.Set<MailLogEntry>().CountAsync(m => m.Category == "customer.automation" && m.Status != MailStatus.Skipped))).ShouldBe(0);

        (await _admin.PutAsJsonAsync("/api/v1/mail/automatic", new { enabled = true, types = AutomationTypes })).EnsureSuccessStatusCode();
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await BauakteAsync(customerId: customer);
        (await RunAsync()).ShouldBe(1);
        var mail = await DbAsync(db => db.Set<MailLogEntry>().AsNoTracking().SingleAsync(m => m.Category == "customer.automation" && m.Status != MailStatus.Skipped));
        mail.ShouldSatisfyAllConditions(m => m.To.ShouldContain("erika@example.org"), m => m.AutomaticType.ShouldBe("automations"));
    }

    [Fact]
    public async Task Rules_ValidationAndPermission()
    {
        async Task<HttpStatusCode> SaveAsync(params AutomationAction[] actions) => (await _admin.PutAsJsonAsync($"/api/v1/automations/{Guid.CreateVersion7()}",
            new SaveAutomationRuleRequest("Regel", true, AutomationTrigger.BauakteCreated, null, null, actions), TestJson.Options)).StatusCode;
        (await SaveAsync(new AutomationAction(AutomationActionKind.ChangeStatus, Phase: BauaktePhase.Completed))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await SaveAsync(new AutomationAction(AutomationActionKind.Notify, "Hinweis"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await SaveAsync(new AutomationAction(AutomationActionKind.CreateTask))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await SaveAsync(new AutomationAction(AutomationActionKind.Notify, "Hinweis", ToResponsible: true))).ShouldBe(HttpStatusCode.OK);

        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        (await office.GetAsync(new Uri("/api/v1/automations", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
