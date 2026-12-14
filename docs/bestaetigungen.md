# Bestätigungen per E-Mail (Sign and Confirm)

Das Büro sendet ein Dokument der Bauakte (Anlageprotokoll, Abnahmeprotokoll, Auftrags- oder Leistungsbestätigung,
Regiebericht, Bautagebuch-Bericht oder jedes andere gespeicherte PDF) per E-Mail an Kunden oder Beteiligte. Der Empfänger
bestätigt oder lehnt über einen persönlichen Link ab. Das Ergebnis steht mit Nachweis-PDF in der Bauakte.

Modul: **Bestätigungen per E-Mail** (`confirmations`, ab Werk aus). Recht: `confirmations.request` (Standardrolle „Büro
und Bauleitung“ und Rollen mit „Alle Bauakten bearbeiten“). Einstellungen ändern: `settings.manage`.

## Grundsatz: keine eingehenden E-Mails

EstrichONE wertet **nie** eingehende E-Mails aus. Die „Rückantwort“ ist ausschließlich der Aufruf des persönlichen Links
auf dem eigenen Server. Damit gibt es keinen Angriffsweg über gefälschte Absender, weitergeleitete Mails oder
präparierte Anhänge. Jede Antwort auf die E-Mail selbst landet nur im Postfach des Absenders und hat keine Wirkung; das
steht auch in der E-Mail.

## Ablauf

1. Bauakte, Reiter **Dokumente**, Menü der Zeile eines PDFs, **Bestätigung anfordern**: Empfänger (Kunde,
   Ansprechpartner, Beteiligte mit E-Mail-Adresse oder freie Adressen, höchstens 10), Nachricht, Frist (Vorgabe 14 Tage,
   höchstens 90).
2. Je Empfänger entsteht eine eigene Anfrage, gebunden an: Datei-ID, **SHA-256 der exakten PDF-Bytes**, die eine
   E-Mail-Adresse, die Bauakte, die Frist. Die E-Mail enthält zwei Links: **Bestätigen** und **Ablehnen oder Rückfrage**
   (`?antwort=ablehnen`), das PDF als Anhang (bis 8 MB, abschaltbar) und die Prüfsumme.
3. Die Seite `/bestaetigen/<link>` (ohne Anmeldung, für Telefon und Desktop) zeigt Absender, Dokument, Vorschau bzw.
   Download genau dieser Fassung, das Kästchen „Ich habe das Dokument gelesen und bestätige es“, den Namen (vorbelegt,
   änderbar) und einen Kommentar. Ablehnen verlangt einen Grund.
4. Bei der Antwort speichert der Server Zeitpunkt (UTC), eingegebenen Namen, E-Mail-Adresse, IP-Adresse, Browserkennung,
   Prüfsumme und Anfrage-ID und legt den **Bestätigungsnachweis** als eigenes PDF unter „Protokolle“, Ordner
   „Bestätigungen“ ab. Das Original bleibt unverändert. Der Absender erhält eine Benachrichtigung
   (`confirmation.decided`, ohne Name und Kommentar). Verlauf der Bauakte, Dokumentzeile und
   **Dokumente**, Reiter **Bestätigungen** zeigen den Stand.

Im Büro wird der Link nie angezeigt: Nur der Empfänger kennt ihn. Ohne eingerichtetes E-Mail-Konto ist keine Anfrage
möglich (`MAIL_NOT_CONFIGURED`). Nach dem Versand leert der Mailversand den Text im Versandprotokoll.
Versand über den Kundenmailversand (`ICustomerMailSender`, Kategorie `customer.confirmation`): HTML mit den Schaltflächen
**Bestätigen** und **Ablehnen** sowie Textteil, dynamische Signatur des anfragenden Benutzers, Eintrag im Verlauf der
Bauakte (Empfänger, Betreff, Anhang, Status, erneuter Versuch). Anfrage und erneutes Senden gelten als manueller Versand
(ein Benutzer drückt „Senden“); sie brauchen nur ein eingerichtetes E-Mail-Konto, nicht die Einstellung „Automatische
E-Mails an Kunden“. Die Code-Mail geht ohne persönliche Signatur und ohne Eintrag im Verlauf hinaus.

## Sicherheitsmodell

| Maßnahme | Umsetzung |
|---|---|
| Geheimnis | 32 Byte aus `RandomNumberGenerator` (256 Bit), Base64url, 43 Zeichen. Gespeichert wird nur SHA-256 (`token_hash`, eindeutig). |
| Vergleich | Suche über den Hash, danach zeitkonstanter Vergleich (`CryptographicOperations.FixedTimeEquals`), ebenso bei Code und Prüfsumme. |
| Einmalig | Nach Bestätigen oder Ablehnen ist der Link für alle Aufrufe ungültig; zwei gleichzeitige Antworten scheitern an der Versionsprüfung. |
| Frist | Vorgabe 14 Tage (1 bis 90), danach ungültig; Stand „abgelaufen“. |
| Widerruf | Büro: **Widerrufen** macht den Link sofort ungültig. **Erneut senden** erzeugt einen neuen Link, der alte wird sofort ungültig. |
| Dokumentbindung | Bei jedem Aufruf (Ansicht, Download, Code, Antwort) liest der Server das Dokument und prüft die Prüfsumme. Weicht sie ab oder fehlt das Dokument, wird die Anfrage endgültig **ungültig** und der Absender benachrichtigt. Neue Fassungen erfordern eine neue Anfrage. |
| Keine Aufzählung | Jeder ungültige Link (unbekannt, falsches Format, abgelaufen, benutzt, widerrufen, Dokument geändert) ergibt dieselbe Antwort 404 `LINK_INVALID` ohne Daten. |
| Protokoll | Jeder Zugriff steht in `confirmation_events` (Art, Zeit, IP, Browser), abgelehnte Versuche auch ohne zugehörige Anfrage; zusätzlich Audit-Log `confirmation.link_denied` und Warnung im Server-Log. Link und Code werden nie gespeichert oder geloggt (`LogRedaction`). |
| Ratenbegrenzung | API: 30 Anfragen je Minute und Adresse (`EstrichOne:Confirmations:RequestsPerMinutePerAddress`), Caddy: Zone `bestaetigung`, 60 je Minute (`ESTRICHONE_RATE_CONFIRM`). |
| Code (optional) | Einstellung „Code per E-Mail verlangen“ (ab Werk aus): Vor dem Bestätigen fordert der Empfänger einen 6-stelligen Code an die Adresse der Anfrage an; 15 Minuten gültig, höchstens 5 Codes je Anfrage, 5 Fehlversuche je Code. Belegt den Zugriff auf das Postfach zum Zeitpunkt der Bestätigung (ein weitergeleiteter oder von einem Scanner geöffneter Link genügt dann nicht). |
| Browser | Antworten mit `Cache-Control: no-store`, `Referrer-Policy: no-referrer`; die Seite läuft unter der strikten CSP der Weboberfläche. Nur die Vorschau des PDFs darf im Rahmen derselben Herkunft erscheinen. Das Öffnen des Links (auch durch Virenscanner) bestätigt nichts; nur ein POST mit Häkchen und Namen. |
| Rechte | Anlegen, Widerrufen, Erneut senden: `confirmations.request` und Schreibrecht auf die Bauakte. Liste der Bauakte: Leserecht. |

## Rechtliche Einordnung

Die Bestätigung ist eine **einfache elektronische Signatur** im Sinne von Art. 3 Nr. 10 eIDAS-Verordnung (EU) Nr. 910/2014.
Sie eignet sich als Nachweis der Kenntnisnahme und Zustimmung (z. B. Abnahme, Regiestunden, Leistungsumfang). Sie ist
**keine qualifizierte elektronische Signatur** und ersetzt keine gesetzliche Schriftform (§ 126 BGB). Das steht im
Dialog, auf der Bestätigungsseite, in der E-Mail und im Nachweis.

## Erinnerungen

Es gibt keine automatischen Erinnerungen. **Erneut senden** verschickt die Bitte von Hand noch einmal (neuer Link).

## Schnittstellen

- `POST /api/v1/bauakten/{id}/confirmations`, `GET /api/v1/bauakten/{id}/confirmations`, `GET /api/v1/bauakten/{id}/confirmation-recipients`
- `GET /api/v1/confirmations?state=open|closed|all`, `POST /api/v1/confirmations/{id}/revoke`, `POST /api/v1/confirmations/{id}/resend`,
  `GET /api/v1/confirmations/{id}/events`, `GET /api/v1/confirmations/{id}/evidence.pdf`, `GET|PUT /api/v1/confirmations/settings`
- Öffentlich: `GET /api/v1/public/confirmations/{token}`, `GET …/document`, `POST …/code`, `POST …/decision`

Tests: `backend/tests/EstrichOne.Api.Tests/Confirmations/ConfirmationTests.cs`, `web/e2e/42-bestaetigungen.spec.ts`.
