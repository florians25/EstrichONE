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
| Nachricht | `subcontractor_messages` | Rückmeldung des Subunternehmers bzw. Antwort des Büros; `read_at` = vom Empfänger gelesen (Lesestatus) |
| Besuch | `subcontractor_visits` | letzter Besuch je Portalkonto und Bauakte (Grundlage für „Neu seit letztem Besuch“) |
| Passwort-Link | `portal_password_resets` | Einmal-Link „Passwort vergessen“: nur SHA-256 des Tokens, 60 Minuten gültig, einmal verwendbar |

Je Subunternehmer schaltet `notify_by_email` (Vorgabe an) die Benachrichtigungen per E-Mail und Push; je Freigabe merkt sich
`last_notified_at`, bis wann neue Dokumente gemeldet sind.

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
  `access/me/permissions` (leer), die Geräteanmeldung der Apps und die Anmeldung von Geräten für Pushnachrichten
  (`/notifications/push-config`, `/notifications/devices`). Alles andere endet mit **403 `PORTAL_ONLY`**,
  unabhängig von Rollen: Bauakten, Dateien (`/files/*`), Synchronisation (`/sync/*`), Suche, Karte (`/bauakten/map`),
  Postfach und Versand von Benachrichtigungen, Chat, Verzeichnis, Einstellungen.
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

## Anmeldung und Passwort vergessen

Das Portal hat eine eigene Anmeldeseite `/portal/anmelden` mit Firmenlogo (`GET /company/logo`), Firmenname und
verständlichen Fehlermeldungen (falsches Passwort, gesperrt nach Fehlversuchen, Zugang gesperrt, Bestätigungscode). Bei der
ersten Anmeldung (Einmalpasswort) führt sie auf `/portal/passwort` im Stil des Portals. **Passwort vergessen?** ruft
`POST /portal/password-reset/request` auf (anonym, Ratenbegrenzung „auth“): Die Antwort ist immer 202, auch für unbekannte
Adressen und Mitarbeiterkonten. Nur für ein aktives Portalkonto einer aktiven Firma bei eingeschaltetem Modul verschickt
EstrichONE die Vorlage **„Subunternehmerportal: Passwort vergessen“** (`subcontractor.password_reset`) mit einem
Einmal-Link `/portal/anmelden?reset=<Token>` (60 Minuten). `POST /portal/password-reset/confirm` setzt das neue Passwort
(Passwortrichtlinie, sonst 400 mit Feldfehler), beendet alle Sitzungen des Kontos und macht den Link ungültig
(400 `RESET_LINK_INVALID` bei falschem, abgelaufenem oder benutztem Link).

## Benachrichtigungen an Subunternehmer

| Anlass | E-Mail-Vorlage | Push in der App |
|---|---|---|
| Neue Freigabe | „Subunternehmerportal: neue Baustelle“ (`subcontractor.shared`) mit Zeitraum | „Neue Baustelle freigegeben“ |
| Neue Pläne, Dokumente oder Fotos | „Subunternehmerportal: neue Dokumente“ (`subcontractor.documents`), Sammelmeldung | „Neue Dokumente“ |
| Antwort des Büros | „Subunternehmerportal: Antwort des Büros“ (`subcontractor.reply`), ohne Inhalt der Nachricht | „Antwort vom Büro“ |

Empfänger sind die aktiven Zugänge der Firma; E-Mails nur an Zugänge mit E-Mail-Adresse und nur mit eingerichtetem
E-Mail-Konto. Pushnachrichten kommen in der iOS-App, wenn der Subunternehmer sie dort eingeschaltet hat (Kontomenü,
„Mitteilungen einschalten“), und öffnen die Baustelle. Die Android-App hat keine Pushnachrichten. Abschalten je Firma: Schalter
**Benachrichtigungen** beim Subunternehmer. Neue Dokumente sammelt `PortalDigestJob` (Vorgabe alle 15 Minuten,
`EstrichOne:Subcontractors:DigestMinutes`): je laufender Freigabe höchstens eine Meldung je Lauf mit den Dateien seit der
letzten Meldung; werden in einer Freigabe einzelne Dokumente neu ausgewählt, meldet EstrichONE sie sofort.

## Neu seit letztem Besuch, Lesestatus, Kalender

`GET /portal/sites/{id}` vermerkt den Besuch und markiert Antworten des Büros als gelesen. Die Antwort enthält
`lastVisitAt`, je Datei `isNew` (nach dem vorigen Besuch angelegt, nicht von der eigenen Firma), `category` und `group`
(Ordner, sonst Dokumentart wie „Pläne“), je Nachricht `readAt`. Die Baustellenliste nennt je Baustelle `newFiles`,
`unreadMessages` und `endsInDays` (Freigabe endet in höchstens 7 Tagen); daraus entstehen die Kennzeichen der Karten.
Im Büro steht „gelesen“ bei Antworten, sobald der Subunternehmer die Baustelle geöffnet hat.

`GET /portal/sites/{id}/appointments.ics` und `GET /portal/appointments.ics` liefern die Termine als Kalenderdatei
(iCalendar mit Zeitzone Europe/Berlin, ganztägige und mehrtägige Termine), zum Import in Outlook, Google Kalender oder das
Handy.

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
| `GET /subcontractors/shares/active` | alle laufenden und geplanten Freigaben, bald ablaufende zuerst (`endsInDays`, `lastVisitAt`, `planned`) |
| `GET /subcontractors/shares/{shareId}/preview` | „So sieht der Subunternehmer die Baustelle“ (gleiche Antwort wie das Portal, ohne Besuch zu vermerken) |
| `GET /portal/me`, `GET /portal/sites`, `GET /portal/sites/{id}` | Portal: Profil, Baustellen, Baustelle |
| `GET /portal/sites/{id}/files/{fileId}/content?variant=&download=` | Datei aus freigegebenem Bereich |
| `POST /portal/sites/{id}/files?kind=photo\|document&name=&caption=` | Upload (Inhalt im Körper) |
| `POST /portal/sites/{id}/messages` | Rückmeldung an das Büro |
| `GET /portal/sites/{id}/appointments.ics`, `GET /portal/appointments.ics` | Termine als Kalenderdatei |
| `POST /portal/password-reset/request`, `POST /portal/password-reset/confirm` | Passwort vergessen (anonym) |

Rückwärtskompatibel: neue Felder `isPortalUser` in `UserSummary` und `UserListItem`, `hasLogo`, `newFiles`,
`unreadMessages`, `endsInDays`, `category`, `group`, `isNew`, `readAt`, `lastVisitAt` und `notifyByEmail` sind optional bzw.
haben Vorgaben (ältere Clients ignorieren sie), neue Spalten mit Vorgaben, neue Tabellen. Bestehende Antworten des Büros
gelten nach dem Update als ungelesen, bis der Subunternehmer die Baustelle öffnet. Ältere Apps zeigen einem Portalkonto nach der Anmeldung
nur Fehlermeldungen (403); Portalzugänge sollten deshalb die aktuelle App verwenden.

## Oberflächen

- **Web, Verwaltung**: Verwaltung › Subunternehmer mit den Reitern **Subunternehmer** (Liste) und **Freigaben** (alle
  laufenden und geplanten Freigaben mit Ablauf, letztem Besuch und Hinweis auf Freigaben, die in den nächsten 7 Tagen
  enden), Objektseite des Subunternehmers (Freigaben, Zugänge, Angaben, Schalter Benachrichtigungen) und in der Bauakte der
  Abschnitt **Subunternehmer**. Der Freigabedialog zeigt die Bereiche als Schalter mit Erklärung und daneben laufend
  „So sieht der Subunternehmer die Baustelle“; **Vollständige Vorschau** (auch als Symbol in den Tabellen) zeigt die
  Baustelle mit den Inhalten, die der Subunternehmer heute sieht.
- **Web, Portal** (eigener Auftritt im Horizon-Stil, hell und dunkel, für Handybreite gebaut): `/portal/anmelden`
  (Anmeldung, Passwort vergessen, neues Passwort per Link), `/portal/passwort` (erste Anmeldung), `/portal` (Shell-Leiste mit
  Firmenlogo und Firmenname, Begrüßung, Suche, Filter „Mit Neuigkeiten“ und „Termine in 7 Tagen“, Karte, Kalenderdatei
  aller Termine, Karten der Baustellen mit Adresse, Zeitraum, nächstem Termin und dezenten Kennzeichen) und
  `/portal/baustellen/{id}` (Objektseite mit Kopf: Titel, Adresse, Zeitraum, nächster Termin, Ansprechpartner mit Anruf und
  E-Mail; Aktionen Hochladen, Route in der Karten-App, Kalender; Reiter **Übersicht**, **Pläne und Dokumente** gruppiert
  nach Ordner bzw. Art mit Suche, Filter und Kennzeichen „Neu“, **Fotos** mit Galerie im Vollbild, **Termine** als Agenda,
  **Nachrichten** als Chatverlauf mit Zeitstempel und Lesestatus). PDF und Bilder öffnen sich in einer Vorschau im Portal;
  Hochladen per Ziehen und Ablegen oder Auswahl mehrerer Dateien mit Fortschritt je Datei. `?reiter=dokumente|fotos|termine|
  nachrichten` öffnet einen Reiter direkt (Links in E-Mails). Leere Bereiche zeigen `sap.m.IllustratedMessage`.
- **Apps**: Bei `isPortalUser` zeigen iOS und Android statt der Reiter das Portal im gleichen Aufbau: Begrüßung, Karten der
  Baustellen mit Kennzeichen, Suche und Filter, je Baustelle Kopf mit Route, Anruf und E-Mail und die Reiter Übersicht,
  Dokumente (gruppiert, Suche, „Neu“), Fotos (Raster, Galerie mit Wischen und Teilen), Termine (Agenda, Kalenderdatei) und
  Nachrichten (Sprechblasen mit Lesestatus, Eingabe unten). Dateien öffnen in iOS mit Quick Look (Teilen, Sichern), in
  Android mit der eingebauten PDF- bzw. Bildansicht und Teilen. Hochladen aus Kamera, Mediathek (mehrere) und Dateien mit
  Fortschritt. Kein Offline-Abgleich, keine Synchronisation.
