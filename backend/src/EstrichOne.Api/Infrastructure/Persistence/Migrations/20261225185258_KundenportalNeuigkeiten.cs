using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KundenportalNeuigkeiten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "known_status",
                table: "customer_shares",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "mail_updates",
                table: "customer_shares",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pending_since",
                table: "customer_shares",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pending_status",
                table: "customer_shares",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portal_url",
                table: "customer_shares",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "mail_updates",
                table: "customer_accounts",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "customer_updates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bauakte_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    mailed = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_updates", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_updates_bauakten_bauakte_id",
                        column: x => x.bauakte_id,
                        principalTable: "bauakten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_customer_updates_contacts_contact_id",
                        column: x => x.contact_id,
                        principalTable: "contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_updates_bauakte_id_contact_id_created_at",
                table: "customer_updates",
                columns: new[] { "bauakte_id", "contact_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_updates_contact_id",
                table: "customer_updates",
                column: "contact_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_updates");

            migrationBuilder.DropColumn(
                name: "known_status",
                table: "customer_shares");

            migrationBuilder.DropColumn(
                name: "mail_updates",
                table: "customer_shares");

            migrationBuilder.DropColumn(
                name: "pending_since",
                table: "customer_shares");

            migrationBuilder.DropColumn(
                name: "pending_status",
                table: "customer_shares");

            migrationBuilder.DropColumn(
                name: "portal_url",
                table: "customer_shares");

            migrationBuilder.DropColumn(
                name: "mail_updates",
                table: "customer_accounts");
        }
    }
}
