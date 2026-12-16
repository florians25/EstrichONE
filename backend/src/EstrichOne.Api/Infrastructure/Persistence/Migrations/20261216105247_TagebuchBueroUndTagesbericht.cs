using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TagebuchBueroUndTagesbericht : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "daily_report",
                table: "form_schemas",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "edited_by_user_id",
                table: "diary_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reviewed_at",
                table: "diary_entries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_by_user_id",
                table: "diary_entries",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "daily_report",
                table: "form_schemas");

            migrationBuilder.DropColumn(
                name: "edited_by_user_id",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "reviewed_at",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "reviewed_by_user_id",
                table: "diary_entries");
        }
    }
}
