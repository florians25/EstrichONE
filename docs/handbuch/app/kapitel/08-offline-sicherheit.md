# Offline arbeiten, Störungen und Sicherheit

Auf Baustellen gibt es oft kein Netz, im Keller, im Rohbau, auf dem Land. EstrichONE ist dafür gebaut: Die App
speichert alles zuerst verschlüsselt auf dem Gerät und überträgt es, sobald der Server wieder erreichbar ist. Dieses
Kapitel erklärt, was dabei im Hintergrund passiert und welche Hinweise die App zeigt.

## Synchronisation

![Synchronisation](bilder/iphone-sync.jpg "Mehr → Synchronisation: alles übertragen"){rechts}

Die App gleicht sich selbstständig mit dem Server ab: beim Öffnen, regelmäßig im Vordergrund und sofort, wenn Sie etwas
erfassen. Den Stand sehen Sie

- an der **Wolke** oben auf der Heute-Seite und in den Listen,
- unter **Mehr** → **Synchronisation**: „Alles übertragen“ mit dem Zeitpunkt des letzten vollständigen Abgleichs, darunter
  **Ausstehend** mit allem, was noch auf die Übertragung wartet (Fotos, Dokumente, Einträge).

**Jetzt synchronisieren** stößt den Abgleich sofort an. Große Dateien wie Fotos und Videos werden einzeln übertragen
und nach einer Unterbrechung an derselben Stelle fortgesetzt. Unter **Dateien** steht je Datei, was es ist und zu welcher
Baustelle sie gehört. Schlägt ein Upload fehl, erklärt die Zeile den Grund in Worten, und **Erneut senden** startet einen
neuen Versuch.

**Übertragungszeile:** Solange Fotos, Videos oder Dokumente noch nicht beim Server sind, zeigt eine ruhige Zeile über den
Reitern, was wartet, z. B. „3 Fotos warten auf Übertragung. Sie liegen sicher auf dem Gerät.“ **Details** öffnet die
Synchronisation. Bei einem Fehler wird die Zeile rot und bietet **Erneut senden** an. Kurze Übertragungen blenden die
Zeile nicht ein. Wechseln Sie die App, nutzt EstrichONE die Hintergrundzeit, die iOS gewährt, um Begonnenes
abzuschließen; der Rest folgt beim nächsten Öffnen.

**Bitte prüfen:** Lehnt der Server eine Änderung ab, etwa weil das Büro dieselbe Angabe gleichzeitig anders geändert
hat oder ein Recht fehlt, steht sie unter **Vom Server abgelehnt** mit dem Grund. Solche Vorgänge werden nicht erneut
gesendet; prüfen Sie den Stand in der Bauakte und wischen Sie den Eintrag nach links, um ihn zu entfernen. Auf der
Heute-Seite weist „Einige Änderungen wurden nicht übernommen“ darauf hin.

## Offline arbeiten

Ohne Netz zeigt die App **Offline**. Sie können wie gewohnt weiterarbeiten: Bauakten öffnen, Fotos, Videos und
Dokumente aufnehmen, Bautagebuch, Mängel, Aufgaben, Erstbegehung, CM-Messung und Abnahme erfassen, neue Bauakten und
Kunden anlegen, Chatnachrichten schreiben und Meldungen an die IT verfassen. Alles wird auf dem Gerät gespeichert und
übertragen, sobald wieder Verbindung besteht.

**Auf dem Gerät verfügbar:** Die Daten Ihrer Bauakten (Kontakte, Hinweise, Räume, Protokolle) liegen nach dem Abgleich
auf dem Gerät. Für die Einsätze von heute und der nächsten Tage lädt die App zusätzlich die Dokumente (Pläne,
Lieferscheine, Protokolle; je Datei bis 30 MB) und die 40 neuesten Fotos in Bildschirmgröße vorab, damit Sie sie auf der
Baustelle ohne Netz öffnen können. Oben in der Leiste der Bauakte zeigt ein Wolkensymbol den Stand: mit Haken **Auf dem Gerät
verfügbar**, mit Pfeil **Wird für unterwegs geladen**. Antippen zeigt, was bereitliegt. Für jede andere Bauakte schalten Sie das über
**Weitere Aktionen** → **Auf dem Gerät bereithalten** ein. Nicht mehr geplante Bauakten gibt die App nach einigen Tagen
wieder frei; **Cache leeren** entfernt alles Vorabgeladene sofort.

Dateien ausgelagerter Bauakten (Kennzeichen **Im Archiv**) lädt die App nicht automatisch vorab, sie kämen jedes Mal vom
Archivserver. Einzelne Dokumente machen Sie bei Bedarf mit **Offline verfügbar machen** für unterwegs bereit (Abschnitt
„Archivierte Fotos und Dokumente“ im Kapitel zur Bauakte). Sie bleiben auf dem Gerät, bis Sie sie wieder freigeben oder
**Cache leeren** wählen.

Nur mit Verbindung möglich sind Dinge, die der Server erzeugt oder prüft: **PDFs** (Bauakte, Protokolle), der
**Änderungsverlauf**, die **Konfliktprüfung** und **Freigabe** in der Disposition, Freigabelinks für die Abnahme und
Tage der Planung, die noch nicht auf dem Gerät liegen.

> **Wichtig:** Solange etwas nur auf dem Gerät liegt, sehen Kollegen und Büro es noch nicht, und es ist nur dort
> gesichert. Öffnen Sie die App, sobald Sie wieder Netz haben, und löschen Sie sie nicht, solange **Ausstehend** nicht
> leer ist.

## Technische Störung

Meldet der Server selbst einen Fehler, zum Beispiel weil die Datenbank ausgefallen ist, zeigt die App die Seite
**Technische Störung**. Ihre Daten bleiben auf dem Gerät. Mit **Offline weiterarbeiten** schließen Sie die Seite und
erfassen wie gewohnt weiter; übertragen wird, sobald der Server wieder arbeitet. Der Hinweis oben bleibt so lange stehen,
**Details** öffnet die Seite erneut.

## „Nur Ansicht“: Schutz vor Datenverlust

![Störungen](bilder/iphone-stoerung.jpg "Rote, gelbe und graue Leiste oben: Backup, Archiv, Nur Ansicht"){rechts}

Ist der Server **seit über 5 Minuten nicht erreichbar**, schaltet die App vorsorglich auf **Nur Ansicht**. Eine graue
Leiste oben sagt: „Nur Ansicht: Der Server ist seit über 5 Minuten nicht erreichbar. Erfassen und Ändern sind gesperrt, bis die Verbindung wieder steht.“ Sie können
weiterhin alles ansehen, aber nichts Neues erfassen. So verhindert die App, dass über längere Zeit wichtige Daten nur
auf einem Gerät liegen, das verloren gehen kann.

Müssen Sie trotzdem erfassen (etwa auf einer Baustelle ganz ohne Netz), tippen Sie in der Leiste auf **Trotzdem
arbeiten** und bestätigen **Auf eigene Gefahr offline arbeiten**. Die Leiste zeigt dann „Offline auf eigene Gefahr“; mit
**Nur Ansicht** kehren Sie in den geschützten Modus zurück. Sobald der Server wieder erreichbar ist, endet der Modus von
selbst und alles wird übertragen.

## Wartung des Servers

Wird der Server gewartet und hat die Administration die Apps dafür gesperrt, zeigt die App den Bildschirm **Wartungsarbeiten** mit dem Grund und
**Voraussichtlich bis …**. Darunter sehen Sie, ob auf dem Gerät noch etwas aussteht, und wann zuletzt geprüft wurde.

Sie müssen nichts tun: Die App prüft regelmäßig und **gibt sich nach der Wartung automatisch wieder frei**. Ihre Daten
bleiben verschlüsselt auf dem Gerät und werden danach übertragen. **Erneut prüfen** fragt sofort nach. Was Sie gerade eingegeben haben, bleibt unter der Sperre
stehen.

Hat die Administration die Apps **nicht** gesperrt, arbeiten Sie mit den Daten auf dem Gerät weiter. Oben auf **Heute**
steht dann die Karte **Wartungsarbeiten laufen**, auf den anderen Seiten eine Leiste; Ihre Einträge werden nach der Wartung übertragen.

Bei einem **Update** des Servers ist die App immer gesperrt. Eine Minute vorher zählt oben eine Leiste herunter: Speichern
Sie Ihre Arbeit. Danach zeigt die App den Fortschritt und führt nach der Freigabe zur Anmeldung.

Eine **geplante Wartung** steht vorher als farbige Karte ganz oben auf **Heute**, mit Zeitraum und der Angabe, ob die App
in dieser Zeit gesperrt ist. Ab einem Tag vorher erscheint sie zusätzlich als Leiste auf allen anderen Seiten. Mit **x**
blenden Sie den Hinweis aus; eine Stunde vor dem Beginn erinnert die App noch einmal.

![Hinweise](bilder/iphone-hinweise.jpg "Heute: Störung und geplante Wartung als Karten")
![Wartung](bilder/iphone-wartung.jpg "Wartungsarbeiten: die App wartet und gibt sich danach selbst frei")

## Hinweise zu Backup- und Archivserver

Oben auf allen Hauptseiten erscheint eine farbige Leiste, wenn die Datensicherung des Betriebs gestört ist:

| Leiste | Bedeutung | Was Sie tun |
|---|---|---|
| **Rot**: „Backup-Ziel nicht erreichbar. Letzte erfolgreiche Sicherung: …“ | Die tägliche Datensicherung läuft nicht. | Geben Sie **umgehend** Ihrer Administration Bescheid. |
| **Gelb**: „Archivserver nicht erreichbar. Letzte Archivierung: …“ | Der Archivserver (Langzeitablage) ist nicht erreichbar. Erscheint nur, wenn ein Archivserver eingerichtet ist. | Informieren Sie Ihre Administration. |

Den Text der Leisten liefert der Server; die App zeigt ihn unverändert. Ohne Störung ist keine Leiste zu sehen. Ihre
Arbeit in der App ist davon nicht betroffen.

## Datenschutz und Sicherheit

- **Ihre Daten bleiben im Betrieb.** Die App spricht ausschließlich mit dem Server Ihres Betriebs, immer verschlüsselt
  (HTTPS mit gültigem Zertifikat). Es gibt keine Cloud des Herstellers, kein Tracking und keine Werbung.
- **Verschlüsselt auf dem Gerät.** Daten, Fotos und Dokumente liegen auf dem Gerät verschlüsselt, je Person getrennt.
  Der Schlüssel ist im iOS-Schlüsselbund geschützt und wird mit Face ID, Gerätecode oder (auf Poolgeräten) mit der
  PIN freigegeben.
- **An das Gerät gebunden.** Bei der Einrichtung erzeugt das Gerät einen eigenen Schlüssel, der es nicht verlassen kann.
  Die Anmeldung gilt nur zusammen mit diesem Gerät; im IT Center sieht die Administration jedes Gerät und kann es
  sperren oder entfernen.
- **Abmelden löscht.** Beim Abmelden und beim Zurücksetzen löscht die App alle Daten dieser Person bzw. alle Daten vom
  Gerät (Kapitel 9).
- **Meldungen an die IT** enthalten nie Passwörter, PINs oder Inhalte aus Bauakten.

## Berechtigungen der App

Die App fragt iOS-Berechtigungen nur, wenn Sie die Funktion benutzen. Eine erteilte oder verweigerte Berechtigung
ändern Sie in der Einstellungen-App unter **EstrichONE**.

| Berechtigung | Wofür |
|---|---|
| **Kamera** | Fotos, Videos, Dokumentenscanner, QR-Code bei der Einrichtung |
| **Fotos (Hinzufügen)** | nur auf Ihren Wunsch ein Foto aus EstrichONE in der Mediathek sichern |
| **Lokales Netzwerk** | Verbindung zum Server, wenn er im Firmennetz steht |
| **Mikrofon** | Ton bei Videoaufnahmen; Diktat im Chat (der Ton wird nie gespeichert) |
| **Spracherkennung** | Diktat im Chat |
| **Standort** | nur auf Knopfdruck: Baustellenadresse übernehmen, Aufnahmeort eines Fotos, Standort im Chat teilen |
| **Kontakte** | Kunden in die Kontakte-App übernehmen |
| **Mitteilungen** | Pushnachrichten |
| **Face ID** | Entsperren auf persönlichen Geräten |
