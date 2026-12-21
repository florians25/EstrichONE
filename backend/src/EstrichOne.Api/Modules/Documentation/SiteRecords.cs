using EstrichOne.Api.Modules.Organization.Exports;
using System.Text.Json;
using System.Globalization;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Documentation;

public sealed record DiaryEntryDto(
    Guid Id, Guid BauakteId, Guid AuthorUserId, DateOnly Day, string Text, DiaryWeather? Weather, int? TemperatureCelsius,
    int? WorkersPresent, DateTimeOffset CreatedAt, DateTimeOffset? EditedAt, long Version, TimeOnly? StartTime = null,
    TimeOnly? EndTime = null, string? Crew = null, IReadOnlyList<Guid>? PhotoFileIds = null, IReadOnlyList<Guid>? VideoFileIds = null,
    int? TemperatureNoonCelsius = null, DiaryPrecipitation? Precipitation = null, DiaryWind? Wind = null,
    IReadOnlyList<DiaryStaff>? Staff = null, IReadOnlyList<string>? Equipment = null, IReadOnlyList<DiaryWork>? Work = null,
    IReadOnlyList<DiaryDelivery>? Deliveries = null, string? Hindrances = null, bool HindranceNotice = false, string? Concerns = null,
    string? Incidents = null, string? Instructions = null, string? Visitors = null, bool HasSignature = false, string? SignedByName = null,
    DateTimeOffset? SignedAt = null, IReadOnlyDictionary<string, JsonElement>? Values = null, string? OpenTasks = null, string? Remarks = null,
    Guid? EditedByUserId = null, DateTimeOffset? ReviewedAt = null, Guid? ReviewedByUserId = null)
{
    public static DiaryEntryDto From(DiaryEntry entry) => new(entry.Id, entry.BauakteId, entry.AuthorUserId, entry.Day, entry.Text,
        entry.Weather, entry.TemperatureCelsius, entry.WorkersPresent, entry.CreatedAt, entry.EditedAt, entry.Version, entry.StartTime,
        entry.EndTime, entry.Crew, entry.PhotoFileIds, entry.VideoFileIds, entry.TemperatureNoonCelsius, entry.Precipitation, entry.Wind,
        entry.Staff, entry.Equipment, entry.Work, entry.Deliveries, entry.Hindrances,
        entry.HindranceNotice, entry.Concerns, entry.Incidents, entry.Instructions, entry.Visitors, entry.SignaturePng is not null,
        entry.SignedByName, entry.SignedAt, entry.Values, entry.OpenTasks, entry.Remarks, entry.EditedByUserId, entry.ReviewedAt,
        entry.ReviewedByUserId);
}

/// <summary>Angaben des Bautagebuchs nach VOB/B-Praxis aus dem Sync lesen (fehlende Felder behalten den bisherigen Wert).</summary>
internal static class DiaryPayload
{
    public static readonly IReadOnlySet<string> JournalFields = new HashSet<string>(
    [
        "temperatureNoonCelsius", "precipitation", "wind", "staff", "equipment", "work", "deliveries",
        "hindrances", "hindranceNotice", "concerns", "incidents", "instructions", "visitors", "openTasks", "remarks",
    ]);

    public static DiaryJournal Read(JsonObject p, DiaryJournal current)
    {
        T? Get<T>(string name, T? fallback) => p.ContainsKey(name) ? SyncPayload.Read<T>(p, name) : fallback;
        return new DiaryJournal
        {
            TemperatureNoonCelsius = Get("temperatureNoonCelsius", current.TemperatureNoonCelsius),
            Precipitation = Get("precipitation", current.Precipitation),
            Wind = Get("wind", current.Wind),
            Staff = p.ContainsKey("staff") ? SyncPayload.Read<List<DiaryStaff>>(p, "staff") ?? [] : current.Staff,
            Equipment = p.ContainsKey("equipment") ? SyncPayload.Read<List<string>>(p, "equipment") ?? [] : current.Equipment,
            Work = p.ContainsKey("work") ? SyncPayload.Read<List<DiaryWork>>(p, "work") ?? [] : current.Work,
            Deliveries = p.ContainsKey("deliveries") ? SyncPayload.Read<List<DiaryDelivery>>(p, "deliveries") ?? [] : current.Deliveries,
            Hindrances = Get("hindrances", current.Hindrances),
            HindranceNotice = p.ContainsKey("hindranceNotice") ? SyncPayload.Read<bool?>(p, "hindranceNotice") == true : current.HindranceNotice,
            Concerns = Get("concerns", current.Concerns),
            Incidents = Get("incidents", current.Incidents),
            Instructions = Get("instructions", current.Instructions),
            Visitors = Get("visitors", current.Visitors),
            OpenTasks = Get("openTasks", current.OpenTasks),
            Remarks = Get("remarks", current.Remarks),
        };
    }

    /// <summary>
    /// Unterschrift aus <c>signature: { png (Base64), name, signedAt }</c>; <c>null</c> entfernt sie. <c>false</c> im ersten Wert: Feld fehlt.
    /// </summary>
    public static (bool Present, DiarySignature? Signature) Signature(JsonObject p, DateTimeOffset now)
    {
        if (!p.TryGetPropertyValue("signature", out var node))
        {
            return (false, null);
        }

        if (node is not JsonObject value)
        {
            return (true, null);
        }

        byte[] png;
        try
        {
            png = Convert.FromBase64String(SyncPayload.Read<string>(value, "png") ?? string.Empty);
        }
        catch (FormatException)
        {
            throw new SyncValidationException("Die Unterschrift ist kein gültiges Bild.");
        }

        var at = SyncPayload.Read<DateTimeOffset?>(value, "signedAt") ?? now;
        return (true, new DiarySignature(png, SyncPayload.Read<string>(value, "name") ?? string.Empty, at > now.AddMinutes(10) ? now : at));
    }
}

/// <param name="LimitCmPercent">Grenzwert für die Belegreife, vom Server aus Bindemittel und Beheizung bestimmt.</param>
/// <param name="IsReadyForCovering">Nur bei CM-Messungen: Messwert ≤ Grenzwert.</param>
public sealed record InspectionDto(
    Guid Id, Guid BauakteId, InspectionKind Kind, Guid PerformedByUserId, DateTimeOffset PerformedAt, Guid? CorrectsInspectionId,
    string? Remarks, bool NotRequired, IReadOnlyDictionary<string, CheckResult> Checks, IReadOnlyList<Guid> PhotoFileIds,
    string? Location, ScreedBinderKind? Binder, bool? Heated, int? ThicknessMm, decimal? MeasuredCmPercent, decimal? LimitCmPercent,
    bool? IsReadyForCovering, long Version, string? Notes = null, IReadOnlyDictionary<string, JsonElement>? Values = null,
    IReadOnlyDictionary<string, string>? CheckRemarks = null, IReadOnlyDictionary<string, List<Guid>>? CheckPhotos = null, long? SchemaVersion = null)
{
    public static InspectionDto From(Inspection i) => new(i.Id, i.BauakteId, i.Kind, i.PerformedByUserId, i.PerformedAt,
        i.CorrectsInspectionId, i.Remarks, i.NotRequired, i.Checks, i.PhotoFileIds, i.Location, i.Binder, i.Heated, i.ThicknessMm,
        i.MeasuredCmPercent, i.LimitCmPercent, i.IsReadyForCovering, i.Version, i.Notes, i.Values, i.CheckRemarks, i.CheckPhotos, i.SchemaVersion);
}

/// <summary>Bautagebuch (anfügen, Verfasser ändert) und Prüfungen (nur anlegen) über den Sync.</summary>
internal sealed class SiteRecordSync(EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, ICurrentUser currentUser,
    IBauakteHistory history, TimeProvider clock, IBauakteAutoStatus autoStatus, IServiceProvider services, ILogger<SiteRecordSync> logger) : ISyncOperationHandler
{
    public IReadOnlyCollection<string> OperationTypes { get; } = ["diary.create", "diary.update", "diary.delete", "inspection.create"];

    public async Task<SyncOperationResult> ApplyAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var permission = op.Type.StartsWith("diary.", StringComparison.Ordinal) ? Permissions.DiaryWrite : Permissions.InspectionsWrite;
        if (!await permissions.HasAsync(permission, cancellationToken))
        {
            return SyncOperationResult.Rejected(op.OpId, "PERMISSION_DENIED", "Für diese Aktion fehlt die Berechtigung.");
        }

        try
        {
            return op.Type switch
            {
                "diary.create" => await CreateDiaryAsync(op, cancellationToken),
                "diary.update" => await UpdateDiaryAsync(op, cancellationToken),
                "diary.delete" => await DeleteDiaryAsync(op, cancellationToken),
                _ => await CreateInspectionAsync(op, cancellationToken),
            };
        }
        catch (ArgumentException exception)
        {
            throw new SyncValidationException(exception.Message);
        }
    }

    private async Task<SyncOperationResult> CreateDiaryAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var bauakteId = SyncPayload.Read<Guid>(op.Payload, "bauakteId");
        if (!await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return BauakteNotFound(op);
        }

        if (!await access.CanWriteAsync(bauakteId, cancellationToken))
        {
            return SyncOperationResult.NotAssigned(op.OpId);
        }

        var existing = await db.Set<DiaryEntry>().IgnoreQueryFilters([QueryFilters.NotDeleted]).SingleOrDefaultAsync(e => e.Id == op.EntityId, cancellationToken);
        if (existing is not null)
        {
            return existing.AuthorUserId == currentUser.UserId
                ? Applied(op, existing.Version, DiaryEntryDto.From(existing))
                : SyncOperationResult.Rejected(op.OpId, "ID_CONFLICT", "Unter dieser ID existiert bereits ein anderer Eintrag.");
        }

        var day = SyncPayload.Read<DateOnly?>(op.Payload, "day") ?? DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var entry = DiaryEntry.Create(op.EntityId, bauakteId, currentUser.UserId, day, SyncPayload.Read<string>(op.Payload, "text") ?? string.Empty,
            SyncPayload.Read<DiaryWeather?>(op.Payload, "weather"), SyncPayload.Read<int?>(op.Payload, "temperatureCelsius"),
            SyncPayload.Read<int?>(op.Payload, "workersPresent"));
        entry.SetWorkDetails(SyncPayload.Read<TimeOnly?>(op.Payload, "startTime"), SyncPayload.Read<TimeOnly?>(op.Payload, "endTime"),
            SyncPayload.Read<string>(op.Payload, "crew"), SyncPayload.Read<List<Guid>>(op.Payload, "photoFileIds") ?? [],
            SyncPayload.Read<List<Guid>>(op.Payload, "videoFileIds") ?? []);
        entry.SetValues(SyncPayload.Read<Dictionary<string, JsonElement>>(op.Payload, "values"));
        entry.SetJournal(DiaryPayload.Read(op.Payload, new DiaryJournal()));
        if (DiaryPayload.Signature(op.Payload, clock.GetUtcNow()) is (true, var signature))
        {
            entry.Sign(signature);
        }

        db.Add(entry);
        history.Record(bauakteId, BauakteHistoryActions.DiaryAdded, new Dictionary<string, string?> { ["day"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        await autoStatus.TryStartAsync(bauakteId, BauakteAutoTrigger.Diary, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return Applied(op, entry.Version, DiaryEntryDto.From(entry));
    }

    /// <summary>Nur der Verfasser ändert; letzte Änderung gewinnt (seine Geräte untereinander).</summary>
    private async Task<SyncOperationResult> UpdateDiaryAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var entry = await db.Set<DiaryEntry>().SingleOrDefaultAsync(e => e.Id == op.EntityId, cancellationToken);
        if (entry is null || !await access.CanReadAsync(entry.BauakteId, cancellationToken))
        {
            return SyncOperationResult.Rejected(op.OpId, "NOT_FOUND", "Der Eintrag existiert nicht (mehr) oder ist nicht sichtbar.");
        }

        if (!await access.CanWriteAsync(entry.BauakteId, cancellationToken))
        {
            return SyncOperationResult.NotAssigned(op.OpId);
        }

        // Büro und Bauleitung (Recht „Alle Bauakten bearbeiten“) ergänzen fremde Tagesberichte im Web und vermerken sie als geprüft.
        var office = await permissions.HasAsync(Permissions.BauaktenEditAll, cancellationToken);
        if (entry.AuthorUserId != currentUser.UserId && !office)
        {
            return SyncOperationResult.Rejected(op.OpId, "NOT_AUTHOR", "Nur der Verfasser kann den Eintrag ändern.");
        }

        var changes = op.Payload["changes"] as JsonObject ?? new JsonObject();
        var allowed = new HashSet<string> { "text", "weather", "temperatureCelsius", "workersPresent", "startTime", "endTime", "crew", "photoFileIds", "videoFileIds", "signature", "values" };
        allowed.UnionWith(DiaryPayload.JournalFields);
        if (office)
        {
            allowed.Add("reviewed");
        }

        if (changes.Select(pair => pair.Key).FirstOrDefault(field => !allowed.Contains(field)) is { } invalid)
        {
            throw new SyncValidationException($"Das Feld „{invalid}“ kann nicht geändert werden.");
        }

        // Nur „geprüft“: Inhalt und Bearbeitungsvermerk bleiben unverändert.
        if (changes.Any(pair => pair.Key != "reviewed"))
        {
            entry.Edit(
                changes.ContainsKey("text") ? SyncPayload.Read<string>(changes, "text") ?? string.Empty : entry.Text,
                changes.ContainsKey("weather") ? SyncPayload.Read<DiaryWeather?>(changes, "weather") : entry.Weather,
                changes.ContainsKey("temperatureCelsius") ? SyncPayload.Read<int?>(changes, "temperatureCelsius") : entry.TemperatureCelsius,
                changes.ContainsKey("workersPresent") ? SyncPayload.Read<int?>(changes, "workersPresent") : entry.WorkersPresent,
                clock.GetUtcNow());
            entry.SetWorkDetails(
                changes.ContainsKey("startTime") ? SyncPayload.Read<TimeOnly?>(changes, "startTime") : entry.StartTime,
                changes.ContainsKey("endTime") ? SyncPayload.Read<TimeOnly?>(changes, "endTime") : entry.EndTime,
                changes.ContainsKey("crew") ? SyncPayload.Read<string>(changes, "crew") : entry.Crew,
                changes.ContainsKey("photoFileIds") ? SyncPayload.Read<List<Guid>>(changes, "photoFileIds") ?? [] : entry.PhotoFileIds,
                changes.ContainsKey("videoFileIds") ? SyncPayload.Read<List<Guid>>(changes, "videoFileIds") ?? [] : null);
            if (changes.ContainsKey("values"))
            {
                entry.SetValues(SyncPayload.Read<Dictionary<string, JsonElement>>(changes, "values"));
            }

            entry.SetJournal(DiaryPayload.Read(changes, entry.Journal));
            if (DiaryPayload.Signature(changes, clock.GetUtcNow()) is (true, var signature))
            {
                entry.Sign(signature);
            }

            entry.MarkEditedBy(currentUser.UserId);
        }

        if (changes.ContainsKey("reviewed"))
        {
            entry.Review(SyncPayload.Read<bool?>(changes, "reviewed") == true ? currentUser.UserId : null, clock.GetUtcNow());
        }

        await db.SaveChangesAsync(cancellationToken);
        return Applied(op, entry.Version, DiaryEntryDto.From(entry));
    }

    private async Task<SyncOperationResult> DeleteDiaryAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var entry = await db.Set<DiaryEntry>().IgnoreQueryFilters([QueryFilters.NotDeleted]).SingleOrDefaultAsync(e => e.Id == op.EntityId, cancellationToken);
        if (entry is null || !await access.CanReadAsync(entry.BauakteId, cancellationToken))
        {
            return SyncOperationResult.Rejected(op.OpId, "NOT_FOUND", "Der Eintrag existiert nicht (mehr) oder ist nicht sichtbar.");
        }

        if (!await access.CanWriteAsync(entry.BauakteId, cancellationToken))
        {
            return SyncOperationResult.NotAssigned(op.OpId);
        }

        if (entry.AuthorUserId != currentUser.UserId)
        {
            return SyncOperationResult.Rejected(op.OpId, "NOT_AUTHOR", "Nur der Verfasser kann den Eintrag löschen.");
        }

        entry.Delete(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: entry.Version);
    }

    private async Task<SyncOperationResult> CreateInspectionAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var p = op.Payload;
        var bauakteId = SyncPayload.Read<Guid>(p, "bauakteId");
        if (!await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return BauakteNotFound(op);
        }

        if (!await access.CanWriteAsync(bauakteId, cancellationToken))
        {
            return SyncOperationResult.NotAssigned(op.OpId);
        }

        var existing = await db.Set<Inspection>().SingleOrDefaultAsync(i => i.Id == op.EntityId, cancellationToken);
        if (existing is not null)
        {
            return existing.PerformedByUserId == currentUser.UserId
                ? Applied(op, existing.Version, InspectionDto.From(existing))
                : SyncOperationResult.Rejected(op.OpId, "ID_CONFLICT", "Unter dieser ID existiert bereits eine andere Prüfung.");
        }

        var corrects = SyncPayload.Read<Guid?>(p, "correctsInspectionId");
        if (corrects is { } correctedId && !await db.Set<Inspection>().AnyAsync(i => i.Id == correctedId && i.BauakteId == bauakteId, cancellationToken))
        {
            throw new SyncValidationException("Die korrigierte Prüfung gehört nicht zu dieser Bauakte.");
        }

        var userId = currentUser.UserId;
        var performedAt = SyncPayload.Read<DateTimeOffset?>(p, "performedAt") ?? clock.GetUtcNow();
        if (performedAt > clock.GetUtcNow().AddMinutes(10))
        {
            throw new SyncValidationException("Der Prüfzeitpunkt liegt in der Zukunft.");
        }

        var kind = SyncPayload.Read<InspectionKind>(p, "kind");
        var remarks = SyncPayload.Read<string>(p, "remarks");
        var notes = SyncPayload.Read<string>(p, "notes");
        if (kind == InspectionKind.InitialInspection && SyncPayload.Read<Dictionary<string, CheckResult>>(p, "checks") is { Count: > 0 } sent)
        {
            // Prüfpunkte aus dem Formular der Stammdaten (und die bisherigen festen Punkte).
            var known = (await services.GetRequiredService<IFormSchemas>().FieldsAsync(FormSchemaKeys.Erstbegehung, cancellationToken))
                .Where(f => f.Type == "check").Select(f => f.Key).Concat(Inspection.InitialChecks).ToHashSet();
            var unknown = sent.Keys.Where(k => !known.Contains(k)).ToList();
            if (unknown.Count > 0)
            {
                throw new SyncValidationException($"Unbekannte Prüfpunkte: {string.Join(", ", unknown)}.");
            }
        }

        var inspection = kind switch
        {
            InspectionKind.InitialInspection => Inspection.CreateInitial(op.EntityId, bauakteId, userId, performedAt,
                SyncPayload.Read<bool>(p, "notRequired"), SyncPayload.Read<Dictionary<string, CheckResult>>(p, "checks") ?? [],
                SyncPayload.Read<List<Guid>>(p, "photoFileIds") ?? [], remarks, corrects, notes),
            _ => Inspection.CreateCmMeasurement(op.EntityId, bauakteId, userId, performedAt, SyncPayload.Read<string>(p, "location") ?? string.Empty,
                SyncPayload.Read<ScreedBinderKind?>(p, "binder") ?? throw new SyncValidationException("Bitte das Bindemittel angeben."),
                SyncPayload.Read<bool>(p, "heated"), SyncPayload.Read<int?>(p, "thicknessMm"),
                SyncPayload.Read<decimal?>(p, "measuredCmPercent") ?? throw new SyncValidationException("Bitte den Messwert angeben."),
                remarks, corrects, notes),
        };

        if (inspection.Kind == InspectionKind.InitialInspection)
        {
            inspection.Capture(SyncPayload.Read<Dictionary<string, JsonElement>>(p, "values"), SyncPayload.Read<Dictionary<string, string>>(p, "checkRemarks"),
                SyncPayload.Read<Dictionary<string, List<Guid>>>(p, "checkPhotos"), SyncPayload.Read<long?>(p, "schemaVersion"));
        }

        db.Add(inspection);
        if (inspection.Kind == InspectionKind.InitialInspection && inspection.Values.Count > 0)
        {
            // Basisdaten aus der Erstbegehung ergänzen (Zuordnung Feld → Basisdaten-Pfad im Formular-Schema).
            var forms = services.GetRequiredService<IFormSchemas>();
            var targets = await forms.TargetsAsync(FormSchemaKeys.Erstbegehung, cancellationToken);
            // Angaben „nur bei Ja“ (z. B. Art der Fußbodenheizung) nur übernehmen, wenn das Ja/Nein-Feld der Erstbegehung auf „ja“ steht.
            var schemaFields = await forms.FieldsAsync(FormSchemaKeys.Erstbegehung, cancellationToken);
            var hidden = schemaFields.Where(f => !FormFieldVisibility.Shown(f, schemaFields, o => inspection.Values.TryGetValue(o.Key, out var ov) ? ov : null))
                .Select(f => f.Key).ToHashSet();
            var fill = inspection.Values.Where(v => targets.ContainsKey(v.Key) && !hidden.Contains(v.Key)).ToDictionary(v => targets[v.Key], v => v.Value);
            if (fill.Count > 0)
            {
                await services.GetRequiredService<IBauakteDataFill>().ApplyAsync(bauakteId, fill, "Erstbegehung", cancellationToken);
            }
        }

        var details = new Dictionary<string, string?> { ["kind"] = inspection.Kind.ToString() };
        if (inspection.Kind == InspectionKind.CmMeasurement)
        {
            details["measured"] = inspection.MeasuredCmPercent?.ToString(CultureInfo.InvariantCulture);
            details["limit"] = inspection.LimitCmPercent?.ToString(CultureInfo.InvariantCulture);
            details["ready"] = inspection.IsReadyForCovering == true ? "true" : "false";
        }
        else
        {
            details["notRequired"] = inspection.NotRequired ? "true" : "false";
        }

        history.Record(bauakteId, BauakteHistoryActions.InspectionAdded, details);
        if (inspection.Kind == InspectionKind.InitialInspection && !inspection.NotRequired)
        {
            await autoStatus.TryStartAsync(bauakteId, BauakteAutoTrigger.Inspection, cancellationToken);
        }

        if (inspection.Kind == InspectionKind.CmMeasurement && inspection.IsReadyForCovering == true)
        {
            await autoStatus.TryAdvanceAsync(bauakteId, BauakteAutoRule.ReadyForCovering,
                $"CM-Messung belegreif ({inspection.MeasuredCmPercent?.ToString("0.0#", CultureInfo.GetCultureInfo("de-DE"))} CM-%, Grenzwert {inspection.LimitCmPercent?.ToString("0.0#", CultureInfo.GetCultureInfo("de-DE"))})",
                null, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (inspection.Kind == InspectionKind.InitialInspection)
        {
            await StoreInspectionPdfAsync(inspection, cancellationToken);
        }

        return Applied(op, inspection.Version, InspectionDto.From(inspection));
    }

    /// <summary>
    /// Erstbegehungsprotokoll als PDF in der Bauakte ablegen (Protokolle / Erstbegehung), nur mit eingeschaltetem Modul „Erstbegehung“.
    /// Fehler blockieren den Sync nicht.
    /// </summary>
    private async Task StoreInspectionPdfAsync(Inspection inspection, CancellationToken cancellationToken)
    {
        try
        {
            // Nur mit eingeschaltetem Modul „Erstbegehung“ (ab Werk aus; nach dem Anlegen entsteht das Anlageprotokoll).
            if (!(await services.GetRequiredService<ISystemSettings>().GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Inspections))
            {
                return;
            }

            var builder = services.GetRequiredService<BauakteReportBuilder>();
            var result = await builder.BuildAsync(inspection.BauakteId, new HashSet<string>(["pruefungen", "fotos"], StringComparer.OrdinalIgnoreCase), 20,
                cancellationToken, inspection.Id);
            if (result is null)
            {
                return;
            }

            var day = inspection.PerformedAt.ToOffset(TimeSpan.FromHours(1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            await services.GetRequiredService<Exports.IGeneratedDocuments>().StoreAsync(inspection.BauakteId, inspection.PerformedByUserId,
                $"Erstbegehungsprotokoll {day}.pdf", result.Value.Pdf, "protocol", "Erstbegehung",
                inspection.CorrectsInspectionId is null ? "Erstbegehung" : "Erstbegehung (Korrektur)", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Erstbegehungsprotokoll für {BauakteId} konnte nicht als PDF abgelegt werden.", inspection.BauakteId);
        }
    }

    private static SyncOperationResult Applied<T>(SyncOperation op, long version, T entity) =>
        new(op.OpId, SyncOperationStatus.Applied, Version: version, Entity: SyncPayload.ToNode(entity));

    private static SyncOperationResult BauakteNotFound(SyncOperation op) =>
        SyncOperationResult.Rejected(op.OpId, "BAUAKTE_NOT_FOUND", "Die Bauakte existiert nicht (mehr) oder ist nicht sichtbar.");
}

internal sealed class DiaryEntrySource(EstrichOneDbContext db) : ISyncEntitySource
{
    public string EntityType => "diaryEntry";

    public string? RequiredPermission => null;

    public async Task<IReadOnlyDictionary<Guid, JsonNode>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Set<DiaryEntry>().AsNoTracking().Where(e => ids.Contains(e.Id)).ToListAsync(cancellationToken))
            .ToDictionary(e => e.Id, e => SyncPayload.ToNode(DiaryEntryDto.From(e))!);
}

internal sealed class InspectionSource(EstrichOneDbContext db) : ISyncEntitySource
{
    public string EntityType => "inspection";

    public string? RequiredPermission => null;

    public async Task<IReadOnlyDictionary<Guid, JsonNode>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Set<Inspection>().AsNoTracking().Where(i => ids.Contains(i.Id)).ToListAsync(cancellationToken))
            .ToDictionary(i => i.Id, i => SyncPayload.ToNode(InspectionDto.From(i))!);
}

/// <summary>Lesen für Web und Desktop. Erfassen läuft über den Sync (eine Logik für alle Plattformen).</summary>
internal static class SiteRecordEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/bauakten/{id:guid}").WithTags("Bautagebuch und Prüfungen");
        group.MapGet("/diary", ListDiaryAsync).WithName("ListDiaryEntries").WithSummary("Bautagebuch (neuester Tag zuerst)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.BauaktenRead).RequireModule(AppModules.Diary);
        group.MapGet("/diary/{entryId:guid}/signature.png", DiarySignatureAsync).WithName("GetDiarySignature")
            .WithSummary("Unterschrift eines Tagesberichts als PNG (zur Anzeige in den Apps)")
            .Produces(StatusCodes.Status200OK, contentType: "image/png")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.BauaktenRead).RequireModule(AppModules.Diary);
        group.MapGet("/inspections", ListInspectionsAsync).WithName("ListInspections").WithSummary("Prüfungen (neueste zuerst)")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.BauaktenRead).RequireModule(AppModules.Inspections);
        group.MapGet("/initial-inspection.pdf", InitialInspectionPdfAsync).WithName("InitialInspectionPdf")
            .WithSummary("Erstbegehungsprotokoll als PDF (neueste Erstbegehung; mit inspectionId eine bestimmte Prüfung)")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.BauaktenRead).RequireModule(AppModules.Inspections);
    }

    private static async Task<IResult> InitialInspectionPdfAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, BauakteReportBuilder builder, CancellationToken cancellationToken,
        [Microsoft.AspNetCore.Mvc.FromQuery] Guid? inspectionId = null)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        var inspection = await db.Set<Inspection>().AsNoTracking()
            .Where(i => i.BauakteId == id && (inspectionId == null ? i.Kind == InspectionKind.InitialInspection : i.Id == inspectionId))
            .OrderByDescending(i => i.PerformedAt).FirstOrDefaultAsync(cancellationToken);
        if (inspection is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Noch keine Erstbegehung",
                detail: "Für diese Bauakte ist noch keine Erstbegehung erfasst.");
        }

        var result = await builder.BuildAsync(id, new HashSet<string>(["pruefungen", "fotos"], StringComparer.OrdinalIgnoreCase), 20,
            cancellationToken, inspection.Id);
        if (result is null)
        {
            return NotFound();
        }

        var day = inspection.PerformedAt.ToOffset(TimeSpan.FromHours(1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return TypedResults.File(result.Value.Pdf, "application/pdf", $"Erstbegehungsprotokoll {day}.pdf");
    }

    private static async Task<Results<Ok<List<DiaryEntryDto>>, ProblemHttpResult>> ListDiaryAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        var entries = await db.Set<DiaryEntry>().AsNoTracking().Where(e => e.BauakteId == id)
            .OrderByDescending(e => e.Day).ThenByDescending(e => e.CreatedAt).ToListAsync(cancellationToken);
        return TypedResults.Ok(entries.Select(DiaryEntryDto.From).ToList());
    }

    private static async Task<IResult> DiarySignatureAsync(Guid id, Guid entryId, IBauakteAccess access, EstrichOneDbContext db, HttpContext http,
        CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        var png = await db.Set<DiaryEntry>().AsNoTracking().Where(e => e.Id == entryId && e.BauakteId == id).Select(e => e.SignaturePng)
            .SingleOrDefaultAsync(cancellationToken);
        if (png is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Keine Unterschrift",
                extensions: new Dictionary<string, object?> { ["code"] = "SIGNATURE_NOT_FOUND" });
        }

        http.Response.Headers.CacheControl = "private, no-store";
        return TypedResults.File(png, "image/png");
    }

    private static async Task<Results<Ok<List<InspectionDto>>, ProblemHttpResult>> ListInspectionsAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        var inspections = await db.Set<Inspection>().AsNoTracking().Where(i => i.BauakteId == id)
            .OrderByDescending(i => i.PerformedAt).ToListAsync(cancellationToken);
        return TypedResults.Ok(inspections.Select(InspectionDto.From).ToList());
    }

    private static ProblemHttpResult NotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound,
        title: "Bauakte nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "BAUAKTE_NOT_FOUND" });
}
