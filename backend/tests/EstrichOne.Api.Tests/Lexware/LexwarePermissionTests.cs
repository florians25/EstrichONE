using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Infrastructure.Persistence.Migrations;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Lexware;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Lexware;

/// <summary>
/// Feine Rechte für Lexware Office (Belege und Beträge sehen, Beleg-PDF öffnen, zuordnen, Kunden übernehmen, einrichten),
/// serverseitig je Recht geprüft, dazu Sync-Daten ohne Lexware für Baustellenrollen, die Migration bestehender Rollen,
/// Rechtekatalog mit Bereichen und Vorlagen und die Sammelübernahme „Kunden aus Lexware übernehmen“.
/// </summary>
public sealed class LexwarePermissionTests(PostgresFixture postgres) : IAsyncLifetime
{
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
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
        _lexware.Dispose();
    }

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string path, object? body = null,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestJson.Options) };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestJson.Options) };
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private async Task ConfigureAsync()
    {
        await SendAsync<JsonObject>(_admin, HttpMethod.Put, "/api/v1/settings/modules", new { modules = new Dictionary<string, bool> { ["lexware"] = true } });
        await SendAsync<LexwareSettingsResponse>(_admin, HttpMethod.Put, "/api/v1/settings/integrations/lexware",
            new { apiKey = FakeLexware.Key, newCustomersSync = false, autoCreate = false });
    }

    private async Task<Guid> CustomerAsync(string name, string? email = null, string? street = null, string? postalCode = null, string? city = null)
    {
        var id = Guid.CreateVersion7();
        await SendAsync<JsonObject>(_admin, HttpMethod.Post, "/api/v1/contacts",
            new { lexwareCreateAnyway = true, lexwareSync = false, id, kind = "company", name, email, street, postalCode, city }, HttpStatusCode.Created);
        return id;
    }

    private async Task<HttpClient> ClientWithAsync(string name, params string[] permissions)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        // „Bauakten sehen“ gilt nur für zugeteilte Bauakten; die Prüfungen hier betreffen Lexware, nicht die Zuteilung.
        string[] grants = permissions.Contains(Permissions.BauaktenRead) ? [.. permissions, Permissions.BauaktenReadUnassigned] : permissions;
        var role = Role.Create(Guid.CreateVersion7(), "Rolle " + name, "", isSystem: false, grants);
        db.Add(role);
        await db.SaveChangesAsync(Ct);
        return await _factory.CreateClientAsAsync(name, role.Id);
    }

    // ---------- Katalog, Bereiche, Vorlagen ----------

    [Fact]
    public async Task Catalog_HasAreasLabelsAndTemplates_SiteTemplatesWithoutLexware()
    {
        var catalog = await SendAsync<List<PermissionInfo>>(_admin, HttpMethod.Get, "/api/v1/access/permissions");
        var groups = await SendAsync<List<PermissionGroupInfo>>(_admin, HttpMethod.Get, "/api/v1/access/permission-groups");
        catalog.ShouldAllBe(p => !string.IsNullOrWhiteSpace(p.Label) && !string.IsNullOrWhiteSpace(p.Description));
        catalog.Select(p => p.Group).Distinct().ShouldBe(groups.Select(g => g.Name), ignoreOrder: true);
        catalog.Where(p => p.Group == "Lexware Office").Select(p => p.Code)
            .ShouldBe(["invoices.read", "lexware.open", "invoices.assign", "lexware.suggestions", "lexware.contacts", "lexware.articles", "lexware.settings"], ignoreOrder: true);
        foreach (var text in catalog.SelectMany(p => new[] { p.Label, p.Description }).Concat(groups.Select(g => g.Description)))
        {
            text.ShouldNotContain("–");
            text.ShouldNotContain("—");
            text.ShouldNotContain("·");
        }

        var templates = await SendAsync<List<RoleTemplate>>(_admin, HttpMethod.Get, "/api/v1/access/role-templates");
        templates.Select(t => t.Name).ShouldBe(["Bauleitung", "Büro", "Kolonnenführer", "Mitarbeiter Baustelle", "Bauarbeiter"]);
        templates.SelectMany(t => t.Permissions).ShouldAllBe(p => Permissions.Exists(p));
        foreach (var site in templates.Where(t => t.Key is "kolonnenfuehrer" or "baustelle" or "bauarbeiter"))
        {
            site.Permissions.Intersect(Permissions.LexwareData).ShouldBeEmpty(site.Name);
        }

        templates.Single(t => t.Key == "buero").Permissions.ShouldContain(Permissions.LexwareContacts);
        templates.Single(t => t.Key == "bauleitung").Permissions.ShouldNotContain(Permissions.InvoicesAssign);

        // Vorlagen und Bereiche nur für die Rechteverwaltung.
        var site2 = await ClientWithAsync("baustelle-katalog", Permissions.BauaktenRead);
        (await StatusAsync(site2, HttpMethod.Get, "/api/v1/access/role-templates")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(site2, HttpMethod.Get, "/api/v1/access/permission-groups")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Migration_KeepsOfficeBehaviour_SiteRolesLoseLexware()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var office = Role.Create(Guid.CreateVersion7(), "Altes Büro", "", false,
            ["bauakten.read", "bauakten.edit_all", "contacts.read", "contacts.edit", "invoices.read", "invoices.assign", "settings.integrations"]);
        var billing = Role.Create(Guid.CreateVersion7(), "Buchhaltung", "", false, ["contacts.read", "invoices.read", "purchases.read"]);
        var site = Role.Create(Guid.CreateVersion7(), "Kolonne alt", "", false,
            ["bauakten.read", "bauakten.edit", "diary.write", "timesheets.own", "invoices.read", "salesinvoices.read", "contacts.read"]);
        db.AddRange(office, billing, site);
        await db.SaveChangesAsync(Ct);

        await db.Database.ExecuteSqlRawAsync(LexwareRechteFein.UpSql, Ct);

        async Task<HashSet<string>> Of(Guid id) =>
            (await db.Set<RoleGrant>().AsNoTracking().Where(g => g.RoleId == id).Select(g => g.Permission).ToListAsync(Ct)).ToHashSet();
        var officeNow = await Of(office.Id);
        officeNow.ShouldContain("lexware.open");
        officeNow.ShouldContain("lexware.contacts");
        officeNow.ShouldContain("lexware.settings");
        officeNow.ShouldContain("invoices.assign");
        var billingNow = await Of(billing.Id);
        billingNow.ShouldBe(["contacts.read", "invoices.read", "purchases.read", "lexware.open"], ignoreOrder: true);
        var siteNow = await Of(site.Id);
        siteNow.ShouldBe(["bauakten.read", "bauakten.edit", "diary.write", "timesheets.own", "contacts.read"], ignoreOrder: true);
        (await Of(StandardRoles.SiteWorkerId)).Intersect(Permissions.LexwareData).ShouldBeEmpty();
        (await Of(StandardRoles.OfficeId)).ShouldContain("lexware.open");
    }

    // ---------- Autorisierung je Recht ----------

    [Fact]
    public async Task EachRight_IsEnforcedOnTheServer()
    {
        await ConfigureAsync();
        var customer = await CustomerAsync("Rechte Bau GmbH");
        var lexContact = _lexware.AddContact("Rechte Bau GmbH");
        await SendAsync<JsonObject>(_admin, HttpMethod.Put, $"/api/v1/lexware/customers/{customer}/sync", new { enabled = true });
        await SendAsync<CustomerLexwareResponse>(_admin, HttpMethod.Post, $"/api/v1/lexware/customers/{customer}/link", new { lexwareContactId = lexContact });
        var bauakte = Guid.CreateVersion7();
        await SendAsync<JsonObject>(_admin, HttpMethod.Post, "/api/v1/bauakten",
            new { id = bauakte, title = "Rechte", customerId = customer, street = "Am Anger 7", postalCode = "83022", city = "Rosenheim" }, HttpStatusCode.Created);
        var unknownLink = Guid.CreateVersion7();

        // Mitarbeiter Baustelle: nichts aus Lexware Office.
        var site = await ClientWithAsync("baustelle", "bauakten.read", "contacts.read", "diary.write");
        var siteStatus = await SendAsync<LexwareStatusResponse>(site, HttpMethod.Get, "/api/v1/lexware/status");
        (siteStatus.CanRead, siteStatus.CanOpen, siteStatus.CanAssign, siteStatus.CanImport, siteStatus.CanManage).ShouldBe((false, false, false, false, false));
        (await StatusAsync(site, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(site, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/plan")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(site, HttpMethod.Get, $"/api/v1/lexware/customers/{customer}")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(site, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/{unknownLink}/document")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(site, HttpMethod.Get, "/api/v1/lexware/contacts/bulk-import/preview")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(site, HttpMethod.Get, "/api/v1/settings/integrations/lexware")).ShouldBe(HttpStatusCode.Forbidden);

        // Belege und Beträge sehen: Liste ja, PDF nein, zuordnen nein.
        var view = await ClientWithAsync("ansehen", "bauakten.read", "contacts.read", "invoices.read");
        var viewData = await SendAsync<BauakteLexwareResponse>(view, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware");
        viewData.CanOpen.ShouldBeFalse();
        viewData.CanAssign.ShouldBeFalse();
        (await StatusAsync(view, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/{unknownLink}/document")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(view, HttpMethod.Get, $"/api/v1/lexware/customers/{customer}/vouchers/x1/document")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(view, HttpMethod.Post, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/assign", new { lexwareId = "x", type = "invoice" }))
            .ShouldBe(HttpStatusCode.Forbidden);

        // Beleg-PDF öffnen: am Server erlaubt (unbekannter Beleg: 404 statt 403), ohne „sehen“ aber nicht.
        var open = await ClientWithAsync("oeffnen", "bauakten.read", "contacts.read", "invoices.read", "lexware.open");
        (await SendAsync<BauakteLexwareResponse>(open, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware")).CanOpen.ShouldBeTrue();
        (await StatusAsync(open, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/{unknownLink}/document")).ShouldBe(HttpStatusCode.NotFound);
        var openOnly = await ClientWithAsync("nur-pdf", "bauakten.read", "lexware.open");
        (await StatusAsync(openOnly, HttpMethod.Get, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/{unknownLink}/document")).ShouldBe(HttpStatusCode.Forbidden);

        // Zuordnen: erlaubt, Kunden übernehmen aber nicht.
        var assign = await ClientWithAsync("zuordnen", "bauakten.read", "contacts.read", "contacts.edit", "invoices.read", "invoices.assign");
        (await StatusAsync(assign, HttpMethod.Delete, $"/api/v1/bauakten/{bauakte}/lexware/vouchers/{unknownLink}")).ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(assign, HttpMethod.Get, "/api/v1/lexware/contacts/bulk-import/preview")).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(assign, HttpMethod.Post, $"/api/v1/lexware/contacts/{lexContact}/import", new { })).ShouldBe(HttpStatusCode.Forbidden);

        // Kunden übernehmen: Vorschau, Liste und Einzelübernahme; ohne „Kontakte bearbeiten“ nicht.
        var contacts = await ClientWithAsync("uebernehmen", "contacts.read", "contacts.edit", "lexware.contacts");
        (await StatusAsync(contacts, HttpMethod.Get, "/api/v1/lexware/contacts/bulk-import/preview")).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(contacts, HttpMethod.Get, "/api/v1/lexware/contacts")).ShouldBe(HttpStatusCode.OK);
        (await SendAsync<LexwareStatusResponse>(contacts, HttpMethod.Get, "/api/v1/lexware/status")).CanImport.ShouldBeTrue();
        // Verknüpfen mit vorhandenen Kunden verlangt zusätzlich „zuordnen“.
        (await StatusAsync(contacts, HttpMethod.Post, "/api/v1/lexware/contacts/bulk-import",
            new { items = new[] { new { lexwareContactId = "x", action = "link", contactId = customer } } })).ShouldBe(HttpStatusCode.Forbidden);
        var contactsWithoutEdit = await ClientWithAsync("uebernehmen-ohne", "contacts.read", "lexware.contacts");
        (await StatusAsync(contactsWithoutEdit, HttpMethod.Get, "/api/v1/lexware/contacts/bulk-import/preview")).ShouldBe(HttpStatusCode.Forbidden);

        // Einrichten: eigenes Recht; „Integrationen einrichten“ allein betrifft nur noch Microsoft Teams.
        var settings = await ClientWithAsync("einrichten", "lexware.settings");
        (await StatusAsync(settings, HttpMethod.Get, "/api/v1/settings/integrations/lexware")).ShouldBe(HttpStatusCode.OK);
        (await SendAsync<LexwareStatusResponse>(settings, HttpMethod.Get, "/api/v1/lexware/status")).CanManage.ShouldBeTrue();
        var teams = await ClientWithAsync("teams", "settings.integrations");
        (await StatusAsync(teams, HttpMethod.Get, "/api/v1/settings/integrations/lexware")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SyncPayload_WithoutLexwareRight_OmitsLexwareData()
    {
        await ConfigureAsync();
        var customer = await CustomerAsync("Sync Bau GmbH");
        await SendAsync<JsonObject>(_admin, HttpMethod.Put, $"/api/v1/lexware/customers/{customer}/sync", new { enabled = true });

        var site = await ClientWithAsync("sync-baustelle", "contacts.read", "bauakten.read");
        var (siteChanges, _) = await site.PullUntilAsync(null, list => list.Any(c => c.Id == customer));
        var siteData = siteChanges.Last(c => c.Id == customer).Data!.AsObject();
        siteData.ContainsKey("name").ShouldBeTrue();
        siteData.ContainsKey("lexwareSync").ShouldBeFalse();

        var office = await ClientWithAsync("sync-buero", "contacts.read", "bauakten.read", "invoices.read");
        var (officeChanges, _) = await office.PullUntilAsync(null, list => list.Any(c => c.Id == customer));
        officeChanges.Last(c => c.Id == customer).Data!["lexwareSync"]!.GetValue<bool>().ShouldBeTrue();
    }

    // ---------- Kunden aus Lexware übernehmen ----------

    private static async Task<LexwareImportJobStatus> WaitAsync(HttpClient client)
    {
        for (var i = 0; i < 200; i++)
        {
            var status = await SendAsync<LexwareImportJobStatus>(client, HttpMethod.Get, "/api/v1/lexware/contacts/bulk-import");
            if (!status.Running)
            {
                return status;
            }

            await Task.Delay(50, Ct);
        }

        throw new TimeoutException("Die Übernahme wurde nicht fertig.");
    }

    [Fact]
    public async Task BulkImport_PreviewSelectionJob_IsIdempotentAndCreatesNoDuplicates()
    {
        await ConfigureAsync();
        var existing = await CustomerAsync("Estrich Huber GmbH", street: "Hauptstr. 1", postalCode: "83022", city: "Rosenheim");
        var linkedCustomer = await CustomerAsync("Schon Verknüpft AG");
        await SendAsync<JsonObject>(_admin, HttpMethod.Put, $"/api/v1/lexware/customers/{linkedCustomer}/sync", new { enabled = true });
        var lexLinked = _lexware.AddContact("Schon Verknüpft AG");
        await SendAsync<CustomerLexwareResponse>(_admin, HttpMethod.Post, $"/api/v1/lexware/customers/{linkedCustomer}/link", new { lexwareContactId = lexLinked });
        // 60 neue Kunden: mehr als eine Seite der Lexware-API bei kleiner Seitengröße (Paging).
        var fresh = Enumerable.Range(1, 60).Select(i => _lexware.AddContact($"Neukunde {i:00} GmbH", street: $"Weg {i}", zip: "80331", city: "München")).ToList();
        var duplicate = _lexware.AddContact("Estrich Huber GmbH", street: "Hauptstr. 1", zip: "83022", city: "Rosenheim");
        var linkDuplicate = _lexware.AddContact("Estrich Huber", street: "Hauptstr. 1", zip: "83022", city: "Rosenheim");

        var preview = await SendAsync<LexwareImportPreviewResponse>(_admin, HttpMethod.Get, "/api/v1/lexware/contacts/bulk-import/preview?refresh=true");
        (preview.Total, preview.New, preview.Linked, preview.Duplicates).ShouldBe((63, 60, 1, 2));
        var dup = preview.Items.Single(i => i.Contact.Id == duplicate);
        dup.State.ShouldBe("duplicate");
        dup.Match!.Customer.Id.ShouldBe(existing);
        dup.Match.Reasons.ShouldNotBeEmpty();
        preview.Items.Single(i => i.Contact.Id == lexLinked).Match!.Customer.Id.ShouldBe(linkedCustomer);

        // Auswahl: alle neuen, die bereits verknüpfte (wird übersprungen), eine Dublette ohne Entscheidung (übersprungen) und eine zum Verknüpfen.
        var items = fresh.Select(id => new LexwareImportItem(id)).Append(new LexwareImportItem(lexLinked)).Append(new LexwareImportItem(duplicate))
            .Append(new LexwareImportItem(linkDuplicate, LexwareCustomerImport.Link, existing)).ToList();
        var started = await SendAsync<LexwareImportJobStatus>(_admin, HttpMethod.Post, "/api/v1/lexware/contacts/bulk-import", new { items }, HttpStatusCode.Accepted);
        started.Total.ShouldBe(63);
        var done = await WaitAsync(_admin);
        (done.Created, done.Linked, done.Skipped, done.Failed).ShouldBe((60, 1, 2, 0), done.Message);
        done.Issues.Select(i => i.LexwareContactId).ShouldBe([lexLinked, duplicate], ignoreOrder: true);
        done.Issues.Single(i => i.LexwareContactId == duplicate).Reason.ShouldContain("Dublette");

        var links = await DbAsync(db => db.Set<LexwareContactLink>().AsNoTracking().ToListAsync(Ct));
        links.Select(l => l.LexwareContactId).ShouldBeUnique();
        links.Single(l => l.LexwareContactId == linkDuplicate).ContactId.ShouldBe(existing);
        fresh.ShouldAllBe(id => links.Any(l => l.LexwareContactId == id && l.Origin == LexwareLinkOrigin.ImportedFromLexware));
        var customers = await DbAsync(db => db.Set<Modules.Contacts.Exports.Contact>().AsNoTracking().CountAsync(Ct));

        // Zweiter Lauf mit derselben Auswahl: nichts Neues, keine Dubletten.
        await SendAsync<LexwareImportJobStatus>(_admin, HttpMethod.Post, "/api/v1/lexware/contacts/bulk-import", new { items }, HttpStatusCode.Accepted);
        var again = await WaitAsync(_admin);
        (again.Created, again.Linked, again.Failed).ShouldBe((0, 0, 0));
        (await DbAsync(db => db.Set<Modules.Contacts.Exports.Contact>().AsNoTracking().CountAsync(Ct))).ShouldBe(customers);

        // Bewusst neu anlegen trotz Dublette.
        await SendAsync<LexwareImportJobStatus>(_admin, HttpMethod.Post, "/api/v1/lexware/contacts/bulk-import",
            new { items = new[] { new LexwareImportItem(duplicate, LexwareCustomerImport.CreateAnyway) } }, HttpStatusCode.Accepted);
        (await WaitAsync(_admin)).Created.ShouldBe(1);
        var after = await SendAsync<LexwareImportPreviewResponse>(_admin, HttpMethod.Get, "/api/v1/lexware/contacts/bulk-import/preview");
        (after.New, after.Linked, after.Duplicates).ShouldBe((0, 63, 0));

        // Ungültige Aktion
        (await StatusAsync(_admin, HttpMethod.Post, "/api/v1/lexware/contacts/bulk-import",
            new { items = new[] { new { lexwareContactId = "x", action = "merge" } } })).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    private async Task<T> DbAsync<T>(Func<EstrichOneDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>());
    }
}
