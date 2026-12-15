using System.Text.Json;
using EstrichOne.Api.Infrastructure.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace EstrichOne.Api.Tests.Hosting;

/// <summary>
/// Stand des Schema-Updates für die Störungsseite: „running“ während der Migration, „failed“ nach einem Absturz (ohne
/// technische Einzelheiten), nach einem erfolgreichen Start keine Datei mehr.
/// </summary>
public sealed class MigrationStatusTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "estrichone-migration", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero));

    private string File => Path.Combine(_directory, MigrationStatus.FileName);

    private MigrationStatus Status(string? directory = null) => new(directory ?? _directory, _clock, NullLogger.Instance);

    private JsonElement Read() => JsonDocument.Parse(System.IO.File.ReadAllText(File)).RootElement;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Migration_LaeuftZeigtRunning_DanachKeineDatei()
    {
        string? during = null;
        await Status().TrackAsync(3, () =>
        {
            during = Read().GetProperty("phase").GetString();
            Read().GetProperty("pending").GetInt32().ShouldBe(3);
            return Task.CompletedTask;
        });

        during.ShouldBe(MigrationStatus.Running);
        System.IO.File.Exists(File).ShouldBeFalse();
    }

    [Fact]
    public async Task Migration_Fehlgeschlagen_SchreibtFailedOhneEinzelheiten_UndReichtFehlerWeiter()
    {
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            Status().TrackAsync(2, () => throw new InvalidOperationException("relation \"geheim\" does not exist")));

        error.Message.ShouldContain("geheim");
        var state = Read();
        state.GetProperty("phase").GetString().ShouldBe(MigrationStatus.Failed);
        state.GetProperty("failedAt").GetDateTimeOffset().ShouldBe(_clock.GetUtcNow());
        System.IO.File.ReadAllText(File).ShouldNotContain("geheim");
    }

    [Fact]
    public async Task Erfolgreicher_Start_EntferntAltenFehlerstand()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => Status().TrackAsync(1, () => throw new InvalidOperationException("x")));
        System.IO.File.Exists(File).ShouldBeTrue();

        // Nächster Start (z. B. nach Rücknahme der Version): nichts ausstehend, Start klappt, Hinweis verschwindet.
        await Status().TrackAsync(0, () => Task.CompletedTask);

        System.IO.File.Exists(File).ShouldBeFalse();
    }

    [Fact]
    public async Task Ohne_Statusverzeichnis_PassiertNichts()
    {
        var ran = false;
        await new MigrationStatus(null, _clock, NullLogger.Instance).TrackAsync(5, () =>
        {
            ran = true;
            return Task.CompletedTask;
        });

        ran.ShouldBeTrue();
        Directory.Exists(_directory).ShouldBeFalse();
    }
}
