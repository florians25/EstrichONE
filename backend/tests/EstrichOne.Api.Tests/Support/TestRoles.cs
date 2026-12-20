using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using Microsoft.EntityFrameworkCore;
using P = EstrichOne.Api.Modules.Access.Exports.Permissions;

namespace EstrichOne.Api.Tests.Support;

/// <summary>
/// Rollen nur für Tests. <see cref="FieldLeadId"/> entspricht der früheren Standardrolle „Baustelle“ (alle Bauakten sehen, zugeteilte
/// bearbeiten und dokumentieren). Die meisten Tests der Baustellenabläufe nutzen sie; die strenge Standardrolle „Baustelle“
/// (Bauarbeiter) prüfen eigene Tests.
/// </summary>
public static class TestRoles
{
    public static readonly Guid FieldLeadId = Guid.Parse("01a00000-0000-7000-8000-0000000000f1");

    public static readonly string[] FieldLeadPermissions =
    [
        P.BauaktenRead, P.BauaktenReadUnassigned, P.BauaktenCreate, P.BauaktenEdit, P.ContactsRead, P.FilesUpload, P.DocumentsRead, P.NotesWrite,
        P.DiaryWrite, P.InspectionsWrite, P.WorkRead, P.WorkEdit, P.PlanningRead, P.CalendarRead, P.AbsenceRequest, P.DevicesSelfEnroll, P.ChatUse,
        P.FuelRecord, P.TimesheetsOwn, P.MaterialsRequest,
    ];
}

/// <summary>Legt die Testrollen bei jedem <c>migrate</c> der Testinstanz an.</summary>
internal sealed class TestRoleSeed(EstrichOneDbContext db) : IDataInitializer
{
    public int Order => 11;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (!await db.Set<Role>().AnyAsync(r => r.Id == TestRoles.FieldLeadId, cancellationToken))
        {
            db.Add(Role.Create(TestRoles.FieldLeadId, "Kolonne (Test)", "Frühere Rolle Baustelle für Tests", isSystem: false, TestRoles.FieldLeadPermissions));
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
