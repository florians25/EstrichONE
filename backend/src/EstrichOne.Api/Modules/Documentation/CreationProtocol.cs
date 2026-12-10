using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>
/// Stand des Anlageprotokolls einer Bauakte (eine Zeile je Bauakte, angelegt mit der Bauakte). Der Hintergrunddienst
/// <see cref="CreationProtocolJob"/> erzeugt das PDF, sobald <see cref="DueAt"/> erreicht ist, und plant eine neue Fassung, wenn
/// Fotos zum Mischplatz aus der Anlage erst später vollständig ankommen (z. B. offline angelegt).
/// </summary>
public sealed class CreationProtocolState : IVersionedEntity
{
    public Guid BauakteId { get; private set; }

    /// <summary>Anlegende Person (Ablage des PDFs in ihrem Namen).</summary>
    public Guid CreatedByUserId { get; private set; }

    /// <summary>Nächste Erzeugung fällig ab; <c>null</c>: nichts geplant.</summary>
    public DateTimeOffset? DueAt { get; private set; }

    /// <summary>Zuletzt erzeugt (<c>null</c>: noch nie).</summary>
    public DateTimeOffset? GeneratedAt { get; private set; }

    /// <summary>Datei der zuletzt abgelegten Fassung.</summary>
    public Guid? FileId { get; private set; }

    /// <summary>Fotos zum Mischplatz, die in die letzte Fassung eingeflossen sind.</summary>
    public List<Guid> PhotoIds { get; private set; } = [];

    /// <summary>Erzeugte Fassungen (begrenzt die Aktualisierungen durch nachgereichte Fotos).</summary>
    public int Runs { get; private set; }

    /// <summary>Fehlgeschlagene Versuche in Folge.</summary>
    public int Failures { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private CreationProtocolState()
    {
    }

    public static CreationProtocolState Create(Guid bauakteId, Guid createdByUserId, DateTimeOffset dueAt) =>
        new() { BauakteId = bauakteId, CreatedByUserId = createdByUserId, DueAt = dueAt };

    public void Schedule(DateTimeOffset dueAt) => DueAt = dueAt;

    /// <summary>Nichts mehr erzeugen (Einstellung aus, Bauakte gelöscht, zu viele Fehler).</summary>
    public void Cancel() => DueAt = null;

    public void Generated(DateTimeOffset at, Guid fileId, IEnumerable<Guid> photoIds)
    {
        GeneratedAt = at;
        FileId = fileId;
        PhotoIds = [.. photoIds];
        Runs++;
        Failures = 0;
        DueAt = null;
    }

    public void Failed(DateTimeOffset retryAt, int maxFailures)
    {
        Failures++;
        DueAt = Failures >= maxFailures ? null : retryAt;
    }
}

internal sealed class CreationProtocolStateConfiguration : IEntityTypeConfiguration<CreationProtocolState>
{
    public void Configure(EntityTypeBuilder<CreationProtocolState> builder)
    {
        builder.ToTable("creation_protocols");
        builder.ConfigureVersioned();
        builder.HasKey(s => s.BauakteId);
        builder.Property(s => s.BauakteId).ValueGeneratedNever();
        builder.Property(s => s.PhotoIds).HasColumnType("uuid[]");
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(s => s.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => s.DueAt);
    }
}

/// <summary>
/// Merkt das Anlageprotokoll beim Anlegen einer Bauakte vor (Einstellungen › Firma › Bauakten: „Anlageprotokoll nach dem Anlegen
/// erzeugen“, Vorgabe an). Erzeugt wird es kurz danach im Hintergrund, damit die Fotos zum Mischplatz aus der Anlage schon
/// enthalten sind und das Anlegen (auch im Sync) nicht auf das PDF wartet.
/// </summary>
internal sealed class CreationProtocolScheduler(EstrichOneDbContext db, ISystemSettings settings, TimeProvider clock) : IBauakteCreated
{
    public async Task OnCreatedAsync(Bauakte bauakte, CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Bauakte.CreationProtocol)
        {
            return;
        }

        db.Add(CreationProtocolState.Create(bauakte.Id, bauakte.CreatedByUserId, clock.GetUtcNow() + CreationProtocolJob.Delay));
    }
}

/// <summary>
/// Erzeugt das Anlageprotokoll im Hintergrund und legt es unter Protokolle / Anlage ab („Anlageprotokoll &lt;Nummer&gt; &lt;Datum&gt;.pdf“).
/// <para>
/// Zeitpunkt: <see cref="Delay"/> nach dem Anlegen. Web und Apps laden die Fotos zum Mischplatz direkt nach dem Anlegen hoch;
/// so sind sie in aller Regel schon in der ersten Fassung. Kommt ein Foto aus der Anlage erst später vollständig an (offline angelegt,
/// langsame Verbindung), plant der Dienst nach <see cref="PhotoDelay"/> eine neue Fassung (gleicher Dateiname, als neue Fassung
/// derselben Datei). Als Foto aus der Anlage zählt ein Foto zum Mischplatz, das spätestens <see cref="PhotoWindow"/> nach der
/// Bauakte angekündigt wurde; nachgereichte Fotos werden <see cref="FollowUpWindow"/> lang berücksichtigt, höchstens
/// <see cref="MaxRuns"/> Fassungen.
/// </para>
/// <para>
/// Robust: Der Stand liegt in der Datenbank (<see cref="CreationProtocolState"/>), ein Neustart verliert nichts. Fehler beim Erzeugen
/// werden protokolliert und später erneut versucht; Anlegen und Synchronisation blockieren sie nie.
/// </para>
/// </summary>
internal sealed class CreationProtocolJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CreationProtocolJob> logger) : BackgroundService
{
    /// <summary>Wartezeit nach dem Anlegen (Fotos zum Mischplatz aus der Anlage kommen in dieser Zeit meist an).</summary>
    internal static readonly TimeSpan Delay = TimeSpan.FromSeconds(45);

    /// <summary>Wartezeit nach dem Eintreffen eines nachgereichten Fotos (mehrere Fotos ergeben eine Fassung).</summary>
    internal static readonly TimeSpan PhotoDelay = TimeSpan.FromSeconds(30);

    /// <summary>Fotos zum Mischplatz, die bis so lange nach der Bauakte angekündigt wurden, gehören zur Anlage.</summary>
    internal static readonly TimeSpan PhotoWindow = TimeSpan.FromHours(1);

    /// <summary>So lange nach dem Anlegen werden nachgereichte Fotos aus der Anlage noch eingearbeitet.</summary>
    internal static readonly TimeSpan FollowUpWindow = TimeSpan.FromDays(14);

    internal const int MaxRuns = 4;
    internal const int MaxFailures = 5;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim _gate = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), clock, stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Anlageprotokolle: Durchlauf fehlgeschlagen");
            }

            await Task.Delay(Interval, clock, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>Nachgereichte Fotos einplanen, dann fällige Protokolle erzeugen. Liefert die Zahl der abgelegten PDFs.</summary>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await ScheduleArrivedPhotosAsync(cancellationToken);
            return await GenerateDueAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ScheduleArrivedPhotosAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var now = clock.GetUtcNow();
        var since = now - FollowUpWindow;
        var open = await db.Set<CreationProtocolState>()
            .Where(s => s.DueAt == null && s.GeneratedAt != null && s.Runs < MaxRuns && s.CreatedAt > since)
            .ToListAsync(cancellationToken);
        if (open.Count == 0)
        {
            return;
        }

        var ids = open.Select(s => s.BauakteId).ToList();
        // Vollständig hochgeladene Fotos dieser Bauakten (wenige); ob sie zum Mischplatz gehören, entscheidet die Bauakte.
        var photos = await db.Set<FileRecord>().AsNoTracking()
            .Where(f => f.BauakteId != null && ids.Contains(f.BauakteId.Value) && f.Kind == FileKind.Photo && f.State == FileState.Stored)
            .Select(f => new { f.Id, BauakteId = f.BauakteId!.Value, f.CreatedAt })
            .ToListAsync(cancellationToken);
        var source = scope.ServiceProvider.GetRequiredService<IBauakteReportSource>();
        foreach (var state in open)
        {
            var arrived = photos.Where(p => p.BauakteId == state.BauakteId && p.CreatedAt <= state.CreatedAt + PhotoWindow && !state.PhotoIds.Contains(p.Id))
                .Select(p => p.Id).ToList();
            if (arrived.Count == 0)
            {
                continue;
            }

            var mixing = (await source.BaseDataAsync(state.BauakteId, cancellationToken))?.Project.MixingSitePhotoIds ?? [];
            if (arrived.Any(mixing.Contains))
            {
                state.Schedule(now + PhotoDelay);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<int> GenerateDueAsync(CancellationToken cancellationToken)
    {
        List<Guid> due;
        using (var scope = scopes.CreateScope())
        {
            var now = clock.GetUtcNow();
            due = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<CreationProtocolState>().AsNoTracking()
                .Where(s => s.DueAt != null && s.DueAt <= now).OrderBy(s => s.DueAt).Select(s => s.BauakteId).Take(20).ToListAsync(cancellationToken);
        }

        var stored = 0;
        foreach (var id in due)
        {
            if (await GenerateAsync(id, cancellationToken))
            {
                stored++;
            }
        }

        return stored;
    }

    /// <summary>Ein Protokoll erzeugen, je Bauakte in eigenem Bereich (ein Fehler betrifft nur diese Bauakte).</summary>
    private async Task<bool> GenerateAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<EstrichOneDbContext>();
        var state = await db.Set<CreationProtocolState>().SingleOrDefaultAsync(s => s.BauakteId == bauakteId, cancellationToken);
        if (state is null)
        {
            return false;
        }

        try
        {
            if (!(await services.GetRequiredService<ISystemSettings>().GetAsync(cancellationToken)).Bauakte.CreationProtocol)
            {
                state.Cancel();
                await db.SaveChangesAsync(cancellationToken);
                return false;
            }

            var result = await services.GetRequiredService<BauakteReportBuilder>().BuildCreationProtocolAsync(bauakteId, cancellationToken);
            if (result is null)
            {
                state.Cancel();
                await db.SaveChangesAsync(cancellationToken);
                return false;
            }

            var fileId = await services.GetRequiredService<Exports.IGeneratedDocuments>().StoreAsync(bauakteId, state.CreatedByUserId,
                result.Value.FileName, result.Value.Pdf, "protocol", "Anlage", state.Runs == 0 ? "Anlageprotokoll" : "Anlageprotokoll (mit nachgereichten Fotos)",
                cancellationToken);
            state.Generated(clock.GetUtcNow(), fileId, result.Value.PhotoIds);
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Anlageprotokoll für {BauakteId} konnte nicht als PDF abgelegt werden.", bauakteId);
            using var retry = scopes.CreateScope();
            var retryDb = retry.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            if (await retryDb.Set<CreationProtocolState>().SingleOrDefaultAsync(s => s.BauakteId == bauakteId, cancellationToken) is { } again)
            {
                again.Failed(clock.GetUtcNow() + RetryDelay, MaxFailures);
                await retryDb.SaveChangesAsync(cancellationToken);
            }

            return false;
        }
    }
}
