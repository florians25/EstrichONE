using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FuelReceiptItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "vehicle_id",
                table: "fuel_receipts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "import_key",
                table: "fuel_receipts",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "time",
                table: "fuel_receipts",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "fuel_receipt_items",
                columns: table => new
                {
                    position = table.Column<int>(type: "integer", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    use = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    liters = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    stated_price_per_liter = table.Column<decimal>(type: "numeric(7,3)", precision: 7, scale: 3, nullable: true),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fuel_receipt_items", x => new { x.receipt_id, x.position });
                    table.ForeignKey(
                        name: "fk_fuel_receipt_items_fuel_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalTable: "fuel_receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fuel_receipts_import_key",
                table: "fuel_receipts",
                column: "import_key");

            migrationBuilder.CreateIndex(
                name: "ix_fuel_receipts_station",
                table: "fuel_receipts",
                column: "station");

            // Bestehende Tankbelege bleiben gültig: jeder bekommt eine Position (Liter, Betrag, Kraftstoff, in den Fahrzeugtank).
            migrationBuilder.Sql("""
                INSERT INTO fuel_receipt_items (receipt_id, position, kind, use, liters, amount)
                SELECT id, 1, CASE fuel_type WHEN 'Diesel' THEN 'Diesel' WHEN 'Petrol' THEN 'Petrol' WHEN 'AdBlue' THEN 'AdBlue' ELSE 'Other' END,
                       'Vehicle', liters, amount_gross
                FROM fuel_receipts
                WHERE NOT EXISTS (SELECT 1 FROM fuel_receipt_items i WHERE i.receipt_id = fuel_receipts.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Belege ohne Fahrzeug lassen sich im alten Schema nicht darstellen.
            migrationBuilder.Sql("DELETE FROM fuel_receipts WHERE vehicle_id IS NULL;");

            migrationBuilder.DropTable(
                name: "fuel_receipt_items");

            migrationBuilder.DropIndex(
                name: "ix_fuel_receipts_import_key",
                table: "fuel_receipts");

            migrationBuilder.DropIndex(
                name: "ix_fuel_receipts_station",
                table: "fuel_receipts");

            migrationBuilder.DropColumn(
                name: "import_key",
                table: "fuel_receipts");

            migrationBuilder.DropColumn(
                name: "time",
                table: "fuel_receipts");

            migrationBuilder.AlterColumn<Guid>(
                name: "vehicle_id",
                table: "fuel_receipts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
