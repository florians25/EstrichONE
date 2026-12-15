using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Organization.Exports;
using MigraDoc.DocumentObjectModel;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Backup;

/// <summary>
/// Notfallblatt zum Ausdrucken: alles, um nach einem Totalverlust des Servers auf neuer Hardware wiederherzustellen –
/// Wiederherstellungsschlüssel (Repository-Passwort), Sicherungsziele mit Zugang und Fingerabdruck, der eine Befehl.
/// </summary>
internal sealed class EmergencySheetService(
    IPdfBranding branding, BackupTargetService targets, BackupMirrorStore mirrors, IOptions<BackupSettings> settings,
    IOptions<EstrichOneOptions> options, TimeProvider clock)
{
    /// <summary>
    /// Notfallblatt im ERP-Formularstil (<see cref="PdfErp"/>): Belegkopf mit Betrieb, Server und Version, Kästen mit grauer Titelleiste für
    /// Vertraulichkeit, Wiederherstellungsschlüssel (gleich breite Schrift wie die Zugangsdaten im Zugangsbrief), Sicherungsziele und die
    /// Schritte der Wiederherstellung; Fußzeile mit den Firmendaten.
    /// </summary>
    public async Task<byte[]> RenderAsync(string serverUrl, CancellationToken cancellationToken)
    {
        var company = await branding.GetAsync(cancellationToken);
        var s = settings.Value;
        var now = clock.GetUtcNow();
        var (document, section) = PdfErp.Create("Notfallblatt Datensicherung", "Wiederherstellung von EstrichONE nach Totalverlust", company, printedAt: now);
        PdfErp.Head(section, company, "Notfallblatt",
        [new("Betrieb", company.Name), new("Server", serverUrl), new("Servername", options.Value.ServerName)],
        [new("Erstellt", PdfReport.DateTime(now), Highlight: true), new("Version", ApplicationVersion.Current)],
        [new("Zweck", "Datensicherung, Wiederherstellung nach Totalverlust")]);
        var sheet = new PdfErpSheet(section);
        sheet.Block("Vertraulich");
        sheet.Note("VERTRAULICH. Getrennt vom Server aufbewahren (Tresor, Bankschließfach). Mit diesem Blatt lassen sich die Sicherungen "
            + "entschlüsseln; ohne den Wiederherstellungsschlüssel ist keine Wiederherstellung möglich.");

        sheet.Block("Wiederherstellungsschlüssel (Repository-Passwort)");
        var missing = string.IsNullOrWhiteSpace(s.RepositoryPassword);
        var key = sheet.Note(missing
            ? "Nicht hinterlegt. Steht als RESTIC_PASSWORD in der Datei .env des Servers (Installationsverzeichnis)."
            : Group(s.RepositoryPassword!));
        if (!missing)
        {
            key.TopPadding = Unit.FromPoint(6);
            key.BottomPadding = Unit.FromPoint(6);
            key.Format.Font.Name = PdfReport.Mono;
            key.Format.Font.Size = 14;
            key.Format.Font.Bold = true;
            sheet.Note("Leerzeichen dienen nur der Lesbarkeit und werden nicht mit eingegeben.", muted: true);
        }

        sheet.Block("Sicherungsziele");
        var table = sheet.Table(sheet.Columns(("Ziel", 4.2, ParagraphAlignment.Left), ("Zugang für die Wiederherstellung", 12.3, ParagraphAlignment.Left)));
        if (s.Repository is { Length: > 0 } primary)
        {
            PdfErp.Line(table, "Hauptziel", primary == "/repository"
                ? $"Ordner auf dem Server bzw. der eingebundenen Platte: {s.HostBackupDir ?? "./backup-repository"} (im Installationsverzeichnis). "
                  + "Nach Totalverlust nur nutzbar, wenn diese Platte erhalten ist. Dann den Ordner auf den neuen Server kopieren."
                : primary);
        }

        if (s.Repository2 is { Length: > 0 } second)
        {
            PdfErp.Line(table, "Zweites Ziel", second);
        }

        foreach (var (name, address, repository, fingerprint) in await targets.RecoveryEntriesAsync(cancellationToken))
        {
            PdfErp.Line(table, $"Backup-Ziel „{name}“", $"{repository}\nFingerabdruck: {fingerprint}\nAdresse: {address}");
        }

        foreach (var mirror in mirrors.List().Where(m => m.Paired))
        {
            PdfErp.Line(table, $"Backup-Ziel „{mirror.TargetName ?? mirror.Name}“ (zieht)",
                "Spiegel auf dem Rechner zuhause. Dort den Ordner sichern: sudo docker cp estrichone-backup-target:/data/mirror ./estrichone-backup "
                + "und auf den neuen Server kopieren (USB-Platte, scp). Dann als Quelle den Ordnerpfad angeben.");
        }

        sheet.Close(table);

        sheet.Block("Wiederherstellen auf einem neuen Server");
        var version = ApplicationVersion.Current.Split('+')[0];
        var steps = sheet.Table(sheet.Columns(("Schritt", 1.4, ParagraphAlignment.Center), ("Vorgehen", 15.1, ParagraphAlignment.Left)));
        foreach (var (n, step) in new[]
        {
            (1, "Neuen Linux-Server mit Docker bereitstellen (gleiche Domain bzw. DNS-Eintrag auf die neue IP umstellen)."),
            (2, $"Diesen Befehl ausführen:\nsudo mkdir -p /opt/estrichone && sudo docker run --rm -it -v /var/run/docker.sock:/var/run/docker.sock -v /opt/estrichone:/opt/estrichone -v /mnt:/mnt {s.InstallerImage}:{version} restore"),
            (3, "Quelle (Ordnerpfad, z. B. /mnt/usb/estrichone-backup, oder Zugang aus der Tabelle), Fingerabdruck (nur bei Backup-Zielen) und "
                + "Wiederherstellungsschlüssel eingeben. Der Installer stellt die letzte Sicherung wieder her und startet EstrichONE."),
            (4, "Anmelden, im Backup Center die Sicherungsziele prüfen und bei geänderter Adresse neu koppeln."),
        })
        {
            PdfErp.Line(steps, $"{n}.", step);
        }

        sheet.Close(steps);
        sheet.Note("Anleitung: docs/backup.md, Abschnitt „Worst Case“.", muted: true);
        sheet.End();
        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    /// <summary>Viererblöcke für das Abschreiben von Hand.</summary>
    internal static string Group(string value) =>
        string.Join(' ', Enumerable.Range(0, (value.Length + 3) / 4).Select(i => value.Substring(i * 4, Math.Min(4, value.Length - (i * 4)))));
}
