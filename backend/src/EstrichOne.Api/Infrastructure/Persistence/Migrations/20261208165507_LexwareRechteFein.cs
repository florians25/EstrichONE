using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Feinere Rechte für Lexware Office. Bestehende Rollen behalten ihr bisheriges Verhalten: Wer Belege sehen durfte, darf sie
    /// weiter als PDF öffnen (<c>lexware.open</c>); wer zuordnen und Kunden bearbeiten durfte, darf weiter Kunden aus Lexware
    /// übernehmen (<c>lexware.contacts</c>); wer Integrationen einrichten durfte, darf weiter Lexware Office einrichten
    /// (<c>lexware.settings</c>). Ausnahme: Reine Baustellenrollen (die Standardrolle „Baustelle“ sowie eigene Rollen mit
    /// Rechten für die Baustelle und ohne Büro- oder Verwaltungsrechte) verlieren alle Rechte, die Belege und Beträge aus
    /// Lexware Office zeigen. Die Administratorrolle bleibt unberührt (sie erhält beim Start ohnehin alle Rechte).
    /// </summary>
    public partial class LexwareRechteFein : Migration
    {
        /// <summary>Rechte mit Belegen und Beträgen aus Lexware Office (wie <c>Permissions.LexwareData</c>).</summary>
        private const string LexwareData = "'invoices.read', 'invoices.assign', 'lexware.open', 'lexware.contacts', 'lexware.settings', 'quotations.read', 'quotations.prepare', 'quotations.finalize', 'orderconfirmations.read', 'orderconfirmations.edit', 'orderconfirmations.finalize', 'salesinvoices.read', 'salesinvoices.edit', 'salesinvoices.finalize', 'creditnotes.read', 'creditnotes.edit', 'creditnotes.finalize', 'purchases.read', 'purchases.edit'";

        /// <summary>Büro- und Verwaltungsrechte: Wer eines davon hat, gilt nicht als reine Baustellenrolle.</summary>
        private const string OfficeRights = "'bauakten.edit_all', 'bauakten.delete', 'contacts.edit', 'contacts.delete', 'planning.manage', 'hr.manage', 'timesheets.edit', 'timesheets.release', 'materials.manage', 'fuel.manage', 'absence.approve', 'users.manage', 'roles.manage', 'settings.manage', 'settings.integrations', 'purchases.edit', 'salesinvoices.edit', 'quotations.prepare', 'orderconfirmations.edit', 'creditnotes.edit'";

        /// <summary>Rechte für die Baustelle.</summary>
        private const string FieldRights = "'diary.write', 'timesheets.own', 'timesheets.piecework', 'fuel.record', 'inspections.write', 'notes.write', 'files.upload', 'materials.request'";

        /// <summary>SQL der Umstellung (auch für den Test der Migration); mehrfach ausführbar.</summary>
        public const string UpSql = $"""
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'lexware.open' FROM role_permissions r WHERE r.permission = 'invoices.read'
            ON CONFLICT DO NOTHING;
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'lexware.contacts' FROM role_permissions r
            WHERE r.permission = 'invoices.assign'
              AND EXISTS (SELECT 1 FROM role_permissions e WHERE e.role_id = r.role_id AND e.permission = 'contacts.edit')
            ON CONFLICT DO NOTHING;
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'lexware.settings' FROM role_permissions r WHERE r.permission = 'settings.integrations'
            ON CONFLICT DO NOTHING;
            DELETE FROM role_permissions p
            WHERE p.permission IN ({LexwareData})
              AND p.role_id <> '01a00000-0000-7000-8000-000000000001'
              AND (p.role_id = '01a00000-0000-7000-8000-000000000003'
                   OR (EXISTS (SELECT 1 FROM role_permissions f WHERE f.role_id = p.role_id AND f.permission IN ({FieldRights}))
                       AND NOT EXISTS (SELECT 1 FROM role_permissions o WHERE o.role_id = p.role_id AND o.permission IN ({OfficeRights}))));
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(UpSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Die neuen Rechte entfallen; entzogene Rechte von Baustellenrollen werden nicht wiederhergestellt.
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission IN ('lexware.open', 'lexware.contacts', 'lexware.settings');");
        }
    }
}
