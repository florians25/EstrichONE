using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Entscheidung des Betriebs: Bauarbeiter dürfen den Chat nutzen. Die Standardrolle „Baustelle“ erhält „Chat nutzen“
    /// (<c>chat.use</c>) zurück; alle anderen Rechte der Rolle bleiben, wie sie sind. Mehrfach ausführbar.
    /// </summary>
    public partial class BaustelleChat : Migration
    {
        private const string SiteWorker = "'01a00000-0000-7000-8000-000000000003'";

        /// <summary>SQL der Umstellung (auch für den Test der Migration).</summary>
        public const string UpSql = $"""
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.id, 'chat.use' FROM roles r WHERE r.id = {SiteWorker}
            ON CONFLICT DO NOTHING;
            UPDATE roles SET description = 'Bauarbeiter: nur eingeplante Bauakten lesen (Baustelleninfos, Fotos, eigene Einsätze), Tagesberichte schreiben, Material anfordern und den Chat nutzen.'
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
            migrationBuilder.Sql($"DELETE FROM role_permissions WHERE role_id = {SiteWorker} AND permission = 'chat.use';");
        }
    }
}
