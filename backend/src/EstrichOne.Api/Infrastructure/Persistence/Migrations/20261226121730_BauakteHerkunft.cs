using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BauakteHerkunft : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "origin_note",
                table: "bauakten",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            // Bereits umgewandelte Anfragen nachtragen; Version und Änderungsfeed ziehen mit, damit die Apps den Hinweis abholen.
            migrationBuilder.Sql("""
                UPDATE bauakten b
                SET origin_note = 'Diese Bauakte wurde aus ' || CASE WHEN c.number IS NULL THEN 'einer Anfrage' ELSE 'der Anfrage ' || c.number END
                        || ' vom ' || to_char(c.called_at AT TIME ZONE 'Europe/Berlin', 'DD.MM.YYYY') || ' übernommen.',
                    version = b.version + 1,
                    updated_at = now()
                FROM calls c
                WHERE c.converted_bauakte_id = b.id AND b.origin_note IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "origin_note",
                table: "bauakten");
        }
    }
}
