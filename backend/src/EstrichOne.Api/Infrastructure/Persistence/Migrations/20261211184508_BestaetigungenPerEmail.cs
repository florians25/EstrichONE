using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BestaetigungenPerEmail : Migration
    {
        /// <summary>Das neue Recht <c>confirmations.request</c> erhält, wer alle Bauakten bearbeiten darf (Büro).</summary>
        public const string GrantSql = """
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'confirmations.request' FROM role_permissions r
            WHERE r.permission = 'bauakten.edit_all'
            ON CONFLICT DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "confirmation_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bauakte_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    document_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    document_size = table.Column<long>(type: "bigint", nullable: false),
                    recipient_email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    recipient_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    token_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    require_code = table.Column<bool>(type: "boolean", nullable: false),
                    code_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    code_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    code_attempts = table.Column<int>(type: "integer", nullable: false),
                    codes_sent = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    decision_comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    decision_ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    decision_user_agent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    decision_code_verified = table.Column<bool>(type: "boolean", nullable: false),
                    evidence_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    open_count = table.Column<int>(type: "integer", nullable: false),
                    send_count = table.Column<int>(type: "integer", nullable: false),
                    last_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_confirmation_requests", x => x.id);
                    table.ForeignKey(
                        name: "fk_confirmation_requests_bauakten_bauakte_id",
                        column: x => x.bauakte_id,
                        principalTable: "bauakten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_confirmation_requests_user_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "confirmation_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    require_code = table.Column<bool>(type: "boolean", nullable: false),
                    validity_days = table.Column<int>(type: "integer", nullable: false),
                    attach_document = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_confirmation_settings", x => x.id);
                    table.CheckConstraint("ck_confirmation_settings_singleton", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "confirmation_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    detail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_confirmation_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_confirmation_events_confirmation_request_request_id",
                        column: x => x.request_id,
                        principalTable: "confirmation_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_confirmation_events_at",
                table: "confirmation_events",
                column: "at");

            migrationBuilder.CreateIndex(
                name: "ix_confirmation_events_request_id_at",
                table: "confirmation_events",
                columns: new[] { "request_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_confirmation_requests_bauakte_id_requested_at",
                table: "confirmation_requests",
                columns: new[] { "bauakte_id", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_confirmation_requests_file_id",
                table: "confirmation_requests",
                column: "file_id");

            migrationBuilder.CreateIndex(
                name: "ix_confirmation_requests_requested_by_user_id",
                table: "confirmation_requests",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_confirmation_requests_status_expires_at",
                table: "confirmation_requests",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_confirmation_requests_token_hash",
                table: "confirmation_requests",
                column: "token_hash",
                unique: true);

            migrationBuilder.Sql(GrantSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission = 'confirmations.request';");
            migrationBuilder.DropTable(
                name: "confirmation_events");

            migrationBuilder.DropTable(
                name: "confirmation_settings");

            migrationBuilder.DropTable(
                name: "confirmation_requests");
        }
    }
}
