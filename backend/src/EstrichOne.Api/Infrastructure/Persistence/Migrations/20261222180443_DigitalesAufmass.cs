using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DigitalesAufmass : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "measurement_sheets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bauakte_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    measured_on = table.Column<DateOnly>(type: "date", nullable: false),
                    basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    rules = table.Column<string>(type: "jsonb", nullable: false),
                    areas = table.Column<string>(type: "jsonb", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    finalized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finalized_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_measurement_sheets", x => x.id);
                    table.ForeignKey(
                        name: "fk_measurement_sheets_bauakten_bauakte_id",
                        column: x => x.bauakte_id,
                        principalTable: "bauakten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "norm_editions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    standard = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    edition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    opening_limit = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: true),
                    interruption_limit = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: true),
                    built_in = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_norm_editions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_measurement_sheets_bauakte_id_number",
                table: "measurement_sheets",
                columns: new[] { "bauakte_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_norm_editions_standard_edition_status",
                table: "norm_editions",
                columns: new[] { "standard", "edition", "status" },
                unique: true);

            // Aufmaß für alle Rollen, die Bauakten ansehen und bearbeiten dürfen; Bauarbeiter erhalten es bewusst nicht.
            migrationBuilder.Sql("""
                INSERT INTO role_permissions (role_id, permission)
                SELECT r.role_id, p.permission
                FROM role_permissions r CROSS JOIN (VALUES ('measurements.read'), ('measurements.edit')) AS p(permission)
                WHERE r.permission = 'bauakten.edit_all'
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "measurement_sheets");

            migrationBuilder.DropTable(
                name: "norm_editions");
        }
    }
}
