using System.Globalization;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Bauakten.Exports;
using MigraDoc.DocumentObjectModel;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>
/// „Bestätigungsnachweis“: eigenes PDF neben dem bestätigten Dokument (das Original bleibt unverändert, seine Prüfsumme steht im
/// Nachweis). Enthält alle Angaben, die die Bestätigung belegen, und den Hinweis auf die einfache elektronische Signatur.
/// </summary>
internal static class ConfirmationEvidence
{
    public static byte[] Render(ConfirmationRequest request, BauakteReportInfo? info, string? requester, PdfCompany company,
        IReadOnlyList<ConfirmationEvent> events)
    {
        PdfReport.EnsureFonts();
        var confirmed = request.Status == ConfirmationStatus.Confirmed;
        var title = confirmed ? "Bestätigungsnachweis" : "Nachweis der Ablehnung";
        var site = info is null ? "unbekannt" : $"{info.Number ?? "ohne Nummer"} {info.Title}".Trim();
        var (document, section) = PdfReport.Create(title, $"{request.DocumentName}, {site}", company);
        var width = PdfReport.Usable(section);
        PdfReport.Head(section, title,
        [
            ("Bauvorhaben", site),
            ("Dokument", request.DocumentName),
            ("Ergebnis", confirmed ? "Bestätigt" : "Abgelehnt"),
        ], "Einfache elektronische Signatur per E-Mail-Link");

        section.AddParagraph("Bestätigtes Dokument", StyleNames.Heading2);
        PdfReport.AddFacts(section, width,
            ("Dateiname", request.DocumentName),
            ("SHA-256", PdfReport.Breakable(request.DocumentSha256, width - 4.2)),
            ("Größe", $"{request.DocumentSize.ToString("N0", PdfReport.German)} Byte"),
            ("Dokument-ID", request.FileId.ToString()));

        section.AddParagraph(confirmed ? "Bestätigung" : "Ablehnung", StyleNames.Heading2);
        PdfReport.AddFacts(section, width,
            ("Ergebnis", confirmed ? "Bestätigt: „Ich habe das Dokument gelesen und bestätige es.“" : "Abgelehnt bzw. Rückfrage"),
            ("Name (eingegeben)", request.DecisionName),
            ("E-Mail-Adresse", request.RecipientEmail),
            ("Zeitpunkt (UTC)", request.DecidedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)),
            ("Zeitpunkt (Ortszeit)", request.DecidedAt is { } at ? $"{PdfReport.DateTime(at)} Uhr" : null),
            ("IP-Adresse", request.DecisionIp ?? "nicht ermittelt"),
            ("Browserkennung", request.DecisionUserAgent is { } ua ? PdfReport.Breakable(ua, width - 4.2) : "nicht übermittelt"),
            ("Bestätigungscode", request.RequireCode ? (request.DecisionCodeVerified ? "per E-Mail gesendet und richtig eingegeben" : "nicht verlangt bei Ablehnung") : "nicht verlangt"),
            (confirmed ? "Kommentar" : "Begründung oder Rückfrage", request.DecisionComment));

        section.AddParagraph("Anfrage", StyleNames.Heading2);
        PdfReport.AddFacts(section, width,
            ("Anfrage-ID", request.Id.ToString()),
            ("Gesendet von", requester),
            ("Gesendet am", $"{PdfReport.DateTime(request.RequestedAt)} Uhr"),
            ("Gesendet an", request.RecipientName is { } n ? $"{n} <{request.RecipientEmail}>" : request.RecipientEmail),
            ("Gültig bis", $"{PdfReport.DateTime(request.ExpiresAt)} Uhr"),
            ("Nachricht", request.Message),
            ("Link zuerst geöffnet", request.FirstOpenedAt is { } opened ? $"{PdfReport.DateTime(opened)} Uhr" : null));

        var rows = events.Where(e => e.Kind != ConfirmationEventKinds.Denied).ToList();
        if (rows.Count > 0)
        {
            section.AddParagraph("Protokoll", StyleNames.Heading2);
            var table = PdfReport.AddTable(section, ("Zeitpunkt (UTC)", 3.6, ParagraphAlignment.Left), ("Ereignis", 4.4, ParagraphAlignment.Left),
                ("IP-Adresse", 3.0, ParagraphAlignment.Left), ("Browser", width - 11.0, ParagraphAlignment.Left));
            foreach (var e in rows)
            {
                PdfReport.AddRow(table, e.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), EventText(e.Kind), e.Ip ?? "",
                    e.UserAgent is null ? "" : PdfReport.Ellipsis(e.UserAgent, (width - 11.2) * 28.35));
            }
        }

        section.AddParagraph("Rechtlicher Hinweis", StyleNames.Heading2);
        section.AddParagraph(
            "Die Bestätigung erfolgte über einen persönlichen, nur einmal verwendbaren Link, der ausschließlich an die oben genannte E-Mail-Adresse "
            + "gesendet wurde. Sie ist eine einfache elektronische Signatur im Sinne von Art. 3 Nr. 10 der Verordnung (EU) Nr. 910/2014 (eIDAS) "
            + "und dient als Nachweis der Kenntnisnahme und Zustimmung. Sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die "
            + "gesetzliche Schriftform (§ 126 BGB). Die Prüfsumme belegt, dass genau das oben genannte Dokument bestätigt wurde: Jede Änderung am "
            + "Dokument ergibt eine andere Prüfsumme.");
        var footnote = section.AddParagraph($"Erstellt von EstrichONE am {PdfReport.DateTime(request.DecidedAt ?? request.RequestedAt)} Uhr.");
        footnote.Style = "Muted";
        footnote.Format.SpaceBefore = Unit.FromPoint(6);
        return PdfReport.Render(document);
    }

    public static string EventText(string kind) => kind switch
    {
        ConfirmationEventKinds.Sent => "E-Mail gesendet",
        ConfirmationEventKinds.Resent => "E-Mail erneut gesendet",
        ConfirmationEventKinds.Opened => "Link geöffnet",
        ConfirmationEventKinds.DocumentViewed => "Dokument angesehen",
        ConfirmationEventKinds.CodeSent => "Code gesendet",
        ConfirmationEventKinds.CodeWrong => "Code falsch",
        ConfirmationEventKinds.Confirmed => "Bestätigt",
        ConfirmationEventKinds.Rejected => "Abgelehnt",
        ConfirmationEventKinds.Revoked => "Widerrufen",
        ConfirmationEventKinds.Invalidated => "Dokument geändert",
        ConfirmationEventKinds.Denied => "Zugriff abgelehnt",
        _ => kind,
    };
}
