using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Projektart : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Neues eingebautes Feld „Projektart“ in gespeicherte Formulare „bauakte“ (wiederholbar; Reihenfolgen bleiben).
            // Die Werteliste legt der Start an, die Werte liegen in bauakten.project (jsonb).
            migrationBuilder.Sql(BauakteFormUpgrade.ProjectTypeSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nichts zurückzunehmen: Das Feld bleibt im Formular, seine Werte in bauakten.project.
        }
    }
}
