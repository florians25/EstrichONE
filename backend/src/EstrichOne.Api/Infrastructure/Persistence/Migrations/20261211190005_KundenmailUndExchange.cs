using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// E-Mails an Kunden aus Bauakte und Kundenseite, Versand über Microsoft 365 (Graph), Signatur und automatische E-Mails
    /// an Kunden (standardmäßig aus). Das neue Recht <c>mail.send.customer</c> erhalten alle Rollen, die Kunden bearbeiten dürfen.
    /// </summary>
    public partial class KundenmailUndExchange : Migration
    {
        /// <summary>SQL der Rechtevergabe; mehrfach ausführbar.</summary>
        public const string GrantSql = """
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'mail.send.customer' FROM role_permissions r WHERE r.permission = 'contacts.edit'
            ON CONFLICT DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "to",
                table: "mail_log",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(254)",
                oldMaxLength: 254);

            migrationBuilder.AddColumn<string>(
                name: "automatic_type",
                table: "mail_log",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "bauakte_id",
                table: "mail_log",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bcc",
                table: "mail_log",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cc",
                table: "mail_log",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "contact_id",
                table: "mail_log",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "html_body",
                table: "mail_log",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reply_to",
                table: "mail_log",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "sender_user_id",
                table: "mail_log",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "allow_user_signatures",
                table: "mail_account",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "automatic_customer_mails",
                table: "mail_account",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "automatic_types",
                table: "mail_account",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "graph_auth",
                table: "mail_account",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Secret");

            migrationBuilder.AddColumn<string>(
                name: "graph_client_id",
                table: "mail_account",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "graph_mailbox",
                table: "mail_account",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "graph_save_to_sent_items",
                table: "mail_account",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "graph_tenant_id",
                table: "mail_account",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "protected_graph_certificate",
                table: "mail_account",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "protected_graph_secret",
                table: "mail_account",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "signature_enabled",
                table: "mail_account",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "signature_html",
                table: "mail_account",
                type: "character varying(20000)",
                maxLength: 20000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "signature_logo",
                table: "mail_account",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "signature_text",
                table: "mail_account",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transport",
                table: "mail_account",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Smtp");

            migrationBuilder.CreateTable(
                name: "mail_user_signatures",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    html = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mail_user_signatures", x => x.user_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mail_log_bauakte_id",
                table: "mail_log",
                column: "bauakte_id");

            migrationBuilder.CreateIndex(
                name: "ix_mail_log_contact_id",
                table: "mail_log",
                column: "contact_id");
            migrationBuilder.Sql(GrantSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission = 'mail.send.customer';");

            migrationBuilder.DropTable(
                name: "mail_user_signatures");

            migrationBuilder.DropIndex(
                name: "ix_mail_log_bauakte_id",
                table: "mail_log");

            migrationBuilder.DropIndex(
                name: "ix_mail_log_contact_id",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "automatic_type",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "bauakte_id",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "bcc",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "cc",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "contact_id",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "html_body",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "reply_to",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "sender_user_id",
                table: "mail_log");

            migrationBuilder.DropColumn(
                name: "allow_user_signatures",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "automatic_customer_mails",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "automatic_types",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "graph_auth",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "graph_client_id",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "graph_mailbox",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "graph_save_to_sent_items",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "graph_tenant_id",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "protected_graph_certificate",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "protected_graph_secret",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "signature_enabled",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "signature_html",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "signature_logo",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "signature_text",
                table: "mail_account");

            migrationBuilder.DropColumn(
                name: "transport",
                table: "mail_account");

            migrationBuilder.AlterColumn<string>(
                name: "to",
                table: "mail_log",
                type: "character varying(254)",
                maxLength: 254,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000);
        }
    }
}
