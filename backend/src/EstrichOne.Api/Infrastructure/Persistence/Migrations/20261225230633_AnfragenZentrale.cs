using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnfragenZentrale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "responsible_user_id",
                table: "inquiry_forms",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "edited_by_user_id",
                table: "inquiry_forms",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Bisher war immer eine Person zuständig; sie gilt als letzte Bearbeiterin.
            migrationBuilder.Sql("UPDATE inquiry_forms SET edited_by_user_id = responsible_user_id;");

            migrationBuilder.AlterColumn<Guid>(
                name: "handled_by_user_id",
                table: "calls",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateIndex(
                name: "ix_inquiry_forms_edited_by_user_id",
                table: "inquiry_forms",
                column: "edited_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_inquiry_forms_user_edited_by_user_id",
                table: "inquiry_forms",
                column: "edited_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE calls c SET handled_by_user_id = f.edited_by_user_id FROM inquiry_forms f WHERE c.form_id = f.id AND c.handled_by_user_id IS NULL;
                UPDATE calls SET handled_by_user_id = (SELECT id FROM users ORDER BY id LIMIT 1) WHERE handled_by_user_id IS NULL;
                UPDATE inquiry_forms SET responsible_user_id = edited_by_user_id WHERE responsible_user_id IS NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_inquiry_forms_user_edited_by_user_id",
                table: "inquiry_forms");

            migrationBuilder.DropIndex(
                name: "ix_inquiry_forms_edited_by_user_id",
                table: "inquiry_forms");

            migrationBuilder.DropColumn(
                name: "edited_by_user_id",
                table: "inquiry_forms");

            migrationBuilder.AlterColumn<Guid>(
                name: "responsible_user_id",
                table: "inquiry_forms",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "handled_by_user_id",
                table: "calls",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
