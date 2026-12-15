using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Neues Recht „Abwesenheitsgründe sehen“ (<c>absence.reasons</c>): Art und Bemerkung fremder Abwesenheiten sehen nur noch Berechtigte.
    /// Bestehende Rollen mit „Personal verwalten“ (Personalverantwortliche) erhalten es, die Administratorrolle erhält es beim Start ohnehin.
    /// Alle anderen Rollen sehen fremde Abwesenheiten künftig nur als „Abwesend“; das Recht lässt sich im Rollen-Editor vergeben.
    /// </summary>
    public partial class AbwesenheitsgruendeRecht : Migration
    {
        /// <summary>SQL der Umstellung (auch für den Test der Migration); mehrfach ausführbar.</summary>
        public const string UpSql = """
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'absence.reasons' FROM role_permissions r WHERE r.permission = 'hr.manage'
            ON CONFLICT DO NOTHING;
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.id, 'absence.reasons' FROM roles r WHERE r.id = '01a00000-0000-7000-8000-000000000001'
            ON CONFLICT DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(UpSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission = 'absence.reasons';");
        }
    }
}
