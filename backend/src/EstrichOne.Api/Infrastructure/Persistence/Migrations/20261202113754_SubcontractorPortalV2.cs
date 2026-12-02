using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubcontractorPortalV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "notify_by_email",
                table: "subcontractors",
                type: "boolean",
                nullable: false,
                defaultValue: true); // bestehende Subunternehmer erhalten E-Mails wie neue

            // Antworten des Büros galten bisher beim Senden als gelesen; ab jetzt zählt das Lesen durch den Subunternehmer.
            migrationBuilder.Sql("UPDATE subcontractor_messages SET read_at = NULL WHERE from_office AND read_at = created_at;");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_notified_at",
                table: "subcontractor_shares",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "portal_password_resets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_portal_password_resets", x => x.id);
                    table.ForeignKey(
                        name: "fk_portal_password_resets_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "subcontractor_visits",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bauakte_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subcontractor_visits", x => new { x.user_id, x.bauakte_id });
                    table.ForeignKey(
                        name: "fk_subcontractor_visits_bauakten_bauakte_id",
                        column: x => x.bauakte_id,
                        principalTable: "bauakten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_subcontractor_visits_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_portal_password_resets_token_hash",
                table: "portal_password_resets",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_portal_password_resets_user_id",
                table: "portal_password_resets",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_visits_bauakte_id",
                table: "subcontractor_visits",
                column: "bauakte_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portal_password_resets");

            migrationBuilder.DropTable(
                name: "subcontractor_visits");

            migrationBuilder.DropColumn(
                name: "notify_by_email",
                table: "subcontractors");

            migrationBuilder.DropColumn(
                name: "last_notified_at",
                table: "subcontractor_shares");
        }
    }
}
