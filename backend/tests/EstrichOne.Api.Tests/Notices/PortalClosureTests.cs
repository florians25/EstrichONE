using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Notices;
using EstrichOne.Api.Tests.Support;

#pragma warning disable CA1861 // Anfragekörper im Test

namespace EstrichOne.Api.Tests.Notices;

/// <summary>Sperre nur des Kundenportals: Zeitraum, Bereiche, Büro arbeitet weiter; eigene Domain für Links an Kunden.</summary>
public sealed class PortalClosureTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;
    private HttpClient _guest = null!;
    private JsonElement _form;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string>
        {
            ["EstrichOne:PublicUrl"] = "https://estrichone.firma.example", ["EstrichOne:PortalDomain"] = "firma-kd.example",
        });
        _admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
        _guest = _factory.CreateClient();
        using var saved = await _admin.PutAsJsonAsync($"/api/v1/inquiries/forms/{Guid.CreateVersion7()}", new
        {
            name = "Website", title = "Anfrage", active = true, statusPage = true, notifyEmails = new[] { "anfragen@firma.example" },
            fields = new object[] { new { key = "name", label = "Name", kind = "text" }, new { key = "email", label = "E-Mail", kind = "email", required = true } },
        }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        _form = await saved.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _guest.Dispose();
        await _factory.DisposeAsync();
    }

    private Uri Form => new($"/api/v1/public/inquiries/forms/{_form.GetProperty("key").GetString()}", UriKind.Relative);

    private Task<HttpResponseMessage> CloseAsync(PortalClosure closure) => _admin.PutAsJsonAsync("/api/v1/system/notices/admin/portal", closure, TestJson.Options, Ct);

    [Fact]
    public async Task Sperre_gilt_im_Zeitraum_fuer_Kunden_und_endet_von_selbst()
    {
        var now = _factory.Clock.GetUtcNow();
        (await CloseAsync(new PortalClosure("Betriebsurlaub <b>", now.AddMinutes(8), now.AddHours(3), IsMaintenance: false))).EnsureSuccessStatusCode();

        // Vorher: Ankündigung auf der Seite, Formular offen.
        WebUtility.HtmlDecode(await _guest.GetStringAsync(Form, Ct)).ShouldContain("Vorübergehend geschlossen ab");

        _factory.Clock.Advance(TimeSpan.FromMinutes(9));
        using var closed = await _guest.GetAsync(Form, Ct);
        closed.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var html = await closed.Content.ReadAsStringAsync(Ct);
        html = html.Replace("&#252;", "ü", StringComparison.Ordinal);
        html.ShouldContain("Vorübergehend geschlossen");
        html.ShouldContain("Betriebsurlaub &lt;b&gt;");
        html.ShouldContain("wieder verfügbar ab");

        using var link = await _guest.GetAsync(new Uri("/api/v1/public/acceptances/unbekannt", UriKind.Relative), Ct);
        link.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await link.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("PORTAL_CLOSED");

        // Büro und Vorschau laufen weiter.
        (await _admin.GetAsync(new Uri("/api/v1/bauakten", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = _form.GetProperty("previewUrl").GetString()!;
        (await _guest.GetAsync(new Uri($"/api/v1/public/inquiries/forms{preview["/formular".Length..]}", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        _factory.Clock.Advance(TimeSpan.FromHours(3));
        (await _guest.GetAsync(Form, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Sperre_gilt_nur_fuer_gewaehlte_Bereiche_und_laesst_sich_aufheben()
    {
        var now = _factory.Clock.GetUtcNow();
        (await CloseAsync(new PortalClosure(null, now, null, Forms: false, Inquiries: false, Approvals: false))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CloseAsync(new PortalClosure(null, now, now.AddMinutes(-1)))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CloseAsync(new PortalClosure(null, now, null, Forms: false))).EnsureSuccessStatusCode();
        (await _guest.GetAsync(Form, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _guest.GetAsync(new Uri("/api/v1/public/inquiries/status/abc", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);

        // Bleibt nach einem Neustart erhalten (Datenbank) und steht in der Verwaltung.
        var admin = await _admin.GetFromJsonAsync<AdminNoticesResponse>("/api/v1/system/notices/admin", TestJson.Options, Ct);
        admin!.Instance.Portal!.Forms.ShouldBeFalse();
        admin.PortalUrl.ShouldBe("https://firma-kd.example");

        (await _admin.DeleteAsync(new Uri("/api/v1/system/notices/admin/portal", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _guest.GetAsync(new Uri("/api/v1/public/inquiries/status/abc", UriKind.Relative), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sperren_darf_nur_die_Verwaltung()
    {
        using var worker = await _factory.CreateClientAsAsync("baustelle", TestRoles.FieldLeadId);
        using var response = await worker.PutAsJsonAsync("/api/v1/system/notices/admin/portal", new PortalClosure(null, _factory.Clock.GetUtcNow(), null), TestJson.Options, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Links_an_Kunden_zeigen_auf_die_eigene_Domain()
    {
        _form.GetProperty("url").GetString()!.ShouldStartWith("https://firma-kd.example/formular/");
        (await _guest.GetStringAsync(new Uri("/api/v1/public/inquiries/start", UriKind.Relative), Ct)).ShouldContain("Kundenportal");
    }

    [Theory]
    [InlineData("https://estrichone.firma.example:8443", "firma-kd.example", "https://firma-kd.example:8443")]
    [InlineData("https://estrichone.firma.example", " Firma-KD.example ", "https://firma-kd.example")]
    [InlineData("https://estrichone.firma.example", "", null)]
    [InlineData("https://estrichone.firma.example", "https://firma-kd.example/", null)]
    public void Adresse_des_Kundenportals(string main, string domain, string? expected) =>
        PublicAddress.Portal(new EstrichOneOptions { PublicUrl = new Uri(main), PortalDomain = domain }).ShouldBe(expected);
}
