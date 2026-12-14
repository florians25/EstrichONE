using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LexwareNaechtlicherKundenabgleich : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "conflict_rule",
                table: "lexware_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Lexware");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_nightly_at",
                table: "lexware_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_nightly_error",
                table: "lexware_settings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_nightly_result",
                table: "lexware_settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "nightly_at",
                table: "lexware_settings",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(2, 30, 0));

            migrationBuilder.AddColumn<bool>(
                name: "nightly_reconcile",
                table: "lexware_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "conflict_rule",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_nightly_at",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_nightly_error",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_nightly_result",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "nightly_at",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "nightly_reconcile",
                table: "lexware_settings");
        }
    }
}
