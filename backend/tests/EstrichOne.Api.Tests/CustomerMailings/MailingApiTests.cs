// Integrationstests laufen unter Linux (CI); kurze Aufrufe ohne Abbruch-Token.
#pragma warning disable xUnit1051, CA1416
using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.CustomerMailings;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.CustomerMailings;

/// <summary>Kundenmailings: Empfängerauswahl mit Sperren und Einwilligungen, Versand ohne Doppelte, Vorlagen, Postausgang, Rechte und Modul.</summary>
public sealed class MailingApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] InquiryOnly = ["inquiry"];
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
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

    private async Task MailAccountAsync() =>
        (await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = 9, security = "none", userName = (string?)null, password = (string?)null,
            clearPassword = false, fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
        })).EnsureSuccessStatusCode();

    private async Task<Guid> ContactAsync(string name, string? email, string postalCode = "84028")
    {
        var id = Guid.CreateVersion7();
        (await _admin.PostAsJsonAsync("/api/v1/contacts", new { id, kind = "person", name, salutation = "Frau", email, postalCode, city = "Landshut" }, TestJson.Options)).EnsureSuccessStatusCode();
        return id;
    }

    private async Task ConsentAsync(Guid contact, string? state) =>
        (await _admin.PutAsJsonAsync($"/api/v1/mailings/consents/{contact}", new { state, note = "Telefonat" }, TestJson.Options)).EnsureSuccessStatusCode();

    private async Task<MailingAudienceResult> AudienceAsync(object request) =>
        await ReadAsync<MailingAudienceResult>(await _admin.PostAsJsonAsync("/api/v1/mailings/audience", request, TestJson.Options));

    [Fact]
    public async Task Audience_RespectsBlocksConsentAndFilters()
    {
        var plain = await ContactAsync("Anna Muster", "anna@example.org");
        var allowed = await ContactAsync("Berta Muster", "berta@example.org", "80331");
        var blocked = await ContactAsync("Clara Muster", "clara@example.org");
        await ContactAsync("Dora Muster", null);
        await ContactAsync("Erna Muster", "ANNA@example.org");
        await ConsentAsync(allowed, "allowed");
        await ConsentAsync(blocked, "blocked");

        var info = await AudienceAsync(new { purpose = "information" });
        info.Rows.Where(r => r.Excluded is null).Select(r => r.ContactId).ShouldBe([plain, allowed]);
        info.Rows.Single(r => r.Name == "Dora Muster").Excluded.ShouldBe("Keine E-Mail-Adresse");
        info.Rows.Single(r => r.Name == "Erna Muster").Excluded.ShouldNotBeNull();
        (await AudienceAsync(new { purpose = "advertising" })).Rows.Where(r => r.Excluded is null).Select(r => r.ContactId).ShouldBe([allowed]);
        (await AudienceAsync(new { purpose = "information", postalCode = "80" })).Rows.Single().ContactId.ShouldBe(allowed);
        (await AudienceAsync(new { purpose = "information", phases = InquiryOnly })).Rows.ShouldBeEmpty();

        await ConsentAsync(blocked, null);
        (await ReadAsync<MailingConsentDto>(await _admin.GetAsync(new Uri($"/api/v1/mailings/consents/{blocked}", UriKind.Relative)))).State.ShouldBeNull();
    }

    [Fact]
    public async Task Send_OncePerCustomer_AndAppearsInOutbox()
    {
        var anna = await ContactAsync("Anna Muster", "anna@example.org");
        var blocked = await ContactAsync("Clara Muster", "clara@example.org");
        await ConsentAsync(blocked, "blocked");
        var request = new { id = Guid.CreateVersion7(), subject = "Betriebsurlaub", body = "{Anrede},\n\nwir haben geschlossen.", purpose = "information", contactIds = new[] { anna, blocked } };

        // Ohne eingerichtetes Konto wird nichts gespeichert und nichts gesendet.
        using (var refused = await _admin.PostAsJsonAsync("/api/v1/mailings", request, TestJson.Options))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await refused.ReadProblemAsync()).Code.ShouldBe("MAIL_NOT_CONFIGURED");
        }

        await MailAccountAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => _admin.PostAsJsonAsync("/api/v1/mailings", request, TestJson.Options)));
        results.Count(r => r.IsSuccessStatusCode).ShouldBeGreaterThan(0);
        (await ReadAsync<MailingSummaryDto>(await _admin.PostAsJsonAsync("/api/v1/mailings", request, TestJson.Options))).Recipients.ShouldBe(1);

        using (var scope = _factory.Services.CreateScope())
        {
            var mails = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<MailLogEntry>().AsNoTracking()
                .Where(m => m.Category == CustomerMailCategories.Mailing).ToListAsync();
            mails.Single().To.ShouldContain("anna@example.org");
        }

        var outbox = await ReadAsync<OutboxPage>(await _admin.GetAsync(new Uri("/api/v1/customer-outbox?search=Anna", UriKind.Relative)));
        outbox.Items.Single().ShouldSatisfyAllConditions(m => m.Subject.ShouldBe("Betriebsurlaub"), m => m.Customer.ShouldBe("Anna Muster"), m => m.Automatic.ShouldBeFalse());
        (await ReadAsync<OutboxPage>(await _admin.GetAsync(new Uri("/api/v1/customer-outbox?search=100%25", UriKind.Relative)))).Total.ShouldBe(0);
        (await ReadAsync<MailingDto>(await _admin.GetAsync(new Uri($"/api/v1/mailings/{request.id}", UriKind.Relative)))).Recipients.Single().Name.ShouldBe("Anna Muster");

        using var none = await _admin.PostAsJsonAsync("/api/v1/mailings", request with { id = Guid.CreateVersion7(), contactIds = [blocked] }, TestJson.Options);
        (await none.ReadProblemAsync()).Code.ShouldBe("MAILING_EMPTY");
        using var empty = await _admin.PostAsJsonAsync("/api/v1/mailings", request with { id = Guid.CreateVersion7(), contactIds = [] }, TestJson.Options);
        empty.IsSuccessStatusCode.ShouldBeFalse();
    }

    [Fact]
    public async Task Preview_AddsObjectionNoteOnlyForAdvertising()
    {
        var anna = await ContactAsync("Anna Muster", "anna@example.org");
        async Task<string> TextAsync(string purpose) => (await ReadAsync<MailingPreview>(await _admin.PostAsJsonAsync("/api/v1/mailings/preview",
            new { subject = "Neues", body = "{Anrede},\n\nHallo {Name} aus {Ort}.", purpose, contactId = anna }, TestJson.Options))).Text;
        var info = await TextAsync("information");
        info.ShouldContain("Sehr geehrte Frau Muster,");
        info.ShouldNotContain(",,");
        info.ShouldContain("Anna Muster aus Landshut");
        info.ShouldNotContain(MailingEndpoints.ObjectionNote);
        (await TextAsync("advertising")).ShouldEndWith(MailingEndpoints.ObjectionNote);
    }

    [Fact]
    public async Task Templates_PermissionAndModule()
    {
        var id = Guid.CreateVersion7();
        var template = new { name = "Urlaub", subject = "Betriebsurlaub", body = "{Anrede},", purpose = "information" };
        (await _admin.PutAsJsonAsync($"/api/v1/mailings/templates/{id}", template, TestJson.Options)).EnsureSuccessStatusCode();
        (await ReadAsync<List<MailingTemplateDto>>(await _admin.GetAsync(new Uri("/api/v1/mailings/templates", UriKind.Relative)))).Single().Name.ShouldBe("Urlaub");
        (await _admin.DeleteAsync(new Uri($"/api/v1/mailings/templates/{id}", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var worker = await _factory.CreateClientAsAsync("bauarbeiter", StandardRoles.SiteWorkerId);
        foreach (var path in new[] { "/api/v1/mailings", "/api/v1/customer-outbox" })
        {
            (await worker.GetAsync(new Uri(path, UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        (await office.GetAsync(new Uri("/api/v1/customer-outbox", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
