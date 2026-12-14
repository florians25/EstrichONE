using EstrichOne.Api.Modules.Mail.Exports;

namespace EstrichOne.Api.Modules.Documentation.Exports;

/// <summary>Dokument der Bauakte, das als E-Mail-Anhang gewählt werden kann.</summary>
/// <param name="Key"><c>file:{id}</c> für gespeicherte Dokumente, <c>report:bauakte</c> bzw. <c>report:diary</c> für frisch erzeugte PDFs.</param>
/// <param name="Group">Gruppe für die Auswahl, z. B. „Erzeugen“, „Protokolle“, „Pläne“.</param>
/// <param name="SizeBytes">Größe (bei erzeugten PDFs unbekannt).</param>
public sealed record MailableDocument(string Key, string Name, string Group, long? SizeBytes, DateTimeOffset? CreatedAt);

/// <summary>Anhänge aus der Bauakte für E-Mails an Kunden (nur Dokumente, die der angemeldete Benutzer lesen darf).</summary>
public interface IBauakteMailDocuments
{
    Task<IReadOnlyList<MailableDocument>> ListAsync(Guid bauakteId, CancellationToken cancellationToken);

    /// <summary>
    /// Lädt die gewählten Anhänge. <c>null</c>, wenn ein Schlüssel unbekannt ist, nicht zur Bauakte gehört oder nicht lesbar ist
    /// (kein Teilergebnis). Erzeugte PDFs werden zusätzlich als Fassung in der Bauakte abgelegt (mit dem nächsten SaveChanges).
    /// </summary>
    Task<IReadOnlyList<MailAttachment>?> LoadAsync(Guid bauakteId, IReadOnlyCollection<string> keys, CancellationToken cancellationToken);
}
