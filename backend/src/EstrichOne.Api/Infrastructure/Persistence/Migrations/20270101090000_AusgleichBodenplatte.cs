using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AusgleichBodenplatte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Neues eingebautes Feld „Ausgleich Bodenplatte“ in gespeicherte Formulare „bauakte“ (wiederholbar; Reihenfolgen bleiben).
            // Die Werteliste legt der Start an, die Werte liegen in bauakten.project (jsonb).
            migrationBuilder.Sql(BauakteFormUpgrade.BaseLevelingSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nichts zurückzunehmen: Das Feld bleibt im Formular, seine Werte in bauakten.project.
        }
    }
}
