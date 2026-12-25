# Kundenportal mit Anmeldung

Kunden erhalten eigene Zugänge und sehen unter `/kunde` die Baustellen, die das Büro für sie freigegeben hat: Stand, Termine,
ausgewählte Dokumente und Fotos, Hinweise, Nachrichten, offene Freigaben und ihre Anfragen. Das Modul **Kundenportal mit
Anmeldung** (`customerPortal`) ist ab Werk aus. Persönliche Links aus E-Mails (Anfrage, Abnahme, Bestätigung) funktionieren
unabhängig davon weiter und brauchen keine Anmeldung.

Verwaltet wird es mit dem Recht `customerportal.manage`. Die Standardrolle „Büro und Bauleitung“ erhält es bei neuen
Installationen, Administratoren immer.

## Bausteine

| Baustein | Tabelle | Inhalt |
|---|---|---|
| Zugang | `customer_accounts` | Name, E-Mail-Adresse (Anmeldename), Passwort, Sperre, Link zum Wählen des Passworts; gehört genau zu einem Kunden |
| Sitzung | `customer_sessions` | SHA-256 der Sitzungskennung, Ablauf nach 12 Stunden oder auf Wunsch 30 Tagen |
| Freigabe | `customer_shares` | je Bauakte eine, gebunden an den Kunden: Hinweise, Termine, einzelne Dateien, Nachrichten erlaubt |
| Neuigkeit | `customer_updates` | was sich für den Kunden geändert hat, wann, ob per E-Mail gesendet |
| Nachricht | `customer_messages` | Text, Dateien, Absender, gelesen am |

Bezeichnung, Anschrift und Stand der Baustelle sieht der Kunde mit der Freigabe immer. Der Stand ist gröber als im Büro
(Beauftragt, Termin geplant, In Ausführung, Trocknung, Fertig). Termine trägt das Büro in der Freigabe ein, die Einsatzplanung
erscheint nicht von selbst. Angebote, Aufträge und Rechnungen lassen sich nicht freigeben. Ersetzt eine neue Fassung ein
freigegebenes Dokument, ist sie ebenfalls freigegeben.

Nie im Portal: Preise, interne Notizen, Planung und Personen, Aufgaben, Mängel, Bautagebuch, nicht ausgewählte Dateien, andere Kunden.

## Regeln

- Wechselt der Kunde einer Bauakte, endet die Freigabe für den bisherigen Kunden sofort. Der neue Kunde erhält nichts, bis das Büro
  neu freigibt.
- Neuigkeiten gehen als Vorgabe von selbst per E-Mail an alle eingerichteten Zugänge des Kunden: neue, geänderte und entfallene Termine,
  Dokumente (mit Namen), Fotos (Anzahl), Hinweise, Nachrichten des Büros (im Wortlaut) und ein neuer Stand. Ohne Änderung für den
  Kunden geht keine E-Mail hinaus. Dieselben Punkte stehen im Portal unter „Neuigkeiten“.
- Je Bauakte lässt sich das in der Freigabe ausschalten, ebenso für eine einzelne Änderung oder Antwort. Der Kunde kann die E-Mails unter
  „Konto“ abbestellen. Der Hauptschalter „Automatische E-Mails an Kunden“ gilt hier nicht, ein eingerichtetes E-Mail-Konto ist nötig.
- Einen neuen Stand meldet EstrichONE erst, wenn er zehn Minuten Bestand hat. „In Vorbereitung“ und „Beendet“ werden nicht gemeldet.
  Eine neue Fassung eines freigegebenen Dokuments wird mit dem nächsten Speichern der Freigabe gemeldet.
- Nachrichten des Kunden erreichen die zuständige Person der Bauakte als Benachrichtigung (`customerportal.message`). Dateien (PDF
  und Bilder, höchstens fünf, zusammen 25 MB) liegen in der Bauakte, Dokumente im Ordner „Kundenportal“.
- Abnahmeprotokolle: Solange ein Freigabelink offen ist, öffnet das Portal die Freigabe direkt. Der Zugang dafür ist signiert und
  zwölf Stunden gültig.
- Bestätigungen per E-Mail erscheinen nur als Hinweis. Bestätigt wird immer über den Link aus der E-Mail, darauf beruht der Nachweis.
- Die Sperre unter System, Hinweise und Wartung, Bereich „Kundenportal“, gilt auch hier.

## Sicherheit

Siehe [sicherheit.md](sicherheit.md), Abschnitt „Kundenportal“. Zugänge haben keine Verbindung zu Benutzern des Programms; das Cookie
`eo_kunde` gilt nur unter `/kunde` und ist für die übrige Schnittstelle wertlos.

## Schnittstelle

- Kunde: `/api/v1/public/customer/*` (HTML, im Container `portal` als Daten), unter `/kunde` veröffentlicht.
- Büro: `/api/v1/customer-portal/customers/{id}`, `/accounts/{id}`, `/bauakten/{id}`, `/bauakten/{id}/messages`.
- Module liefern Einträge über `ICustomerPortalSource` (Anfragen, Abnahmen, Bestätigungen). Abgeschaltete Module erscheinen nicht.

Mengen: `EstrichOne:CustomerPortal:ViewsPerMinutePerAddress` (600) und `SubmissionsPerTenMinutesPerAddress` (30).
