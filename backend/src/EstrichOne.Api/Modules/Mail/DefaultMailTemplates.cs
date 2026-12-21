using EstrichOne.Api.Modules.Mail.Exports;

namespace EstrichOne.Api.Modules.Mail;

public sealed record MailTemplateDefinition(string Key, string Name, string Subject, string Body, IReadOnlyList<string> Placeholders);

/// <summary>Eingebaute Vorlagen (deutsch). Anpassungen speichert die Tabelle <c>mail_templates</c>.</summary>
public static class DefaultMailTemplates
{
    public static IReadOnlyList<MailTemplateDefinition> All { get; } =
    [
        new(MailTemplateKeys.Test, "Testmail", "Testmail von {{firma}}",
            "Guten Tag,\n\ndiese Testmail bestätigt, dass das E-Mail-Konto von {{firma}} korrekt eingerichtet ist.\n\n" +
            "Gesendet: {{zeitpunkt}}\nServer: {{adresse}}\n\nMit freundlichen Grüßen\n{{firma}}", ["firma", "adresse", "zeitpunkt"]),
        new(MailTemplateKeys.UserWelcome, "Zugangsdaten für neue Benutzer", "Ihr Zugang bei {{firma}}",
            "Guten Tag {{name}},\n\nfür Sie wurde ein Zugang zur Auftragsverwaltung von {{firma}} (Anwendung und App EstrichONE) eingerichtet.\n\n" +
            "Adresse: {{adresse}}\nBenutzername: {{benutzername}}\n" +
            "Einmalpasswort: {{passwort}}\n\nBitte melden Sie sich an und vergeben Sie ein eigenes Passwort. Die Anleitung zur Einrichtung der App " +
            "finden Sie im beigefügten Schreiben.\n\nMit freundlichen Grüßen\n{{firma}}", ["name", "benutzername", "passwort", "firma", "adresse"]),
        new(MailTemplateKeys.PasswordReset, "Passwort zurückgesetzt", "Neues Einmalpasswort für Ihren Zugang bei {{firma}}",
            "Guten Tag {{name}},\n\nIhr Passwort für den Zugang bei {{firma}} wurde zurückgesetzt.\n\nAdresse: {{adresse}}\nBenutzername: {{benutzername}}\n" +
            "Einmalpasswort: {{passwort}}\n\nBitte vergeben Sie nach der Anmeldung ein eigenes Passwort.\n\nMit freundlichen Grüßen\n{{firma}}",
            ["name", "benutzername", "passwort", "firma", "adresse"]),
        new(MailTemplateKeys.ApprovalRequested, "Freigabe angefordert", "Freigabe angefordert: {{dokument}}",
            "Guten Tag {{name}},\n\nfolgendes Dokument wartet auf Ihre Freigabe: {{dokument}} (Bauakte {{bauakte}}).\n\n{{nachricht}}\n\n{{link}}\n\nMit freundlichen Grüßen\n{{firma}}",
            ["name", "dokument", "bauakte", "nachricht", "link", "firma"]),
        new(MailTemplateKeys.ApprovalDecided, "Freigabe entschieden", "Freigabe {{entscheidung}}: {{dokument}}",
            "Guten Tag {{name}},\n\ndas Dokument {{dokument}} (Bauakte {{bauakte}}) wurde {{entscheidung}}.\n\n{{kommentar}}\n\n{{link}}\n\nMit freundlichen Grüßen\n{{firma}}",
            ["name", "dokument", "bauakte", "entscheidung", "kommentar", "link", "firma"]),
        new(MailTemplateKeys.HelpdeskUpdated, "Helpdesk-Ticket geändert", "Ticket {{ticket}}: {{titel}}",
            "Guten Tag {{name}},\n\nIhr Ticket {{ticket}} „{{titel}}“ wurde aktualisiert. Status: {{status}}.\n\n{{kommentar}}\n\n{{link}}\n\nMit freundlichen Grüßen\n{{firma}}",
            ["name", "ticket", "titel", "status", "kommentar", "link", "firma"]),
        new(MailTemplateKeys.AcceptanceCustomerApproval, "Abnahme: Freigabe durch den Kunden", "Abnahmeprotokoll {{bauakte}}: Bitte um Freigabe",
            "Guten Tag {{name}},\n\nanbei bzw. unter folgendem Link finden Sie das Abnahmeprotokoll für das Bauvorhaben {{bauakte}}:\n\n{{link}}\n\n" +
            "Wir bitten Sie, das Protokoll bis {{frist}} zu prüfen und freizugeben.\n\nMit freundlichen Grüßen\n{{firma}}", ["name", "bauakte", "link", "frist", "firma"]),
        new(MailTemplateKeys.MaterialOrder, "Bestellung an Lieferanten", "Bestellung {{bestellnummer}} von {{firma}}",
            "{{anrede}}\n\nanbei erhalten Sie unsere Bestellung {{bestellnummer}} als PDF.\n\nLiefertermin: {{liefertermin}}\nLieferadresse: {{lieferadresse}}\n" +
            "Bauvorhaben: {{bauvorhaben}}\n\nBitte bestätigen Sie uns die Bestellung und den Liefertermin.\n\nMit freundlichen Grüßen\n{{absender}}\n{{firma}}\n{{telefon}}",
            ["anrede", "lieferant", "bestellnummer", "bauvorhaben", "liefertermin", "lieferadresse", "absender", "telefon", "firma"]),
        new(MailTemplateKeys.SubcontractorInvitation, "Einladung ins Subunternehmerportal", "Ihr Zugang zum Subunternehmerportal von {{firma}}",
            "Guten Tag {{name}},\n\n{{firma}} hat für {{subunternehmer}} einen Zugang zum Subunternehmerportal eingerichtet. Dort finden Sie die für Sie " +
            "freigegebenen Baustellen mit Plänen, Hinweisen und Terminen und können Fotos und Dokumente hochladen.\n\nAnmeldung: {{link}}\n" +
            "Benutzername: {{benutzername}}\nEinmalpasswort: {{passwort}}\n\nBitte vergeben Sie bei der ersten Anmeldung ein eigenes Passwort. " +
            "Das Portal steht auch in der App EstrichONE für iPhone und Android zur Verfügung; melden Sie sich dort mit denselben Daten an.\n\n" +
            "Mit freundlichen Grüßen\n{{firma}}", ["name", "subunternehmer", "benutzername", "passwort", "link", "firma", "adresse"]),
        new(MailTemplateKeys.SubcontractorShared, "Subunternehmerportal: neue Baustelle", "Neue Baustelle im Portal: {{baustelle}}",
            "Guten Tag {{name}},\n\n{{firma}} hat Ihnen die Baustelle {{baustelle}} ({{anschrift}}) im Subunternehmerportal freigegeben, Zeitraum: {{zeitraum}}.\n\n" +
            "Pläne, Hinweise und Termine finden Sie hier:\n{{adresse}}{{pfad}}\n\nMit freundlichen Grüßen\n{{firma}}",
            ["name", "subunternehmer", "baustelle", "anschrift", "zeitraum", "pfad", "firma", "adresse"]),
        new(MailTemplateKeys.SubcontractorDocuments, "Subunternehmerportal: neue Dokumente", "Neue Unterlagen zur Baustelle {{baustelle}}",
            "Guten Tag {{name}},\n\nzur Baustelle {{baustelle}} gibt es Neues im Subunternehmerportal:\n\n{{dokumente}}\n\n" +
            "Ansehen und herunterladen:\n{{adresse}}{{pfad}}\n\nMit freundlichen Grüßen\n{{firma}}",
            ["name", "subunternehmer", "baustelle", "anzahl", "dokumente", "pfad", "firma", "adresse"]),
        new(MailTemplateKeys.SubcontractorReply, "Subunternehmerportal: Antwort des Büros", "Antwort zur Baustelle {{baustelle}}",
            "Guten Tag {{name}},\n\n{{firma}} hat Ihnen zur Baustelle {{baustelle}} geantwortet. Die Nachricht lesen Sie im Subunternehmerportal:\n" +
            "{{adresse}}{{pfad}}\n\nMit freundlichen Grüßen\n{{firma}}", ["name", "subunternehmer", "baustelle", "pfad", "firma", "adresse"]),
        new(MailTemplateKeys.SubcontractorPasswordReset, "Subunternehmerportal: Passwort vergessen", "Neues Passwort für das Subunternehmerportal",
            "Guten Tag {{name}},\n\nfür Ihren Zugang {{benutzername}} wurde ein neues Passwort angefordert. Über diesen Link vergeben Sie ein neues Passwort " +
            "(gültig {{gueltig}}, nur einmal verwendbar):\n{{adresse}}{{pfad}}\n\nHaben Sie das nicht angefordert, können Sie diese E-Mail ignorieren; " +
            "Ihr bisheriges Passwort bleibt gültig.\n\nMit freundlichen Grüßen\n{{firma}}", ["name", "benutzername", "pfad", "gueltig", "firma", "adresse"]),
        new(MailTemplateKeys.CustomerMessage, "Kunde: Nachricht zum Bauvorhaben", "Ihr Bauvorhaben {{bauvorhaben}}",
            "{{anrede}}\n\n\n\nMit freundlichen Grüßen", CustomerPlaceholders),
        new(MailTemplateKeys.CustomerDocuments, "Kunde: Unterlagen zum Bauvorhaben", "Unterlagen zu Ihrem Bauvorhaben {{bauvorhaben}}",
            "{{anrede}}\n\nanbei erhalten Sie folgende Unterlagen zu Ihrem Bauvorhaben {{bauvorhaben}} ({{baustelle}}):\n\n{{dokumente}}\n\n" +
            "Bei Fragen stehen wir Ihnen gerne zur Verfügung.\n\nMit freundlichen Grüßen", CustomerPlaceholders),
        new(MailTemplateKeys.CustomerProtocol, "Kunde: Protokoll", "Protokoll zu Ihrem Bauvorhaben {{bauvorhaben}}",
            "{{anrede}}\n\nanbei erhalten Sie das Protokoll zu Ihrem Bauvorhaben {{bauvorhaben}} ({{baustelle}}):\n\n{{dokumente}}\n\n" +
            "Bitte prüfen Sie das Protokoll und melden Sie sich bei Rückfragen.\n\nMit freundlichen Grüßen", CustomerPlaceholders),
        new(MailTemplateKeys.CustomerContact, "Kunde: Nachricht (Kundenseite)", "Nachricht von {{firma}}",
            "{{anrede}}\n\n\n\nMit freundlichen Grüßen", ["anrede", "kunde", "firma"]),
        new(MailTemplateKeys.ArchiveFailed, "Archivierung fehlgeschlagen", "Archivierung fehlgeschlagen: {{dokument}}",
            "Guten Tag,\n\ndas Dokument „{{dokument}}“ (Bauakte {{bauakte}}) konnte nicht archiviert werden.\n\nFehler: {{fehler}}\n\n" +
            "Die Archivierung wird automatisch erneut versucht. Status: {{link}}\n\nMit freundlichen Grüßen\n{{firma}}", ["dokument", "bauakte", "fehler", "link", "firma"]),
    ];

    private static IReadOnlyList<string> CustomerPlaceholders => ["anrede", "kunde", "bauvorhaben", "nummer", "baustelle", "dokumente", "firma"];

    public static MailTemplateDefinition? Find(string key) => All.FirstOrDefault(template => template.Key == key);

    /// <summary>Ersetzt <c>{{name}}</c>; unbekannte Platzhalter werden leer.</summary>
    public static string Render(string text, IReadOnlyDictionary<string, string?> values) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\{\{\s*([a-zA-Z0-9_.]+)\s*\}\}",
            match => values.TryGetValue(match.Groups[1].Value, out var value) ? value ?? string.Empty : string.Empty,
            System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
}
