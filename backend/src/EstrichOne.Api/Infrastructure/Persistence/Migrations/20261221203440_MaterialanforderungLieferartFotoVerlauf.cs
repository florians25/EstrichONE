using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MaterialanforderungLieferartFotoVerlauf : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "delivery_mode",
                table: "material_request_lines",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Site");

            migrationBuilder.AddColumn<string>(
                name: "history",
                table: "material_request_lines",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<Guid>(
                name: "photo_file_id",
                table: "material_request_lines",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "delivery_mode",
                table: "material_request_lines");

            migrationBuilder.DropColumn(
                name: "history",
                table: "material_request_lines");

            migrationBuilder.DropColumn(
                name: "photo_file_id",
                table: "material_request_lines");
        }
    }
}
