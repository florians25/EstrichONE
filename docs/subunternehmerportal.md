# Subunternehmerportal

Subunternehmer (Fliesenleger, Bodenleger, Heizungsbauer und andere Gewerke) erhalten eigene Zugänge und sehen im Web unter
`/portal` und in den Apps (iOS, Android) nur die Baustellen, die das Büro für ihre Firma freigegeben hat. Das Modul
**Subunternehmerportal** ist ab Werk aus (Einstellungen › Module, Bereich „Baustelle und Dokumentation“). Verwaltet wird es
mit dem eigenen Recht `subcontractors.manage` („Subunternehmer, ihre Zugänge und die Freigaben je Bauakte verwalten“); die
Standardrolle „Büro und Bauleitung“ erhält es bei neuen Installationen, Administratoren immer.

## Bausteine

| Baustein | Tabelle | Inhalt |
|---|---|---|
| Subunternehmer | `subcontractors` | Firma, Gewerk, E-Mail, Telefon, interne Notiz, optional verknüpfter Kontakt bzw. Lieferant (nur zur Übernahme der Daten), aktiv |
| Zugang | `subcontractor_accounts` + `users.is_portal_user` | Benutzerkonto mit Rolle „Subunternehmer“, gehört genau zu einer Firma |
| Freigabe | `subcontractor_shares` | Firma und Bauakte (eindeutig), Zeitraum `valid_from`/`valid_until` (ganze Tage, deutsche Zeit), Bereiche, Hinweis an den Subunternehmer, einzeln freigegebene Dokumente |
| Termin | `subcontractor_appointments` | Termin der Freigabe (Datum, optional bis, Uhrzeit, Bezeichnung, Hinweis) |
| Nachricht | `subcontractor_messages` | Rückmeldung des Subunternehmers bzw. Antwort des Büros, gelesen-Zeitpunkt |

Bereiche einer Freigabe: **Pläne** (alle Dokumente der Art „Plan“ in aktueller Fassung), **Dokumente** (einzeln ausgewählt;
Angebote, Aufträge und Rechnungen lassen sich wegen der Preise nicht freigeben), **Infos und Hinweise** („Hinweise und
Zugang“ der Bauakte und der Hinweis der Freigabe), **Termine**, **Fotos** (Fotos der Bauakte ohne Uploads anderer
Subunternehmer), **Upload** (Fotos und Dokumente hochladen) und **Nachrichten**. Adresse, Karte und Ansprechpartner
(zuständige Bauleitung, Ansprechpartner vor Ort) sieht der Subunternehmer immer.

Nie im Portal: Preise und Belege, Lexware-Daten, Kunde und Kundendaten, interne Notizen, Notizen der Bauakte, Aufgaben und
Mängel, Bautagebuch, Planung, Daten anderer Bauakten und Uploads anderer Subunternehmer.

## Sicherheit

- **Abschottung je Anfrage** (`PortalAccess.UsePortalFence`, vor der Autorisierung): Für ein Portalkonto (Anspruch `portal`
  aus `users.is_portal_user`, bei jeder Anfrage frisch aus der Datenbank) beantwortet die API nur Endpunkte mit
  `AllowPortalUser`: `/portal/*`, `auth/me`, Abmelden, Passwort ändern, Zwei-Faktor, eigene Sitzungen,
  `access/me/permissions` (leer) und die Geräteanmeldung der Apps. Alles andere endet mit **403 `PORTAL_ONLY`**,
  unabhängig von Rollen: Bauakten, Dateien (`/files/*`), Synchronisation (`/sync/*`), Suche, Karte (`/bauakten/map`),
  Benachrichtigungen, Chat, Verzeichnis, Einstellungen.
- **Keine Rechte**: `UserPermissions` liefert für Portalkonten immer eine leere Menge, auch wenn der Rolle „Subunternehmer“
  Rechte zugeordnet würden. Die Rolle wird nur über das Portal vergeben; `PUT /access/users/{id}/roles` lehnt sie und
  jede Rollenänderung an Portalkonten mit 422 `PORTAL_ROLE` ab.
- **Portalendpunkte** verlangen die Richtlinie `PortalUser` (Anspruch `portal`) und eine aktive Firma
  (sonst 403 `PORTAL_ACCOUNT_REQUIRED`); bei abgeschaltetem Modul 409 `MODULE_DISABLED`.
- **Freigabe und Zeitraum** prüft `PortalScope` bei jeder Anfrage: Bauakte nicht gelöscht, Freigabe der eigenen Firma, heute
  zwischen Beginn und Ende. Sonst 404 `PORTAL_SITE_NOT_FOUND`. Dateien liefert das Portal nur, wenn sie in einem
  freigegebenen Bereich der Bauakte liegen (`/portal/sites/{id}/files/{fileId}/content`, sonst 404).
- **Uploads** prüft der Server wie die Uploads der Apps (Größe, Inhaltstyp aus dem Inhalt, Bildgröße, Verdichtung). Sie liegen
  in der Bauakte (Dokumente im Ordner `Subunternehmer/<Firma>`, Dokumentart „Sonstiges“).
- Tests: `SubcontractorPortalTests` (Zeitraum, Bereiche, fremde Bauakten und Dateien, Sync, Suche, Karte,
  Benachrichtigungen, andere Subunternehmer, Rollen, Sperren) und
  `EndpointAccessTests.EveryEndpoint_AsSubcontractor_Returns403PortalOnly_ExceptPortalAndOwnAccount` über alle Endpunkte.

## Zugänge und Einladung

`POST /subcontractors/{id}/accounts` legt ein Konto mit Einmalpasswort an (wie die Benutzerverwaltung, Zwangswechsel bei
der ersten Anmeldung) und verschickt die E-Mail-Vorlage **„Einladung ins Subunternehmerportal“**
(`subcontractor.invitation`, anpassbar unter Einstellungen › E-Mail) mit Link `<Adresse>/portal`, Benutzername und
Einmalpasswort. Ohne E-Mail-Konto zeigt die Weboberfläche die Daten einmalig zur Weitergabe. „Neues Einmalpasswort“
(`reset-password`) beendet alle Sitzungen und lädt erneut ein; Sperren wirkt sofort.

Die Apps melden ein Portalkonto wie jedes Konto an. Ein persönliches Gerät eines Portalkontos wird ohne Freigabe durch die
IT eingerichtet (wie mit „Eigenes persönliches Gerät ohne Freigabe einrichten“), da es nur das Portal erreicht.

## Benutzer- und Lizenzzählung

EstrichONE hat keine Lizenz- oder Benutzerzählung und keine Zeiterfassung. Portalkonten zählen nicht als Mitarbeiter:
Sie fehlen im Mitarbeiterverzeichnis (`/directory/users`, Auswahl von Zuständigen und Beteiligten), in „Wer fährt wohin“,
bei der Übernahme von Benutzern in den Personalstamm, im Urlaubsplan, bei „Nachricht an alle“ samt Empfängerzahl, bei
Wartungshinweisen an alle und in der Agentenauswahl des Helpdesks. Planung, Kolonnen, Einsätze, Aufgaben und Beteiligte
der Bauakte lehnen Portalkonten ab. In der Benutzerverwaltung erscheinen sie mit der Rolle „Subunternehmer“
(Feld `isPortalUser`).

## Verlauf der Bauakte

| Ereignis | Text im Verlauf |
|---|---|
| `bauakte.subcontractor_shared` | „… hat die Bauakte für den Subunternehmer „Firma“ freigegeben (Zeitraum; Bereiche).“ |
| `bauakte.subcontractor_share_changed` | „… hat die Freigabe für den Subunternehmer „Firma“ geändert (…).“ |
| `bauakte.subcontractor_unshared` | „… hat die Freigabe für den Subunternehmer „Firma“ beendet.“ |
| `bauakte.subcontractor_upload` | „Name (Subunternehmer Firma) hat ein Foto im Portal hochgeladen.“ bzw. „… das Dokument „Datei“ …“ |
| `bauakte.subcontractor_message` | „Name (Subunternehmer Firma) hat im Portal eine Nachricht geschrieben.“ (ohne Inhalt) |

Uploads und Nachrichten benachrichtigen die zuständige Bauleitung und die Person, die freigegeben hat (Ereignis
`subcontractor.feedback`, abbestellbar; Uploads höchstens einmal je Tag und Freigabe).

## API

| Endpunkt | Zweck |
|---|---|
| `GET/PUT /subcontractors[/{id}]` | Subunternehmer auflisten, lesen, anlegen, ändern |
| `POST /subcontractors/{id}/accounts`, `…/{userId}/reset-password`, `…/activate`, `…/deactivate` | Zugänge |
| `GET /subcontractors/shares?bauakteId=`, `PUT/DELETE /subcontractors/shares/{shareId}` | Freigaben einer Bauakte |
| `PUT/DELETE /subcontractors/shares/{shareId}/appointments/{id}` | Termine |
| `GET/POST /subcontractors/shares/{shareId}/messages` | Nachrichten lesen (markiert gelesen) und beantworten |
| `GET /portal/me`, `GET /portal/sites`, `GET /portal/sites/{id}` | Portal: Profil, Baustellen, Baustelle |
| `GET /portal/sites/{id}/files/{fileId}/content?variant=&download=` | Datei aus freigegebenem Bereich |
| `POST /portal/sites/{id}/files?kind=photo\|document&name=&caption=` | Upload (Inhalt im Körper) |
| `POST /portal/sites/{id}/messages` | Rückmeldung an das Büro |

Rückwärtskompatibel: neue Felder `isPortalUser` in `UserSummary` und `UserListItem` (ältere Clients ignorieren sie), neue
Spalte `users.is_portal_user` mit Vorgabe `false`, neue Tabellen. Ältere Apps zeigen einem Portalkonto nach der Anmeldung
nur Fehlermeldungen (403); Portalzugänge sollten deshalb die aktuelle App verwenden.

## Oberflächen

- **Web, Verwaltung**: Verwaltung › Subunternehmer (Liste, Objektseite mit Freigaben, Zugängen, Angaben) und in der Bauakte
  der Abschnitt **Subunternehmer** (nur mit Modul und Recht) mit Freigeben, Termine, Nachrichten, Beenden.
- **Web, Portal**: `/portal` (Meine Baustellen mit Karte) und `/portal/baustellen/{id}` (Objektseite mit Baustelle,
  Ansprechpartnern, Infos und Hinweisen, Terminen, Plänen, Dokumenten, Fotos, eigenen Uploads, Nachrichten), ohne
  Programmrahmen. Ein Portalkonto landet nach der Anmeldung immer dort; andere Adressen leiten zurück.
- **Apps**: Bei `isPortalUser` zeigen iOS und Android statt der Reiter das Portal: Baustellenliste, Baustelle mit Karte,
  Ansprechpartnern (Anruf), Hinweisen, Terminen, Plänen und Dokumenten (Ansehen, Teilen), Foto-Upload aus Kamera oder
  Mediathek und Rückmeldung. Kein Offline-Abgleich, keine Synchronisation.
