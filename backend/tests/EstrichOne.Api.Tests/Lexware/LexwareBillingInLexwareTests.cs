using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Lexware;
using EstrichOne.Api.Modules.Organization;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Lexware;

/// <summary>
/// Abrechnung in Lexware Office (Serverschalter <c>EstrichOne:Lexware:VoucherCreation</c> aus, Vorgabe): Verkauf,
/// Festschreiben und das Hochladen von Eingangsbelegen gelten als aus, lassen sich nicht einschalten und ihre schreibenden
/// Endpunkte antworten verständlich. Die Statusregeln der Bauakte laufen vollständig über zugeordnete und automatisch
/// zugeordnete Belege aus Lexware Office; der Rechnungsplan ist eine Übersicht dieser Belege.
/// </summary>
public sealed class LexwareBillingInLexwareTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly FakeLexware _lexware = new();
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    private static readonly string[] HiddenModules = ["sales", "quotations", "salesInvoices", "salesFinalize", "salesPayments", "purchasesUpload"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:Lexware:VoucherCreation"] = "false",
            ["EstrichOne:Lexware:MinRequestInterval"] = "00:00:00", ["EstrichOne:Lexware:RetryDelay"] = "00:00:00.020",
            ["EstrichOne:Lexware:BackgroundChangeSync"] = "false", ["EstrichOne:Lexware:StatusCacheDuration"] = "00:00:00",
        }, services => services.AddHttpClient(LexwareClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _lexware));
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
        _lexware.Dispose();
    }

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestJson.Options) };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static async Task<JsonNode> ProblemAsync(HttpClient client, HttpMethod method, string path, HttpStatusCode expected, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        using var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(expected, text);
        return JsonNode.Parse(text)!;
    }

    private async Task<T> DbAsync<T>(Func<EstrichOneDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>());
    }

    private async Task ConfigureAsync(params string[] modules)
    {
        await SendAsync<JsonObject>(_admin, HttpMethod.Put, "/api/v1/settings/modules",
            new { modules = modules.Append("lexware").ToDictionary(k => k, _ => true) });
        await SendAsync<LexwareSettingsResponse>(_admin, HttpMethod.Put, "/api/v1/settings/integrations/lexware", new { apiKey = FakeLexware.Key });
    }

    private async Task<(Guid Id, string Contact)> CustomerAsync(string name)
    {
        var contact = _lexware.AddContact(name, email: $"{Guid.NewGuid():N}@kunde.example");
        var id = Guid.CreateVersion7();
        await SendAsync<JsonObject>(_admin, HttpMethod.Post, "/api/v1/contacts", new { lexwareCreateAnyway = true, id, kind = "company", name }, HttpStatusCode.Created);
        await SendAsync<CustomerLexwareResponse>(_admin, HttpMethod.Post, $"/api/v1/lexware/customers/{id}/link", new { lexwareContactId = contact });
        return (id, contact);
    }

    private async Task<(Guid Id, string Number)> BauakteAsync(Guid customer, string status = "inquiry")
    {
        var id = Guid.CreateVersion7();
        var created = await SendAsync<JsonObject>(_admin, HttpMethod.Post, "/api/v1/bauakten", new { id, title = "EFH Kraus", customerId = customer, status },
            HttpStatusCode.Created);
        return (id, created["number"]!.GetValue<string>());
    }

    private async Task<string> PhaseAsync(Guid id) =>
        (await SendAsync<JsonObject>(_admin, HttpMethod.Get, $"/api/v1/bauakten/{id}"))["phase"]!.GetValue<string>();

    /// <summary>Hintergrundlauf wie alle 15 Minuten: erst sichere Belege zuordnen, dann die Statusregeln.</summary>
    private async Task BackgroundAsync()
    {
        _factory.Clock.Advance(TimeSpan.FromSeconds(5));
        await using var scope = _factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<LexwareAutoAssignService>().RunAsync(null, Ct)).Error.ShouldBeNull();
        await scope.ServiceProvider.GetRequiredService<LexwareBauakteStatusService>().RunAsync(Ct);
    }

    [Fact]
    public async Task VoucherCreationOff_SalesAndUploadHiddenAndOff_WriteEndpointsRefuse_StoredSwitchesKept()
    {
        await ConfigureAsync("purchases");
        var overview = await SendAsync<ModulesResponse>(_admin, HttpMethod.Get, "/api/v1/settings/modules");
        overview.VoucherCreation.ShouldBeFalse();
        foreach (var key in HiddenModules)
        {
            var module = overview.Modules.Single(m => m.Key == key);
            module.Available.ShouldBeFalse(key);
            module.Enabled.ShouldBeFalse(key);
        }

        overview.Modules.Single(m => m.Key == "purchases").Enabled.ShouldBeTrue();
        overview.Modules.Single(m => m.Key == "purchases").RequiredBy.ShouldNotContain("purchasesUpload");
        overview.Modules.Single(m => m.Key == "lexwareArticles").Available.ShouldBeTrue();

        // Einschalten ist nicht möglich; Ausschalten bleibt ohne Wirkung.
        using (var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/modules")
        {
            Content = JsonContent.Create(new { modules = new { sales = true } }, options: TestJson.Options),
        })
        using (var response = await _admin.SendAsync(request, Ct))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("MODULE_UNAVAILABLE");
        }

        await SendAsync<ModulesResponse>(_admin, HttpMethod.Put, "/api/v1/settings/modules", new { modules = new { sales = false, purchasesUpload = false } });

        // Ein früher eingeschalteter Verkauf bleibt gespeichert, gilt aber als aus (auch für das Speichern aller Einstellungen).
        await DbAsync(db => db.Database.ExecuteSqlRawAsync(
            """UPDATE system_settings SET data = jsonb_set(jsonb_set(jsonb_set(data, '{{modules,sales}}', 'true'), '{{modules,salesInvoices}}', 'true'), '{{modules,quotations}}', 'true')""",
            Ct));
        var settings = await SendAsync<JsonObject>(_admin, HttpMethod.Get, "/api/v1/settings");
        settings["settings"]!["modules"]!["sales"]!.GetValue<bool>().ShouldBeFalse();
        settings["settings"]!["modules"]!["purchasesUpload"]!.GetValue<bool>().ShouldBeFalse();
        await SendAsync<JsonObject>(_admin, HttpMethod.Put, "/api/v1/settings",
            new JsonObject { ["settings"] = settings["settings"]!.DeepClone(), ["version"] = settings["version"]!.DeepClone() });
        var stored = await DbAsync(db => db.Set<SystemSettingsRow>().AsNoTracking().Select(r => r.Data).SingleAsync(Ct));
        JsonNode.Parse(stored)!["modules"]!["sales"]!.GetValue<bool>().ShouldBeTrue();
        (await SendAsync<ModulesResponse>(_admin, HttpMethod.Get, "/api/v1/settings/modules")).Modules.Single(m => m.Key == "sales").Enabled.ShouldBeFalse();

        // Schreibende Endpunkte: verständlicher Fehler, nichts geht an Lexware Office.
        var (customer, _) = await CustomerAsync("Familie Kraus");
        var (bauakte, _) = await BauakteAsync(customer);
        var refused = await ProblemAsync(_admin, HttpMethod.Post, "/api/v1/sales/vouchers", HttpStatusCode.Conflict,
            JsonContent.Create(new { id = Guid.CreateVersion7(), type = "quotation", bauakteId = bauakte }, options: TestJson.Options));
        refused["code"]!.GetValue<string>().ShouldBe("MODULE_UNAVAILABLE");
        refused["detail"]!.GetValue<string>().ShouldContain("in Lexware Office erstellt");
        (await ProblemAsync(_admin, HttpMethod.Post, $"/api/v1/sales/bauakten/{bauakte}/down-payment", HttpStatusCode.Conflict,
            JsonContent.Create(new { id = Guid.CreateVersion7(), percent = 30 }, options: TestJson.Options)))["code"]!.GetValue<string>().ShouldBe("MODULE_UNAVAILABLE");
        (await ProblemAsync(_admin, HttpMethod.Post, $"/api/v1/sales/bauakten/{bauakte}/final-invoice", HttpStatusCode.Conflict,
            JsonContent.Create(new { id = Guid.CreateVersion7() }, options: TestJson.Options)))["code"]!.GetValue<string>().ShouldBe("MODULE_UNAVAILABLE");
        using (var pdf = new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray()))
        {
            pdf.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            (await ProblemAsync(_admin, HttpMethod.Post, "/api/v1/purchases/documents", HttpStatusCode.Conflict, pdf))["code"]!.GetValue<string>()
                .ShouldBe("MODULE_UNAVAILABLE");
        }

        // Lesen bleibt: Eingangsbelege und der Rechnungsplan als Übersicht ohne Verkauf.
        await SendAsync<JsonObject>(_admin, HttpMethod.Get, "/api/v1/purchases/vouchers");
        var plan = await SendAsync<SalesPlanResponse>(_admin, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/plan");
        plan.VoucherCreation.ShouldBeFalse();
        plan.Vouchers.ShouldBeEmpty();
        _lexware.Calls.ShouldAllBe(c => c.Method == "GET" || c.Path.StartsWith("/v1/contacts", StringComparison.Ordinal));
    }

    [Fact]
    public async Task VoucherPdfs_StayVisibleWithoutSales_ForEveryLinkedVoucherType_CustomerAndPurchases()
    {
        await ConfigureAsync("purchases");
        (await SendAsync<ModulesResponse>(_admin, HttpMethod.Get, "/api/v1/settings/modules")).Modules.Single(m => m.Key == "sales").Enabled.ShouldBeFalse();
        var (customer, contact) = await CustomerAsync("Familie Kraus");
        var (bauakte, _) = await BauakteAsync(customer, "planned");
        using var office = await _factory.CreateClientAsAsync("bauleitung", StandardRoles.OfficeId);

        foreach (var type in new[] { "quotation", "orderconfirmation", "invoice", "creditnote", "deliverynote" })
        {
            var id = _lexware.AddVoucher(type, type == "quotation" ? "accepted" : "open", $"NR-{type}", "2026-11-20", null, 100m, 119m, contact, "Kraus");
            var link = await SendAsync<LexwareVoucherResponse>(_admin, HttpMethod.Post, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/assign",
                new { lexwareId = id, type }, HttpStatusCode.Created);
            foreach (var client in new[] { _admin, office })
            {
                using var shown = await client.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/lexware/vouchers/{link.Id}/document", UriKind.Relative), Ct);
                shown.StatusCode.ShouldBe(HttpStatusCode.OK, $"{type}: {await shown.Content.ReadAsStringAsync(Ct)}");
                shown.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
            }

            using var download = await office.GetAsync(new Uri($"/api/v1/bauakten/{bauakte}/lexware/vouchers/{link.Id}/document?download=true", UriKind.Relative), Ct);
            download.StatusCode.ShouldBe(HttpStatusCode.OK);
            download.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");

            using var atCustomer = await office.GetAsync(new Uri($"/api/v1/lexware/customers/{customer}/vouchers/{id}/document", UriKind.Relative), Ct);
            atCustomer.StatusCode.ShouldBe(HttpStatusCode.OK, $"{type} am Kunden: {await atCustomer.Content.ReadAsStringAsync(Ct)}");
        }

        // Eingangsbeleg aus Lexware Office: PDF, auch ohne „Eingangsbelege: Hochladen“.
        var supplier = _lexware.AddContact("Estrichwerk Süd", email: "info@estrichwerk.example");
        var purchase = _lexware.AddVoucher("purchaseinvoice", "open", "ER-77", "2026-11-18", null, 500m, 595m, supplier, "Estrichwerk Süd");
        using (var pdf = await office.GetAsync(new Uri($"/api/v1/purchases/vouchers/{purchase}/document", UriKind.Relative), Ct))
        {
            pdf.StatusCode.ShouldBe(HttpStatusCode.OK, await pdf.Content.ReadAsStringAsync(Ct));
            pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        }

        // Kein Eingangsbeleg unter dieser ID (z. B. eine Rechnung): Lexware Office meldet ihn nicht (wie alle Fehler von dort mit 424).
        var invoice = _lexware.Vouchers.Single(v => v.Value["voucherType"]!.GetValue<string>() == "invoice").Key;
        using (var wrong = await office.GetAsync(new Uri($"/api/v1/purchases/vouchers/{invoice}/document", UriKind.Relative), Ct))
        {
            wrong.StatusCode.ShouldBe(HttpStatusCode.FailedDependency);
            (await wrong.Content.ReadAsStringAsync(Ct)).ShouldContain("NOT_FOUND");
        }

        _lexware.Calls.ShouldAllBe(c => c.Method == "GET" || c.Path.StartsWith("/v1/contacts", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StatusRules_WithoutSales_RunOverAutoAssignedAndAssignedLexwareVouchers_PlanShowsLinkedVouchers()
    {
        await ConfigureAsync();
        (await SendAsync<ModulesResponse>(_admin, HttpMethod.Get, "/api/v1/settings/modules")).Modules.Single(m => m.Key == "sales").Enabled.ShouldBeFalse();
        var (customer, contact) = await CustomerAsync("Familie Kraus");
        var (bauakte, number) = await BauakteAsync(customer);

        // Angebot in Lexware Office mit der Bauaktennummer: automatisch zugeordnet, „Angebot erstellt“.
        var quotation = _lexware.AddVoucher("quotation", "open", "AG-0101", "2026-11-02", "2026-12-02", 10_000m, 11_900m, contact, "Kraus",
            title: $"Angebot Estrich Bauvorhaben {number}");
        await BackgroundAsync();
        (await PhaseAsync(bauakte)).ShouldBe("quoted");

        // Angenommen: „Beauftragt“.
        _lexware.Vouchers[quotation]["voucherStatus"] = "accepted";
        await BackgroundAsync();
        (await PhaseAsync(bauakte)).ShouldBe("ordered");

        // Auftragsbestätigung über die Belegkette, Abschlagsrechnung mit Nummer: zugeordnet. Rechnungen aus Lexware Office
        // wirken erst ab „In Ausführung“.
        var confirmation = _lexware.AddVoucher("orderconfirmation", "open", "AB-0101", "2026-11-05", null, 10_000m, 11_900m, contact, "Kraus",
            title: "Auftragsbestätigung");
        _lexware.Vouchers[confirmation]["precedingSalesVoucherId"] = quotation;
        var down = _lexware.AddVoucher("invoice", "open", "RE-0101", "2026-11-10", "2026-11-24", 3_000m, 3_570m, contact, "Kraus",
            title: $"1. Abschlagsrechnung {number}");
        await BackgroundAsync();
        await BackgroundAsync();
        var links = await DbAsync(db => db.Set<LexwareVoucherLink>().AsNoTracking().Where(l => l.BauakteId == bauakte).ToListAsync(Ct));
        links.Select(l => l.LexwareId).ShouldBe([quotation, confirmation, down], ignoreOrder: true);
        links.ShouldAllBe(l => l.Origin == LexwareVoucherLink.OriginAuto);
        (await PhaseAsync(bauakte)).ShouldBe("ordered");

        await DbAsync(async db =>
        {
            (await db.Set<Bauakte>().SingleAsync(b => b.Id == bauakte, Ct)).ChangePhase(BauaktePhase.InProgress);
            return await db.SaveChangesAsync(Ct);
        });

        // Schlussrechnung in Lexware Office, von Hand zugeordnet: „Abgerechnet“.
        var final = _lexware.AddVoucher("invoice", "open", "RE-0102", "2026-11-28", "2026-12-12", 7_000m, 8_330m, contact, "Kraus", title: "Schlussrechnung");
        await SendAsync<LexwareVoucherResponse>(_admin, HttpMethod.Post, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/assign",
            new { lexwareId = final, type = "invoice" }, HttpStatusCode.Created);
        (await PhaseAsync(bauakte)).ShouldBe("invoiced");

        // Rechnungsplan: reine Übersicht der zugeordneten Belege.
        var plan = await SendAsync<SalesPlanResponse>(_admin, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/plan");
        plan.VoucherCreation.ShouldBeFalse();
        plan.OrderNet.ShouldBe(10_000m);
        plan.OrderSource.ShouldBe("Auftragsbestätigung AB-0101");
        plan.DownPaymentCount.ShouldBe(1);
        plan.DownPaymentsNet.ShouldBe(3_000m);
        plan.FinalInvoiceExists.ShouldBeTrue();
        plan.FinalInvoiceNet.ShouldBe(7_000m);
        plan.PaidGross.ShouldBe(0m);
        plan.OpenGross.ShouldBe(11_900m);
        plan.NotBilledNet.ShouldBe(0m);
        plan.Vouchers.Count.ShouldBe(4);
        plan.Vouchers.ShouldAllBe(v => v.Id == null && v.LexwareUrl != null);
        plan.Vouchers.Single(v => v.LexwareId == down).TypeName.ShouldBe("Abschlagsrechnung");
        plan.Vouchers.Single(v => v.LexwareId == final).TypeName.ShouldBe("Schlussrechnung");
        plan.Hints.ShouldNotContain(h => h.Contains("Abschlag nach Leistungsstand", StringComparison.Ordinal));

        // Alles bezahlt: „Zur Abschlussprüfung“ (im Hintergrund wie beim Öffnen der Bauakte).
        _lexware.Vouchers[down]["voucherStatus"] = "paid";
        _lexware.Vouchers[final]["voucherStatus"] = "paid";
        await BackgroundAsync();
        (await PhaseAsync(bauakte)).ShouldBe("review");
        plan = await SendAsync<SalesPlanResponse>(_admin, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/plan");
        plan.PaidGross.ShouldBe(11_900m);
        plan.OpenGross.ShouldBe(0m);

        // Abgelehntes Angebot einer anderen Bauakte: „Angebot abgelehnt“.
        var (other, otherNumber) = await BauakteAsync(customer);
        _lexware.AddVoucher("quotation", "rejected", "AG-0102", "2026-11-12", null, 5_000m, 5_950m, contact, "Kraus", title: $"Angebot {otherNumber}");
        await BackgroundAsync();
        (await PhaseAsync(other)).ShouldBe("declined");

        // Nur lesende Aufrufe bei Lexware Office.
        _lexware.Calls.ShouldAllBe(c => c.Method == "GET" || c.Path.StartsWith("/v1/contacts", StringComparison.Ordinal));
        (await DbAsync(db => db.Set<SalesVoucher>().CountAsync(Ct))).ShouldBe(0);
    }
}
