using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BauakteBearbeiter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "created_by_name",
                table: "bauakten",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "updated_by_name",
                table: "bauakten",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "updated_by_user_id",
                table: "bauakten",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_bauakten_updated_by_user_id",
                table: "bauakten",
                column: "updated_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_bauakten_user_updated_by_user_id",
                table: "bauakten",
                column: "updated_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            // Bestehende Bauakten: Anlegenden aus dem Benutzerkonto übernehmen; der letzte Bearbeiter bleibt unbekannt.
            migrationBuilder.Sql(
                "UPDATE bauakten b SET created_by_name = u.display_name FROM users u WHERE u.id = b.created_by_user_id AND b.created_by_name IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_bauakten_user_updated_by_user_id",
                table: "bauakten");

            migrationBuilder.DropIndex(
                name: "ix_bauakten_updated_by_user_id",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "created_by_name",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "updated_by_name",
                table: "bauakten");

            migrationBuilder.DropColumn(
                name: "updated_by_user_id",
                table: "bauakten");
        }
    }
}
