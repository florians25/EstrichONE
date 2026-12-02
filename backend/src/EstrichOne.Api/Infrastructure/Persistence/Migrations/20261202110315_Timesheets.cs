using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Timesheets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "timesheet_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_timesheet_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "timesheet_rates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                    hourly_rate = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    supplement = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_timesheet_rates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "timesheet_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    advisor_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    advisor_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    default_break_minutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_timesheet_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "timesheets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    hourly_rate = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    supplement = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    piece_rate = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    daily_hours = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    vacation_entitlement = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    vacation_carry_over = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    vacation_hours = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    unpaid_days = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    holiday_hours = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    sick_pay_hours = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    other_paid_hours = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    bad_weather_hours = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    bad_weather_factor = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    christmas_bonus = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    advance_payment = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    piecework_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    handed_over_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    handed_over_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_to_advisor_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_edited_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_timesheets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "timesheet_days",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break_minutes = table.Column<int>(type: "integer", nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind_fraction = table.Column<decimal>(type: "numeric(3,2)", precision: 3, scale: 2, nullable: false),
                    piece_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    workers = table.Column<int>(type: "integer", nullable: true),
                    area = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    bauakte_id = table.Column<Guid>(type: "uuid", nullable: true),
                    site = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    away = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_timesheet_days", x => x.id);
                    table.ForeignKey(
                        name: "fk_timesheet_days_timesheets_timesheet_id",
                        column: x => x.timesheet_id,
                        principalTable: "timesheets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_timesheet_days_bauakte_id",
                table: "timesheet_days",
                column: "bauakte_id");

            migrationBuilder.CreateIndex(
                name: "ix_timesheet_days_timesheet_id_date",
                table: "timesheet_days",
                columns: new[] { "timesheet_id", "date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_timesheet_events_timesheet_id_at",
                table: "timesheet_events",
                columns: new[] { "timesheet_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_timesheet_rates_employee_id_valid_from",
                table: "timesheet_rates",
                columns: new[] { "employee_id", "valid_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_timesheets_employee_id_year_month",
                table: "timesheets",
                columns: new[] { "employee_id", "year", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_timesheets_year_month_status",
                table: "timesheets",
                columns: new[] { "year", "month", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "timesheet_days");

            migrationBuilder.DropTable(
                name: "timesheet_events");

            migrationBuilder.DropTable(
                name: "timesheet_rates");

            migrationBuilder.DropTable(
                name: "timesheet_settings");

            migrationBuilder.DropTable(
                name: "timesheets");
        }
    }
}
