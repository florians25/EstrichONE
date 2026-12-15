using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TerminAnhaengeUndSichtbarkeit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<Guid>>(
                name: "attachment_file_ids",
                table: "calendar_events",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<string>(
                name: "description_html",
                table: "calendar_events",
                type: "character varying(8000)",
                maxLength: 8000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "show_as",
                table: "calendar_events",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Busy");

            migrationBuilder.AddColumn<string>(
                name: "visibility",
                table: "calendar_events",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Default");

            migrationBuilder.CreateIndex(
                name: "ix_calendar_events_attachment_file_ids",
                table: "calendar_events",
                column: "attachment_file_ids")
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_calendar_events_attachment_file_ids",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "attachment_file_ids",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "description_html",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "show_as",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "visibility",
                table: "calendar_events");
        }
    }
}
