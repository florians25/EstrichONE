using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LexwareCustomerSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "contacts_mirror_stamp",
                table: "lexware_settings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "contacts_mirrored_at",
                table: "lexware_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "customer_sync",
                table: "lexware_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Immediate");

            migrationBuilder.AddColumn<bool>(
                name: "import_new_contacts",
                table: "lexware_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_customer_sync_at",
                table: "lexware_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_customer_sync_error",
                table: "lexware_settings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_customer_sync_result",
                table: "lexware_settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lexware_contact_mirror",
                columns: table => new
                {
                    lexware_contact_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    data = table.Column<string>(type: "text", nullable: false),
                    synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lexware_contact_mirror", x => x.lexware_contact_id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lexware_contact_mirror");

            migrationBuilder.DropColumn(
                name: "contacts_mirror_stamp",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "contacts_mirrored_at",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "customer_sync",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "import_new_contacts",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_customer_sync_at",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_customer_sync_error",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_customer_sync_result",
                table: "lexware_settings");
        }
    }
}
