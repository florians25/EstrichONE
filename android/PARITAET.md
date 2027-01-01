# Parität iOS ↔ Android

Stand: Android 1.0.x gegenüber der iOS-App (ios/EstrichONE, ios/Packages/EstrichCore). Gleiche Funktionen und Abläufe,
Gestaltung nach Material 3 (docs/reengineering/08).

Legende: ✅ umgesetzt · 🟡 teilweise (siehe Bemerkung) · ❌ fehlt noch

## Grundlagen

| Bereich | iOS | Android | Bemerkung |
|---|---|---|---|
| Ersteinrichtung: Server, Anmeldung, Einrichtungscode, Freigabe abwarten | ✅ | ✅ | |
| Zwei-Faktor-Anmeldung, Einmalpasswort wechseln | ✅ | ✅ | |
| Gerätebindung mit Geräteschlüssel (ECDSA P-256), Erneuern mit Signatur | ✅ Secure Enclave | ✅ Android Keystore (StrongBox, wenn vorhanden) | |
| Einrichtung per QR-Code / Einrichtungslink | ✅ | ❌ | Code wird von Hand eingegeben; QR-Scan bräuchte ML Kit (Google-Dienste) oder ZXing |
| Persönliches Gerät oder Poolgerät wählen | ✅ | ✅ | |
| Poolgerät: Benutzerwahl, PIN (6 Ziffern, keine trivialen), 5 Fehlversuche, Sperre nach Inaktivität | ✅ | ✅ | PIN-Tresor PBKDF2-SHA256 + AES-GCM wie ADR 0012 |
| App-Sperre persönliches Gerät (Face ID/Touch ID ↔ BiometricPrompt Klasse 3 / Gerätecode) | ✅ | ✅ | Zeitspanne wählbar, Bildschirminhalt in der App-Übersicht verborgen |
| Sitzungsende durch den Server (Gerät gesperrt/entfernt) | ✅ | ✅ | |
| Abmelden, Gerät zurücksetzen | ✅ | ✅ | |
| Passwort ändern | ✅ | ✅ | |
| Subunternehmerportal (Portalkonto: nur freigegebene Baustellen, Pläne, Dokumente, Hinweise, Termine, Foto-Upload, Rückmeldung) | ✅ | ✅ | online, ohne Abgleich; iOS mit Karte, Android mit Route (docs/subunternehmerportal.md) |
| Demomodus mit Beispieldaten (Server im App-Prozess) | ✅ | ✅ | gleiche Beispieldaten; Störungen vorführen (Backup, Archiv, Wartung) |
| Offline-Datenbank, verschlüsselt | ✅ SQLite + eigene Verschlüsselung | ✅ SQLCipher, Schlüssel per Keystore umhüllt | |
| Synchronisation (Outbox, feldweises Zusammenführen, Upload in Teilen, Pull, Snapshot, RESYNC) | ✅ | ✅ | gleicher Ablauf (docs/sync-protokoll.md), getestet gegen echten Server |
| Abgleich alle 2 Minuten, nach Änderungen, im Hintergrund | ✅ | ✅ | Hintergrund: WorkManager alle 15 Minuten mit Netz |
| Fotos verschlüsselt auf dem Gerät, 7 Tage nach Upload aufbewahrt | ✅ | ✅ | |
| Synchronisationsseite (Warteschlange, abgelehnte Änderungen) | ✅ | ✅ | |
| „Nur Ansicht“ nach längerem Serverausfall | ✅ | 🟡 | Android zeigt „Offline“ und speichert lokal weiter, ohne eigenen Nur-Ansicht-Modus |
| Wartung (503 MAINTENANCE) | ✅ | ✅ | Sperrbildschirm nach Schalter „Apps sperren“, beim Update immer; ohne Sperre Hinweis, Abgleich pausiert |
| Push-Benachrichtigungen | ✅ APNs | 🟡 | Server hat noch kein FCM („Android-Push ist noch nicht eingerichtet“): Postfach wird im Hintergrund abgefragt und als Mitteilung gezeigt; Antippen öffnet das Ziel (Bauakte mit Aufgaben bzw. Dokumenten, Chat, Urlaub, Anträge) |

## Heute

| Funktion | iOS | Android | Bemerkung |
|---|---|---|---|
| Kompakte Kopfzeile: Datum als Unterzeile, Abgleich als Symbol, Glocke mit Zahl, „Demo“ klein rechts | ✅ | ✅ | ab 1.0.34 ohne großen Titel und Leerraum |
| Mein Tag: drei Kennzahlen (Einsätze ab Uhrzeit, offene Aufgaben mit Mängeln, Freigaben bzw. weitere Einsätze) | ✅ | ✅ | `TodayOverview` (unit-getestet) |
| Mitteilungen (Störung, Wartung, Neuigkeiten) als eine Zeile, aufklappbar; Störungen rot, Ausblenden bleibt | ✅ | ✅ | `TodayOverview.noticeSummary` |
| Ausfall-Hinweise Backup/Archiv nur, wenn der Server sie liefert | ✅ | ✅ | |
| Jetzt im Einsatz bzw. Nächster Einsatz als Hauptkarte (Zeit, Status, Adresse, Leistung mit Kennwerten, Kolonne, Fahrzeuge, Hinweise und Zugang) | ✅ | ✅ | Plan offline aus dem letzten Abruf |
| Schnellaktionen der Hauptkarte: Route, Anrufen, Chat, Bauakte; Foto, Tagebuch, Mangel im Menü „⋮“ | ✅ | ✅ | |
| Weitere Einsätze heute als kompakte Zeilen mit Route | ✅ | ✅ | |
| Offene Aufgaben (drei, mit Bauakte) bzw. Aufgaben und Freigaben | ✅ | ✅ | |
| Morgen bzw. Demnächst mit Meine Woche und Wer fährt wohin, Zuletzt geöffnet | ✅ | ✅ | Android: langes Drücken auf Einsatz- und Baustellenzeilen für Route, Foto, Tagebuch, Mangel; Wischen nur iOS |
| Laden: graue Platzhalterzeilen statt Drehkreisel (Listen, Bauakte) | ✅ | ✅ | |
| „Foto“ und „Tagebuch“ im Einsatz öffnen die Bauakte und erfassen dort (Zurück führt in die Bauakte) | ✅ | ✅ | ab 1.0.32 |
| Heute als Liste im Stil der Systemapps: Datum und Begrüßung als großer Titel, alle Einsätze in zeitlicher Reihenfolge, der nächste ausgeklappt mit Route, Anrufen, Chat, Mehr | ✅ | 🟡 | Android behält Hauptkarte und Kopfzeile (Material Design); Begrüßung `TodayHints.greeting` |
| Abschnitt „Hinweise“: Aufgaben und Mängel, Freigaben, wartende Stundenzettel, offenes Material, neue Benachrichtigungen | ✅ | 🟡 | `TodayHints` (unit-getestet); Android zeigt Aufgaben und Freigaben, ohne Stundenzettel und Material |
| iPad: Heute zweispaltig (Liste links, gewählte Seite rechts) | ✅ | ❌ | Android-Tablets nutzen die Telefonansicht |

## Baustelle und Kunde vor Ort (ab 1.0.37)

| Funktion | Android | Bemerkung |
|---|---|---|
| Bauakten der Einsätze von heute bis in 6 Tagen vorab laden (Dokumente bis 25 MB, Vorschaubilder der Fotos), Stand als Symbol oben in der Bauakte (verfügbar, Dokumente werden geladen, nur Daten), Antippen zeigt die Einzelheiten | ✅ | `OfflinePack` im Kern; höchstens 400 MB, Überholtes wird entfernt |
| Übertragungsstand in Worten („3 Fotos warten auf Übertragung“) auf Heute und in der Bauakte | ✅ | `TransferStatus` im Kern |
| Fehlgeschlagene Uploads einzeln mit Grund und „Erneut senden“, Mitteilung „Übertragung prüfen“ | ✅ | |
| Upload im Hintergrund auch nach Beenden der App | ✅ | WorkManager stellt die Sitzung wieder her (nicht auf Poolgeräten: dort braucht es die PIN) |
| Entwürfe für Tagebuch, Mangel, Aufgabe, Notiz, CM-Messung, Erstbegehung, Abnahme | ✅ | `Drafts` im Kern, in der verschlüsselten Datenbank; Unterschriften nur bis zum Neustart |
| Bildschirm bleibt während Erfassung, Kamera und Kundenansicht an | ✅ | |
| App-Shortcuts Foto, Tagebuch, Mangel zur Bauakte des laufenden Einsatzes | ✅ | `QuickShortcut` im Kern |
| Angekommen und Fertig am Einsatz | entfällt | Bewusst entfernt (iPhone und Android): keine Zeiterfassung und kein Abschluss des Einsatzes auf der Heute-Seite |
| Kundenansicht: Fotos im Vollbild, Protokoll mit Unterschrift ohne interne Angaben | ✅ | |

## Mehr

| Funktion | iOS | Android | Bemerkung |
|---|---|---|---|
| Konto und Synchronisation, Kommunikation (Benachrichtigungen, Chat, Teams), Service (Urlaub, IT-Service/Helpdesk, Problem melden) | ✅ | ✅ | Meine Aufgaben, Wer fährt wohin, Meine Woche nur noch auf „Heute“ |
| Selten Gebrauchtes gebündelt | ✅ „Gerät, Server und App“ (Gerät, Server, App-Update, Konto löschen, App zurücksetzen) | ✅ „Einstellungen“ (Sicherheit, Mitteilungen, Darstellung, Info) | |
| Demo beenden | ✅ | ✅ | nur oben links unter „Demo“ |
| Stundenzettel und Akkordpflege: Monatsübersicht, Tage bearbeiten (iPad als Tabelle), Übernehmen auf folgende Tage, Übergabe, Rückgabe, Abschluss, PDF | ✅ | ❌ | online; Rechenregeln in `EstrichCore/Timesheets` wie `web/webapp/util/timesheets.ts`; Android offen (Büroarbeit, vorrangig am iPad und im Web) |

## Baustellen (Bauakten)

| Funktion | iOS | Android | Bemerkung |
|---|---|---|---|
| Liste mit Suche, Filter (Heute, Laufend, Status, Alle) mit Anzahl, „Heute im Einsatz“ zuerst, dann Status und nächster Termin | ✅ | ✅ | `SiteList` (unit-getestet); kompakte Zeilen mit Status-Kennzeichen und nächstem Termin; Suche auch nach Kunde und Kundennummer, Ziehen zum Abgleichen |
| Schnellanlage mit Art, Adresse, Kunde (vorhanden oder neu) – offline | ✅ | ✅ | |
| Dublettenprüfung beim neuen Kunden | ✅ | 🟡 | Hinweis auf ähnliche Kunden aus dem Bestand auf dem Gerät (offline); Serverprüfung `contacts/duplicates` nicht genutzt |
| Aufbau der Bauakte: Kopf mit Aktionsleiste (Route, Anrufen mit Kontaktauswahl, Chat, Einplanen für Planer, Teams), Adresse im Kopf mit Bearbeiten, Nummer links und Status rechtsbündig in derselben Zeile, danach zuerst Wichtigste Angaben kompakt (Bezeichnung links, Wert rechts), Standort (Karte), Hinweise und Zugang als eigener Hinweisblock mit Punkten, Baustellenbedingungen als eigene ruhige Karte (Bezeichnung über der Angabe, Mischplatz mit Fotos), Bemerkungen (Überschrift nur einmal), Fotos und Videos (Vorschauleiste, Alle anzeigen, Foto aufnehmen), dann weitere Hinweise, Kontakte, heute bzw. nächster Termin, Aufgaben und Mängel, Dokumente und Bereiche, Verlauf; leere Abschnitte entfallen (Bemerkungen, Hinweise und Zugang sowie Baustellenbedingungen dann über das Menü erfassen), nichts doppelt | ✅ | ✅ | ab 1.0.77; Punkte aus `OnSiteBoard.siteNotePoints` und `OnSiteBoard.conditionPoints` (Kern, beide Plattformen getestet); der Abschnitt „Ablauf“ ist entfallen (`SiteWorkflow` entfernt) |
| Tablet quer: Ansicht „Bauakte vor Ort“ mit dem Status als farbigem Kennzeichen oben rechts vor „Alle Details“ (Antippen öffnet den Statuswechsel, falls berechtigt), großen Schnellaktionen „Route starten“, „Ansprechpartner anrufen“ (bei mehreren mit Auswahl) und „Tagesbericht“ (dasselbe einfache Formular wie auf dem Telefon; fehlt Adresse oder Telefonnummer, entfällt der Knopf), Erfassen über den bestehenden Knopf „Erfassen“, „Zur Information“ in zwei Spalten (links Kenndaten, Hinweise und Zugang als Hinweisblock und Baustellenbedingungen als ruhige Karte, rechts Standort mit Adresse und Karte, Bemerkungen, Ansprechpartner, weitere Hinweise, heutiger Einsatz, Noch zu tun), rechte Spalte oben „Fotos und Videos“ als Vorschauleiste (Alle anzeigen, Foto aufnehmen), darunter „Zur Bearbeitung“ (nur Aufgaben und Mängel), unter der Information „Zusätzlich erfasst“ (ohne Fotos und Videos, nur wenn heute etwas dazukam); „Alle Details“ bzw. „Vor Ort“ schaltet um (gemerkt) | ✅ | ✅ | Zusammenstellung in `OnSiteBoard` (Kern, beide Plattformen getestet); keine Zeiterfassung, kein Abschluss des Einsatzes |
| Einplanen vom Handy für Planer: in der Bauakte (Aktionsleiste, Menü, „Nächster Termin“) und im Langdruck-Menü der Baustellenliste; kompaktes Blatt mit Tag (Heute, Morgen, Übermorgen, Datum), Kolonne mit Auslastung, Tätigkeit, Uhrzeit, Konfliktprüfung; „Verschieben“ des nächsten Einsatzes | ✅ | ✅ | Android `QuickPlan` in core/DayPlan.kt (unit-getestet), Blatt `QuickPlanSheet` in ui/Dispatch.kt, auch für „Baustelle zuweisen“; gleiche Endpunkte (`POST /planning/batch`), offline vorgemerkt |
| Aktionsreihe „Nächster Termin“ der Bauakte (Einplanen, Mitarbeiter, Verschieben): gleich breite, gleich hohe Knöpfe mit Symbol über einzeiliger Beschriftung, ohne Silbentrennung; bei sehr großer Schrift untereinander über die ganze Breite; gleicher Baustein für die Kontaktaktionen (Anrufen, E-Mail, Route) | ✅ | ✅ | iOS `ActionButtonRow` (Design/Buttons.swift), Android `ActionButtonRow` (ui/Components.kt); Szenen `bauakte-termin`, `bauakte-termin-gross` |
| Schnelländerung Fußbodenheizung aus den Wichtigsten Angaben: bei „Ja“ direkt darunter die Art der Fußbodenheizung (Werteliste, plus „Keine Angabe“), Titel ungekürzt; Anzeige „Ja, <Art>“ in einer Zeile | ✅ | ✅ | allgemein für Felder „nur bei Ja“ (`showIf`); bei „Nein“ bleibt die Art gespeichert und ist ausgeblendet (wie Server und Web); Szene `basisdaten-fbh` |
| „Erfassen“ unten rechts (klappt beim Scrollen ein, verdeckt nichts) | ✅ | ✅ | Blatt mit Fotos zuerst, dann Video, Scan, Datei, Tagebuch, Erstbegehung, CM-Messung, Abnahme, Mangel, Aufgabe, Notiz für diese Bauakte |
| Menü „…“/„⋮“: Basisdaten, PDF, Teams-Chat, Austragen, Stornieren | ✅ | ✅ | Chat und Teams stehen in der Aktionsleiste |
| Per E-Mail senden (Bauakte, Dokument, Abnahmeprotokoll) an Kunde und Beteiligte | ✅ | ✅ | online, gleicher Endpunkt wie das Web (`bauakten/{id}/mail`); Empfänger, Vorlage, Anhänge, Kopie an mich; Recht `mail.send.customer` |
| Rechnungsplan als eigene Seite: Belege mit Bezeichnung, Nummer, Datum, Fälligkeit, Betrag und Status, Summen (Auftrag, berechnet, noch nicht berechnet, bezahlt, offen), Beleg in Lexware Office öffnen | ✅ | 🟡 | `SalesPlanPresentation` im Kern (unit-getestet); Android zeigt nur den Text des Plans |
| Freitexte (Hinweise und Zugang als ein Block, Beschreibung, mehrzeilige Schema-Felder) als Textblöcke mit Überschrift, Links/Telefon antippbar, „Mehr anzeigen“ | ✅ | ✅ | `FreeText` im Kern, unit-getestet |
| Basisdaten: vier Kennwerte direkt (zuerst Estrichart, Dicke, Fläche, Termin), „Alle Basisdaten“ klappt auf | ✅ | ✅ | unit-getestet |
| Angeheftete Notiz, Hinweise nur bei Bedarf; Offene Punkte und neueste Fotos nur, wenn vorhanden | ✅ | ✅ | |
| Basisdaten nach Formular-Schema bearbeiten | ✅ | ✅ | |
| Notizen (anheften, löschen) | ✅ | ✅ | |
| Fotos und Videos (Raster nach Tagen, Großansicht, Beschriftung, Teilen, Löschen) | ✅ | ✅ | |
| Dokumente nach Art, öffnen, scannen, hochladen | ✅ | ✅ | |
| Aufgaben und Mängel (Fälligkeit, abhaken) | ✅ | ✅ | |
| Bautagebuch (Wetter, Temperatur, Personen, Zeiten, Text, Diktat) | ✅ | ✅ | Fotos des Tages werden angehängt |
| Erstbegehung nach Schema (Prüfpunkte, Bemerkungen, Messwerte) | ✅ | ✅ | Zusammenfassung und Pflichtprüfung vor dem Abschluss, Fotos des Tages am Protokoll, PDF ansehen und teilen; Fotos je Prüfpunkt fehlen noch |
| Erstbegehung nicht erforderlich (Hinweiskarte, Protokolle, Rückgängig, offline) | ✅ | ✅ | |
| Angelegt und zuletzt geändert („Angelegt am … um … von …“, „Zuletzt geändert am … von …“) klein unter Wichtigste Angaben bzw. in Vor Ort unter den Kenndaten (ohne Kenndaten am Ende von „Zur Information“), auch offline | ✅ | ✅ | Felder `createdAt`, `createdByName`, `updatedAt`, `updatedByName` aus der Synchronisation; Text im Kern (`createdText`, `updatedText`, beide Plattformen getestet) |
| CM-Messung mit Belegreife | ✅ | ✅ | |
| Abnahme mit Unterschriften Kunde/Auftragnehmer | ✅ | ✅ | geführt in drei Schritten mit Zusammenfassung; Kunde unterschreibt in der Kundenansicht; PDF ansehen, teilen, per E-Mail senden; Freigabelink an den Kunden (`acceptances/{id}/customer-link`) |
| Räume und Flächen (Summen, Stand, bearbeiten) | ✅ | ✅ | |
| Kontakte und Beteiligte | ✅ | ✅ | |
| Bauakte als PDF | ✅ | ✅ | nur mit Verbindung |
| Stornieren mit Begründung | ✅ | ✅ | |
| Verlauf (Historie) | 🟡 | ❌ | |
| Alle Bauakten sehen (online), „Nur ansehen“, „Mich als Beteiligten eintragen“/„Austragen“ | ✅ | ✅ | nicht zugeteilte nur online als Kopf |

## Erfassen

| Funktion | iOS | Android | Bemerkung |
|---|---|---|---|
| Erfassen-Blatt der Bauakte (kein eigener Reiter mehr) | ✅ | ✅ | ab 1.0.32; Baustellenwahl nur noch intern |
| Kamera mit Serienaufnahme | ✅ | ✅ CameraX | Lautstärketaste löst aus |
| Galerie | ✅ | ✅ Photo Picker | ohne Speicherberechtigung |
| Video | ✅ eigene Ansicht | 🟡 | Kamera-App des Geräts |
| Dokument scannen zu PDF | ✅ mit Kantenerkennung | 🟡 | Seiten fotografieren → PDF, ohne automatisches Zuschneiden |
| Standort an Fotos | ✅ | ✅ | auf Wunsch (Kapsel „Standort“ in der Kamera), ohne Google-Dienste |
| Serienfotos mit Art (Vorher, Einbau, Nachher, Mangel, Detail) und Raum bzw. Bereich, für die Serie gemerkt | siehe iOS | ✅ | `PhotoSeries` im Kern, steht in der Beschriftung |
| Geschoss schnell wählen: Auswahlchips (Geschosse der Bauakte zuerst, dann KG, EG, OG, 1. bis 3. OG, DG, Spitzboden, Tiefgarage, Außenbereich; „Weitere …“ nur als Ausweg), darunter die Räume des Geschosses | ✅ Kapseln | ✅ FilterChips | Kamera (Raum oder Bereich), Raum anlegen, CM-Messung (Messort), Mangel und Aufgabe (Ort vor dem Titel), Basisdaten „Geschosse“ (Mehrfachauswahl); Logik `FloorChoice` (iOS) bzw. `Floors` (Android) im Kern |
| Letztes Geschoss je Bauakte gemerkt | ✅ | ✅ | `FloorMemory` im Kern, verschlüsselte Datenbank; Vorschlag für nächstes Foto, nächste Messung, nächsten Raum |

## Kunden

| Funktion | iOS | Android | Bemerkung |
|---|---|---|---|
| Verzeichnis mit Suche | ✅ | ✅ | |
| Kundenkarte (Nummern, E-Mail, Anschrift, Notiz, Bauakten) | ✅ | ✅ | |
| Kunde bearbeiten | ✅ | 🟡 | Name, Anschrift, Webseite, Notiz; Telefonnummern/E-Mails noch nicht |

## Planung

| Funktion | iOS | Android | Bemerkung |
|---|---|---|---|
| Meine Woche | ✅ | ✅ | |
| Kalender auf dem Handy: Kopfzeile mit Monat (öffnet Monatsübersicht), Suche, Heute und Ansicht (Liste, Tag, 3 Tage, Monat; keine Woche am Handy, eine gespeicherte Woche öffnet als Liste), Kalender auswählen als Blatt; Terminplan als Vorgabe überall (Datum links, Karten in Kalenderfarbe, Monats- und Wochentrenner, leere Tage zusammengefasst, endlos in beide Richtungen); Tag und 3 Tage scrollen senkrecht immer flüssig (Anlegen und Verschieben erst nach langem Drücken, iOS über UIKit-Gesten statt einer SwiftUI-Geste, die das Scrollen ab iOS 18 blockierte); gleichzeitige Termine überlappend (später beginnende eingerückt darüber mit Rand und Schatten, fast gleichzeitige nebeneinander, Titelzeile jeder Kachel bleibt frei, Mindestbreite mit Text, sonst Sammelkachel „+3 Termine“), Antippen holt eine teils verdeckte Kachel nach vorn und öffnet sie; jede Kachel mit Titel (ganze Wörter, sonst Kurztitel, nie nur Farbe) und mindestens eine Zeile hoch, aufklappbare ganztägige Leiste, Stundenhöhe per Zwei-Finger-Zoom gespeichert; Anlegen durch Tippen (Viertelstunde) oder langes Drücken und Ziehen, Entwurf verschiebbar (auch auf andere Tage) und in der Länge änderbar, Haptik je Schritt; Monat mit 4 bis 6 Wochen und Titelzeilen je Tag, „+n“, zweites Tippen öffnet den Tag; zuletzt gewählte Ansicht bleibt; Termin, Einsatz und Abwesenheit öffnen sofort als volles Blatt mit Route und Bauakte | ✅ | ✅ | Logik in `CalendarOverlap` (Einzug, Zeichenreihenfolge, Mindestbreite, Titelzeile), `CalendarColumns`, `CalendarTextFit`, `CalendarMonthLayout`, `CalendarDayIndex`, `CalendarAgendaFeed`, `CalendarGridMath`, `CalendarPhone` und `CalendarViewKind` (`available`, `shown`, `restore`; Kern beider Apps, unit-getestet); Scrollen als UI-Test (XCUITest `CalendarUITests.testDayViewScrollsToLateHours`, Compose `CalendarScrollTests`); iPad und Android-Tablet behalten Woche (überlappend) und Seitenleiste |
| Kalender: Wiederholung direkt bei Beginn und Ende (Nie, Täglich, Werktags (Mo bis Fr), Wöchentlich am Wochentag, Monatlich am Tag, Jährlich, Benutzerdefiniert mit alle n Tagen, Wochen, Monaten oder Jahren, Wochentagen, Ende nie, am Datum oder nach n Terminen und Zusammenfassung als Satz), auch beim kurzen Anlegen; im Termin der Wiederholungstext unter der Zeit; Serien bearbeiten als nur dieser, dieser und alle folgenden oder alle (die ganze Serie behält ihren ersten Tag); Einladungen und Zusagen nur mit der Einstellung `settings.calendar.invitationsEnabled` (Standard aus, zwischengespeichert): sonst keine eigene Antwort, keine umrandeten Kacheln, Teilnehmer sind zugeordnete Personen | ✅ | ✅ | Texte und Regeln wie im Web in `CalendarRepeat`, `CalendarRepeatCustom` und `CalendarRepeatChoice` (Kern beider Apps, unit-getestet); Einstellung in `CalendarAgenda` (`invitationsEnabled`) |
| Wer fährt wohin (lesend, Kolonnen mit Einsätzen in Fahrtreihenfolge, Freigabestand) | ✅ | ✅ | beide `GET /planning/day/{day}`; offline der zuletzt geladene Stand |
| Disposition für Planer: zuweisen mit Suche und Tätigkeit, verschieben (Morgen, Übermorgen, +1 Woche, Datum, Kolonne), Uhrzeit, nächster freier Tag, aus dem Plan nehmen, Reihenfolge ziehen, Mitarbeiter/Fahrzeug/Kolonnen tauschen, Freigabe, Konfliktprüfung, offline vormerken | ✅ | ✅ | iOS CrewPlanView/PlanningSheets, Android ui/Dispatch.kt mit Logik in core/DayPlan.kt; Rechte vom Server (`canPlan`, Recht `planning.manage`) |
| Einstieg Disposition: „Disposition heute“ auf Heute unter den Mitteilungen (Planer), Abschnitt „Planung“ in Mehr | ✅ | ✅ | ab 1.0.36 |
| Disposition auf einer Seite: Tag, Personen ohne Einsatz, Einsätze als Karten, Personen je Einsatz (Mehrfachauswahl) oder je Person einteilen, umsetzen, herausnehmen, Einsatz anlegen mit Kolonne und Uhrzeit (auch ohne Personen), verschieben, freigeben, Besetzung übernehmen (Vortag, Vorwoche), Kolonnen und Fahrzeuge als eigene Ansicht, offline vormerken; Tablet mit Personenspalte und Ziehen | ✅ | ✅ | iOS PlanBoardView/PlanBoardSheets mit Logik in EstrichCore DailyStaffing, Android ui/PlanBoard.kt und PlanBoardSheets.kt mit Logik in core/DailyStaffing.kt |
| Interne Bereiche (z. B. VERW): Personen in der Disposition auf einen Bereich einplanen (ganztägig oder Uhrzeit, mehrere Tage, Konflikthinweise), herausnehmen über die Person; Anzeige in Heute („Intern heute“), Meine Woche und Kalender ohne Bauakten-Aktionen | ✅ | ✅ | iOS StaffingQuickSheet/PlanBoardView mit Logik in EstrichCore InternalPlanning, Android ui/StaffingInternal.kt mit Logik in core/InternalPlanning.kt; Bereiche pflegt nur das Web |
| Disposition auf dem Tablet als Kolonnenraster | ✅ | ❌ | Android zeigt auch auf dem Tablet die Liste (lesbar begrenzt) |
| Urlaub: Konto, Anträge, Vorschau mit Feiertagen, Genehmigen | ✅ | ✅ | |
| Urlaub: Vertretung wählen, Änderungsantrag zu genehmigtem Urlaub | ✅ | ✅ | Demomodus rechnet Feiertage (Bayern) heraus |
| Tankbelege: Beleg fotografieren, Fahrzeug vorbelegt (Dispo), offline über die Outbox, eigene Belege mit Status | ✅ | ✅ | iOS Dokumentkamera, Android Kamera-App bzw. Galerie |
| Tankbelege: Betrag, Liter, Datum aus dem Foto vorschlagen (Texterkennung auf dem Gerät) | ✅ Vision | ❌ | bräuchte Google ML Kit (neue, schwere Abhängigkeit) |
| Material der Bauakte im Vollbild: eine Position je Eingabe mit Material (auch diktiert), Menge und Einheit, Geschoss für neue Positionen; „Aus Artikeln wählen“ und „Letzte Liste übernehmen“ nachrangig; Menge und Einheit direkt in der Zeile; Reiter „Bisher erfasst“ mit Offen, Aus Lager, Bestellt, Abgelehnt; Büro erledigt mit „Bestellt“ oder „Aus Lager“, „Wieder öffnen“ nimmt zurück; „Erfassen“ legt alle Positionen in die Outbox; iPad mittig in lesbarer Breite, Android-Tablet zweispaltig | ✅ | ✅ | ab 1.1.16, Einzeleingabe ab 1.1.17; MaterialEntryParser.single (gleiche Testfälle, auch im Web), ShoppingBasket, ShoppingNote und ShoppingOverview im Kern beider Apps; Schließen mit offenen Positionen fragt nur iOS nach |
| Mehr: Materialbedarf aller Baustellen mit Auswahl Offen, Bestellt, Aus Lager, Alle, Suche und „Bestellt“ in der Zeile | ✅ | ✅ | ab 1.1.16; MaterialOverview im Kern beider Apps |
| Material: Reiter Sand, Zement, Dämmung, Sonstiges mit üblicher Einheit über dem Textfeld; Kästchen „Bestellt“ und freies Feld „Bestellt bei“ mit Vorschlägen auf „Ihrer Liste“, im Reiter „Bisher erfasst“, in der Bearbeitung und in der Liste aller Baustellen | ✅ | ✅ | ab 1.1.17; Werteliste materialGroup, MaterialGroup und MaterialMerchants im Kern beider Apps, gleiche Testfälle auch im Web |
| Ausgleich Bodenplatte zusätzlich zur Estrichart: Basisdaten, Wichtigste Angaben, Anlage einer Bauakte | ✅ | ✅ | ab 1.1.17; Werteliste baseLeveling |
| „Material erfassen“: Aktionsleiste der Bauakte, Erfassen der Bauakte, Heute (Menü der Einsatzkarte, Weitere Aktionen mit Baustellenauswahl); nur mit Modul „Bestellungen“ und Recht, mit Leserecht nur Ansicht | ✅ | ✅ | MaterialAccess, ShoppingSuggestions und ShoppingOverview im Kern beider Apps |
| Materialliste der Bauakte als PDF ansehen und teilen | ✅ QuickLook | ✅ Teilen | braucht Verbindung |

## Kommunikation

| Funktion | iOS | Android | Bemerkung |
|---|---|---|---|
| Chat: Unterhaltungen, Verlauf, Senden, Antworten, Reaktionen, Bearbeiten, Löschen | ✅ | ✅ | |
| Chat: eigener Reiter unten mit Ungelesen-Zahl | ✅ | ✅ | ab 1.0.32 |
| Chat im Messenger-Muster: Liste mit rundem Bild, Name fett, letzte Nachricht mit „Sie:“/Absender, Häkchen und Symbol (Foto, Dokument, Standort), Zeit (Uhrzeit, Gestern, Wochentag, Datum), runder Zähler in Akzentfarbe, stumm, Erwähnung; Verlauf mit Blasen (iOS wie die App Nachrichten: Akzentfarbe mit weißer Schrift bzw. systemGray5, Schwänzchen an der letzten Blase; Android Material 3: primaryContainer bzw. Fläche, Schwänzchen an der ersten Blase), Gruppierung, farbiger Name je Person, Datums-Trenner, Zitat mit farbigem Balken, Reaktions-Kapsel; Eingabe iOS mit Plus links und arrow.up.circle.fill im Feld, Android mit Büroklammer und rundem Senden bzw. Mikrofon; Kopfzeile mit Bild und Mitgliedern | ✅ | ✅ | ab 1.0.58; `ChatPresentation` im Kern (Zeitformat, Datums-Trenner, Gruppierung, Farbe je Person); Häkchen der letzten Nachricht vom Server (`lastMessage.status`); Neuer Chat: iOS oben rechts, Android FAB; Wischaktionen (gelesen, stumm) und Anheften nur iOS |
| Chat: keine Dateien/Fotos mehr senden, Hinweis „Dateien und Fotos tauschen Sie über Microsoft Teams aus.“ (iOS im Plus-Menü, Android über dem Eingabefeld; mit „In Teams öffnen“, wenn Teams im Einsatz) | ✅ | ✅ | `ChatComposerPolicy`; Ziel aus `teamsWebUrl` der Unterhaltung (Server ab 1.0.32) |
| Chatliste ohne Erklärtexte: keine Fußzeile, kein Teams-Hinweis in der Liste, leere Liste als Systemhinweis, „Hinweise zum Chat“ im Menü oben | ✅ | ❌ | iOS ab dieser Version; Android zeigt Hinweise noch in der Liste |
| Chat: Standort senden (eigener Standort nach Freigabe, Baustellenadresse) | ✅ | ✅ | ab 1.0.32 |
| Chat: Fotos und Dokumente älterer Nachrichten ansehen/öffnen, Standort ansehen | ✅ | ✅ | |
| Chat: Diktat | ✅ | ✅ Android-Spracheingabe | |
| Microsoft Teams: „In Teams öffnen“ (Bauakte und Heute im Menü, Mehr), Chat-Archiv im Modus „Microsoft Teams“ | ✅ | ✅ | Teams-App per `msteams:`, sonst Browser |
| Chat: Einzelchat starten, Info (Mitglieder, Stummschalten) | ✅ | ✅ | |
| Chat: Gruppen anlegen, Weiterleiten, Anheften, Suche, Medienübersicht | ✅ | ❌ | API im Kern teils vorhanden |
| Chat: Echtzeit | ✅ SSE | 🟡 | Abfrage alle 5 s im Verlauf, 15 s in der Liste |
| Chat: Ausgang offline (Nachrichten später senden) | ✅ | ❌ | ohne Netz schlägt das Senden sichtbar fehl |
| Postfach (Benachrichtigungen, gelesen, alle gelesen, Ziel öffnen) | ✅ | ✅ | |
| Mitteilungseinstellungen je Ereignis | ✅ | ✅ | |
| Meldungen an die IT (melden, Liste, Verlauf, antworten, wieder öffnen) | ✅ | ✅ | Anhänge (Bildschirmfotos) fehlen |

## Gestaltung und Bedienung

| Thema | Android |
|---|---|
| Navigation | Eigene Leiste mit Heute, Baustellen, Chat, Kunden, Mehr (gewählter Reiter mit gelbem Strich): unten auf Telefonen, seitlich auf Tablets; Liste + Detail nebeneinander ab 840 dp |
| Hell/dunkel | beide, wählbar (System/Hell/Dunkel); optional Systemfarben (Material You) nur für Flächen |
| Große Schrift | folgt der Systemschriftgröße |
| Schaltflächen | Material-3-Standard: Button und OutlinedButton 40 dp hoch mit Tippfläche 48 dp, Beschriftung in Standardschrift (wie iOS: 40 bzw. 34 pt sichtbar, Tippfläche 44 pt); Schnellaktionen 56 dp; „Erfassen“ als Liste statt Kacheln |
| Zurück | Predictive Back (enableOnBackInvokedCallback), eigener Stapel je Reiter |

## Tests

- `android/core`: JUnit 5 – Synchronisation gegen den Demoserver (Erstabgleich, offline anlegen, Upload, Zusammenführen,
  Ablehnung, Sichtbarkeit), Systemhinweise (wie iOS), PIN-Tresor, Benachrichtigungsziele; gegen den echten Server
  (`scripts/test-core-against-server.sh`, CI „Kern (Kotlin) gegen echten Server“) inklusive Offline-Sync mit Foto-Upload
  und zweitem Gerät.
- `android/app`: Roborazzi-Screenshots (Robolectric, ohne Emulator) Telefon und Tablet, hell und dunkel.

## Offen (Reihenfolge nach Nutzen auf der Baustelle)

1. Chat-Ausgang offline und Echtzeit (SSE), Gruppen anlegen
2. Fotos an Prüfpunkten
3. Ankunft und Abschluss am Einsatz an den Server melden (braucht ein Feld bzw. einen Endpunkt in der Planung)
4. QR-Code bei der Einrichtung
5. FCM, sobald der Server Android-Push anbietet
6. Stundenzettel und Akkordpflege, Hinweise „Stundenzettel“ und „Material“ auf Heute
