using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Kalender : Migration
    {
        public const string UpSql = """
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'calendar.read' FROM role_permissions r WHERE r.permission = 'planning.read'
            ON CONFLICT DO NOTHING;
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'calendar.edit' FROM role_permissions r WHERE r.permission = 'planning.manage'
            ON CONFLICT DO NOTHING;
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'calendar.admin' FROM role_permissions r WHERE r.permission = 'planning.manage'
            ON CONFLICT DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "crew_id",
                table: "calendars",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "resource_id",
                table: "calendars",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "restricted",
                table: "calendars",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<string>>(
                name: "external_attendees",
                table: "calendar_events",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "google_etag",
                table: "calendar_events",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "google_event_id",
                table: "calendar_events",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "google_synced_version",
                table: "calendar_events",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "i_cal_uid",
                table: "calendar_events",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<List<int>>(
                name: "reminder_minutes",
                table: "calendar_events",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<Guid>(
                name: "updated_by_user_id",
                table: "calendar_events",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "calendar_event_responses",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    comment = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendar_event_responses", x => new { x.event_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_calendar_event_responses_calendar_events_event_id",
                        column: x => x.event_id,
                        principalTable: "calendar_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_calendar_event_responses_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "calendar_feeds",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    calendar_id = table.Column<Guid>(type: "uuid", nullable: true),
                    layer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_access_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendar_feeds", x => x.id);
                    table.ForeignKey(
                        name: "fk_calendar_feeds_calendars_calendar_id",
                        column: x => x.calendar_id,
                        principalTable: "calendars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_calendar_feeds_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "calendar_reminders_sent",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurrence_start = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendar_reminders_sent", x => new { x.event_id, x.occurrence_start, x.minutes });
                    table.ForeignKey(
                        name: "fk_calendar_reminders_sent_calendar_events_event_id",
                        column: x => x.event_id,
                        principalTable: "calendar_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "calendar_shares",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    principal_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    principal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    access = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendar_shares", x => x.id);
                    table.ForeignKey(
                        name: "fk_calendar_shares_calendars_calendar_id",
                        column: x => x.calendar_id,
                        principalTable: "calendars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "calendar_user_settings",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    hidden = table.Column<bool>(type: "boolean", nullable: false),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    filter = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calendar_user_settings", x => new { x.user_id, x.key });
                    table.ForeignKey(
                        name: "fk_calendar_user_settings_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "google_calendar_connections",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    protected_refresh_token = table.Column<string>(type: "text", nullable: false),
                    connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_sync_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_google_calendar_connections", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_google_calendar_connections_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "google_calendar_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    client_id = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    protected_client_secret = table.Column<string>(type: "text", nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_google_calendar_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "google_calendar_links",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    google_calendar_id = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    target_calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    sync_token = table.Column<string>(type: "text", nullable: true),
                    last_sync_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    imported = table.Column<int>(type: "integer", nullable: false),
                    exported = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_google_calendar_links", x => x.id);
                    table.ForeignKey(
                        name: "fk_google_calendar_links_calendars_target_calendar_id",
                        column: x => x.target_calendar_id,
                        principalTable: "calendars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_google_calendar_links_google_calendar_connections_user_id",
                        column: x => x.user_id,
                        principalTable: "google_calendar_connections",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "google_calendar_deletions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    google_event_id = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_google_calendar_deletions", x => x.id);
                    table.ForeignKey(
                        name: "fk_google_calendar_deletions_google_calendar_link_link_id",
                        column: x => x.link_id,
                        principalTable: "google_calendar_links",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_calendars_crew_id",
                table: "calendars",
                column: "crew_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendars_resource_id",
                table: "calendars",
                column: "resource_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendar_events_calendar_id_i_cal_uid",
                table: "calendar_events",
                columns: new[] { "calendar_id", "i_cal_uid" });

            migrationBuilder.CreateIndex(
                name: "ix_calendar_events_google_event_id",
                table: "calendar_events",
                column: "google_event_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendar_event_responses_user_id",
                table: "calendar_event_responses",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendar_feeds_calendar_id",
                table: "calendar_feeds",
                column: "calendar_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendar_feeds_token_hash",
                table: "calendar_feeds",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_calendar_feeds_user_id",
                table: "calendar_feeds",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_calendar_reminders_sent_sent_at",
                table: "calendar_reminders_sent",
                column: "sent_at");

            migrationBuilder.CreateIndex(
                name: "ix_calendar_shares_calendar_id_principal_type_principal_id",
                table: "calendar_shares",
                columns: new[] { "calendar_id", "principal_type", "principal_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_calendar_shares_principal_id",
                table: "calendar_shares",
                column: "principal_id");

            migrationBuilder.CreateIndex(
                name: "ix_google_calendar_deletions_link_id",
                table: "google_calendar_deletions",
                column: "link_id");

            migrationBuilder.CreateIndex(
                name: "ix_google_calendar_links_target_calendar_id",
                table: "google_calendar_links",
                column: "target_calendar_id");

            migrationBuilder.CreateIndex(
                name: "ix_google_calendar_links_user_id_google_calendar_id",
                table: "google_calendar_links",
                columns: new[] { "user_id", "google_calendar_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_calendars_crew_crew_id",
                table: "calendars",
                column: "crew_id",
                principalTable: "crews",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_calendars_resource_resource_id",
                table: "calendars",
                column: "resource_id",
                principalTable: "resources",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // Bestehende Rollen behalten ihren Zugriff: wer die Planung sehen durfte, nutzt den Kalender; wer sie
            // bearbeiten durfte, bearbeitet und verwaltet gemeinsame Kalender.
            migrationBuilder.Sql(UpSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission IN ('calendar.read', 'calendar.edit', 'calendar.admin');");
            migrationBuilder.DropForeignKey(
                name: "fk_calendars_crew_crew_id",
                table: "calendars");

            migrationBuilder.DropForeignKey(
                name: "fk_calendars_resource_resource_id",
                table: "calendars");

            migrationBuilder.DropTable(
                name: "calendar_event_responses");

            migrationBuilder.DropTable(
                name: "calendar_feeds");

            migrationBuilder.DropTable(
                name: "calendar_reminders_sent");

            migrationBuilder.DropTable(
                name: "calendar_shares");

            migrationBuilder.DropTable(
                name: "calendar_user_settings");

            migrationBuilder.DropTable(
                name: "google_calendar_deletions");

            migrationBuilder.DropTable(
                name: "google_calendar_settings");

            migrationBuilder.DropTable(
                name: "google_calendar_links");

            migrationBuilder.DropTable(
                name: "google_calendar_connections");

            migrationBuilder.DropIndex(
                name: "ix_calendars_crew_id",
                table: "calendars");

            migrationBuilder.DropIndex(
                name: "ix_calendars_resource_id",
                table: "calendars");

            migrationBuilder.DropIndex(
                name: "ix_calendar_events_calendar_id_i_cal_uid",
                table: "calendar_events");

            migrationBuilder.DropIndex(
                name: "ix_calendar_events_google_event_id",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "crew_id",
                table: "calendars");

            migrationBuilder.DropColumn(
                name: "resource_id",
                table: "calendars");

            migrationBuilder.DropColumn(
                name: "restricted",
                table: "calendars");

            migrationBuilder.DropColumn(
                name: "external_attendees",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "google_etag",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "google_event_id",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "google_synced_version",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "i_cal_uid",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "reminder_minutes",
                table: "calendar_events");

            migrationBuilder.DropColumn(
                name: "updated_by_user_id",
                table: "calendar_events");
        }
    }
}
