using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InterneBereiche : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "internal_areas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_internal_areas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "internal_assignments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    area_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    user_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_internal_assignments", x => x.id);
                    table.CheckConstraint("ck_internal_assignments_end", "end_time IS NULL OR start_time IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_internal_assignments_internal_areas_area_id",
                        column: x => x.area_id,
                        principalTable: "internal_areas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_internal_areas_code",
                table: "internal_areas",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_internal_assignments_area_id",
                table: "internal_assignments",
                column: "area_id");

            migrationBuilder.CreateIndex(
                name: "ix_internal_assignments_day",
                table: "internal_assignments",
                column: "day");

            migrationBuilder.CreateIndex(
                name: "ix_internal_assignments_user_ids",
                table: "internal_assignments",
                column: "user_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            // Standardbereich für bestehende und neue Mandanten: „VERW Verwaltung“ (Bürozeit planen). Weitere legt der Kunde selbst an.
            migrationBuilder.Sql(
                "INSERT INTO internal_areas (id, code, name, color, is_active, sort_order, version, created_at, updated_at) "
                + "VALUES ('01a20000-0000-7000-8000-000000000001', 'VERW', 'Verwaltung', '#5C6BC0', TRUE, 0, 1, now(), now()) "
                + "ON CONFLICT DO NOTHING;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "internal_assignments");

            migrationBuilder.DropTable(
                name: "internal_areas");
        }
    }
}
