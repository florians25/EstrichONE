# Benachrichtigungen und Pushnachrichten

EstrichONE hat ein Postfach je Benutzer. Jede Benachrichtigung landet dort (gelesen/ungelesen, Link auf das Objekt)
und wird – wenn eingerichtet – zusätzlich als Pushnachricht zugestellt: im Browser per **Web Push** (PWA, VAPID)
und auf dem iPhone/iPad per **APNs** (Token-Anmeldung mit .p8-Schlüssel). Ohne Einrichtung bleibt es beim Postfach;
nichts bricht ab.

## Ereignisse

Jedes Ereignis hat einen festen Code. Jeder Benutzer wählt je Ereignis unter **Konto → Benachrichtigungen**
„Aus“, „Nur Postfach“ oder „Postfach und Push“ (Standard). Pflicht-Ereignisse lassen sich nicht abbestellen, nur
die Pushnachricht lässt sich abschalten.

| Code | Ereignis | Empfänger | Kategorie |
|---|---|---|---|
| `bauakte.assigned` | Bauakte zugewiesen (Mitglied oder zuständig) | neu zugewiesene Person | `bauakte` |
| `bauakte.comment` | Neue Notiz in meiner Bauakte (ohne Notiztext; höchstens eine je Bauakte, Autor und Tag) | Zuständige(r) und Mitglieder | `bauakte` |
| `acceptance.signed` | Abnahme unterschrieben bzw. abgelehnt | Zuständige(r) und Mitglieder | `bauakte` |
| `work.assigned` | Aufgabe oder Mangel mir zugewiesen (Web/API; nicht beim Offline-Sync) | zugewiesene Person | `work` |
| `deadline.due` | Frist: zugewiesene Aufgabe/Mangel heute oder morgen fällig, überfällig (höchstens 7 Tage, einmal je Tag) | zugewiesene Person | `deadline` |
| `approval.requested` | Dokument zur Genehmigung | zugewiesene Person bzw. alle Mitglieder der Rolle | `approval` (dringend) |
| `approval.decided` | Genehmigung erteilt oder abgelehnt | anfragende Person | `approval` |
| `planning.released` | Plan freigegeben (gebündelt: eine Nachricht je Person und Freigabe) | alle eingeplanten Mitarbeiter | `planning` |
| `planning.changed` | Planänderung für mich nach Freigabe – nur Personen, deren Einsätze neu sind oder sich geändert haben | betroffene Mitarbeiter | `planning` (dringend) |
| `absence.decided` | Urlaubsantrag genehmigt oder abgelehnt (ohne Kommentar) | antragstellende Person | `absence` |
| `absence.planning_impact` | Abwesenheit betrifft geplante Einsätze (sofort beim Erfassen einer Krankmeldung, sonst einmal, wenn der erste betroffene Einsatz heute oder morgen ist). Nur „abwesend“, nie der Grund | Recht `planning.manage`, Personalverwaltung, optional Kolonnenführer (Einstellung) | `absence` |
| `absence.warning` | Neue Abwesenheitsmeldung oder „Personalhinweis“ (AU-Nachweis, Entgeltfortzahlung, BEM, Urlaubsüberschneidung). Ohne Gesundheitsdaten, einmal je Warnung | Recht `hr.manage` (Einstellung) | `absence` |
| `ticket.updated` | Antwort/Statusänderung an einem Helpdesk-Ticket | Melder bzw. zuständige Person | `ticket` |
| `chat.message` | Neue Chatnachricht (siehe docs/chat.md; je Nachricht, im Postfach nur der neueste je Unterhaltung; APNs `thread-id` je Unterhaltung, aps.category `chat` mit Antwort-Aktion) | Mitglieder (außer stumm geschaltet; @Erwähnte immer) | `chat` |
| `calendar.invitation` | Termin neu, geändert (Zeit, Titel, Ort), verschoben oder abgesagt, auch ein einzelner Termin einer Serie. Ein einzelner geänderter Termin einer Serie lädt nicht erneut ein | Teilnehmer und Mitglieder zugeordneter Kolonnen (mit Kolonnenführer) | `calendar` |
| `calendar.response` | Zu- oder Absage eines Teilnehmers | Organisator | `calendar` |
| `calendar.reminder` | Terminerinnerung (Zeitpunkt je Termin, in Ortszeit Europe/Berlin, auch über die Sommerzeitumstellung); je Termin, Vorkommen und Vorlauf genau einmal, auch bei mehreren Serverinstanzen; nach einem Neustart werden Erinnerungen der letzten 30 Minuten nachgeholt | Teilnehmer und Kolonnenmitglieder, die nicht abgesagt haben | `calendar` |
| `office.message` | Nachricht aus dem Büro (**Pflicht**) | ausgewählte Personen, Rollen, Kolonnen oder alle | `message` |
| `system.maintenance` | Wartung angekündigt (**Pflicht**) | alle aktiven Benutzer | `system` (dringend) |
| `backup.succeeded` | Backup erfolgreich (nur Administratoren) | Recht `backup.manage` | `system` |
| `backup.failed` | Backup fehlgeschlagen (**Pflicht**, nur Administratoren) | Recht `backup.manage` | `system` |
| `backup.target_down` | Backup-Ziel nicht erreichbar / letzte Sicherung zu alt (**Pflicht**, nur Administratoren) | Recht `backup.manage` | `system` |
| `archive.down` | Archivserver nicht erreichbar (**Pflicht**, nur Administratoren) | Recht `backup.manage` | `system` |
| `storage.low_space` | Speicherplatz knapp (Schwelle der Speicher-Auslagerung unterschritten, höchstens täglich; **Pflicht**, nur Administratoren) | Recht `settings.manage` | `system` (dringend) |
| `storage.offloaded` | Originale auf den Storage ausgelagert (geprüft und gesichert), mit freiem Platz danach | Recht `settings.manage` | `system` |
| `storage.offload_unreachable` | Storage der Auslagerung nicht erreichbar oder Originale fehlen dort (täglich; **Pflicht**, nur Administratoren) | Recht `settings.manage` | `system` (dringend) |
| `peer.update_available` | Nach einem Update des Servers: Zusatzserver (Backup-Ziel, Archivserver) noch auf älterer Version – einmal je Version (nur Administratoren) | Recht `backup.manage` | `system` |
| `peer.update_succeeded` | Fernaktualisierung eines Zusatzservers erfolgreich (nur Administratoren) | Recht `backup.manage` | `system` |
| `peer.update_failed` | Fernaktualisierung fehlgeschlagen oder zurückgerollt – vorige Version läuft wieder (**Pflicht**, nur Administratoren) | Recht `backup.manage` | `system` (dringend) |

Die handelnde Person selbst wird nie benachrichtigt. Module übergeben den Code in `NotificationRequest.Event`
(Katalog `NotificationEvents` in `Modules/Notifications/Exports/INotifier.cs`); die Backup-/Archiv-Ereignisse und die der
Fernaktualisierung (`peer.*`) löst das Backup-Modul aus (docs/backup.md).

### Texte der Pushnachrichten

Titel nennen das Ereignis, der Text das Objekt und die wesentliche Angabe (getrennt durch „ · “). Keine Ausrufezeichen,
keine Emojis, keine vertraulichen Inhalte (Notiztexte, Kommentare, Krankmeldungen; Chat-Inhalt nur mit erlaubter Vorschau).

| Ereignis | Titel | Text (Beispiel) |
|---|---|---|
| `bauakte.assigned` | Bauakte zugewiesen / Zuständigkeit übertragen | 2026-117 BV Müller, Hauptstr. 5 |
| `bauakte.comment` | Neue Notiz | 2026-117 BV Müller · Anna Admin |
| `acceptance.signed` | Abnahme unterschrieben / Abnahme abgelehnt | 2026-117 BV Müller |
| `work.assigned` | Aufgabe zugewiesen / Mangel zugewiesen | Randdämmstreifen nacharbeiten · 2026-117 BV Müller |
| `deadline.due` | Heute fällig / Morgen fällig / Frist überschritten | Randdämmstreifen nacharbeiten · fällig seit 03.11. |
| `approval.requested` | Freigabe angefordert | Angebot.pdf · 2026-117 BV Müller |
| `approval.decided` | Dokument freigegeben / Freigabe abgelehnt | Angebot.pdf · 2026-117 BV Müller |
| `planning.released` / `planning.changed` | Einsatzplan freigegeben / Einsatzplan geändert | Mo 10.11. · 7:00 Uhr · BV Müller (je Einsatz eine Zeile, höchstens drei, dann „2 weitere Einsätze“) |
| `absence.decided` | Urlaubsantrag genehmigt / Urlaubsantrag abgelehnt | 10.11. – 14.11.2026 |
| `ticket.updated` | Antwort zu Ticket T-2026-0012 / Rückmeldung zu Ticket T-2026-0012 | Drucker im Büro · In Bearbeitung |
| `feedback.*` | Neue Fehlermeldung F-… / Neuer Funktionswunsch F-… / Rückmeldung zu Meldung F-… / Antwort zu Meldung F-… / Status geändert: Meldung F-… | Titel der Meldung (· Status) |
| `chat.message` | Nachricht von Max Huber / Max Huber in Kolonne 2 | Vorschau bzw. „Neue Nachricht“, „Sie wurden erwähnt“; Anhänge als „Foto“, „3 Fotos“, „Dokument“, „Standort“ |
| `system.maintenance` | Wartung angekündigt | Mo 10.11., 18:00–20:00 Uhr · EstrichONE ist in dieser Zeit nicht verfügbar. |
| `backup.*` | Sicherung erfolgreich / Sicherung fehlgeschlagen / Backup-Ziel nicht erreichbar / Backup-Ziel wieder erreichbar | Zeitpunkt, Art, Dauer, Ziele bzw. letzte erfolgreiche Sicherung |
| `archive.down` | Archivserver nicht erreichbar / Archivserver wieder erreichbar | Letzte Archivierung: … |
| `storage.*` | Speicherplatz knapp / Dateien ausgelagert / Storage nicht erreichbar / Ausgelagerte Originale fehlen | freier Platz bzw. Anzahl der Originale |
| `peer.*` | Aktualisierung für Zusatzserver verfügbar / Zusatzserver aktualisiert / Aktualisierung zurückgerollt / Aktualisierung fehlgeschlagen | Name · Version |
| `security.login_attack` | Anmeldeangriff erkannt | Konto, Anzahl der Fehlversuche, Zeitraum, Adresse |
| `security.new_login` | Neue Anmeldung (an die Person selbst, nicht abbestellbar) | Browser und System bzw. App |

### Abbestellen (je Benutzer)
| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/notifications/preferences` | `items: [{ event, group, label, description, adminOnly, mandatory, delivery }]` – Admin-Ereignisse nur für Benutzer mit `backup.manage` oder `settings.manage` |
| PUT | `/notifications/preferences` | `{ items: [{ event, delivery }] }` mit `delivery` ∈ `off`, `inbox`, `push`; Pflicht-Ereignis auf `off` → 422 |

„Nur Postfach“ legt den Eintrag an, versendet aber keine Pushnachricht (`pushState: inAppOnly`).

## API (alle unter `/api/v1`, Anmeldung erforderlich)

### Postfach
| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/notifications?unread=true&category=ticket&limit=50&before=<Zeitpunkt>` | eigenes Postfach (`items`, `unreadCount`) |
| GET | `/notifications/unread-count` | `{ "count": 3 }` (Glocke, App-Badge) |
| POST | `/notifications/{id}/read` · `/notifications/{id}/unread` | gelesen / ungelesen |
| POST | `/notifications/read-all` | alles gelesen |
| DELETE | `/notifications/{id}` | Eintrag entfernen |
| POST | `/notifications/test` | Testnachricht an sich selbst (Postfach + Push) |

Eintrag: `id, category, urgency (low|normal|high), title, body, link, objectType, objectId, senderName, createdAt, readAt`.
`link` ist immer ein relativer Pfad der Weboberfläche (z. B. `/bauakten/{id}`, `/it-center/helpdesk/{id}`,
`/planung/wer-faehrt-wohin?tag=2026-11-03`); Apps bilden daraus ihren Deep Link. `objectType` ∈ `bauakte`, `ticket`,
`approval`, `plan`, `workItem`, `chat`, `absenceRequest`, `maintenance`, `peerUpdate`. Kategorien: `message`, `ticket`, `approval`,
`planning`, `bauakte`, `deadline`, `system`, `chat`, `work`, `absence` (Apps sollten unbekannte Werte tolerieren).
Der Link `/planung/wer-faehrt-wohin?tag=…` bleibt für die Apps erhalten; die Weboberfläche leitet ihn auf die
Einsatzplanung um (die Seite „Wer fährt wohin“ gibt es im Web nicht mehr).

### Geräte (Push-Token)
| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/notifications/push-config` | `webPushEnabled`, `vapidPublicKey` (für `PushManager.subscribe`), `apnsEnabled`, `showContent` |
| GET | `/notifications/devices` | eigene registrierte Geräte/Browser |
| POST | `/notifications/devices` | registrieren oder auffrischen (bei jedem App-Start aufrufen) |
| DELETE | `/notifications/devices/{id}` | Gerät entfernen |
| DELETE | `/notifications/devices?token=<token>` | abmelden per Token (beim Abmelden in der App) |

Registrierung:

```json
// iOS (Token als Hex-Text aus didRegisterForRemoteNotificationsWithDeviceToken)
{ "platform": "ios", "token": "a1b2…", "sandbox": false, "bundleId": "de.estrichone.EstrichONE", "deviceName": "iPhone Lukas", "appVersion": "0.1.0" }
// Browser (PushSubscription.toJSON())
{ "platform": "web", "token": "<endpoint>", "p256dh": "<keys.p256dh>", "auth": "<keys.auth>", "deviceName": "Chrome unter Windows" }
// Android (FCM-Token; Versand über FCM ist noch nicht angebunden – nur Postfach)
{ "platform": "android", "token": "<fcm-token>" }
```

Ein Token gehört immer dem zuletzt angemeldeten Benutzer (Gerätewechsel). `sandbox: true` für Entwicklungs-Builds aus
Xcode. Web-Push-Endpunkte werden nur für bekannte Push-Dienste angenommen (Google, Mozilla, Apple, Microsoft;
weitere über `EstrichOne:Push:WebPushHosts`) und nur per HTTPS – der Server ruft keine beliebigen Adressen auf.

### Senden (Recht `notifications.send`)
| Methode | Pfad | Zweck |
|---|---|---|
| POST | `/notifications/send` | `{ title, body?, link?, urgency, userIds?, roleIds?, crewIds?, all }` |
| GET | `/notifications/sent` | Verlauf mit Zählern: Empfänger, gelesen, per Push zugestellt, nur Postfach, fehlgeschlagen, wartend |
| GET | `/notifications/sent/{id}` | Empfänger einzeln mit `readAt`, `pushState`, `pushError` |

`pushState`: `pending` (wartet), `sent` (vom Push-Dienst angenommen), `noDevice` (kein Gerät registriert),
`inAppOnly` (Kanal nicht eingerichtet, z. B. APNs ohne Schlüssel), `failed`, `expired` (über 24 h liegen geblieben).

Das Recht `notifications.send` haben Administratoren und – bei Neuinstallationen – die Rolle „Büro und Bauleitung“.
Bei bestehenden Installationen in **Verwaltung → Rollen** ergänzen.

### Einrichtung (Recht `settings.manage`)
`GET/PUT /notifications/settings` – Web Push an/aus, Kontakt (`mailto:`/`https://`), APNs (Key-ID, Team-ID,
Bundle-ID, Produktion/Sandbox, .p8-Schlüssel), „Inhalt in Pushnachrichten zeigen“. Der .p8-Schlüssel wird nur
verschlüsselt gespeichert und nie zurückgegeben (`apnsKeyStored`).

## Web Push (Browser)

1. Nichts zu tun: Beim ersten Bedarf erzeugt der Server ein VAPID-Schlüsselpaar (P-256). Der private Schlüssel liegt
   verschlüsselt (ASP.NET Data Protection, AES-256-GCM) in der Datenbank; Schlüsselring in `data/files/.keys`
   (Teil der Sicherung).
2. Jeder Benutzer schaltet Pushnachrichten unter **Konto → Benachrichtigungen** für seinen Browser ein. Der Service
   Worker (`/sw.js`) zeigt die Nachricht und öffnet beim Klick den Link.
3. Voraussetzung: HTTPS (Web Push funktioniert nicht über `http://`, außer `localhost`). iPhone/iPad: nur als
   Web-App auf dem Home-Bildschirm (ab iOS 16.4).

Die Nachricht ist Ende-zu-Ende verschlüsselt (RFC 8291 „aes128gcm“); der Push-Dienst des Browserherstellers sieht den
Inhalt nicht.

## APNs (iOS-App)

Voreingestellt (deploy/compose.yml): Team-ID `9GVGJKZ9H5`, Key-ID `HT48M8LMF3`, Bundle-ID `de.estrichone.EstrichONE`.
Es fehlt nur noch der `.p8`-Schlüssel: unter **Einstellungen → Benachrichtigungen → Apple Push (APNs)** hochladen,
APNs einschalten, speichern, „Testnachricht“. Xcode-Builds melden sich automatisch als Sandbox-Gerät an.

Benötigt ein Apple Developer Program-Konto.

1. **Apple Developer → Certificates, Identifiers & Profiles → Keys → +**: Name „EstrichONE Push“, Haken bei
   **Apple Push Notifications service (APNs)**, anlegen, `.p8` herunterladen (nur einmal möglich!). Key-ID notieren.
2. Team-ID: oben rechts im Developer-Konto (10 Zeichen).
3. Bundle-ID der App (z. B. `de.estrichone.EstrichONE`), Capability **Push Notifications** muss für diese App-ID aktiv sein
   (siehe `ios/README.md`).
4. In EstrichONE: **Einstellungen → Benachrichtigungen → Apple Push (APNs)**: Key-ID, Team-ID, Bundle-ID eintragen,
   `.p8` hochladen, „Produktion“ für App Store/TestFlight, „Sandbox“ für Xcode-Builds. Speichern, dann „Testnachricht“.
   Alternativ per `.env`: `ESTRICHONE_APNS_KEY_ID`, `ESTRICHONE_APNS_TEAM_ID`, `ESTRICHONE_APNS_BUNDLE_ID`,
   `ESTRICHONE_APNS_KEY_PATH` (Datei z. B. unter `data/files/.push/AuthKey.p8`), `ESTRICHONE_APNS_PRODUCTION`.
   Einstellungen in der Oberfläche haben Vorrang.
5. Ausgehende Verbindung des Servers zu `api.push.apple.com:443` (bzw. `api.sandbox.push.apple.com`) per HTTP/2
   muss erlaubt sein.

Versand: `POST https://api.push.apple.com/3/device/<token>` mit `authorization: bearer <JWT ES256, kid=Key-ID,
iss=Team-ID>` (alle 45 Minuten erneuert), `apns-topic: <Bundle-ID>`, `apns-push-type: alert`, Priorität 10 (5 bei
„niedrig“), Ablauf 24 h. Antwortet APNs mit `BadDeviceToken`/`Unregistered`/410, wird das Gerät entfernt.

Payload:

```json
{
  "aps": { "alert": { "title": "Einsatzplan freigegeben", "body": "Mo 03.11. · 7:00 Uhr · Neubau Halle Ost" }, "sound": "default",
           "badge": 3, "thread-id": "planning", "mutable-content": 1 },
  "notificationId": "0193…", "link": "/planung/wer-faehrt-wohin?tag=2026-11-03", "category": "planning",
  "objectType": "plan", "objectId": "0193…"
}
```

`thread-id` ist `<objectType>-<objectId ohne Bindestriche>` (Gruppierung je Objekt, z. B. je Chat-Unterhaltung), sonst
die Kategorie. `apns-collapse-id` ist je Benachrichtigung eindeutig. Chat-Hinweise tragen zusätzlich
`aps.category = "chat"` (Antwort-Aktion) und `conversationId` (docs/chat.md). `badge` zählt ungelesene Hinweise,
Chat je Unterhaltung einmal. Web Push enthält dieselbe Gruppierung als `tag`.

Die App öffnet beim Tippen `link` (Deep Link) und markiert `notificationId` per `POST /notifications/{id}/read`.
Termine tragen `/kalender?datum=JJJJ-MM-TT&termin=<id>`: Die Apps öffnen den Kalender an diesem Tag und zeigen den
Termin. Ist er inzwischen gelöscht oder nicht mehr sichtbar, erscheint ein Hinweis statt eines Fehlers.

### Zustellung, Wiederholung und Bündelung

- **Wiederholen:** Antwortet ein Push-Dienst mit 429, 408 oder 5xx, bricht die Verbindung ab oder läuft die Anfrage
  in die Zeitüberschreitung (10 Sekunden), versucht der Server es bis zu dreimal (Abstand nach `Retry-After`, sonst 1
  und 3 Sekunden, höchstens 10 Sekunden). Danach bleibt die Nachricht wartend und wird beim nächsten Durchlauf erneut
  versucht (bis 24 Stunden, dann `expired`).
- **Abgemeldete Geräte:** Web Push 404/410 sowie APNs `BadDeviceToken`, `Unregistered`, `DeviceTokenNotForTopic` und
  410 entfernen das Gerät sofort. Ein Gerät, das 25-mal in Folge scheitert und seit 30 Tagen nichts mehr angenommen
  hat, wird ebenfalls entfernt. Abgelaufene APNs-Anmeldetoken (`ExpiredProviderToken`) erneuert der Server selbst.
- **Bündeln:** Kommen für eine Person innerhalb von zwei Sekunden vier oder mehr Hinweise derselben Kategorie (z. B.
  viele Kalenderänderungen auf einmal), geht nur eine Pushnachricht („5 Änderungen im Kalender“). Im Postfach stehen
  alle Einträge einzeln. Chatnachrichten werden nie gebündelt.

## Datenschutz und Sicherheit

- Pushnachrichten enthalten nur Titel, einen kurzen Hinweis (max. 180 Zeichen) und den Link – keine Kommentare,
  Ticket-Texte, Preise oder Personaldaten. Mit „Inhalt in Pushnachrichten zeigen“ = aus steht auf dem Sperrbildschirm
  nur „Neue Benachrichtigung“; den Inhalt lädt die App nach der Anmeldung aus dem Postfach.
- Links sind nur relative Pfade der eigenen Oberfläche (kein offener Weiterleiter).
- Private Schlüssel (VAPID, APNs) nur verschlüsselt in der Datenbank, nie in Antworten oder Protokollen.
- Gesendete Nachrichten werden im Audit-Log vermerkt (`notifications.sent`).

## Backup, Archiv und Status-Banner (Paket infra)

| Ereignis | Empfänger | Kategorie |
|---|---|---|
| Sicherung erfolgreich (kurz: Art, Dauer, Ziele) bzw. fehlgeschlagen (dringend) – nach jedem Lauf, abschaltbar im Backup Center → Zeitplan | alle mit Recht `backup.manage` | `system` (`backup.succeeded` abbestellbar, `backup.failed` Pflicht) |
| Backup-Ziel länger als die Meldefrist (Standard 3 min, Einstellungen › Benachrichtigungen) nicht erreichbar, letzter Lauf fehlgeschlagen bzw. letzte Sicherung älter als 26 h – einmal, dann täglich; „wieder in Ordnung“ nur nach Ausfallmeldung | alle mit Recht `backup.manage` | `system` (dringend, `backup.target_down`) |
| Archivserver länger als die Meldefrist (Standard 3 min) ununterbrochen nicht erreichbar – einmal, dann täglich; „wieder erreichbar“ nur nach Ausfallmeldung | alle mit Recht `backup.manage` | `system` (`archive.down`) |

Das rote bzw. gelbe Banner für **alle** Benutzer liefert `GET /api/v1/system/health-banner` (Felder, Texte und Regeln:
[docs/backup.md](backup.md#status-banner-und-wartung-für-alle-clients-web-shell-ios-android)); Wartungssperre der Apps
(`503`, `code = MAINTENANCE`) ebenda.
