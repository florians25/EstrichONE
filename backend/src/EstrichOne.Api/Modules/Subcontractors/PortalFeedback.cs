using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Subcontractors;

/// <summary>Uploads und Nachrichten eines Subunternehmers: Verlauf der Bauakte und Hinweis an Bauleitung und Freigebende.</summary>
internal sealed class PortalFeedback(EstrichOneDbContext db, IBauakteHistory history, INotifier notifier, ICurrentUser current, TimeProvider clock)
{
    public async Task UploadedAsync(SubcontractorShare share, Subcontractor company, PortalFileInfo file, CancellationToken cancellationToken)
    {
        history.Record(share.BauakteId, BauakteHistoryActions.SubcontractorUpload, new Dictionary<string, string?>
        {
            ["subcontractor"] = company.Name, ["kind"] = file.Kind, ["file"] = file.Name,
        });
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(share, company, file.Kind == "photo" ? "hat Fotos hochgeladen" : "hat Dokumente hochgeladen", $"upload:{file.Kind}", cancellationToken);
    }

    public async Task<SubcontractorMessage> MessageAsync(SubcontractorShare share, Subcontractor company, string text, CancellationToken cancellationToken)
    {
        var message = SubcontractorMessage.Create(Guid.CreateVersion7(clock.GetUtcNow()), share, current.UserId, fromOffice: false, text, clock.GetUtcNow());
        db.Add(message);
        history.Record(share.BauakteId, BauakteHistoryActions.SubcontractorMessage, new Dictionary<string, string?> { ["subcontractor"] = company.Name });
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(share, company, "hat eine Nachricht geschrieben", $"message:{message.Id}", cancellationToken);
        return message;
    }

    private async Task NotifyAsync(SubcontractorShare share, Subcontractor company, string what, string key, CancellationToken cancellationToken)
    {
        var bauakte = await db.Set<Bauakte>().AsNoTracking().Where(b => b.Id == share.BauakteId)
            .Select(b => new { b.Number, b.Title, b.ResponsibleUserId }).SingleOrDefaultAsync(cancellationToken);
        if (bauakte is null)
        {
            return;
        }

        var recipients = new[] { bauakte.ResponsibleUserId, share.CreatedByUserId }.OfType<Guid>().Distinct().ToList();
        var day = PortalScope.Day(clock).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await notifier.NotifyAsync(recipients, new NotificationRequest(
            NotificationCategory.Bauakte, $"Subunternehmer {company.Name} {what}",
            $"Bauakte {$"{bauakte.Number} {bauakte.Title}".Trim()}", $"/bauakten/{share.BauakteId}?abschnitt=subunternehmer", "bauakte", share.BauakteId,
            DedupKey: key.StartsWith("upload", StringComparison.Ordinal) ? $"subcontractor:{share.Id}:{day}:{key}" : null,
            Event: NotificationEvents.SubcontractorFeedback), cancellationToken);
    }
}
