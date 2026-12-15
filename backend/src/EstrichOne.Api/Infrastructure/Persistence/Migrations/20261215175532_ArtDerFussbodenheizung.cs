using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ArtDerFussbodenheizung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // „Art der Fußbodenheizung“ direkt unter „Fußbodenheizung“ und nur bei „ja“ (gespeicherte Formulare „bauakte“ und
            // „erstbegehung“; wiederholbar, eigene Beschriftungen bleiben). Die Werte liegen unverändert in bauakten.project (jsonb).
            migrationBuilder.Sql(HeatingTypeFormUpgrade.Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nichts zurückzunehmen: Das Feld bleibt im Formular, sein Wert in bauakten.project.
        }
    }
}
