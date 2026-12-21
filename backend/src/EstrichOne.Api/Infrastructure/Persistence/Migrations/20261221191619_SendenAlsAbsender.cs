using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SendenAlsAbsender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "from_address",
                table: "mail_log",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "from_name",
                table: "mail_log",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "send_as",
                table: "mail_log",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "allow_own_address",
                table: "mail_account",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "default_sender_address",
                table: "mail_account",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sender_name_mode",
                table: "mail_account",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Company");

            migrationBuilder.CreateTable(
                name: "mail_sender_addresses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    address = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    send_as = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    last_test_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_test_ok = table.Column<bool>(type: "boolean", nullable: true),
                    last_test_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mail_sender_addresses", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mail_sender_addresses_address",
                table: "mail_sender_addresses",
                column: "address",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mail_sender_addresses");

            migrationBuilder.DropColumn(
                name: "from_address",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "from_name",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "send_as",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "allow_own_address",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "default_sender_address",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "sender_name_mode",
                table: "mail_account");
        }
    }
}
