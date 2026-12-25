using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using Microsoft.EntityFrameworkCore;
using P = EstrichOne.Api.Modules.Access.Exports.Permissions;

namespace EstrichOne.Api.Modules.Access;

/// <summary>
/// Standardrollen (docs/reengineering/03, Abschnitt 6). Sie werden angelegt, wenn sie fehlen, und danach nicht
/// mehr verändert, mit einer Ausnahme: Die Administratorrolle erhält immer alle Rechte des Katalogs.
/// </summary>
internal sealed class StandardRoles(EstrichOneDbContext db) : IDataInitializer
{
    public static readonly Guid AdministratorId = Guid.Parse("01a00000-0000-7000-8000-000000000001");
    public static readonly Guid OfficeId = Guid.Parse("01a00000-0000-7000-8000-000000000002");
    public static readonly Guid SiteWorkerId = Guid.Parse("01a00000-0000-7000-8000-000000000003");
    public static readonly Guid ItAdministratorId = Guid.Parse("01a00000-0000-7000-8000-000000000004");
    public static readonly Guid SubcontractorId = PortalRoles.SubcontractorRoleId;
    public static readonly Guid PieceworkId = Guid.Parse("01a00000-0000-7000-8000-000000000006");

    public int Order => 10;

    /// <summary>Beschreibung der Rolle „Baustelle“ (auch für die Migration <c>BaustellenRechte</c>).</summary>
    public const string BaustelleDescription =
        "Bauarbeiter: nur eingeplante Bauakten lesen (Baustelleninfos, Fotos, eigene Einsätze), Tagesberichte schreiben, Material anfordern und den Chat nutzen.";

    /// <summary>
    /// Strenge Vorgabe für gewerbliche Mitarbeiter: lesen nur zugeteilte Bauakten ohne Dokumente, Preise und Kundendaten;
    /// schreiben nur Bautagebuch (mit Fotos und Videos) und Materialanforderungen. Der Betrieb kann in der Verwaltung mehr freigeben.
    /// </summary>
    public static string[] BaustellePermissions { get; } =
        [P.BauaktenRead, P.DiaryWrite, P.FilesUpload, P.MaterialsRequest, P.PlanningOwn, P.ChatUse, P.DevicesSelfEnroll];

    public static IReadOnlyList<(Guid Id, string Name, string Description, string[] Permissions)> Definitions { get; } =
    [
        (AdministratorId, "Administrator", "Alle Rechte. Mindestens ein aktiver Benutzer muss diese Rolle haben.",
            P.All.Select(p => p.Code).ToArray()),
        (OfficeId, "Büro und Bauleitung", "Bauakten, Kontakte, Planung und Aufgaben vollständig bearbeiten.",
        [
            P.BauaktenRead, P.BauaktenReadUnassigned, P.BauaktenReadAll, P.BauaktenCreate, P.BauaktenEdit, P.BauaktenEditAll, P.BauaktenDelete, P.BauaktenAssign,
            P.ContactsRead, P.ContactsEdit, P.ContactsDelete, P.MailSendCustomer, P.FilesUpload, P.FilesDelete, P.DocumentsRead, P.NotesWrite, P.DiaryWrite, P.InspectionsWrite, P.WorkRead, P.WorkEdit,
            P.PlanningRead, P.PlanningManage, P.CalendarRead, P.CalendarEdit, P.CalendarAdmin, P.HrRead, P.AbsenceRequest, P.AbsenceApprove, P.MaterialsRead, P.MaterialsManage, P.MaterialsRequest, P.DevicesRead, P.DevicesSelfEnroll,
            P.NotificationsSend, P.ChatUse, P.ChatAdmin, P.FuelRecord, P.FuelManage, P.FuelExport, P.InvoicesRead, P.InvoicesAssign, P.LexwareOpen, P.LexwareContacts, P.LexwareArticles,
            P.QuotationsPrepare, P.QuotationsRead, P.OrderConfirmationsRead, P.OrderConfirmationsEdit, P.SalesInvoicesRead, P.SalesInvoicesEdit,
            P.CreditNotesRead, P.CreditNotesEdit, P.PurchasesRead, P.PurchasesEdit, P.SubcontractorsManage, P.CustomerPortalManage, P.ConfirmationsRequest,
            P.TimesheetsOwn, P.TimesheetsEdit, P.TimesheetsRelease, P.MeasurementsRead, P.MeasurementsEdit, P.PlansEdit, P.MailingsManage,
        ]),
        (SiteWorkerId, "Baustelle", BaustelleDescription, BaustellePermissions),
        (ItAdministratorId, "IT-Administration", "Geräte, Support und Backups verwalten.",
        [
            P.DevicesRead, P.DevicesManage, P.DevicesWipe, P.DevicesSelfEnroll, P.HelpdeskAgent, P.HelpdeskManage, P.FeedbackManage, P.BackupManage,
            P.UsersManage, P.AuditRead,
        ]),
        (PieceworkId, "Akkordpflege", "Übergebene Stundenzettel öffnen und nur die Akkordspalten pflegen (Akkord, Anzahl Arbeiter, m²).",
            [P.TimesheetsPiecework, P.TimesheetsOwn]),
        (SubcontractorId, "Subunternehmer", "Zugang zum Subunternehmerportal: nur freigegebene Baustellen. Vergabe über Verwaltung › Subunternehmer.", []),
    ];

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var existing = await db.Set<Role>().Include(role => role.Permissions)
            .Where(role => Definitions.Select(d => d.Id).Contains(role.Id))
            .ToDictionaryAsync(role => role.Id, cancellationToken);

        foreach (var (id, name, description, permissions) in Definitions)
        {
            if (!existing.TryGetValue(id, out var role))
            {
                db.Add(Role.Create(id, name, description, isSystem: true, permissions));
            }
            else if (id == AdministratorId)
            {
                role.SetPermissions(permissions);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
