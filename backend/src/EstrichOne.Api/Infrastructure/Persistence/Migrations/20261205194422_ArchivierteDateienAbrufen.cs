using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstrichOne.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ArchivierteDateienAbrufen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "content_archived_at",
                table: "files",
                type: "timestamp with time zone",
                nullable: true);

            // Bereits ausgelagerte Akten: Dateien, deren Original nachweislich im Archiv liegt, als „archiviert“ kennzeichnen
            // (Version erhöht, damit die Apps es über die Synchronisation erfahren). Fehlende Vorschauen erzeugt der Server beim
            // ersten Abruf aus dem Original vom Archivserver.
            migrationBuilder.Sql("""
                UPDATE files f
                   SET content_archived_at = COALESCE(d.archived_at, now()), version = f.version + 1, updated_at = now()
                  FROM archive_dossiers d
                 WHERE f.bauakte_id = d.bauakte_id
                   AND d.status IN ('Archived', 'Restoring')
                   AND f.state = 'Stored' AND f.deleted_at IS NULL
                   AND EXISTS (SELECT 1 FROM archive_records r WHERE r.file_id = f.id AND r.status = 'Archived' AND r.sha256 = f.sha256);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "content_archived_at",
                table: "files");
        }
    }
}
