using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Documentation.Exports;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Anhänge eines Termins sieht, wer den Termin mit Inhalt sieht: Rechte wie in der Kalenderansicht (private Kalender nur der
/// Besitzer, private Termine nur mit Bearbeitungsrecht oder als Teilnehmer).
/// </summary>
internal sealed class CalendarAttachmentGrant(EstrichOneDbContext db, CalendarService service) : IFileReadGrant
{
    public Task<bool> CanReadAsync(Guid fileId, CancellationToken cancellationToken) =>
        CalendarEndpoints.CanReadAttachmentAsync(fileId, service, db, cancellationToken);
}
