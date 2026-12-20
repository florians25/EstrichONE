using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Standardarbeitsplan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "standard_plan_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    area_id = table.Column<Guid>(type: "uuid", nullable: false),
                    weekdays = table.Column<int>(type: "integer", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: true),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_standard_plan_rules", x => x.id);
                    table.CheckConstraint("ck_standard_plan_rules_end", "end_time IS NULL OR start_time IS NOT NULL");
                    table.CheckConstraint("ck_standard_plan_rules_weekdays", "weekdays BETWEEN 1 AND 127");
                    table.ForeignKey(
                        name: "fk_standard_plan_rules_internal_areas_area_id",
                        column: x => x.area_id,
                        principalTable: "internal_areas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "standard_plan_skips",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_standard_plan_skips", x => x.id);
                    table.ForeignKey(
                        name: "fk_standard_plan_skips_standard_plan_rules_rule_id",
                        column: x => x.rule_id,
                        principalTable: "standard_plan_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_standard_plan_rules_area_id",
                table: "standard_plan_rules",
                column: "area_id");

            migrationBuilder.CreateIndex(
                name: "ix_standard_plan_rules_user_id",
                table: "standard_plan_rules",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_standard_plan_skips_rule_id_day",
                table: "standard_plan_skips",
                columns: new[] { "rule_id", "day" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "standard_plan_skips");

            migrationBuilder.DropTable(
                name: "standard_plan_rules");
        }
    }
}
