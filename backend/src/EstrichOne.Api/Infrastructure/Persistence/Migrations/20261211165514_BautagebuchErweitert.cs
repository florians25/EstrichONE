using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BautagebuchErweitert : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "concerns",
                table: "diary_entries",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "deliveries",
                table: "diary_entries",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<List<string>>(
                name: "equipment",
                table: "diary_entries",
                type: "text[]",
                nullable: false,
                defaultValueSql: "ARRAY[]::text[]");

            migrationBuilder.AddColumn<bool>(
                name: "hindrance_notice",
                table: "diary_entries",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "hindrances",
                table: "diary_entries",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "incidents",
                table: "diary_entries",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "instructions",
                table: "diary_entries",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "precipitation",
                table: "diary_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "signature_png",
                table: "diary_entries",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "signed_at",
                table: "diary_entries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "signed_by_name",
                table: "diary_entries",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "staff",
                table: "diary_entries",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<int>(
                name: "temperature_noon_celsius",
                table: "diary_entries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "values",
                table: "diary_entries",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "visitors",
                table: "diary_entries",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "wind",
                table: "diary_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "work",
                table: "diary_entries",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "concerns",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "deliveries",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "equipment",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "hindrance_notice",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "hindrances",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "incidents",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "instructions",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "precipitation",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "signature_png",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "signed_at",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "signed_by_name",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "staff",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "temperature_noon_celsius",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "values",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "visitors",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "wind",
                table: "diary_entries");

            migrationBuilder.DropColumn(
                name: "work",
                table: "diary_entries");
        }
    }
}
