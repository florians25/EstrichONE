using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LexwareMaterialSync : Migration
    {
        /// <summary>Das neue Recht <c>lexware.articles</c> erhält, wer Material verwalten und Kunden mit Lexware Office abgleichen darf.</summary>
        public const string GrantSql = """
            INSERT INTO role_permissions (role_id, permission)
            SELECT r.role_id, 'lexware.articles' FROM role_permissions r
            WHERE r.permission = 'materials.manage'
              AND EXISTS (SELECT 1 FROM role_permissions e WHERE e.role_id = r.role_id AND e.permission = 'lexware.contacts')
            ON CONFLICT DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "materials",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "sales_price",
                table: "materials",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "tax_rate",
                table: "materials",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 19m);

            migrationBuilder.AddColumn<string>(
                name: "articles_mirror_stamp",
                table: "lexware_settings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "articles_mirrored_at",
                table: "lexware_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_material_sync_at",
                table: "lexware_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_material_sync_error",
                table: "lexware_settings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_material_sync_result",
                table: "lexware_settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "material_create_in_lexware",
                table: "lexware_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "material_create_since",
                table: "lexware_settings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "material_sync",
                table: "lexware_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Off");

            migrationBuilder.CreateTable(
                name: "lexware_article_mirror",
                columns: table => new
                {
                    lexware_article_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    data = table.Column<string>(type: "text", nullable: false),
                    synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lexware_article_mirror", x => x.lexware_article_id);
                });

            migrationBuilder.CreateTable(
                name: "lexware_material_links",
                columns: table => new
                {
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lexware_article_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    lexware_version = table.Column<int>(type: "integer", nullable: true),
                    synced_fields = table.Column<string>(type: "text", nullable: true),
                    synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deviations = table.Column<string>(type: "text", nullable: true),
                    deviation_count = table.Column<int>(type: "integer", nullable: false),
                    remote_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    sync_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lexware_material_links", x => x.material_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lexware_material_links_lexware_article_id",
                table: "lexware_material_links",
                column: "lexware_article_id",
                unique: true);

            migrationBuilder.Sql(GrantSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission = 'lexware.articles';");

            migrationBuilder.DropTable(
                name: "lexware_article_mirror");

            migrationBuilder.DropTable(
                name: "lexware_material_links");

            migrationBuilder.DropColumn(
                name: "description",
                table: "materials");

            migrationBuilder.DropColumn(
                name: "sales_price",
                table: "materials");

            migrationBuilder.DropColumn(
                name: "tax_rate",
                table: "materials");

            migrationBuilder.DropColumn(
                name: "articles_mirror_stamp",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "articles_mirrored_at",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_material_sync_at",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_material_sync_error",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "last_material_sync_result",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "material_create_in_lexware",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "material_create_since",
                table: "lexware_settings");

            migrationBuilder.DropColumn(
                name: "material_sync",
                table: "lexware_settings");
        }
    }
}
