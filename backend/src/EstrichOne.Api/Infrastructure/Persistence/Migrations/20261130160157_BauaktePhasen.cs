using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BauaktePhasen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "auto_phase_rules",
                table: "bauakten",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phase",
                table: "bauakten",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Planned");

            // Bestandsdaten: Phase aus dem bisherigen Status; das Merkmal „Zur Abschlussprüfung“ wird zur Phase.
            // Nur Zeilen mit anderer Phase als der Vorgabe „Geplant“ ändern (jede Änderung landet im Änderungsfeed der Apps).
            migrationBuilder.Sql("""
                UPDATE bauakten SET phase = CASE
                    WHEN status IN ('Completed', 'Cancelled') THEN status
                    WHEN review_requested_at IS NOT NULL THEN 'Review'
                    ELSE status END,
                  status = CASE WHEN status NOT IN ('Completed', 'Cancelled') AND review_requested_at IS NOT NULL THEN 'InProgress' ELSE status END
                WHERE status <> 'Planned' OR review_requested_at IS NOT NULL;
                """);

            // Automatische Statuswechsel: Wer die Lexware-Regeln bisher bewusst ausgeschaltet hatte, behält das; „Geplant →
            // In Ausführung“ übernimmt die frühere Auswahl.
            migrationBuilder.Sql("""
                UPDATE system_settings s SET data = jsonb_set(COALESCE(s.data, '{}'::jsonb), '{bauakte}',
                    COALESCE(s.data -> 'bauakte', '{}'::jsonb) || jsonb_build_object('autoPhase', jsonb_build_object(
                        'started', COALESCE(s.data -> 'bauakte' ->> 'autoStart', 'both') IN ('both', 'firstAssignmentDay'),
                        'siteActivity', COALESCE(s.data -> 'bauakte' ->> 'autoStart', 'both') = 'firstSiteActivity',
                        'ordered', COALESCE((SELECT l.status_on_quotation_accepted OR COALESCE((s.data -> 'modules' ->> 'lexwareStatus')::boolean, false) = false
                            FROM lexware_settings l LIMIT 1), true),
                        'paid', COALESCE((SELECT l.status_on_invoices_paid OR COALESCE((s.data -> 'modules' ->> 'lexwareStatus')::boolean, false) = false
                            FROM lexware_settings l LIMIT 1), true))))
                WHERE s.data -> 'bauakte' -> 'autoPhase' IS NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_bauakten_phase",
                table: "bauakten",
                column: "phase");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE bauakten SET review_requested_at = COALESCE(review_requested_at, now()) WHERE phase = 'Review';");

            migrationBuilder.DropIndex(
                name: "ix_bauakten_phase",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "auto_phase_rules",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "phase",
                table: "bauakten");
        }
    }
}
