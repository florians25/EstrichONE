using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

public enum CreateBauakteOutcome
{
    Created,
    AlreadyExists,
    IdConflict,
    UnknownCustomer,

    /// <summary>Kunde archiviert (<see cref="CustomerAssignment"/>).</summary>
    CustomerArchived,

    /// <summary>Kunde gelöscht (Tombstone).</summary>
    CustomerDeleted,
}

public sealed record NewBauakte(
    Guid Id, string Title, string? Street = null, string? PostalCode = null, string? City = null, double? Latitude = null,
    double? Longitude = null, string? Description = null, Guid? CustomerId = null, string? TemplateKey = null,
    BauakteStatus InitialStatus = BauakteStatus.Planned, BauakteProject? Project = null, DateOnly? PlannedStart = null,
    DateOnly? PlannedEnd = null, string? SiteNotes = null, BauaktePhase? InitialPhase = null,
    string? OriginNote = null, SiteContact? SiteContact = null);

/// <summary>Anlage einer Bauakte – gemeinsam für REST-API und Synchronisation.</summary>
public sealed class BauakteCommands(EstrichOneDbContext db, ICurrentUser currentUser, BauakteNumberGenerator numbers, IBauakteHistory history,
    BauaktePhaseAvailability phases, IEnumerable<IBauakteCreated> created, ILogger<BauakteCommands> logger)
{
    /// <summary>Erwartet eine offene Transaktion des Aufrufers oder legt selbst eine an.</summary>
    public async Task<(Bauakte? Bauakte, CreateBauakteOutcome Outcome)> CreateAsync(NewBauakte request, CancellationToken cancellationToken)
    {
        if (request.Id == Guid.Empty)
        {
            throw new ArgumentException("Die ID fehlt.", nameof(request));
        }

        var existing = await db.Set<Bauakte>().IgnoreQueryFilters([QueryFilters.NotDeleted]).AsNoTracking()
            .SingleOrDefaultAsync(b => b.Id == request.Id, cancellationToken);
        if (existing is not null)
        {
            // Wiederholte Übertragung derselben Anlage (z. B. nach Verbindungsabbruch).
            return existing.CreatedByUserId == currentUser.UserId && existing.Title == request.Title.Trim() && existing.DeletedAt is null
                ? (existing, CreateBauakteOutcome.AlreadyExists)
                : (null, CreateBauakteOutcome.IdConflict);
        }

        if (await CustomerAssignment.CheckAsync(db, request.CustomerId, null, cancellationToken) is { } refused)
        {
            return (null, refused.Code switch
            {
                CustomerAssignment.ArchivedCode => CreateBauakteOutcome.CustomerArchived,
                CustomerAssignment.DeletedCode => CreateBauakteOutcome.CustomerDeleted,
                _ => CreateBauakteOutcome.UnknownCustomer,
            });
        }

        var bauakte = Bauakte.Create(request.Id, request.Title, currentUser.UserId);
        bauakte.ChangeAddress(request.Street, request.PostalCode, request.City, request.Latitude, request.Longitude);
        bauakte.Describe(request.Description);
        bauakte.SetOrigin(request.OriginNote);
        bauakte.AssignCustomer(request.CustomerId);
        bauakte.ApplyTemplate(request.TemplateKey);
        bauakte.ChangeSiteNotes(request.SiteNotes);
        if (request.SiteContact is { } contact)
        {
            // Längen wie in der Datenbank (BauakteConfigurations); gekürzte Telefonnummern oder Adressen wären falsch.
            bauakte.ChangeSiteContact(Fitting(contact.Name, 100), Fitting(contact.Phone, 50), Fitting(contact.Email, 320));
        }

        if (request.Project is { } project)
        {
            bauakte.ChangeProject(project);
        }

        if (request.PlannedStart is not null || request.PlannedEnd is not null)
        {
            bauakte.Schedule(request.PlannedStart, request.PlannedEnd);
        }
        if (request.InitialPhase is { } phase && !BauaktePhases.IsClosed(phase) && phase != BauaktePhase.Review)
        {
            // Neue Clients wählen die Phase direkt (z. B. „Angebot erstellt“ oder „Geplant“).
            // Vom Server deaktivierter Status (z. B. „Trocknung“): Die Bauakte beginnt mit „In Ausführung“.
            bauakte.ChangePhase(await phases.IsUnavailableAsync(phase, cancellationToken) ? BauaktePhase.InProgress : phase);
        }
        else if (request.InitialStatus == BauakteStatus.Inquiry)
        {
            // Anfrage aus dem Büro: wird später per Statuswechsel zum Auftrag (02: „Anfragen → Bauakte“).
            bauakte.ChangeStatus(BauakteStatus.Inquiry);
        }

        var ownTransaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        try
        {
            bauakte.AssignNumber(await numbers.NextAsync(cancellationToken));
            db.Add(bauakte);
            history.Record(bauakte.Id, BauakteHistoryActions.Created);
            foreach (var handler in created)
            {
                try
                {
                    await handler.OnCreatedAsync(bauakte, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Folgeschritte anderer Module (z. B. Anlageprotokoll) dürfen das Anlegen nie verhindern.
                    logger.LogWarning(exception, "Folgeschritt {Handler} nach dem Anlegen der Bauakte {BauakteId} fehlgeschlagen.", handler.GetType().Name, bauakte.Id);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            if (ownTransaction is not null)
            {
                await ownTransaction.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (ownTransaction is not null)
            {
                await ownTransaction.DisposeAsync();
            }
        }

        return (bauakte, CreateBauakteOutcome.Created);
    }

    private static string? Fitting(string? value, int maxLength) => value?.Trim() is { Length: > 0 } text && text.Length <= maxLength ? text : null;
}
