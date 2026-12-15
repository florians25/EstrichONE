using System.Text.Json;

namespace EstrichOne.Api.Infrastructure.Hosting;

/// <summary>
/// Stand des Schema-Updates beim Start für die Störungsseite (web/webapp/stoerung.html). Solange die API migriert, lauscht
/// sie noch nicht; Caddy liefert dann die Störungsseite und diese Datei als <c>/migration-status.json</c> (deploy/Caddyfile).
/// So sehen Benutzer „Update wird eingespielt“ statt „nicht erreichbar“, und nach einem Fehlschlag einen ruhigen Hinweis
/// ohne technische Einzelheiten (die stehen nur im Server-Log).
/// Die Datei liegt im Statusverzeichnis (<c>EstrichOne:Backup:StatusPath</c>, im Docker-Stack <c>/status</c>):
/// <c>{"phase":"running","pending":3,"startedAt":"…"}</c> bzw. <c>{"phase":"failed","startedAt":"…","failedAt":"…"}</c>;
/// nach einem erfolgreichen Start wird sie entfernt. Ohne Statusverzeichnis (Entwicklung, Tests) passiert nichts.
/// </summary>
public sealed partial class MigrationStatus(string? directory, TimeProvider clock, ILogger logger)
{
    public const string FileName = "migration-status.json";
    public const string Running = "running";
    public const string Failed = "failed";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string? Path => string.IsNullOrWhiteSpace(directory) ? null : System.IO.Path.Combine(directory, FileName);

    public static MigrationStatus From(IServiceProvider services, ILogger logger) =>
        new(services.GetRequiredService<IConfiguration>()["EstrichOne:Backup:StatusPath"], services.GetService<TimeProvider>() ?? TimeProvider.System, logger);

    /// <summary>
    /// Führt das Schema-Update aus: vorher „running“ (nur wenn Migrationen ausstehen), danach Datei entfernen; bei einem
    /// Fehler „failed“ schreiben und den Fehler weiterreichen (der Prozess endet, Docker startet neu).
    /// </summary>
    public async Task TrackAsync(int pending, Func<Task> migrate)
    {
        var startedAt = clock.GetUtcNow();
        if (pending > 0)
        {
            Write(new { phase = Running, pending, startedAt });
        }

        try
        {
            await migrate();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Write(new { phase = Failed, pending, startedAt, failedAt = clock.GetUtcNow() });
            throw;
        }

        Clear();
    }

    private void Write(object state)
    {
        if (Path is not { } path)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(state, Json));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotWritten(logger, exception, path);
        }
    }

    private void Clear()
    {
        if (Path is not { } path)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotWritten(logger, exception, path);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stand des Schema-Updates {Path} nicht schreibbar.")]
    private static partial void LogNotWritten(ILogger logger, Exception exception, string path);
}
