using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InquiryForms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "answers",
                table: "calls",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "awaiting_reply",
                table: "calls",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "form_id",
                table: "calls",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status_token_hash",
                table: "calls",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status_token_protected",
                table: "calls",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "inquiry_entries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    inquiry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inquiry_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_inquiry_entries_calls_inquiry_id",
                        column: x => x.inquiry_id,
                        principalTable: "calls",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_inquiry_entries_user_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "inquiry_files",
                columns: table => new
                {
                    inquiry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inquiry_files", x => new { x.inquiry_id, x.file_id });
                    table.ForeignKey(
                        name: "fk_inquiry_files_calls_inquiry_id",
                        column: x => x.inquiry_id,
                        principalTable: "calls",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "inquiry_forms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    intro = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    submit_text = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    thanks_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    consent_text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    privacy_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    show_logo = table.Column<bool>(type: "boolean", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    fields = table.Column<string>(type: "jsonb", nullable: false),
                    sites = table.Column<string>(type: "jsonb", nullable: false),
                    notify_emails = table.Column<string>(type: "jsonb", nullable: false),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    confirm_by_mail = table.Column<bool>(type: "boolean", nullable: false),
                    confirm_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    status_page = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inquiry_forms", x => x.id);
                    table.ForeignKey(
                        name: "fk_inquiry_forms_user_responsible_user_id",
                        column: x => x.responsible_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_calls_form_id",
                table: "calls",
                column: "form_id");

            migrationBuilder.CreateIndex(
                name: "ix_calls_status_token_hash",
                table: "calls",
                column: "status_token_hash",
                unique: true,
                filter: "status_token_hash IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_inquiry_entries_inquiry_id_at",
                table: "inquiry_entries",
                columns: new[] { "inquiry_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_inquiry_entries_user_id",
                table: "inquiry_entries",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_inquiry_files_file_id",
                table: "inquiry_files",
                column: "file_id");

            migrationBuilder.CreateIndex(
                name: "ix_inquiry_forms_key",
                table: "inquiry_forms",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inquiry_forms_responsible_user_id",
                table: "inquiry_forms",
                column: "responsible_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_calls_inquiry_form_form_id",
                table: "calls",
                column: "form_id",
                principalTable: "inquiry_forms",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_calls_inquiry_form_form_id",
                table: "calls");

            migrationBuilder.DropTable(
                name: "inquiry_entries");

            migrationBuilder.DropTable(
                name: "inquiry_files");

            migrationBuilder.DropTable(
                name: "inquiry_forms");

            migrationBuilder.DropIndex(
                name: "ix_calls_form_id",
                table: "calls");

            migrationBuilder.DropIndex(
                name: "ix_calls_status_token_hash",
                table: "calls");

            migrationBuilder.DropColumn(
                name: "answers",
                table: "calls");

            migrationBuilder.DropColumn(
                name: "awaiting_reply",
                table: "calls");

            migrationBuilder.DropColumn(
                name: "form_id",
                table: "calls");

            migrationBuilder.DropColumn(
                name: "status_token_hash",
                table: "calls");

            migrationBuilder.DropColumn(
                name: "status_token_protected",
                table: "calls");
        }
    }
}
