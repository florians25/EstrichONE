using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BestellungenLexware : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "delivery_target",
                table: "material_orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Other");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sent_at",
                table: "material_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sent_to",
                table: "material_orders",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "shipping_method",
                table: "material_orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "material_orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "web");

            migrationBuilder.AddColumn<string>(
                name: "supplier_reference",
                table: "material_orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "article_number",
                table: "material_order_lines",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "catalog_item_id",
                table: "material_order_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "received_quantity",
                table: "material_order_lines",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "material_order_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_order_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_material_order_events_material_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "material_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_material_order_lines_catalog_item_id",
                table: "material_order_lines",
                column: "catalog_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_material_order_events_order_id_at",
                table: "material_order_events",
                columns: new[] { "order_id", "at" });

            // Bisherige Bestellungen: Lieferadresse gleich Baustelle der Bauakte gilt als „Baustelle“.
            migrationBuilder.Sql("""
                UPDATE material_orders o SET delivery_target = 'Site'
                FROM bauakten b
                WHERE o.bauakte_id = b.id AND coalesce(o.delivery_street, '') = coalesce(b.street, '') AND coalesce(o.delivery_city, '') = coalesce(b.city, '');
                """);

            // Neues Recht „Material anfordern“: Wer bisher bestellen durfte, darf auch anfordern; die Standardrolle „Baustelle“ erhält es.
            migrationBuilder.Sql("""
                INSERT INTO role_permissions (role_id, permission)
                SELECT r.role_id, 'materials.request' FROM role_permissions r WHERE r.permission = 'materials.manage'
                ON CONFLICT DO NOTHING;
                INSERT INTO role_permissions (role_id, permission)
                SELECT id, 'materials.request' FROM roles WHERE id = '01a00000-0000-7000-8000-000000000003'
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM role_permissions WHERE permission = 'materials.request';");
            migrationBuilder.Sql("UPDATE material_orders SET status = 'Confirmed' WHERE status = 'PartiallyDelivered';");

            migrationBuilder.DropTable(
                name: "material_order_events");

            migrationBuilder.DropIndex(
                name: "ix_material_order_lines_catalog_item_id",
                table: "material_order_lines");

            migrationBuilder.DropColumn(
                name: "delivery_target",
                table: "material_orders");

            migrationBuilder.DropColumn(
                name: "sent_at",
                table: "material_orders");

            migrationBuilder.DropColumn(
                name: "sent_to",
                table: "material_orders");

            migrationBuilder.DropColumn(
                name: "shipping_method",
                table: "material_orders");

            migrationBuilder.DropColumn(
                name: "source",
                table: "material_orders");

            migrationBuilder.DropColumn(
                name: "supplier_reference",
                table: "material_orders");

            migrationBuilder.DropColumn(
                name: "article_number",
                table: "material_order_lines");

            migrationBuilder.DropColumn(
                name: "catalog_item_id",
                table: "material_order_lines");

            migrationBuilder.DropColumn(
                name: "received_quantity",
                table: "material_order_lines");
        }
    }
}
