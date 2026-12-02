using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubcontractorPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_portal_user",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "subcontractors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    trade = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subcontractors", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "subcontractor_accounts",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subcontractor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subcontractor_accounts", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_subcontractor_accounts_subcontractor_subcontractor_id",
                        column: x => x.subcontractor_id,
                        principalTable: "subcontractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_subcontractor_accounts_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "subcontractor_shares",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subcontractor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bauakte_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: true),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    show_plans = table.Column<bool>(type: "boolean", nullable: false),
                    show_documents = table.Column<bool>(type: "boolean", nullable: false),
                    show_info = table.Column<bool>(type: "boolean", nullable: false),
                    show_appointments = table.Column<bool>(type: "boolean", nullable: false),
                    show_photos = table.Column<bool>(type: "boolean", nullable: false),
                    allow_upload = table.Column<bool>(type: "boolean", nullable: false),
                    allow_messages = table.Column<bool>(type: "boolean", nullable: false),
                    info = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: true),
                    document_file_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subcontractor_shares", x => x.id);
                    table.ForeignKey(
                        name: "fk_subcontractor_shares_bauakten_bauakte_id",
                        column: x => x.bauakte_id,
                        principalTable: "bauakten",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_subcontractor_shares_subcontractors_subcontractor_id",
                        column: x => x.subcontractor_id,
                        principalTable: "subcontractors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subcontractor_appointments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    share_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subcontractor_appointments", x => x.id);
                    table.ForeignKey(
                        name: "fk_subcontractor_appointments_subcontractor_share_share_id",
                        column: x => x.share_id,
                        principalTable: "subcontractor_shares",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "subcontractor_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    share_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bauakte_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subcontractor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_office = table.Column<bool>(type: "boolean", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subcontractor_messages", x => x.id);
                    table.ForeignKey(
                        name: "fk_subcontractor_messages_subcontractor_share_share_id",
                        column: x => x.share_id,
                        principalTable: "subcontractor_shares",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_subcontractor_messages_users_author_user_id",
                        column: x => x.author_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_accounts_subcontractor_id",
                table: "subcontractor_accounts",
                column: "subcontractor_id");

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_appointments_share_id_date",
                table: "subcontractor_appointments",
                columns: new[] { "share_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_messages_author_user_id",
                table: "subcontractor_messages",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_messages_bauakte_id",
                table: "subcontractor_messages",
                column: "bauakte_id");

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_messages_share_id_created_at",
                table: "subcontractor_messages",
                columns: new[] { "share_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_shares_bauakte_id",
                table: "subcontractor_shares",
                column: "bauakte_id");

            migrationBuilder.CreateIndex(
                name: "ix_subcontractor_shares_subcontractor_id_bauakte_id",
                table: "subcontractor_shares",
                columns: new[] { "subcontractor_id", "bauakte_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_subcontractors_name",
                table: "subcontractors",
                column: "name");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "subcontractor_accounts");

            migrationBuilder.DropTable(
                name: "subcontractor_appointments");

            migrationBuilder.DropTable(
                name: "subcontractor_messages");

            migrationBuilder.DropTable(
                name: "subcontractor_shares");

            migrationBuilder.DropTable(
                name: "subcontractors");

            migrationBuilder.DropColumn(
                name: "is_portal_user",
                table: "users");
        }
    }
}
