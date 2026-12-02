using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TimesheetSickCertified : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "from_absence",
                table: "timesheet_days",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.InsertData(
                table: "absence_types",
                columns: new[] { "id", "code", "color", "counts_as_vacation", "is_active", "is_paid", "is_system", "key", "kind", "name", "requestable", "requires_approval", "sort_order" },
                values: new object[] { new Guid("01a10000-0000-7000-8000-00000000000b"), "AU", "#C62828", false, true, true, true, "sick_certificate", "Sick", "Krank mit AU", false, false, 25 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "absence_types",
                keyColumn: "id",
                keyValue: new Guid("01a10000-0000-7000-8000-00000000000b"));

            migrationBuilder.DropColumn(
                name: "from_absence",
                table: "timesheet_days");
        }
    }
}
