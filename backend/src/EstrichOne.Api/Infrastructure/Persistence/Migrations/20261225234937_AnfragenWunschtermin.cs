using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnfragenWunschtermin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Das unveränderte Vorlagenfeld „Gewünschter Zeitraum“ (Freitext) wird zum Wunschtermin mit Datumsauswahl; angepasste Felder bleiben.
            migrationBuilder.Sql("""
                UPDATE inquiry_forms f SET fields = (
                    SELECT jsonb_agg(CASE WHEN e.item->>'key' = 'period' AND e.item->>'kind' = 'text' AND e.item->>'label' = 'Gewünschter Zeitraum'
                        THEN jsonb_build_object('key', 'desiredStart', 'label', 'Wunschtermin', 'kind', 'date', 'required', false, 'help', NULL, 'options', NULL, 'half', true, 'placeholder', NULL)
                        ELSE e.item END ORDER BY e.n)
                    FROM jsonb_array_elements(f.fields) WITH ORDINALITY AS e(item, n))
                WHERE f.fields @> '[{"key": "period", "kind": "text", "label": "Gewünschter Zeitraum"}]' AND NOT f.fields @> '[{"key": "desiredStart"}]';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
