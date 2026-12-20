using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Rechte für Bauarbeiter. „Bauakten sehen“ zeigt künftig nur zugeteilte Bauakten; neu sind „Alle Bauakten sehen“
    /// (<c>bauakten.read_unassigned</c>), „Dokumente sehen“ (<c>documents.read</c>) und „Eigene Einsätze sehen“ (<c>planning.own</c>).
    /// Alle bestehenden Rollen mit Leserecht behalten ihr bisheriges Verhalten (sie erhalten die beiden neuen Leserechte). Ausnahme ist die
    /// Standardrolle „Baustelle“: Sie erhält die strenge Vorgabe (nur zugeteilte Bauakten lesen, Bautagebuch mit Fotos und Videos,
    /// Materialanforderung, eigene Einsätze, eigenes Gerät einrichten). Die Administratorrolle erhält beim Start ohnehin alle Rechte.
    /// </summary>
    public partial class BaustellenRechte : Migration
    {
        private const string SiteWorker = "'01a00000-0000-7000-8000-000000000003'";

        /// <summary>SQL der Umstellung (auch für den Test der Migration); mehrfach ausführbar.</summary>
        public const string UpSql = $"""
            INSERT INTO role_permissions (role_id, permission)
            SELECT DISTINCT r.role_id, 'bauakten.read_unassigned' FROM role_permissions r
            WHERE r.permission IN ('bauakten.read', 'bauakten.read_all') AND r.role_id <> {SiteWorker}
            ON CONFLICT DO NOTHING;
            INSERT INTO role_permissions (role_id, permission)
            SELECT DISTINCT r.role_id, 'documents.read' FROM role_permissions r
            WHERE r.permission IN ('bauakten.read', 'bauakten.read_all') AND r.role_id <> {SiteWorker}
            ON CONFLICT DO NOTHING;
            DELETE FROM role_permissions WHERE role_id = {SiteWorker};
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.id, p.permission FROM roles r
            CROSS JOIN (VALUES ('bauakten.read'), ('diary.write'), ('files.upload'), ('materials.request'), ('planning.own'), ('devices.self_enroll')) AS p(permission)
            WHERE r.id = {SiteWorker}
            ON CONFLICT DO NOTHING;
            UPDATE roles SET description = 'Bauarbeiter: nur eingeplante Bauakten lesen (Baustelleninfos, Fotos, eigene Einsätze), Tagesberichte schreiben und Material anfordern.'
            WHERE id = {SiteWorker};
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(UpSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Die neuen Rechte entfallen; die frühere Ausstattung der Rolle „Baustelle“ wird nicht wiederhergestellt.
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission IN ('bauakten.read_unassigned', 'documents.read', 'planning.own');");
        }
    }
}
