namespace EstrichOne.Api.Modules.Documentation.Exports;

/// <summary>
/// Vom Server erzeugte PDFs (Berichte, Protokolle, Bestellscheine …) automatisch als Dokument der Bauakte ablegen –
/// mit Dokumentart, Unterordner und Fassungen (gleicher Name an gleicher Stelle = neue Fassung).
/// </summary>
public interface IGeneratedDocuments
{
    /// <summary>Speichert mit dem nächsten SaveChanges; liefert die Datei-ID.</summary>
    Task<Guid> StoreAsync(Guid bauakteId, Guid uploadedBy, string fileName, byte[] pdf, string category, string? folder, string? caption,
        CancellationToken cancellationToken);

    /// <summary>PDF ohne Bauakte ablegen (z. B. Onboarding-Unterlagen für die Mitarbeiterakte); mit dem nächsten SaveChanges.</summary>
    Task<Guid> StoreLooseAsync(Guid uploadedBy, string fileName, byte[] pdf, CancellationToken cancellationToken);

    /// <summary>
    /// Foto oder Dokument aus einem anderen Modul (z. B. Chat-Anhang „in Bauakte übernehmen“) als Datei der Bauakte ablegen.
    /// Fotos erhalten Vorschauvarianten. Speichert sofort; liefert die Datei-ID. Mit <c>folder</c> liegen Dokumente als „Sonstiges“ in diesem Ordner.
    /// </summary>
    Task<Guid> StoreAttachmentAsync(Guid bauakteId, Guid uploadedBy, string fileName, string contentType, byte[] content, bool photo, string? caption,
        CancellationToken cancellationToken, string? folder = null);

    /// <summary>
    /// Foto oder Dokument ohne Bauakte ablegen (z. B. Anlage einer Anfrage aus dem Webformular). Liefert null, wenn der Inhalt keine
    /// erlaubte Art hat (JPEG, PNG, WebP, HEIC, PDF). Gespeichert wird mit dem nächsten SaveChanges.
    /// </summary>
    Task<Guid?> StoreLooseAttachmentAsync(Guid uploadedBy, string fileName, byte[] content, CancellationToken cancellationToken);

    /// <summary>Dateien ohne Bauakte löschen (z. B. beim Anonymisieren). Gespeichert wird mit dem nächsten SaveChanges.</summary>
    Task RemoveLooseAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken);

    /// <summary>Dateien ohne Bauakte endgültig entfernen: Eintrag, Original, Vorschaubilder und ausgelagerte Kopie. Wirkt sofort.</summary>
    Task EraseLooseAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken);

    /// <summary>Datei ohne Bauakte in eine Bauakte kopieren (Anfrage wird Bauakte). false, wenn es sie nicht mehr gibt.</summary>
    Task<bool> CopyLooseToBauakteAsync(Guid fileId, Guid bauakteId, Guid uploadedBy, string? caption, CancellationToken cancellationToken);
}
