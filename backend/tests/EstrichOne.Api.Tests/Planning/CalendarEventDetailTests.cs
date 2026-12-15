using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Tests.Support;

namespace EstrichOne.Api.Tests.Planning;

/// <summary>
/// Termindetails: Beschreibung mit einfacher Formatierung (serverseitig bereinigt), höchstens drei Anhänge (eigene Dateien,
/// Rechte wie der Termin, nie im Abo), „Beschäftigt/Frei“ und private Termine (andere sehen nur „Beschäftigt“).
/// </summary>
public sealed class CalendarEventDetailTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private DateTime Day => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), ICalendarFormat.Berlin).DateTime)
        .AddDays(5).ToDateTime(new TimeOnly(9, 0));

    private static string Local(DateTime value) => value.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    private static async Task<(HttpStatusCode Status, string Body)> StatusAsync(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string url, object? body = null)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private async Task<HttpClient> LoginAsync(string userName)
    {
        var client = _factory.CreateClient();
        return client.WithToken((await client.LoginOkAsync(userName)).AccessToken);
    }

    private static async Task<Guid> CalendarAsync(HttpClient client, string name, bool isPrivate = false)
    {
        var id = Guid.CreateVersion7();
        await SendAsync<CalendarResponse>(client, HttpMethod.Put, $"/api/v1/calendar/calendars/{id}", new { name, color = "#188918", kind = "personal", isPrivate });
        return id;
    }

    private Dictionary<string, object?> Body(Guid calendarId, string title, object? extra = null)
    {
        var start = Day;
        var body = new Dictionary<string, object?>
        {
            ["calendarId"] = calendarId, ["title"] = title, ["kind"] = "appointment", ["allDay"] = false,
            ["start"] = Local(start), ["end"] = Local(start.AddHours(1)),
        };
        foreach (var property in extra?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(extra);
        }

        return body;
    }

    /// <summary>Eigene Datei ohne Bauakte hochladen (wie aus dem Editor).</summary>
    private static async Task<Guid> FileAsync(HttpClient client, string name)
    {
        var content = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n" + name);
        var id = Guid.CreateVersion7();
        (await client.PostAsJsonAsync("/api/v1/files", new
        {
            id, kind = "document", originalName = name, contentType = "application/pdf", sizeBytes = (long)content.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
        }, Ct)).EnsureSuccessStatusCode();
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new("application/octet-stream");
        (await client.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body, Ct)).EnsureSuccessStatusCode();
        return id;
    }

    [Fact]
    public async Task Description_Formatting_IsSanitized_PlainTextForAppsAndFeed_AppSaveKeepsFormatting()
    {
        await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        using var lukas = await LoginAsync("lukas");
        var calendar = await CalendarAsync(lukas, "Montage Lukas");
        var id = Guid.CreateVersion7();

        var html = "<p>Bitte <b>Schlüssel</b> mitbringen &amp; <i>pünktlich</i> sein</p><script>alert(1)</script>"
            + "<ul><li onclick=\"x()\">Zugang Tor 2</li><li>Ansprechpartner <a href=\"https://example.org/plan\" onmouseover=\"y()\">Plan</a></li></ul>"
            + "<a href=\"javascript:alert(2)\">Klick</a><img src=x onerror=alert(3)><u>Wichtig</u><div style=\"color:red\">";
        var saved = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}", Body(calendar, "Baubesprechung", new { descriptionHtml = html }));

        saved.DescriptionHtml.ShouldNotBeNull();
        saved.DescriptionHtml.ShouldContain("<b>Schlüssel</b>");
        saved.DescriptionHtml.ShouldContain("<a href=\"https://example.org/plan\" target=\"_blank\" rel=\"noopener noreferrer\">Plan</a>");
        foreach (var bad in new[] { "script", "alert", "onclick", "onmouseover", "javascript", "<img", "style", "onerror" })
        {
            saved.DescriptionHtml.ShouldNotContain(bad, Case.Insensitive);
        }

        saved.DescriptionHtml.ShouldEndWith("</div>");
        saved.Description.ShouldBe("Bitte Schlüssel mitbringen & pünktlich sein\n\nZugang Tor 2\nAnsprechpartner Plan (https://example.org/plan)\nKlickWichtig");

        // Die App kennt nur den reinen Text: unverändert gespeichert bleibt die Formatierung erhalten …
        var app = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}",
            Body(calendar, "Baubesprechung Halle", new { description = saved.Description, expectedVersion = saved.Version }));
        app.DescriptionHtml.ShouldBe(saved.DescriptionHtml);

        // … geänderter Text ersetzt sie.
        var changed = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}",
            Body(calendar, "Baubesprechung Halle", new { description = "Nur noch Text" }));
        changed.DescriptionHtml.ShouldBeNull();
        changed.Description.ShouldBe("Nur noch Text");

        // Ohne Formatierung wird nur reiner Text gespeichert.
        var plain = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}",
            Body(calendar, "Baubesprechung Halle", new { descriptionHtml = "<div>Zeile eins</div><div>Zeile &lt;zwei&gt;</div>" }));
        plain.DescriptionHtml.ShouldBeNull();
        plain.Description.ShouldBe("Zeile eins\nZeile <zwei>");
    }

    [Fact]
    public void Sanitizer_KeepsOnlyAllowedMarkup()
    {
        CalendarHtml.Clean("<B>fett</B><EM>schräg</EM>").ShouldBe("<b>fett</b><em>schräg</em>");
        CalendarHtml.Clean("<p></p><br>  ").ShouldBeNull();
        CalendarHtml.Clean("<style>p{}</style>Text<iframe src=x></iframe>").ShouldBe("Text");
        CalendarHtml.Clean("<a href='mailto:info@example.org'>Mail</a>").ShouldBe("<a href=\"mailto:info@example.org\" target=\"_blank\" rel=\"noopener noreferrer\">Mail</a>");
        CalendarHtml.Clean("<a href=\"data:text/html,x\">x</a>").ShouldBe("x");
        CalendarHtml.Clean("<b><i>offen</b>").ShouldBe("<b><i>offen</i></b>");
        CalendarHtml.Clean("</b>Text").ShouldBe("Text");
        CalendarHtml.Clean("\"Zitat\" <!-- versteckt -->").ShouldBe("&quot;Zitat&quot;");
    }

    [Fact]
    public async Task Attachments_AtMostThree_OwnFiles_ReadableLikeTheEvent_NeverInFeed()
    {
        await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        await _factory.CreateUserAsync("anna", roleIds: StandardRoles.OfficeId);
        await _factory.CreateUserAsync("paul", roleIds: StandardRoles.SiteWorkerId);
        using var lukas = await LoginAsync("lukas");
        using var anna = await LoginAsync("anna");
        using var paul = await LoginAsync("paul");
        var team = await CalendarAsync(lukas, "Montage Lukas");
        var secret = await CalendarAsync(lukas, "Privat Lukas", isPrivate: true);
        var files = new List<Guid>();
        for (var i = 1; i <= 4; i++)
        {
            files.Add(await FileAsync(lukas, $"Plan {i}.pdf"));
        }

        // Vier Anhänge: abgelehnt mit Hinweis auf die Bauakte; drei gehen.
        var id = Guid.CreateVersion7();
        var four = await StatusAsync(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}", Body(team, "Aufmaß", new { attachmentFileIds = files }));
        four.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        four.Body.ShouldContain("Maximal 3 Anhänge pro Termin. Weitere Dokumente bitte in der Bauakte ablegen.");
        var saved = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}",
            Body(team, "Aufmaß", new { attachmentFileIds = files.Take(3) }));
        saved.Attachments.ShouldNotBeNull().Select(a => a.FileName).ShouldBe(["Plan 1.pdf", "Plan 2.pdf", "Plan 3.pdf"]);
        saved.Attachments!.ShouldAllBe(a => a.ContentType == "application/pdf" && a.SizeBytes > 0);

        // Ohne Angabe bleiben die Anhänge (App speichert ohne Anhänge), eine Liste ersetzt sie.
        var kept = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}", Body(team, "Aufmaß EG"));
        kept.Attachments!.Count.ShouldBe(3);
        var swapped = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}",
            Body(team, "Aufmaß EG", new { attachmentFileIds = new[] { files[0], files[3] } }));
        swapped.Attachments!.Select(a => a.Id).ShouldBe([files[0], files[3]]);

        // Fremde Dateien lassen sich nicht anhängen.
        var annaFile = await FileAsync(anna, "Angebot.pdf");
        (await StatusAsync(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}",
            Body(team, "Fremd", new { attachmentFileIds = new[] { annaFile } }))).Status.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Lesen wie der Termin: Anna sieht Lukas' Kalender (nur lesen) und damit die Anhänge, auch beim Duplizieren in den eigenen Kalender.
        (await StatusAsync(anna, HttpMethod.Get, $"/api/v1/files/{files[0]}/content")).Status.ShouldBe(HttpStatusCode.OK);
        var annaCalendar = (await anna.GetFromJsonAsync<List<CalendarResponse>>("/api/v1/calendar/calendars", TestJson.Options, Ct))!
            .Single(c => c.Kind == CalendarKind.Personal && c.Access == CalendarAccess.Manage).Id;
        var copy = await SendAsync<CalendarEventDetail>(anna, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}",
            Body(annaCalendar, "Aufmaß (Kopie)", new { attachmentFileIds = new[] { files[0] } }));
        copy.Attachments!.ShouldHaveSingleItem().FileName.ShouldBe("Plan 1.pdf");

        // Privater Kalender: niemand sonst sieht die Anhänge.
        await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{Guid.CreateVersion7()}",
            Body(secret, "Arzt", new { attachmentFileIds = new[] { files[1] } }));
        (await StatusAsync(anna, HttpMethod.Get, $"/api/v1/files/{files[1]}/content")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(paul, HttpMethod.Get, $"/api/v1/files/{files[1]}/content")).Status.ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(paul, HttpMethod.Get, $"/api/v1/files/{files[2]}/content")).Status.ShouldBe(HttpStatusCode.NotFound);

        // Abo: weder Inhalt noch Dateiname der Anhänge.
        var feed = await SendAsync<CalendarFeedResponse>(lukas, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarIds = new[] { team, secret } });
        using var ics = await _factory.CreateClient().GetAsync(new Uri(new Uri(feed.Url!).AbsolutePath, UriKind.Relative), Ct);
        var text = await ics.Content.ReadAsStringAsync(Ct);
        text.ShouldContain("SUMMARY:Aufmaß EG");
        text.ShouldNotContain("Plan 1");
        text.ShouldNotContain("ATTACH");
        text.ShouldNotContain("%PDF");
    }

    [Fact]
    public async Task PrivateEvent_OthersSeeOnlyBusy_InListDetailSearchAndFeed_FreeIsKept()
    {
        var lukasUser = await _factory.CreateUserAsync("lukas", roleIds: StandardRoles.SiteWorkerId);
        await _factory.CreateUserAsync("anna", roleIds: StandardRoles.OfficeId);
        using var lukas = await LoginAsync("lukas");
        using var anna = await LoginAsync("anna");
        var team = await CalendarAsync(lukas, "Montage Lukas");
        var file = await FileAsync(lukas, "Befund.pdf");
        var id = Guid.CreateVersion7();
        var saved = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Put, $"/api/v1/calendar/events/{id}", Body(team, "Zahnarzt Geheimsache",
            new { location = "Praxis Beispiel", description = "Vertraulich", visibility = "private", showAs = "free", attachmentFileIds = new[] { file } }));
        saved.Visibility.ShouldBe(CalendarVisibility.Private);
        saved.ShowAs.ShouldBe(CalendarShowAs.Free);
        saved.Title.ShouldBe("Zahnarzt Geheimsache");

        var from = Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var list = await anna.GetFromJsonAsync<List<CalendarOccurrence>>($"/api/v1/calendar/events?from={from}&to={from}&calendars={team}", TestJson.Options, Ct);
        var seen = list!.ShouldHaveSingleItem();
        seen.Title.ShouldBe("Beschäftigt");
        seen.Location.ShouldBeNull();
        seen.Description.ShouldBeNull();
        seen.Masked.ShouldBeTrue();
        seen.CanEdit.ShouldBeFalse();

        var detail = await SendAsync<CalendarEventDetail>(anna, HttpMethod.Get, $"/api/v1/calendar/events/{id}");
        detail.Title.ShouldBe("Beschäftigt");
        detail.Masked.ShouldBeTrue();
        detail.Attachments.ShouldBeNull();
        detail.Description.ShouldBeNull();
        (await StatusAsync(anna, HttpMethod.Get, $"/api/v1/files/{file}/content")).Status.ShouldBe(HttpStatusCode.NotFound);

        var search = await anna.GetFromJsonAsync<List<CalendarOccurrence>>("/api/v1/calendar/search?q=Geheimsache", TestJson.Options, Ct);
        search!.ShouldBeEmpty();

        var feed = await SendAsync<CalendarFeedResponse>(anna, HttpMethod.Post, "/api/v1/calendar/feeds", new { calendarIds = new[] { team } });
        var text = await _factory.CreateClient().GetStringAsync(new Uri(new Uri(feed.Url!).AbsolutePath, UriKind.Relative), Ct);
        text.ShouldContain("SUMMARY:Beschäftigt");
        text.ShouldNotContain("Geheimsache");
        text.ShouldNotContain("Praxis");

        // Der Besitzer sieht alles, auch im eigenen Abo.
        var own = await SendAsync<CalendarEventDetail>(lukas, HttpMethod.Get, $"/api/v1/calendar/events/{id}");
        own.Masked.ShouldBeFalse();
        own.Attachments!.ShouldHaveSingleItem();
        lukasUser.Id.ShouldNotBe(Guid.Empty);
    }
}
