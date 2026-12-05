// Integrationstests laufen unter Linux (CI); kurze Aufrufe ohne Abbruch-Token.
#pragma warning disable xUnit1051, CA1416
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Archive;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Archive;

/// <summary>Suite ↔ echter Archivserver über HTTPS: Kopplung, automatische Archivierung, Unveränderbarkeit, Löschsperre, Prüfung, Export.</summary>
public sealed class ArchiveTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private ArchiveServerHost _archive = null!;
    private HttpClient _admin = null!;
    private Guid _bauakteId;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres, new Dictionary<string, string> { ["EstrichOne:Archive:Worker"] = "false" });
        _archive = await ArchiveServerHost.StartAsync();
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
        using var response = await _admin.PostAsJsonAsync("/api/v1/bauakten", new { id = Guid.CreateVersion7(), title = "EFH Archiv" });
        _bauakteId = (await response.Content.ReadFromJsonAsync<BauakteDetail>(TestJson.Options))!.Id;
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _archive.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Pairing_WithWrongCode_IsRejected_WithRightCode_PinsCertificate()
    {
        var before = (await _admin.GetFromJsonAsync<ArchiveOverview>("/api/v1/archive/status", TestJson.Options))!;
        before.Connected.ShouldBeFalse();
        (await _admin.GetFromJsonAsync<List<ArchiveRuleDto>>("/api/v1/archive/rules", TestJson.Options))!.Count.ShouldBe(13);
        var code = _archive.NewCode();
        using var wrong = await _admin.PostAsJsonAsync("/api/v1/archive/pair", new { address = _archive.Address, code = "AAAA-BBBB-CCCC" });
        wrong.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await wrong.Content.ReadAsStringAsync()).ShouldContain("PEER_CODE_WRONG");

        using var paired = await _admin.PostAsJsonAsync("/api/v1/archive/pair", new { address = _archive.Address, code });
        paired.StatusCode.ShouldBe(HttpStatusCode.OK, await paired.Content.ReadAsStringAsync());
        var connection = (await paired.Content.ReadFromJsonAsync<ArchiveConnectionDto>(TestJson.Options))!;
        connection.ServerName.ShouldBe("Archiv Test");
        connection.CaFingerprint.Length.ShouldBe(64);

        // Code ist verbraucht.
        using var again = await _admin.PostAsJsonAsync("/api/v1/archive/pair", new { address = _archive.Address, code });
        (await again.Content.ReadAsStringAsync()).ShouldContain("PEER_PAIRING_CLOSED");

        var status = (await _admin.GetFromJsonAsync<ArchiveOverview>("/api/v1/archive/status", TestJson.Options))!;
        status.Connected.ShouldBeTrue();
        status.Server!.Name.ShouldBe("Archiv Test");

        // Token liegt nur verschlüsselt in der Datenbank.
        await using var scope = _factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<ArchiveConnection>().SingleAsync();
        stored.ProtectedToken.ShouldStartWith("CfDJ8");
    }

    [Fact]
    public async Task Invoice_IsArchivedAutomatically_Immutable_AndProtectedUntilRetentionEnds()
    {
        await PairAsync();
        var (fileId, content) = await UploadDocumentAsync("invoice", "Rechnung-4711.pdf");

        await RunArchiveAsync();

        var record = (await _admin.GetFromJsonAsync<ArchiveRecordDto>($"/api/v1/archive/files/{fileId}", TestJson.Options))!;
        record.Status.ShouldBe(ArchiveRecordStatus.Archived);
        record.RetentionYears.ShouldBe(10);
        record.RetainUntil.ShouldBe(new DateOnly(DateTime.UtcNow.Year + 10, 12, 31));
        record.LedgerHash!.Length.ShouldBe(64);
        record.Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(content)));

        var bauakte = (await _admin.GetFromJsonAsync<List<ArchiveRecordDto>>($"/api/v1/archive/bauakten/{_bauakteId}", TestJson.Options))!;
        bauakte.ShouldContain(r => r.FileId == fileId);

        using var http = await ArchiveClientAsync();
        // Inhalt im Archiv identisch
        (await http.GetByteArrayAsync(new Uri($"/api/v1/objects/{fileId}", UriKind.Relative))).ShouldBe(content);

        // Unveränderbar: Überschreiben und abweichender Inhalt unter derselben ID werden abgelehnt.
        using var put = await http.PutAsync(new Uri($"/api/v1/objects/{fileId}", UriKind.Relative), new ByteArrayContent([1, 2, 3]));
        put.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var other = Encoding.UTF8.GetBytes("%PDF-1.4 gefälscht");
        using var overwrite = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/objects/{fileId}")
        {
            Content = new ByteArrayContent(other),
        };
        overwrite.Headers.Add("X-Archive-Sha256", Convert.ToHexStringLower(SHA256.HashData(other)));
        overwrite.Headers.Add("X-Archive-Metadata", Convert.ToBase64String(Encoding.UTF8.GetBytes("""{"name":"x.pdf","retentionYears":10}""")));
        using var overwritten = await http.SendAsync(overwrite);
        overwritten.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await overwritten.Content.ReadAsStringAsync()).ShouldContain("ARCHIVE_IMMUTABLE");

        // Löschsperre bis Fristende
        using var delete = await http.DeleteAsync(new Uri($"/api/v1/objects/{fileId}", UriKind.Relative));
        delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await delete.Content.ReadAsStringAsync()).ShouldContain("ARCHIVE_RETENTION_ACTIVE");

        // Prüfprotokoll: in Ordnung …
        using var verify = await _admin.PostAsync(new Uri("/api/v1/archive/verify", UriKind.Relative), null);
        var report = (await verify.Content.ReadFromJsonAsync<ArchiveVerification>(TestJson.Options))!;
        report.Ok.ShouldBeTrue();
        report.ObjectsChecked.ShouldBe(1);

        // … Export für den Betriebsprüfer enthält Dokument, Journal, Prüfsummen und Prüfskript.
        await using (var zip = await _admin.GetStreamAsync(new Uri("/api/v1/archive/export", UriKind.Relative)))
        {
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
            archive.Entries.Select(e => e.FullName).ShouldContain($"dokumente/{fileId}_Rechnung-4711.pdf");
            archive.Entries.Select(e => e.FullName).ShouldContain("journal.jsonl");
            archive.Entries.Select(e => e.FullName).ShouldContain("journal_pruefen.py");
            using var sums = new StreamReader(archive.GetEntry("sha256sums.txt")!.Open());
            (await sums.ReadToEndAsync()).ShouldContain(record.Sha256);
        }

        // … und erkennt eine Manipulation auf der Festplatte des Archivrechners.
        var file = Directory.EnumerateFiles(Path.Combine(_archive.Options.DataPath, "objects"), $"{fileId}.bin", SearchOption.AllDirectories).Single();
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        await File.WriteAllBytesAsync(file, other);
        using var verifyAgain = await _admin.PostAsync(new Uri("/api/v1/archive/verify", UriKind.Relative), null);
        var broken = (await verifyAgain.Content.ReadFromJsonAsync<ArchiveVerification>(TestJson.Options))!;
        broken.Ok.ShouldBeFalse();
        broken.Errors.ShouldContain(e => e.Contains("Inhalt verändert", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rules_ControlWhatIsArchived_ManualArchivingOfBauakte_Works()
    {
        await PairAsync();
        var (protocolId, _) = await UploadDocumentAsync("protocol", "Abnahme.pdf");
        await RunArchiveAsync();
        (await RecordAsync(protocolId)).ShouldBeNull(); // Protokolle erst bei Abschluss der Bauakte

        // Regel ändern: Protokolle sofort, 12 Jahre
        var rules = (await _admin.GetFromJsonAsync<List<ArchiveRuleDto>>("/api/v1/archive/rules", TestJson.Options))!;
        var changed = rules.Select(r => r.DocumentType == "protocol" ? r with { Trigger = ArchiveTrigger.OnUpload, RetentionYears = 12 } : r).ToList();
        using var put = await _admin.PutAsJsonAsync("/api/v1/archive/rules", changed, TestJson.Options);
        put.StatusCode.ShouldBe(HttpStatusCode.OK);
        await RunArchiveAsync();
        var protocol = await RecordAsync(protocolId);
        protocol!.Status.ShouldBe(ArchiveRecordStatus.Archived);
        protocol.RetentionYears.ShouldBe(12);

        // Manuell: ganze Bauakte (auch Dokumentarten ohne aktive Regel)
        var (otherId, _) = await UploadDocumentAsync("other", "Notiz.pdf");
        using var queue = await _admin.PostAsync(new Uri($"/api/v1/archive/bauakten/{_bauakteId}", UriKind.Relative), null);
        (await queue.Content.ReadFromJsonAsync<QueueResult>(TestJson.Options))!.Queued.ShouldBe(1);
        await RunArchiveAsync();
        (await RecordAsync(otherId))!.Status.ShouldBe(ArchiveRecordStatus.Archived);
    }

    [Fact]
    public async Task AbschliessenUndArchivieren_SchliesstAb_ReihtDokumenteEin_ProtokolliertAnlass()
    {
        await PairAsync();
        var (fileId, _) = await UploadDocumentAsync("other", "Aufmass.pdf");

        // Ohne Archivserver-Rechte (Bauleitung): Abschluss und Archivierung mit „bauakten.edit“ wie die bestehende Archivierung.
        using var office = await _factory.CreateClientAsAsync("bauleitung", StandardRoles.OfficeId);
        var detail = (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{_bauakteId}", TestJson.Options))!;
        using var complete = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/bauakten/{_bauakteId}")
        {
            Content = JsonContent.Create(new { title = detail.Title, status = "completed" }),
        };
        complete.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{detail.Version}\""));
        (await _admin.SendAsync(complete)).EnsureSuccessStatusCode();

        // Statusbanner (jeder Angemeldete) sagt der Weboberfläche, ob „Abschließen & Archivieren“ angeboten wird.
        var banner = await office.GetStringAsync(new Uri("/api/v1/system/health-banner", UriKind.Relative));
        banner.ShouldContain("\"archive\":{\"configured\":true");

        using var invalid = await office.PostAsync(new Uri($"/api/v1/archive/bauakten/{_bauakteId}?reason=irgendwas", UriKind.Relative), null);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var queue = await office.PostAsync(new Uri($"/api/v1/archive/bauakten/{_bauakteId}?reason=completion", UriKind.Relative), null);
        queue.StatusCode.ShouldBe(HttpStatusCode.OK, await queue.Content.ReadAsStringAsync());
        (await queue.Content.ReadFromJsonAsync<QueueResult>(TestJson.Options))!.Queued.ShouldBe(1);
        await RunArchiveAsync();
        (await RecordAsync(fileId))!.Status.ShouldBe(ArchiveRecordStatus.Archived);
        (await _admin.GetFromJsonAsync<BauakteDetail>($"/api/v1/bauakten/{_bauakteId}", TestJson.Options))!.Status.ShouldBe(BauakteStatus.Completed);

        await using var scope = _factory.Services.CreateAsyncScope();
        var audit = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<EstrichOne.Api.Modules.Audit.AuditEvent>()
            .Where(e => e.Action == "archive.bauakte_queued" && e.EntityId == _bauakteId.ToString()).SingleAsync();
        audit.Details.ShouldNotBeNull();
        audit.Details.ShouldContain("completion");
    }

    [Fact]
    public async Task UnreachableArchive_MarksRecordForRetry()
    {
        await PairAsync();
        var (fileId, _) = await UploadDocumentAsync("invoice", "R-1.pdf");
        await _archive.DisposeAsync();
        _archive = await ArchiveServerHost.StartAsync(); // anderer Port, alte Adresse nicht mehr erreichbar

        await RunArchiveAsync();

        var record = await RecordAsync(fileId);
        record!.Status.ShouldBe(ArchiveRecordStatus.Pending);
        record.Attempts.ShouldBe(1);
        record.LastError.ShouldNotBeNull();
        using var retry = await _admin.PostAsync(new Uri($"/api/v1/archive/records/{record.Id}/retry", UriKind.Relative), null);
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Dossier_ArchivedEvicted_RestoredFor5Days_ReadOnlyUntilUnlocked_RearchivedAsNewVersion()
    {
        await PairAsync();
        var (fileId, content) = await UploadDocumentAsync("plan", "Plan-EG.pdf");
        using var start = await _admin.PostAsync(new Uri($"/api/v1/archive/dossiers/{_bauakteId}", UriKind.Relative), null);
        start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync());
        await DossiersAsync();
        var first = await DossierAsync();
        first.Status.ShouldBe(DossierStatus.Archived, first.ToString());

        // Ausgelagert: Inhalt nicht im Produktivsystem (kommt beim Öffnen vom Archivserver), Akte schreibgeschützt.
        using (var evicted = await _admin.GetAsync(new Uri($"/api/v1/files/{fileId}/content", UriKind.Relative)))
        {
            evicted.StatusCode.ShouldBe(HttpStatusCode.OK);
            evicted.Headers.GetValues("X-EstrichOne-Storage").ShouldBe(["archive"]);
            (await evicted.Content.ReadAsByteArrayAsync()).ShouldBe(content);
        }

        (await PatchAsync()).ShouldBe((HttpStatusCode)423);

        // Abrufen → 5 Tage verfügbar (nur Ansicht) → danach wieder entfernt.
        using (var _ = await _admin.PostAsync(new Uri($"/api/v1/archive/dossiers/{_bauakteId}/restore", UriKind.Relative), null))
        {
        }

        await DossiersAsync();
        (await DossierAsync()).Status.ShouldBe(DossierStatus.Available);
        (await _admin.GetByteArrayAsync(new Uri($"/api/v1/files/{fileId}/content", UriKind.Relative))).ShouldBe(content);
        (await PatchAsync()).ShouldBe((HttpStatusCode)423);
        _factory.Clock.Advance(TimeSpan.FromDays(5.5));
        await ReloginAsync();
        await DossiersAsync();
        (await DossierAsync()).Status.ShouldBe(DossierStatus.Archived);
        using (var again = await _admin.GetAsync(new Uri($"/api/v1/files/{fileId}/content", UriKind.Relative)))
        {
            again.StatusCode.ShouldBe(HttpStatusCode.OK);
            again.Headers.GetValues("X-EstrichOne-Storage").ShouldBe(["archive"]);
        }

        // Entsperren nur mit Passwort, danach neue Fassung im Archiv.
        using (var _ = await _admin.PostAsync(new Uri($"/api/v1/archive/dossiers/{_bauakteId}/restore", UriKind.Relative), null))
        {
        }

        await DossiersAsync();
        using (var wrong = await _admin.PostAsJsonAsync($"/api/v1/archive/dossiers/{_bauakteId}/unlock", new { password = "falsch" }))
        {
            wrong.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using (var unlock = await _admin.PostAsJsonAsync($"/api/v1/archive/dossiers/{_bauakteId}/unlock", new { password = AuthClient.DefaultPassword, hours = 2 }))
        {
            unlock.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await PatchAsync()).ShouldNotBe((HttpStatusCode)423);
        _factory.Clock.Advance(TimeSpan.FromHours(3));
        await ReloginAsync();
        await DossiersAsync();
        await DossiersAsync();
        var dossier = await DossierAsync();
        dossier.Status.ShouldBe(DossierStatus.Archived);
        dossier.Version.ShouldBe(2);

        var monitoring = (await _admin.GetFromJsonAsync<MonitoringOverview>("/api/v1/system/monitoring", TestJson.Options))!;
        monitoring.Systems.ShouldContain(s => s.Key == "archive" && s.Disk != null);
        monitoring.Systems.ShouldContain(s => s.Key == "production");
        // Meldezeile ohne doppeltes „Status –“ (Verwaltung zeigt sie als Handlungsbedarf).
        monitoring.Warnings.ShouldContain(w => w.StartsWith("Backup-Ziel: keines gekoppelt"));
        // Prozentangaben deutsch formatiert (Komma), unabhängig von der Kultur des Servers.
        monitoring.Systems.SelectMany(s => s.Items).Where(i => i.Label == "Platte")
            .ShouldAllBe(i => !System.Text.RegularExpressions.Regex.IsMatch(i.Value, @"\(\d+\.\d+ %\)"));
    }

    [Fact]
    public async Task ArchivedDossier_FilesOpenFromArchive_ThumbnailsStay_RangeWorks_UnreachableArchiveGives503()
    {
        await PairAsync();
        var jpeg = TestFiles.Jpeg(1600, 1200);
        var photoId = await UploadAsync("photo", "Estrich-EG.jpg", "image/jpeg", jpeg);
        var video = new byte[300_000];
        RandomNumberGenerator.Fill(video);
        new byte[] { 0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m' }.CopyTo(video, 0);
        var videoId = await UploadAsync("video", "Einbau.mp4", "video/mp4", video);
        var (documentId, document) = await UploadDocumentAsync("plan", "Plan-OG.pdf");
        await WaitForThumbAsync(photoId);

        using (var start = await _admin.PostAsync(new Uri($"/api/v1/archive/dossiers/{_bauakteId}", UriKind.Relative), null))
        {
            start.StatusCode.ShouldBe(HttpStatusCode.OK, await start.Content.ReadAsStringAsync());
        }

        await DossiersAsync();
        (await DossierAsync()).Status.ShouldBe(DossierStatus.Archived);

        // Listen kennzeichnen ausgelagerte Dateien; die Apps erfahren es auch über die Synchronisation (Version erhöht).
        var files = (await _admin.GetFromJsonAsync<List<FileResponse>>($"/api/v1/bauakten/{_bauakteId}/files", TestJson.Options))!;
        files.Where(f => f.Id == photoId || f.Id == videoId || f.Id == documentId).ShouldAllBe(f => f.Archived);
        files.Single(f => f.Id == photoId).Version.ShouldBeGreaterThan(1);

        // Originale liegen nicht mehr im Produktivsystem, die Vorschaustufen thumb und display schon (large entfällt).
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var storage = scope.ServiceProvider.GetRequiredService<EstrichOne.Api.Modules.Documentation.LocalFileStorage>();
            var record = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<EstrichOne.Api.Modules.Documentation.FileRecord>()
                .SingleAsync(f => f.Id == photoId);
            File.Exists(storage.PathOf(record.StorageKey!)).ShouldBeFalse();
            File.Exists(storage.VariantPath(photoId, "thumb")).ShouldBeTrue();
            File.Exists(storage.VariantPath(photoId, "display")).ShouldBeTrue();
            File.Exists(storage.VariantPath(photoId, "large")).ShouldBeFalse();
        }

        // Archivserver fällt aus: Vorschauen kommen weiter sofort, das Original meldet verständlich 503 ARCHIVE_UNAVAILABLE.
        await _archive.StopAsync();
        using (var thumb = await _admin.GetAsync(new Uri($"/api/v1/files/{photoId}/content?variant=thumb", UriKind.Relative)))
        {
            thumb.StatusCode.ShouldBe(HttpStatusCode.OK);
            thumb.Content.Headers.ContentType!.MediaType.ShouldBe("image/webp");
        }

        using (var large = await _admin.GetAsync(new Uri($"/api/v1/files/{photoId}/content?variant=large", UriKind.Relative)))
        {
            large.StatusCode.ShouldBe(HttpStatusCode.OK, "Großansicht nimmt display, wenn large ausgelagert ist.");
        }

        using (var unavailable = await _admin.GetAsync(new Uri($"/api/v1/files/{documentId}/content", UriKind.Relative)))
        {
            unavailable.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            var problem = await unavailable.Content.ReadAsStringAsync();
            problem.ShouldContain("ARCHIVE_UNAVAILABLE");
            problem.ShouldContain("Archivserver ist gerade nicht erreichbar");
        }

        // Wieder erreichbar: Original transparent vom Archivserver, geprüft und zwischengespeichert.
        await _archive.StartAgainAsync();
        using (var opened = await _admin.GetAsync(new Uri($"/api/v1/files/{documentId}/content", UriKind.Relative)))
        {
            opened.StatusCode.ShouldBe(HttpStatusCode.OK);
            opened.Headers.GetValues("X-EstrichOne-Storage").ShouldBe(["archive"]);
            opened.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
            (await opened.Content.ReadAsByteArrayAsync()).ShouldBe(document);
        }

        // Fotos werden beim Upload ggf. verdichtet: Die Prüfsumme beschreibt den gespeicherten Inhalt.
        var photo = await _admin.GetByteArrayAsync(new Uri($"/api/v1/files/{photoId}/content", UriKind.Relative));
        Convert.ToHexStringLower(SHA256.HashData(photo)).ShouldBe(files.Single(f => f.Id == photoId).Sha256);

        // Videos: Range-Anfragen (Vorspulen) wie bei lokalen Dateien.
        using (var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/files/{videoId}/content"))
        {
            request.Headers.Range = new RangeHeaderValue(1000, 1999);
            using var range = await _admin.SendAsync(request);
            range.StatusCode.ShouldBe(HttpStatusCode.PartialContent);
            range.Content.Headers.ContentRange!.Length.ShouldBe(video.Length);
            (await range.Content.ReadAsByteArrayAsync()).ShouldBe(video[1000..2000]);
        }

        // Zwischengespeichert: auch bei erneutem Ausfall weiter lesbar.
        await _archive.StopAsync();
        (await _admin.GetByteArrayAsync(new Uri($"/api/v1/files/{documentId}/content", UriKind.Relative))).ShouldBe(document);

        // ZIP der Bauakte enthält die ausgelagerten Originale.
        using var zip = await _admin.GetAsync(new Uri($"/api/v1/bauakten/{_bauakteId}/files/archive?ids={documentId},{photoId}", UriKind.Relative));
        zip.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var archive = new ZipArchive(await zip.Content.ReadAsStreamAsync());
        archive.Entries.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ArchivedDossier_MissingThumbnailOfOlderVersion_IsRenderedFromArchiveOnDemand()
    {
        await PairAsync();
        var jpeg = TestFiles.Jpeg(900, 600);
        var photoId = await UploadAsync("photo", "Alt.jpg", "image/jpeg", jpeg);
        await WaitForThumbAsync(photoId);
        using (var start = await _admin.PostAsync(new Uri($"/api/v1/archive/dossiers/{_bauakteId}", UriKind.Relative), null))
        {
            start.EnsureSuccessStatusCode();
        }

        await DossiersAsync();

        // Wie vor dieser Version ausgelagert: Vorschauen fehlen.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var storage = scope.ServiceProvider.GetRequiredService<EstrichOne.Api.Modules.Documentation.LocalFileStorage>();
            File.Delete(storage.VariantPath(photoId, "thumb"));
            File.Delete(storage.VariantPath(photoId, "display"));
        }

        using var thumb = await _admin.GetAsync(new Uri($"/api/v1/files/{photoId}/content?variant=thumb", UriKind.Relative));
        thumb.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var image = NetVips.Image.NewFromBuffer(await thumb.Content.ReadAsByteArrayAsync());
        Math.Max(image.Width, image.Height).ShouldBe(320);
    }

    private async Task WaitForThumbAsync(Guid id)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var response = await _admin.GetAsync(new Uri($"/api/v1/files/{id}/content?variant=thumb", UriKind.Relative));
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Vorschau wurde nicht erzeugt.");
    }

    private async Task<Guid> UploadAsync(string kind, string name, string contentType, byte[] content)
    {
        var id = Guid.CreateVersion7();
        using var announce = await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id, bauakteId = _bauakteId, kind, originalName = name, contentType, sizeBytes = (long)content.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
        });
        announce.StatusCode.ShouldBe(HttpStatusCode.Created, await announce.Content.ReadAsStringAsync());
        var body = new ByteArrayContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var upload = await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body);
        upload.EnsureSuccessStatusCode();
        return id;
    }

    private async Task ReloginAsync()
    {
        using var client = _factory.CreateClient();
        _admin.WithToken((await client.LoginOkAsync("admin")).AccessToken);
    }

    private async Task<HttpStatusCode> PatchAsync()
    {
        using var response = await _admin.PatchAsJsonAsync($"/api/v1/bauakten/{_bauakteId}", new { });
        return response.StatusCode;
    }

    private async Task DossiersAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DossierService>().ProcessAsync(CancellationToken.None);
    }

    private async Task<DossierDto> DossierAsync() =>
        (await _admin.GetFromJsonAsync<DossierDto>($"/api/v1/archive/dossiers/{_bauakteId}", TestJson.Options))!;

    private async Task PairAsync()
    {
        using var paired = await _admin.PostAsJsonAsync("/api/v1/archive/pair", new { address = _archive.Address, code = _archive.NewCode() });
        paired.EnsureSuccessStatusCode();
    }

    private async Task<ArchiveRecordDto?> RecordAsync(Guid fileId)
    {
        using var response = await _admin.GetAsync(new Uri($"/api/v1/archive/files/{fileId}", UriKind.Relative));
        return response.StatusCode == HttpStatusCode.NoContent ? null : await response.Content.ReadFromJsonAsync<ArchiveRecordDto>(TestJson.Options);
    }

    private async Task RunArchiveAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ArchiveService>();
        await service.EnqueueByRulesAsync(CancellationToken.None);
        await service.ProcessDueAsync(CancellationToken.None);
    }

    private async Task<HttpClient> ArchiveClientAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ArchiveService>();
        var connection = await service.ConnectionAsync(CancellationToken.None);
        return service.Client(connection!, TimeSpan.FromSeconds(30));
    }

    private async Task<(Guid Id, byte[] Content)> UploadDocumentAsync(string category, string name)
    {
        var content = Encoding.UTF8.GetBytes($"%PDF-1.4\n% {name} {Guid.NewGuid()}\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
        var id = Guid.CreateVersion7();
        using var announce = await _admin.PostAsJsonAsync("/api/v1/files", new
        {
            id,
            bauakteId = _bauakteId,
            kind = "document",
            originalName = name,
            contentType = "application/pdf",
            sizeBytes = (long)content.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
            category,
        });
        announce.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = new ByteArrayContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var upload = await _admin.PutAsync(new Uri($"/api/v1/files/{id}/content", UriKind.Relative), body);
        upload.EnsureSuccessStatusCode();
        return (id, content);
    }
}
