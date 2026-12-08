using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BaustellenbedingungenFelder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Wunschtermin und Baustellenbedingungen als eingebaute Felder in gespeicherte Formulare „bauakte“ übernehmen
            // (wiederholbar; vorhandene Felder und Reihenfolgen bleiben). Die Werte liegen in bauakten.project (jsonb).
            migrationBuilder.Sql(BauakteFormUpgrade.Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nichts zurückzunehmen: Die Felder bleiben im Formular, ihre Werte in bauakten.project.
        }
    }
}
