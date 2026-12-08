using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Sync.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Contacts;

/// <summary>
/// Kunden für die Offline-Kundenauswahl in der App (nur mit <c>contacts.read</c>). Ohne das Recht „Belege und Beträge
/// sehen“ (<c>invoices.read</c>) fehlt die Angabe zu Lexware Office (<c>lexwareSync</c>): Mitarbeiter auf der Baustelle
/// erhalten keine Lexware-Daten. Die Apps senden das Feld dann nicht; der Server behält den gespeicherten Wert.
/// </summary>
internal sealed class ContactSource(EstrichOneDbContext db, IUserPermissions permissions) : ISyncEntitySource
{
    public string EntityType => "contact";

    public string? RequiredPermission => Permissions.ContactsRead;

    public async Task<IReadOnlyDictionary<Guid, JsonNode>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var lexware = await permissions.HasAsync(Permissions.InvoicesRead, cancellationToken);
        return (await db.Set<Contact>().AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken))
            .ToDictionary(c => c.Id, c =>
            {
                var node = SyncPayload.ToNode(ContactEndpoints.ToResponse(c))!;
                if (!lexware && node is JsonObject data)
                {
                    data.Remove("lexwareSync");
                }

                return node;
            });
    }
}
