using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Personen sind nicht mehr fest einer Kolonne zugeordnet: Jeder Einsatz trägt seine vollständige Tagesbesetzung in <c>user_ids</c>.
    /// Bisher ergab sich die Besetzung aus der Kolonne (Vorbesetzung des Tages oder Stammbesetzung) ohne Ausnahmen plus Zusatzpersonen.
    /// Diese Besetzung wird für alle Einsätze mit Kolonne festgeschrieben, damit nichts verloren geht; die Ausnahmen werden geleert.
    /// Die Mitglieder der Kolonnen bleiben als Stammbesetzung (Vorschlag) erhalten. Keine Schemaänderung, ältere Clients lesen weiter.
    /// </summary>
    public partial class TagesbesetzungImEinsatz : Migration
    {
        /// <summary>Besetzung festschreiben (auch in Tests geprüft).</summary>
        public const string MaterializeSql = """
                UPDATE assignments AS a
                SET user_ids = ARRAY(
                        SELECT p FROM unnest(
                            COALESCE((SELECT d.member_user_ids FROM crew_days AS d WHERE d.crew_id = a.crew_id AND d.day = a.day),
                                     c.member_user_ids, '{}'::uuid[])) AS p
                        WHERE NOT (p = ANY (COALESCE(a.excluded_user_ids, '{}'::uuid[])))
                        UNION
                        SELECT unnest(COALESCE(a.user_ids, '{}'::uuid[]))),
                    excluded_user_ids = '{}'::uuid[]
                FROM crews AS c
                WHERE a.crew_id = c.id;
                """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(MaterializeSql);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Datenmigration: Die festgeschriebene Besetzung bleibt gültig (ältere Versionen lesen sie als Zusatzpersonen).
        }
    }
}
