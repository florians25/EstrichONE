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
    /// <summary>
    /// Nachweis im ERP-Formularstil (<see cref="PdfErp"/>): Belegkopf mit Bauvorhaben, Dokument und hervorgehobenem Ergebnis, Kästen für das
    /// bestätigte Dokument (Prüfsumme), die Bestätigung, die Anfrage, das Protokoll und den rechtlichen Hinweis. Nur die Gestaltung folgt dem
    /// Formularstil; Inhalt und Prüfsumme des bestätigten Dokuments bleiben unberührt. Das Druckdatum der Fußzeile ist der Zeitpunkt der
    /// Entscheidung, damit derselbe Nachweis bei jedem Abruf gleich aussieht.
    /// </summary>
    public static byte[] Render(ConfirmationRequest request, BauakteReportInfo? info, string? requester, PdfCompany company,
        IReadOnlyList<ConfirmationEvent> events)
    {
        PdfReport.EnsureFonts();
        var confirmed = request.Status == ConfirmationStatus.Confirmed;
        var title = confirmed ? "Bestätigungsnachweis" : "Nachweis der Ablehnung";
        var site = info is null ? "unbekannt" : $"{info.Number ?? "ohne Nummer"} {info.Title}".Trim();
        var stamp = request.DecidedAt ?? request.RequestedAt;
        var (document, section) = PdfErp.Create(title, $"{request.DocumentName}, {site}", company, printedAt: stamp);
        PdfErp.Head(section, company, title,
        [new("Dokument", request.DocumentName)],
        [new("Ergebnis", confirmed ? "Bestätigt" : "Abgelehnt", Highlight: true)],
        [new("Verfahren", "Einfache elektronische Signatur per E-Mail-Link")],
        project: info is null ? new(null, "unbekannt") : new(info.Number ?? "ohne Nummer", info.Title), barcode: info?.Number);
        var sheet = new PdfErpSheet(section);

        sheet.Block("Bestätigtes Dokument");
        sheet.Facts(
        [
            new("Dateiname", request.DocumentName),
            new("SHA-256", request.DocumentSha256),
            new("Größe", $"{request.DocumentSize.ToString("N0", PdfReport.German)} Byte"),
            new("Dokument-ID", request.FileId.ToString()),
        ]);

        sheet.Block(confirmed ? "Bestätigung" : "Ablehnung");
        sheet.Facts(
        [
            new("Ergebnis", confirmed ? "Bestätigt: „Ich habe das Dokument gelesen und bestätige es.“" : "Abgelehnt bzw. Rückfrage"),
            new("Name (eingegeben)", request.DecisionName),
            new("E-Mail-Adresse", request.RecipientEmail),
            new("Zeitpunkt (UTC)", request.DecidedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)),
            new("Zeitpunkt (Ortszeit)", request.DecidedAt is { } at ? $"{PdfReport.DateTime(at)} Uhr" : null),
            new("IP-Adresse", request.DecisionIp ?? "nicht ermittelt"),
            new("Browserkennung", request.DecisionUserAgent ?? "nicht übermittelt"),
            new("Bestätigungscode", request.RequireCode ? (request.DecisionCodeVerified ? "per E-Mail gesendet und richtig eingegeben" : "nicht verlangt bei Ablehnung") : "nicht verlangt"),
            new(confirmed ? "Kommentar" : "Begründung oder Rückfrage", request.DecisionComment),
        ]);

        sheet.Block("Anfrage");
        sheet.Facts(
        [
            new("Anfrage-ID", request.Id.ToString()),
            new("Gesendet von", requester),
            new("Gesendet am", $"{PdfReport.DateTime(request.RequestedAt)} Uhr"),
            new("Gesendet an", request.RecipientName is { } n ? $"{n} <{request.RecipientEmail}>" : request.RecipientEmail),
            new("Gültig bis", $"{PdfReport.DateTime(request.ExpiresAt)} Uhr"),
            new("Nachricht", request.Message),
            new("Link zuerst geöffnet", request.FirstOpenedAt is { } opened ? $"{PdfReport.DateTime(opened)} Uhr" : null),
        ]);

        var rows = events.Where(e => e.Kind != ConfirmationEventKinds.Denied).ToList();
        if (rows.Count > 0)
        {
            sheet.Block("Protokoll");
            var columns = sheet.Columns(("Zeitpunkt (UTC)", 3.6, ParagraphAlignment.Left), ("Ereignis", 4.4, ParagraphAlignment.Left),
                ("IP-Adresse", 3.0, ParagraphAlignment.Left), ("Browser", 5.5, ParagraphAlignment.Left));
            var table = sheet.Table(columns);
            foreach (var e in rows)
            {
                PdfErp.Line(table, e.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), EventText(e.Kind), e.Ip ?? "",
                    e.UserAgent is null ? "" : PdfReport.Ellipsis(e.UserAgent, Unit.FromCentimeter(columns[3].Width).Point - 8, PdfErp.Font, PdfErp.Body));
            }

            sheet.Close(table);
        }

        sheet.Block("Rechtlicher Hinweis");
        sheet.Note(
            "Die Bestätigung erfolgte über einen persönlichen, nur einmal verwendbaren Link, der ausschließlich an die oben genannte E-Mail-Adresse "
            + "gesendet wurde. Sie ist eine einfache elektronische Signatur im Sinne von Art. 3 Nr. 10 der Verordnung (EU) Nr. 910/2014 (eIDAS) "
            + "und dient als Nachweis der Kenntnisnahme und Zustimmung. Sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die "
            + "gesetzliche Schriftform (§ 126 BGB). Die Prüfsumme belegt, dass genau das oben genannte Dokument bestätigt wurde: Jede Änderung am "
            + "Dokument ergibt eine andere Prüfsumme.");
        sheet.End();
        var footnote = section.AddParagraph($"Erstellt von EstrichONE am {PdfReport.DateTime(stamp)} Uhr.");
        footnote.Format.Font.Size = PdfErp.Small + 0.5;
        PdfErp.UseFormFont(document);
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
