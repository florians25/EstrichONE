using System.Text.Json;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>
/// Sync-Operationen für Bauakten und Notizen (docs/sync-protokoll.md, Abschnitt 4).
/// Bauakte ändern: feldweises Zusammenführen. Notizen: anfügen; bearbeiten nur durch den Verfasser.
/// </summary>
internal sealed class BauakteSync(
    EstrichOneDbContext db,
    BauakteCommands commands,
    IBauakteAccess access,
    IUserPermissions permissions,
    ICurrentUser currentUser,
    IBauakteHistory history,
    TimeProvider clock,
    BauakteProjectValidator projectValidator,
    BauaktePhaseAvailability phases) : ISyncOperationHandler
{
    private static readonly HashSet<string> EditableFields =
        ["title", "status", "phase", "street", "postalCode", "city", "latitude", "longitude", "description", "customerId", "responsibleUserId",
            "siteContactName", "siteContactPhone", "siteContactEmail", "siteNotes", "project",
            "initialInspectionWaived", "initialInspectionWaivedReason"];

    public IReadOnlyCollection<string> OperationTypes { get; } =
        ["bauakte.create", "bauakte.update", "bauakte.setStatus", "bauakte.delete", "note.create", "note.update", "note.delete"];

    public Task<SyncOperationResult> ApplyAsync(SyncOperation operation, CancellationToken cancellationToken) => operation.Type switch
    {
        "bauakte.create" => CreateBauakteAsync(operation, cancellationToken),
        "bauakte.update" => UpdateBauakteAsync(operation, cancellationToken),
        "bauakte.setStatus" => SetStatusAsync(operation, cancellationToken),
        "bauakte.delete" => DeleteBauakteAsync(operation, cancellationToken),
        "note.create" => CreateNoteAsync(operation, cancellationToken),
        "note.update" => UpdateNoteAsync(operation, cancellationToken),
        _ => DeleteNoteAsync(operation, cancellationToken),
    };

    private async Task<SyncOperationResult> CreateBauakteAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        if (!await permissions.HasAsync(Permissions.BauaktenCreate, cancellationToken))
        {
            return Denied(op);
        }

        var p = op.Payload;
        var title = SyncPayload.Read<string>(p, "title");
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new SyncValidationException("Das Bauvorhaben braucht eine Bezeichnung.");
        }

        var siteNotes = SyncPayload.Read<string>(p, "siteNotes");
        var newProject = await ReadProjectAsync(p["project"], cancellationToken);
        if (Bauakte.MergeSiteAccess(siteNotes, newProject?.SiteAccess) is { Length: > Bauakte.MaxSiteNotesLength })
        {
            throw new SyncValidationException($"Hinweise und Zugang: höchstens {Bauakte.MaxSiteNotesLength} Zeichen.");
        }

        var (bauakte, outcome) = await commands.CreateAsync(new NewBauakte(op.EntityId, title,
            SyncPayload.Read<string>(p, "street"), SyncPayload.Read<string>(p, "postalCode"), SyncPayload.Read<string>(p, "city"),
            SyncPayload.Read<double?>(p, "latitude"), SyncPayload.Read<double?>(p, "longitude"), SyncPayload.Read<string>(p, "description"),
            SyncPayload.Read<Guid?>(p, "customerId"), SyncPayload.Read<string>(p, "templateKey"),
            Project: newProject,
            PlannedStart: SyncPayload.Read<DateOnly?>(p, "plannedStart"), PlannedEnd: SyncPayload.Read<DateOnly?>(p, "plannedEnd"),
            SiteNotes: siteNotes), cancellationToken);

        // Offline angelegt und gleich „Erstbegehung nicht erforderlich“ vermerkt: Die App führt das in der Anlage mit.
        if (outcome == CreateBauakteOutcome.Created && SyncPayload.Read<bool?>(p, "initialInspectionWaived") == true)
        {
            var reason = SyncPayload.Read<string>(p, "initialInspectionWaivedReason");
            if (reason is { Length: > Bauakte.MaxWaiverReasonLength })
            {
                reason = reason[..Bauakte.MaxWaiverReasonLength];
            }

            await BauakteWaiver.ApplyAsync(db, bauakte!, true, reason, currentUser, clock, history, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        return outcome switch
        {
            CreateBauakteOutcome.IdConflict => SyncOperationResult.Rejected(op.OpId, "ID_CONFLICT", "Unter dieser ID existiert bereits eine andere Bauakte."),
            CreateBauakteOutcome.UnknownCustomer => SyncOperationResult.Rejected(op.OpId, "UNKNOWN_CUSTOMER", "Der Kunde existiert nicht."),
            CreateBauakteOutcome.CustomerArchived => SyncOperationResult.Rejected(op.OpId, CustomerAssignment.ArchivedCode, CustomerAssignment.ArchivedMessage),
            CreateBauakteOutcome.CustomerDeleted => SyncOperationResult.Rejected(op.OpId, CustomerAssignment.DeletedCode, CustomerAssignment.DeletedMessage),
            _ => new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: bauakte!.Version,
                Entity: SyncPayload.ToNode(BauakteEndpoints.ToDetail(bauakte))),
        };
    }

    /// <summary>„project“ als Objekt; unbekannte Auswahlwerte werden als Validierungsfehler gemeldet.</summary>
    private async Task<BauakteProject?> ReadProjectAsync(JsonNode? node, CancellationToken cancellationToken)
    {
        if (node is null)
        {
            return null;
        }

        var project = SyncPayload.Value<BauakteProject>(node, "project")?.Normalize();
        if (project is not null && await projectValidator.ValidateAsync(project, cancellationToken) is { } error)
        {
            throw new SyncValidationException(error);
        }

        return project;
    }

    private async Task<SyncOperationResult> UpdateBauakteAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        if (!await permissions.HasAsync(Permissions.BauaktenEdit, cancellationToken))
        {
            return Denied(op);
        }

        if (await WriteRejectionAsync(op, op.EntityId, cancellationToken) is { } rejected)
        {
            return rejected;
        }

        var bauakte = await (await access.VisibleAsync(db.Set<Bauakte>(), cancellationToken)).SingleOrDefaultAsync(b => b.Id == op.EntityId, cancellationToken);
        if (bauakte is null)
        {
            return NotFound(op);
        }

        var current = (JsonObject)SyncPayload.ToNode(BauakteEndpoints.ToDetail(bauakte))!;
        if (op.Payload["changes"] is JsonObject requested && requested.ContainsKey("initialInspectionWaived"))
        {
            // Geräte mit einem Stand von vor dem Feld kennen es nicht: fehlend bzw. null heißt „nicht vermerkt“.
            if (op.Payload["base"] is null)
            {
                op.Payload["base"] = new JsonObject();
            }

            if (op.Payload["base"] is JsonObject bases && (!bases.TryGetPropertyValue("initialInspectionWaived", out var waivedBase) || waivedBase is null))
            {
                bases["initialInspectionWaived"] = false;
            }
        }

        var (accepted, conflicts) = SyncPayload.Merge(op.Payload, current.ToDictionary(pair => pair.Key, pair => pair.Value), EditableFields);
        var changes = (JsonObject)op.Payload["changes"]!;
        var before = BauakteEndpoints.ToDetail(bauakte);
        bool? waived = null;
        string? waiverReason = bauakte.InitialInspectionWaivedReason;
        var waiverReasonChanged = false;

        // „project“ zuletzt: Ein älteres Gerät kann darin noch „Zugang / Besonderheiten“ senden; der Text wird an die
        // (ggf. im selben Vorgang geänderten) Hinweise angehängt.
        // „phase“ nach „status“: Neue Apps senden die Phase, sie gilt vor dem groben Status.
        foreach (var field in accepted.OrderBy(f => f == "project" ? 2 : f == "phase" ? 1 : 0))
        {
            var value = changes[field];
            switch (field)
            {
                case "title":
                    var title = SyncPayload.Value<string>(value, field);
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        throw new SyncValidationException("Das Bauvorhaben braucht eine Bezeichnung.");
                    }

                    bauakte.Rename(title);
                    break;
                case "status":
                    var status = SyncPayload.Value<BauakteStatus>(value, field);
                    if (status == BauakteStatus.Cancelled && bauakte.Status != BauakteStatus.Cancelled)
                    {
                        // Stornieren braucht eine Begründung und geschieht im Büro.
                        throw new SyncValidationException("Stornieren ist nur im Büro mit Begründung möglich.");
                    }

                    bauakte.ChangeStatus(await phases.LegacyAsync(status, cancellationToken));
                    break;
                case "phase":
                    var phase = SyncPayload.Value<BauaktePhase>(value, field);
                    if (phase == BauaktePhase.Cancelled && bauakte.Phase != BauaktePhase.Cancelled)
                    {
                        throw new SyncValidationException("Stornieren ist nur im Büro mit Begründung möglich.");
                    }

                    if (phase != bauakte.Phase && await phases.IsUnavailableAsync(phase, cancellationToken))
                    {
                        throw new SyncValidationException(BauaktePhaseAvailability.Message(phase));
                    }

                    if (!BauakteStatusRules.CanChangePhase(bauakte.Phase, phase))
                    {
                        throw new SyncValidationException($"Von „{BauaktePhases.Name(bauakte.Phase)}“ ist der Wechsel auf „{BauaktePhases.Name(phase)}“ nicht möglich.");
                    }

                    if (phase != bauakte.Phase)
                    {
                        bauakte.ChangePhase(phase);
                    }

                    break;
                case "street":
                    bauakte.ChangeAddress(SyncPayload.Value<string>(value, field), bauakte.PostalCode, bauakte.City, bauakte.Latitude, bauakte.Longitude);
                    break;
                case "postalCode":
                    bauakte.ChangeAddress(bauakte.Street, SyncPayload.Value<string>(value, field), bauakte.City, bauakte.Latitude, bauakte.Longitude);
                    break;
                case "city":
                    bauakte.ChangeAddress(bauakte.Street, bauakte.PostalCode, SyncPayload.Value<string>(value, field), bauakte.Latitude, bauakte.Longitude);
                    break;
                case "latitude":
                    // Breite und Länge gehören zusammen: Kommt die Länge im selben Vorgang, beide auf einmal setzen
                    // (sonst gälte ein halber Standort als entfernt).
                    bauakte.ChangeAddress(bauakte.Street, bauakte.PostalCode, bauakte.City, SyncPayload.Value<double?>(value, field),
                        accepted.Contains("longitude") ? SyncPayload.Value<double?>(changes["longitude"], "longitude") : bauakte.Longitude);
                    break;
                case "longitude":
                    bauakte.ChangeAddress(bauakte.Street, bauakte.PostalCode, bauakte.City, bauakte.Latitude, SyncPayload.Value<double?>(value, field));
                    break;
                case "description":
                    bauakte.Describe(SyncPayload.Value<string>(value, field));
                    break;
                case "siteContactName":
                    bauakte.ChangeSiteContact(SyncPayload.Value<string>(value, field), bauakte.SiteContactPhone, bauakte.SiteContactEmail);
                    break;
                case "siteContactPhone":
                    bauakte.ChangeSiteContact(bauakte.SiteContactName, SyncPayload.Value<string>(value, field), bauakte.SiteContactEmail);
                    break;
                case "siteContactEmail":
                    bauakte.ChangeSiteContact(bauakte.SiteContactName, bauakte.SiteContactPhone, SyncPayload.Value<string>(value, field));
                    break;
                case "siteNotes":
                    try
                    {
                        bauakte.ChangeSiteNotes(SyncPayload.Value<string>(value, field));
                    }
                    catch (ArgumentException exception)
                    {
                        throw new SyncValidationException(exception.Message);
                    }

                    break;
                case "project":
                    var project = await ReadProjectAsync(value, cancellationToken) ?? BauakteProject.Empty;
                    try
                    {
                        bauakte.ChangeProject(project);
                    }
                    catch (ArgumentException exception)
                    {
                        throw new SyncValidationException(exception.Message);
                    }

                    break;
                case "customerId":
                    var customerId = SyncPayload.Value<Guid?>(value, field);
                    if (await CustomerAssignment.CheckAsync(db, customerId, bauakte.CustomerId, cancellationToken) is { } refused)
                    {
                        throw new SyncValidationException(refused.Message);
                    }

                    bauakte.AssignCustomer(customerId);
                    break;
                case "responsibleUserId":
                    var userId = SyncPayload.Value<Guid?>(value, field);
                    if (userId is { } uid && !await db.Set<User>().AnyAsync(u => u.Id == uid && !u.IsPortalUser, cancellationToken))
                    {
                        throw new SyncValidationException("Der Benutzer existiert nicht.");
                    }

                    bauakte.AssignResponsible(userId);
                    break;
                case "initialInspectionWaived":
                    waived = SyncPayload.Value<bool?>(value, field) ?? false;
                    break;
                case "initialInspectionWaivedReason":
                    waiverReason = SyncPayload.Value<string>(value, field);
                    waiverReasonChanged = true;
                    if (waiverReason is { Length: > Bauakte.MaxWaiverReasonLength })
                    {
                        throw new SyncValidationException($"Die Begründung ist länger als {Bauakte.MaxWaiverReasonLength} Zeichen.");
                    }

                    break;
            }
        }

        // „Erstbegehung nicht erforderlich“: wer und wann setzt der Server; die Begründung allein ändert nur einen bestehenden Vermerk.
        if (waived is { } waive)
        {
            await BauakteWaiver.ApplyAsync(db, bauakte, waive, waiverReason, currentUser, clock, history, cancellationToken);
        }
        else if (waiverReasonChanged && bauakte.InitialInspectionWaived)
        {
            await BauakteWaiver.ApplyAsync(db, bauakte, true, waiverReason, currentUser, clock, history, cancellationToken);
        }

        BauakteEndpoints.RecordChanges(history, before, BauakteEndpoints.ToDetail(bauakte));
        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, conflicts.Count == 0 ? SyncOperationStatus.Applied : SyncOperationStatus.Conflict,
            Code: conflicts.Count == 0 ? null : "FIELD_CONFLICT",
            Message: conflicts.Count == 0 ? null : "Einige Felder wurden inzwischen von jemand anderem geändert.",
            Version: bauakte.Version, Conflicts: conflicts.Count == 0 ? null : conflicts,
            Entity: SyncPayload.ToNode(BauakteEndpoints.ToDetail(bauakte)));
    }

    /// <summary>
    /// Status ändern bzw. stornieren (mit Pflicht-Begründung) – auch offline erfasst. Konfliktregel: Eine inzwischen
    /// stornierte Bauakte bleibt storniert (Server gewinnt); hat sich der Status seit dem Stand des Geräts (<c>baseStatus</c>)
    /// anders geändert, wird abgelehnt statt blind zu überschreiben.
    /// </summary>
    private async Task<SyncOperationResult> SetStatusAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        if (!await permissions.HasAsync(Permissions.BauaktenEdit, cancellationToken))
        {
            return Denied(op);
        }

        if (await WriteRejectionAsync(op, op.EntityId, cancellationToken) is { } rejected)
        {
            return rejected;
        }

        var bauakte = await (await access.VisibleAsync(db.Set<Bauakte>(), cancellationToken)).SingleOrDefaultAsync(b => b.Id == op.EntityId, cancellationToken);
        if (bauakte is null)
        {
            return NotFound(op);
        }

        var reason = SyncPayload.Read<string>(op.Payload, "reason")?.Trim();
        var entity = SyncPayload.ToNode(BauakteEndpoints.ToDetail(bauakte));
        BauaktePhase? phase;
        BauaktePhase? basePhase;
        try
        {
            phase = SyncPayload.Read<BauaktePhase?>(op.Payload, "phase");
            basePhase = SyncPayload.Read<BauaktePhase?>(op.Payload, "basePhase");
        }
        catch (JsonException)
        {
            throw new SyncValidationException("Unbekannte Phase.");
        }

        if (phase is { } wanted)
        {
            // Neue Apps: Phase mit dem Stand des Geräts (basePhase).
            return await SetPhaseAsync(op, bauakte, wanted, basePhase, reason, entity, cancellationToken);
        }

        BauakteStatus status;
        BauakteStatus? baseStatus;
        try
        {
            status = await phases.LegacyAsync(SyncPayload.Read<BauakteStatus?>(op.Payload, "status") ?? throw new SyncValidationException("Der neue Status fehlt."), cancellationToken);
            baseStatus = SyncPayload.Read<BauakteStatus?>(op.Payload, "baseStatus");
        }
        catch (JsonException)
        {
            throw new SyncValidationException("Unbekannter Status.");
        }

        if (bauakte.Status == status)
        {
            // Schon so (z. B. doppelt gesendet oder parallel gleich entschieden).
            return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: bauakte.Version, Entity: entity);
        }

        if (bauakte.Status == BauakteStatus.Cancelled && baseStatus != BauakteStatus.Cancelled)
        {
            return SyncOperationResult.Rejected(op.OpId, "ALREADY_CANCELLED",
                $"Die Bauakte wurde inzwischen storniert ({bauakte.CancellationReason ?? "ohne Angabe"}). Der Status bleibt „Storniert“.") with { Entity = entity };
        }

        if (baseStatus is { } expected && expected != bauakte.Status)
        {
            return SyncOperationResult.Rejected(op.OpId, "STATUS_CHANGED",
                $"Der Status wurde inzwischen auf „{BauakteHistoryEndpoints.StatusName(bauakte.Status)}“ geändert. Bitte prüfen und erneut wählen.") with { Entity = entity };
        }

        if (status != BauakteStatus.Cancelled && !BauakteStatusRules.CanChange(bauakte.Status, status))
        {
            return SyncOperationResult.Rejected(op.OpId, "STATUS_NOT_ALLOWED",
                $"Von „{BauakteHistoryEndpoints.StatusName(bauakte.Status)}“ ist der Wechsel auf „{BauakteHistoryEndpoints.StatusName(status)}“ nicht möglich.") with { Entity = entity };
        }

        var before = BauakteEndpoints.ToDetail(bauakte);
        if (status == BauakteStatus.Cancelled)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new SyncValidationException("Bitte einen Stornogrund angeben.");
            }

            bauakte.Cancel(reason);
        }
        else
        {
            bauakte.ChangeStatus(status);
        }

        BauakteEndpoints.RecordChanges(history, before, BauakteEndpoints.ToDetail(bauakte));
        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: bauakte.Version,
            Entity: SyncPayload.ToNode(BauakteEndpoints.ToDetail(bauakte)));
    }

    private async Task<SyncOperationResult> SetPhaseAsync(SyncOperation op, Bauakte bauakte, BauaktePhase phase, BauaktePhase? basePhase, string? reason,
        System.Text.Json.Nodes.JsonNode? entity, CancellationToken cancellationToken)
    {
        if (bauakte.Phase == phase)
        {
            return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: bauakte.Version, Entity: entity);
        }

        if (bauakte.Phase == BauaktePhase.Cancelled && basePhase != BauaktePhase.Cancelled)
        {
            return SyncOperationResult.Rejected(op.OpId, "ALREADY_CANCELLED",
                $"Die Bauakte wurde inzwischen storniert ({bauakte.CancellationReason ?? "ohne Angabe"}). Der Status bleibt „Storniert“.") with { Entity = entity };
        }

        if (basePhase is { } expected && expected != bauakte.Phase)
        {
            return SyncOperationResult.Rejected(op.OpId, "STATUS_CHANGED",
                $"Der Status wurde inzwischen auf „{BauaktePhases.Name(bauakte.Phase)}“ geändert. Bitte prüfen und erneut wählen.") with { Entity = entity };
        }

        if (await phases.IsUnavailableAsync(phase, cancellationToken))
        {
            return SyncOperationResult.Rejected(op.OpId, BauaktePhaseAvailability.Code, BauaktePhaseAvailability.Message(phase)) with { Entity = entity };
        }

        if (phase != BauaktePhase.Cancelled && !BauakteStatusRules.CanChangePhase(bauakte.Phase, phase))
        {
            return SyncOperationResult.Rejected(op.OpId, "STATUS_NOT_ALLOWED",
                $"Von „{BauaktePhases.Name(bauakte.Phase)}“ ist der Wechsel auf „{BauaktePhases.Name(phase)}“ nicht möglich.") with { Entity = entity };
        }

        var before = BauakteEndpoints.ToDetail(bauakte);
        if (phase == BauaktePhase.Cancelled)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new SyncValidationException("Bitte einen Stornogrund angeben.");
            }

            bauakte.Cancel(reason);
        }
        else
        {
            bauakte.ChangePhase(phase);
        }

        BauakteEndpoints.RecordChanges(history, before, BauakteEndpoints.ToDetail(bauakte));
        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: bauakte.Version,
            Entity: SyncPayload.ToNode(BauakteEndpoints.ToDetail(bauakte)));
    }

    private async Task<SyncOperationResult> DeleteBauakteAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        if (!await permissions.HasAsync(Permissions.BauaktenDelete, cancellationToken))
        {
            return Denied(op);
        }

        if (await WriteRejectionAsync(op, op.EntityId, cancellationToken) is { } rejected)
        {
            return rejected;
        }

        var bauakte = await (await access.VisibleAsync(db.Set<Bauakte>(), cancellationToken)).SingleOrDefaultAsync(b => b.Id == op.EntityId, cancellationToken);
        if (bauakte is null)
        {
            return NotFound(op);
        }

        bauakte.Delete(clock.GetUtcNow());
        history.Record(bauakte.Id, BauakteHistoryActions.Deleted);
        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: bauakte.Version);
    }

    private async Task<SyncOperationResult> CreateNoteAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        if (!await permissions.HasAsync(Permissions.NotesWrite, cancellationToken))
        {
            return Denied(op);
        }

        var bauakteId = SyncPayload.Read<Guid>(op.Payload, "bauakteId");
        if (await WriteRejectionAsync(op, bauakteId, cancellationToken) is { } rejected)
        {
            return rejected;
        }

        var existing = await db.Set<Note>().IgnoreQueryFilters([QueryFilters.NotDeleted]).SingleOrDefaultAsync(n => n.Id == op.EntityId, cancellationToken);
        if (existing is not null)
        {
            return existing.AuthorUserId == currentUser.UserId
                ? new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: existing.Version, Entity: SyncPayload.ToNode(NoteDto.From(existing)))
                : SyncOperationResult.Rejected(op.OpId, "ID_CONFLICT", "Unter dieser ID existiert bereits eine andere Notiz.");
        }

        Note note;
        try
        {
            note = Note.Create(op.EntityId, bauakteId, currentUser.UserId, SyncPayload.Read<string>(op.Payload, "text") ?? string.Empty);
        }
        catch (ArgumentException exception)
        {
            throw new SyncValidationException(exception.Message);
        }

        if (SyncPayload.Read<bool>(op.Payload, "pinned"))
        {
            note.Pin(SyncPayload.Read<string>(op.Payload, "color"));
        }

        db.Add(note);
        history.Record(bauakteId, BauakteHistoryActions.NoteAdded);
        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: note.Version, Entity: SyncPayload.ToNode(NoteDto.From(note)));
    }

    private async Task<SyncOperationResult> UpdateNoteAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var note = await OwnNoteAsync(op.EntityId, cancellationToken);
        if (note is null)
        {
            return NotFound(op);
        }

        if (await WriteRejectionAsync(op, note.BauakteId, cancellationToken) is { } rejected)
        {
            return rejected;
        }

        if (SyncPayload.Read<string>(op.Payload, "text") is { } text)
        {
            try
            {
                note.Edit(text, clock.GetUtcNow());
            }
            catch (ArgumentException exception)
            {
                throw new SyncValidationException(exception.Message);
            }
        }

        if (op.Payload.ContainsKey("pinned"))
        {
            if (SyncPayload.Read<bool>(op.Payload, "pinned"))
            {
                note.Pin(SyncPayload.Read<string>(op.Payload, "color"));
            }
            else
            {
                note.Unpin();
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: note.Version, Entity: SyncPayload.ToNode(NoteDto.From(note)));
    }

    private async Task<SyncOperationResult> DeleteNoteAsync(SyncOperation op, CancellationToken cancellationToken)
    {
        var note = await OwnNoteAsync(op.EntityId, cancellationToken);
        if (note is null)
        {
            return NotFound(op);
        }

        if (await WriteRejectionAsync(op, note.BauakteId, cancellationToken) is { } rejected)
        {
            return rejected;
        }

        note.Delete(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return new SyncOperationResult(op.OpId, SyncOperationStatus.Applied, Version: note.Version);
    }

    /// <summary>Notizen ändert nur der Verfasser – auch das macht sie offline konfliktfrei.</summary>
    private async Task<Note?> OwnNoteAsync(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Set<Note>().SingleOrDefaultAsync(n => n.Id == id && n.AuthorUserId == currentUser.UserId, cancellationToken);
        return note is not null && await access.CanReadAsync(note.BauakteId, cancellationToken) ? note : null;
    }

    /// <summary>Nur zugeteilte Bauakten (oder mit „Alle Bauakten bearbeiten“) ändern; sonst NOT_FOUND bzw. BAUAKTE_NOT_ASSIGNED.</summary>
    private async Task<SyncOperationResult?> WriteRejectionAsync(SyncOperation op, Guid bauakteId, CancellationToken cancellationToken) =>
        await access.CheckWriteAsync(bauakteId, cancellationToken) switch
        {
            BauakteWriteCheck.NotFound => NotFound(op),
            BauakteWriteCheck.NotAssigned => SyncOperationResult.NotAssigned(op.OpId),
            _ => null,
        };

    private static SyncOperationResult Denied(SyncOperation op) =>
        SyncOperationResult.Rejected(op.OpId, "PERMISSION_DENIED", "Für diese Aktion fehlt die Berechtigung.");

    private static SyncOperationResult NotFound(SyncOperation op) =>
        SyncOperationResult.Rejected(op.OpId, "NOT_FOUND", "Der Datensatz existiert nicht (mehr) oder ist nicht sichtbar.");
}

internal sealed class BauakteSource(EstrichOneDbContext db) : ISyncEntitySource
{
    public string EntityType => "bauakte";

    public string? RequiredPermission => null;

    public async Task<IReadOnlyDictionary<Guid, JsonNode>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id)).ToListAsync(cancellationToken))
            .ToDictionary(b => b.Id, b => SyncPayload.ToNode(BauakteEndpoints.ToDetail(b))!);
}

internal sealed class NoteSource(EstrichOneDbContext db) : ISyncEntitySource
{
    public string EntityType => "note";

    public string? RequiredPermission => null;

    public async Task<IReadOnlyDictionary<Guid, JsonNode>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Set<Note>().AsNoTracking().Where(n => ids.Contains(n.Id)).ToListAsync(cancellationToken))
            .ToDictionary(n => n.Id, n => SyncPayload.ToNode(NoteDto.From(n))!);
}

internal sealed class ScreedTypeSource(EstrichOneDbContext db) : ISyncEntitySource
{
    public string EntityType => "screedType";

    public string? RequiredPermission => Permissions.BauaktenRead;

    public async Task<IReadOnlyDictionary<Guid, JsonNode>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Set<ScreedType>().AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken))
            .ToDictionary(t => t.Id, t => SyncPayload.ToNode(ScreedTypeDto.From(t))!);
}
