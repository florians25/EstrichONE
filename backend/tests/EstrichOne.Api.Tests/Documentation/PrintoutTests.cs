using System.Net;
using System.Net.Http.Json;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Modules.Planning;
using EstrichOne.Api.Modules.Sync;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Ausdrucke im ERP-Stil: Kundenschreiben, Erstbegehungsprotokoll, Arbeitsplan, Abnahmeprotokoll und Onboarding-Unterlagen mit Belegtitel,
/// Inhalt und durchgehend der Formularschrift Liberation Sans (IBM Plex Mono nur für Zugangsdaten).
/// </summary>
public sealed class PrintoutTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";
    private ApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _factory = await ApiFactory.CreateMigratedAsync(postgres);

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static async Task<Guid> BauakteAsync(HttpClient client, string title)
    {
        var id = Guid.CreateVersion7();
        (await client.PushAsync(SyncClient.Op("bauakte.create", id, new { title, street = "Lindenstraße 5", postalCode = "84028", city = "Landshut" })))
            .Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        return id;
    }

    /// <summary>Text des Ausdrucks; Briefe und Berichte durchgehend in IBM Plex, Formulare (<paramref name="form"/>) in Liberation Sans.</summary>
    private static string Text(byte[] pdf, string sample, bool form = false)
    {
        var text = PdfText.Of(pdf, sample);
        using var document = PdfDocument.Open(pdf);
        var fonts = document.GetPages().SelectMany(p => p.Letters).Select(l => l.FontName ?? "").Distinct().ToList();
        // Formulare in Liberation Sans; gleich breite Schrift (IBM Plex Mono) nur für Zugangsdaten.
        var family = form ? "Liberation Sans" : "IBM Plex";
        fonts.ShouldContain(f => f.Contains(form ? family : "IBM Plex Sans", StringComparison.Ordinal), string.Join(", ", fonts));
        fonts.ShouldAllBe(f => f.Contains(family, StringComparison.Ordinal) || (form && f.Contains("IBM Plex Mono", StringComparison.Ordinal)), string.Join(", ", fonts));
        return text;
    }

    [Fact]
    public async Task CustomerLetter_InitialInspection_WorkPlan_AndAcceptance_UseTheBusinessLayout()
    {
        using var office = await _factory.CreateClientAsAsync("buero", StandardRoles.OfficeId);
        var bauakte = await BauakteAsync(office, "MFH Lindenstraße");

        using var created = await office.PostAsJsonAsync($"/api/v1/bauakten/{bauakte}/letters",
            new { subject = "Terminbestätigung {Bauvorhaben}", body = "wir bestätigen den Estrichtermin.\n\nBitte halten Sie die Zufahrt frei." }, Ct);
        created.StatusCode.ShouldBe(HttpStatusCode.OK, await created.Content.ReadAsStringAsync(Ct));
        var letter = (await created.Content.ReadFromJsonAsync<CustomerLetterResult>(TestJson.Options, Ct))!;
        var letterText = Text(await office.GetByteArrayAsync(new Uri($"/api/v1/files/{letter.FileId}/content", UriKind.Relative), Ct), "kundenschreiben", form: true);
        foreach (var expected in new[] { "Terminbestätigung MFH Lindenstraße", "Sehr geehrte Damen und Herren,", "Estrichtermin.", "Zufahrt", "Mit freundlichen Grüßen", "Seite:", "1 von 1" })
        {
            letterText.ShouldContain(expected);
        }

        (await office.PushAsync(SyncClient.Op("inspection.create", Guid.CreateVersion7(), new
        {
            bauakteId = bauakte, kind = "initialInspection", checks = new Dictionary<string, string> { ["substrate"] = "ok", ["edgeInsulation"] = "notOk" },
            remarks = "Randdämmstreifen fehlen im Bad.",
        }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        var inspection = Text(await office.GetByteArrayAsync(new Uri($"/api/v1/bauakten/{bauakte}/initial-inspection.pdf", UriKind.Relative), Ct), "erstbegehung", form: true);
        foreach (var expected in new[] { "Erstbegehung", "Prüfpunkt", "in Ordnung", "Mangel", "Randdämmstreifen fehlen im Bad." })
        {
            inspection.ShouldContain(expected);
        }

        var crewId = Guid.CreateVersion7();
        using (var crew = await office.PutAsJsonAsync($"/api/v1/planning/crews/{crewId}", new { name = "Kolonne Nord", memberUserIds = Array.Empty<Guid>() }, Ct))
        {
            crew.StatusCode.ShouldBe(HttpStatusCode.OK, await crew.Content.ReadAsStringAsync(Ct));
        }

        using (var assignment = await office.PutAsJsonAsync($"/api/v1/planning/assignments/{Guid.CreateVersion7()}",
            new { bauakteId = bauakte, day = "2026-11-04", startTime = "07:00:00", activity = "Estrich einbringen EG", crewId }, Ct))
        {
            assignment.StatusCode.ShouldBe(HttpStatusCode.OK, await assignment.Content.ReadAsStringAsync(Ct));
        }

        var plan = Text(await office.GetByteArrayAsync(new Uri("/api/v1/planning/work-plan.pdf?from=2026-11-02&days=5", UriKind.Relative), Ct), "arbeitsplan", form: true);
        foreach (var expected in new[] { "Arbeitsplan", "Mi 04.11.", "07:00", "Estrich einbringen EG", "Kolonne Nord", "MFH Lindenstraße" })
        {
            plan.ShouldContain(expected);
        }

        (await office.PushAsync(SyncClient.Op("acceptance.create", Guid.CreateVersion7(), new
        {
            bauakteId = bauakte, result = "accepted", clientName = "Herr Kraus", contractorName = "M. Huber", scope = "Heizestrich EG und OG",
            clientSignature = new { png = Png, signedAt = _factory.Clock.GetUtcNow() }, contractorSignature = new { png = Png },
        }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        var files = (await office.GetFromJsonAsync<List<FileResponse>>($"/api/v1/bauakten/{bauakte}/files", TestJson.Options, Ct))!;
        var protocol = files.First(f => f.OriginalName.StartsWith("Abnahmeprotokoll", StringComparison.Ordinal));
        var acceptancePdf = await office.GetByteArrayAsync(new Uri($"/api/v1/files/{protocol.Id}/content", UriKind.Relative), Ct);
        var acceptance = Text(acceptancePdf, "abnahmeprotokoll", form: true);
        // Keine Dopplungen: Bauvorhaben und Firma (Auftragnehmer) nur im Kopf, der Ort der Abnahme nur, wenn er von der Baustelle abweicht.
        PdfText.Duplicates(acceptancePdf).ShouldBeEmpty();
        acceptance.ShouldNotContain("Ort der Abnahme");
        foreach (var expected in new[] { "Abnahmeprotokoll", "Heizestrich EG und OG", "Herr Kraus", "M. Huber", "Firmenstempel", "Ort, Datum" })
        {
            acceptance.ShouldContain(expected);
        }

        var form = Text(await office.GetByteArrayAsync(new Uri($"/api/v1/bauakten/{bauakte}/acceptance-form.pdf", UriKind.Relative), Ct), "abnahmeprotokoll-vordruck", form: true);
        form.ShouldContain("abgenommen mit Vorbehalt");
        form.ShouldContain("Firmenstempel");
    }

    [Fact]
    public async Task OnboardingLetter_ShowsAccessData()
    {
        using var admin = await _factory.CreateClientAsAsync("chefin", StandardRoles.AdministratorId);
        var employee = Guid.CreateVersion7();
        using (var saved = await admin.PutAsJsonAsync($"/api/v1/staff/employees/{employee}", new { firstName = "Anna", lastName = "Kraus", jobTitle = "Estrichlegerin" }, Ct))
        {
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        }

        using var response = await admin.PostAsJsonAsync($"/api/v1/staff/employees/{employee}/onboarding", new { userName = "anna.kraus", roleIds = new[] { StandardRoles.SiteWorkerId } }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var result = (await response.Content.ReadFromJsonAsync<EmployeeOnboardingResponse>(TestJson.Options, Ct))!;
        var text = Text(await admin.GetByteArrayAsync(new Uri($"/api/v1/files/{result.DocumentFileId}/content", UriKind.Relative), Ct), "onboarding", form: true);
        foreach (var expected in new[] { "anna.kraus", result.OneTimePassword, "Estrichlegerin", "Einmalpasswort", "Mit freundlichen Grüßen" })
        {
            text.ShouldContain(expected);
        }
    }
}
