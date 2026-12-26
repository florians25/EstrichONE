using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnfragenKundennachricht : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "customer_message",
                table: "calls",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: true);

            // Nur seit dem Eingang unveränderte Anfragen: In bearbeiteten kann der Text interne Notizen des Büros enthalten.
            migrationBuilder.Sql("UPDATE calls SET customer_message = notes WHERE form_id IS NOT NULL AND version <= 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "customer_message",
                table: "calls");
        }
    }
}
