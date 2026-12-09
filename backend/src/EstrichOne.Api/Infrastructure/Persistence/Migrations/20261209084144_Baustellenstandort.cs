using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Baustellenstandort : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "geocode_attempts",
                table: "bauakten",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "geocode_retry_at",
                table: "bauakten",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "geocode_state",
                table: "bauakten",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "location_source",
                table: "bauakten",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.CreateTable(
                name: "geocode_cache",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(700)", maxLength: 700, nullable: false),
                    found = table.Column<bool>(type: "boolean", nullable: false),
                    latitude = table.Column<double>(type: "double precision", nullable: true),
                    longitude = table.Column<double>(type: "double precision", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_geocode_cache", x => x.key);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bauakten_geocode_state_geocode_retry_at",
                table: "bauakten",
                columns: new[] { "geocode_state", "geocode_retry_at" },
                filter: "geocode_state IN ('Pending', 'Failed', 'Disabled')");

            migrationBuilder.CreateIndex(
                name: "ix_geocode_cache_created_at",
                table: "geocode_cache",
                column: "created_at");

            // Bestand: Vorhandene Standorte wurden bisher von Hand gesetzt und bleiben unverändert. Bauakten mit Adresse ohne
            // Standort merkt der einmalige Nachlauf vor; der Hintergrundauftrag arbeitet sie ab (Ratenbegrenzung des Dienstes).
            // Version und Änderungsfeed ziehen mit, damit die Apps die Herkunft des Standorts kennen.
            migrationBuilder.Sql(EstrichOne.Api.Modules.Bauakten.BauakteLocationBackfill.Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "geocode_cache");

            migrationBuilder.DropIndex(
                name: "ix_bauakten_geocode_state_geocode_retry_at",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "geocode_attempts",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "geocode_retry_at",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "geocode_state",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "location_source",
                table: "bauakten");
        }
    }
}
