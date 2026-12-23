# Die App für Android

Für Android-Smartphones und -Tablets gibt es EstrichONE als eigene App. Sie arbeitet mit demselben Server und denselben
Bauakten wie die App für iPhone und iPad, ist nach Android-Art gestaltet (Material 3) und kann auch ohne Verbindung
arbeiten. Dieser Anhang beschreibt Aufbau und Unterschiede.

## Aufbau

Unten (auf Tablets links) stehen fünf Bereiche: **Heute**, **Baustellen**, **Chat**, **Kunden** und **Mehr**. Der Chat ist
direkt erreichbar, eine Zahl zeigt ungelesene Unterhaltungen. Ohne Chat-Recht oder bei ausgeschaltetem Chat entfällt er.

**Erfassen gibt es nur in der Bauakte.** Unten rechts in jeder Bauakte steht **Erfassen**; beim Scrollen klappt der
Knopf auf das Plus-Symbol ein und verdeckt keinen Inhalt. **Erfassen** öffnet alle Erfassungen für genau diese Baustelle,
**Fotos aufnehmen** steht an erster Stelle, danach Aus Galerie, Video, Dokument scannen, Datei hochladen, Bautagebuch,
Erstbegehung, CM-Messung, Abnahme, Mangel melden, Aufgabe anlegen und Notiz schreiben. So ist immer klar, zu welcher
Baustelle ein Foto oder Eintrag gehört. Auf **Heute** stehen **Foto aufnehmen**, **Bautagebuch** und **Mangel melden**
im Menü **⋮** der Einsatzkarte; sie öffnen die Bauakte und erfassen dort, **Zurück** führt in die Bauakte.

| Bereich | Funktionen |
|---|---|
| **Einrichtung** | Serveradresse, Anmeldung mit Anmeldename oder E-Mail und Passwort, optional **Einrichtungscode**, Zwei-Faktor-Anmeldung, persönliches Gerät oder Poolgerät mit PIN |
| **Heute** | Kopfzeile mit Datum, Kalender, Abgleich (Wolkensymbol) und Benachrichtigungen; Mitteilungen der Verwaltung als eine Zeile (Störungen rot, antippen klappt die Liste auf); für Planer **Disposition heute**; **Meine Einsätze heute** aus der Tagesbesetzung: der laufende bzw. nächste Einsatz als Hauptkarte mit **Route**, **Anrufen**, **Chat** und **Bauakte** und den Mitarbeitenden im Einsatz, weitere Einsätze kompakt; **Nächste Einsätze** mit **Meine Woche** und (ohne Recht zur Planung) **Wer fährt wohin**; für Planer **Alle Einsätze heute** mit Besetzung und **Besetzung planen**; **Offene Aufgaben** bzw. **Aufgaben und Freigaben**; Zuletzt geöffnet |
| **Baustellen** | Suche nach Nummer, Bauvorhaben, Ort und Kunde, Filter **Heute**, **Laufend**, je Status (nur Status mit Bauakten, z. B. **Beauftragt**, **In Ausführung**, **Zur Abschlussprüfung**), **Archiv** und **Alle** mit Anzahl; heute eingeplante Baustellen zuerst, dann nach Status und nächstem Termin; je Zeile Nummer, Status, Bauvorhaben, Ort, Kunde und nächster Termin; **Neue Bauakte** (auch offline) |
| **Bauakte** | Aufbau nach dem Arbeitsablauf (siehe unten), unten rechts **Erfassen** |
| **Chat** | Liste wie im Messenger (Bild, Name, letzte Nachricht mit „Sie:“, Häkchen und Symbol, Zeit, runder Zähler), Suche, **Neuer Chat** unten rechts; Verlauf mit Sprechblasen, Datums-Trennern und gruppierten Nachrichten; Text, Diktat über das runde Mikrofon, **Standort teilen** über die Büroklammer (eigener Standort oder Baustellenadresse), Antworten, Reaktionen; Hinweis „Dateien und Fotos tauschen Sie über Microsoft Teams aus.“ mit **In Teams öffnen** |
| **Kunden** | Kundenliste mit Suche, Kundenakte mit **Anrufen**, **E-Mail**, **Route**, **Anschrift bearbeiten** (mit dem Recht **Kunden bearbeiten**) und Bauakten |
| **Mehr** | Benachrichtigungen, Microsoft Teams, **Planung** (**Disposition** bzw. **Wer fährt wohin**, für Planer **Tagesbesetzung**, **Meine Woche**), Urlaub, Tankbelege, IT-Service/Helpdesk, Problem melden, Synchronisation, Einstellungen |
| **Disposition** | Für Planer wie auf dem iPhone: Tagesleiste mit Kalender, Freigabestand, Kolonnen mit Einsätzen in Fahrtreihenfolge, Menü **⋮** je Einsatz, **Anpassen** je Kolonne (Baustelle zuweisen, Reihenfolge ändern, Mitarbeiter, Fahrzeug oder Kolonnen tauschen), **Freigabe**; oben rechts **Tagesbesetzung planen** für den gewählten Tag; ohne Verbindung vorgemerkt (Kapitel 6) |
| **Tagesbesetzung** | Für Planer: Personen je Tag den Einsätzen zuteilen, mit Vortag und Folgetag, Einsätzen nach Kolonne, Auswahl mit Suche und Status, **Besetzung übernehmen**, **Ohne Einsatz** und **Intern einplanen** (Symbol Gebäude: Bereich wie VERW, Personen, ganztägig oder Uhrzeit; Kreuz nimmt heraus); auf Tablets zweispaltig mit Ziehen und Ablegen (siehe unten) |

Listen auf **Heute**, **Baustellen**, **Chat** und **Kunden** aktualisieren Sie, indem Sie die Seite nach unten ziehen.

**Aufbau der Bauakte.** Von oben nach unten:

1. **Kopf**: links die Nummer, rechts in derselben Zeile der Status (antippen ändert ihn), darunter Bauvorhaben und Adresse, darunter die Aktionsleiste **Route**,
   **Anrufen** (bei mehreren Kontakten mit Auswahl: Ansprechpartner vor Ort, Kunde, Bauleiter und weitere Beteiligte),
   **Chat** der Baustelle, für Planer **Einplanen** und **Teams**, wenn die Bauakte mit Microsoft Teams verknüpft ist.
   Neben der Adresse öffnet der Stift **Baustellenadresse** (Straße, PLZ und Ort, mit dem Recht **Bauakten bearbeiten**);
   nach dem Sichern ermittelt der Server den Standort aus der Adresse, ein von Hand gesetzter bleibt.
2. **Wichtigste Angaben**: die Kennwerte kompakt, Bezeichnung links und Wert rechts (ohne Eintrag „Keine Angabe“),
   dazu die Räume mit Gesamtfläche; **Alle Basisdaten** klappt die übrigen Felder auf, **Bearbeiten** öffnet ein Blatt
   nur mit den Wichtigsten Angaben, ein Tipp auf eine Zeile ändert genau diese Angabe.
3. **Standort**: Herkunft des Standorts, Antippen zeigt ihn in der Karten-App; Hinweise und **Standort aus Adresse
   übernehmen** wie unter iOS.
4. **Hinweise und Zugang** als eigener, farbig hinterlegter Hinweisblock mit Punkten; **Bearbeiten** öffnet nur dieses Feld.
5. **Baustellenbedingungen** als eigene, ruhige Karte (je Zeile die Bezeichnung über der Angabe): Zugang zum Gebäude, Anlieferung,
   Mischplatz (mit Fotos), Wasser, Strom und Restsand; **Bearbeiten** öffnet nur die Baustellenbedingungen.
6. **Bemerkungen**; **Bearbeiten** öffnet ein Blatt nur mit den Bemerkungen.
7. **Fotos und Videos**: die neuesten Aufnahmen als Leiste, **Alle anzeigen** und **Foto aufnehmen**.
8. **Hinweise**: weitere mehrzeilige Felder, **angeheftete Notizen**, **Noch zu tun** aus dem letzten Tagesbericht, bei
   Bedarf der Hinweis auf eine fehlende Erstbegehung.
9. **Kontakte**: eingeklappt eine Zeile mit allen Namen, aufgeklappt je Kontakt Rolle, Telefonnummer und Anruf.
10. **Heute auf der Baustelle** bzw. **Nächster Termin**: Tag und Uhrzeit, Tätigkeit, Kolonne mit Besetzung, Fahrzeuge.
   Planer sehen den nächsten Einsatz jeder Kolonne und darunter **Einplanen** und **Verschieben**.
11. **Offene Aufgaben und Mängel**, Mängel zuerst; der Kreis hakt einen Punkt ab.
12. **Dokumente und Bereiche**: Dokumente, Bautagebuch, Notizen, Protokolle, Erstbegehung und Räume mit Anzahl.
13. **Verlauf** (neueste Einträge im Bautagebuch).

Abschnitte ohne Inhalt entfallen; fehlende Bemerkungen, Hinweise und Zugang oder Baustellenbedingungen erfassen Sie über
**⋮** mit **Bemerkungen hinzufügen**, **Hinweise und Zugang erfassen** bzw. **Baustellenbedingungen erfassen**.

Einen eigenen Abschnitt zum Ablauf gibt es nicht mehr. Erstbegehung, CM-Messung und Abnahme erfassen Sie über
**Erfassen** unten rechts oder unter **Dokumente und Bereiche**.

Ganz oben rechts steht neben **⋮** ein kleines Symbol zur Verfügbarkeit ohne Netz: grün bedeutet, die Bauakte liegt
vollständig auf dem Gerät; sonst werden Dokumente noch geladen oder es liegen nur die Daten vor. Antippen zeigt die
Einzelheiten. Unter **⋮** stehen für Planer Einplanen und Einsatz verschieben, außerdem Basisdaten erfassen,
Baustellenadresse bearbeiten, Bauakte als PDF, Chat mit dem Team in Teams, Austragen und Stornieren.

**Einplanen vom Handy.** Planer (Recht zur Planung) planen eine Baustelle direkt ein: in der Bauakte über **Einplanen**
oder in der Liste **Baustellen** durch langes Drücken auf die Zeile. Das Blatt fragt nur das Nötige ab: **Tag** (Heute,
Morgen, Übermorgen oder Datum), **Kolonne** mit der Auslastung des Tages (zum Beispiel „2 Einsätze“), **Tätigkeit** (nach
dem Stand der Bauakte vorgeschlagen) und auf Wunsch die **Uhrzeit**. Konflikte prüft die App vor dem Speichern, sie
verhindern das Einplanen nicht. Nach **Einplanen** bestätigt die App den Tag und **Nächster Termin** zeigt den Einsatz.
**Verschieben** setzt den nächsten Einsatz auf einen anderen Tag, eine andere Kolonne oder eine andere Uhrzeit. Ohne
Verbindung gilt der zuletzt geladene Tagesplan und die Änderung wird vorgemerkt; liegt für den Tag kein Plan auf dem
Gerät, sagt das Blatt das. **Baustelle zuweisen** in der Disposition nutzt dasselbe Blatt, Kolonne und Tag sind dort
vorbelegt.

**Tagesbesetzung planen.** Personen gehören nicht fest zu einer Kolonne; wer an einem Tag bei welchem Einsatz arbeitet,
legt die Tagesbesetzung fest (Kapitel 6, „Tagesbesetzung planen“). Planer öffnen sie auf **Heute** unter **Alle Einsätze
heute** mit **Besetzung planen**, unter **Mehr** → **Planung** → **Tagesbesetzung** oder in der Disposition über das
Personensymbol oben rechts (dort mit dem gewählten Tag).

- Oben wechseln die Pfeile zum **Vortag** bzw. **Folgetag**, ein Tipp auf das Datum öffnet den Kalender.
- Die Einsätze stehen **nach Kolonne** gruppiert (Einsätze ohne Kolonne zuletzt), je mit Uhrzeit, Bauvorhaben,
  Tätigkeit und den eingeteilten Personen. **Niemand eingeteilt** steht in Rot, Konflikte wie **bereits eingeteilt**,
  **abwesend** oder **Termin** in Orange direkt bei der Person.
- **Person einteilen** öffnet ein Auswahlblatt mit Suche: zuerst **Frei**, dann **Bei anderem Einsatz**, zuletzt
  **Abwesend**, jeweils mit Hinweis. Ist die Person schon bei einer anderen Kolonne eingeteilt, fragt die App, ob Sie sie
  **zusätzlich einteilen** oder **hierher umsetzen** möchten. Einsätze derselben Kolonne am Tag gelten als Tour und nicht
  als Doppelbelegung.
- Das Menü **⋮** neben einer Person bietet **Umsetzen nach** (anderer Einsatz) und **Herausnehmen**.
- Unter **Ohne Einsatz** stehen alle verfügbaren Personen ohne Einsatz, darunter die abwesenden. Das Plus neben einer
  Person teilt sie einem Einsatz zu.
- **Besetzung übernehmen** (Symbol oben rechts) übernimmt wie im Web die Besetzung **vom vorherigen Arbeitstag** oder
  **aus der Vorwoche auf diese Woche**. **Nur leere** lässt bereits besetzte Einsätze unverändert, **Alle ersetzen**
  überschreibt sie.
- **Tablet:** Die Seite ist zweispaltig, links die Einsätze, rechts die Personen (**Ohne Einsatz**, **Eingeteilt**,
  **Abwesend**). Lange drücken und auf einen Einsatz ziehen teilt eine Person ein; eine Person aus einem Einsatz auf einen
  anderen gezogen wird umgesetzt. Der Einsatz unter dem Finger ist umrandet.

Der Server prüft jede Änderung; seine Hinweise erscheinen oben in der Liste, die Einteilung bleibt trotzdem bestehen.
Ohne Verbindung zeigt die Seite den zuletzt geladenen Stand des Tages; Einteilen, Umsetzen und Herausnehmen werden vorgemerkt und
beim nächsten Laden gesendet (Zeile **… vorgemerkt**, **Anzeigen** listet sie). **Besetzung übernehmen** geht nur mit
Verbindung.

**Mitarbeiter einplanen** aus der Bauakte: Planer finden im Menü **⋮** der Bauakte **Mitarbeiter einplanen**. Das Blatt
bietet **Heute**, **Morgen**, **Übermorgen** und den Tag des nächsten Einsatzes, darunter alle Mitarbeiter zum Ankreuzen
(frei zuerst, mit Stand und Hinweisen). Hat die Baustelle an dem Tag schon einen Einsatz, ergänzt **Einplanen** dort die
Personen; sonst entsteht ein Einsatz ohne Kolonne ab 7:00 Uhr mit der Tätigkeit nach dem Stand der Bauakte. Mehrere Tage
und die Auswahl der Baustelle aus Heute oder der Disposition gibt es bisher nur auf iPhone und iPad.

**Freitexte in der Bauakte.** **Hinweise und Zugang** (farbig markiert), Beschreibung und eigene mehrzeilige Felder
Ihres Betriebs stehen als eigene Karten mit Überschrift. Zeilenumbrüche bleiben erhalten, Links,
E-Mail-Adressen und Telefonnummern lassen sich antippen, lange Texte zeigen zuerst den Anfang (**Mehr anzeigen**). Der
Stift öffnet **Basisdaten erfassen** im Schritt **Freitexte**.

**Neue Bauakte.** Im Schritt **Wie sieht es vor Ort aus?** nimmt **Foto aufnehmen** die Fotos zum Mischplatz direkt mit
der Kamera auf, **Aus der Galerie** übernimmt vorhandene Bilder. Beim ersten Mal fragt Android nach dem Zugriff auf die
Kamera. Die Fotos erscheinen als Vorschaubilder (das Kreuz entfernt eines) und werden nach dem Anlegen mit der Bauakte
gespeichert und im Hintergrund übertragen, auch ohne Verbindung.

**Basisdaten erfassen.** Wie auf dem iPhone Schritt für Schritt: **Objekt und Estrich** (mit Bauvorhaben und Adresse),
**Baustellenbedingungen**, **Termine**, **Beteiligte** (zum Ansehen und Anrufen; Beteiligte pflegt das Büro) und
**Freitexte**. Fortschritt mit markierten Lücken, große Kacheln, **Ja**, **Nein**, **Keine Angabe**, Minus und Plus für
Zahlen, Fotos zum Mischplatz mit **Foto aufnehmen** oder aus der Galerie, Diktat bei Texten. Der Entwurf wird laufend
gesichert, die Zurück-Geste geht einen Schritt zurück, **Schließen** fragt bei Änderungen nach. **Alles auf einer Seite**
oben rechts zeigt alle Schritte untereinander. Auf Tablets stehen die Schritte links und der Schritt rechts.

**Dateien und Fotos im Chat.** Im EstrichONE-Chat senden Sie Text und Standort. Dateien und Fotos tauschen Sie über
Microsoft Teams aus; **In Teams öffnen** führt in den Teams-Chat der Baustelle (wenn verknüpft) bzw. nach Teams. Ältere
Fotos und Dokumente im Chat bleiben sichtbar. Fotos zur Baustelle erfassen Sie in der Bauakte.

Die Anmeldung ist wie unter iOS an das Gerät gebunden: Der Geräteschlüssel liegt im Android Keystore (wo vorhanden im
Sicherheitschip StrongBox), die Anmeldung wird verschlüsselt gespeichert und nicht in ein Cloud-Backup übernommen.

## Auf der Baustelle und beim Kunden

**Ohne Netz arbeiten.** Die Bauakten Ihrer Einsätze von heute und der nächsten sechs Tage lädt die App vorab vollständig:
Daten, Kontakte, Hinweise und Protokolle kommen mit dem Abgleich, dazu die Dokumente (Pläne, Aufträge, bis 25 MB je Datei)
und die Vorschaubilder der neuesten Fotos. Das Symbol oben rechts in der Bauakte zeigt den Stand, Antippen nennt
die Zahl der geladenen Dokumente. Was zu keinem kommenden Einsatz mehr gehört, entfernt die App wieder. Eigene Aufnahmen sind davon nie betroffen.

**Archivierte Dateien.** Fotos und Dokumente ausgelagerter Bauakten tragen ein kleines Archiv-Symbol. Vorschaubilder
erscheinen wie gewohnt, beim Öffnen steht „Wird aus dem Archiv geladen …“. Vorab geladen werden sie nicht; das Symbol
rechts in der Dokumentzeile macht ein Dokument **Offline verfügbar**, erneutes Antippen gibt es wieder frei.

**Übertragung.** Alles Erfasste liegt zuerst verschlüsselt auf dem Gerät. Wartet etwas, zeigen **Heute** und die Bauakte
eine ruhige Zeile, zum Beispiel „3 Fotos warten auf Übertragung“. Die App sendet automatisch: nach jeder Änderung, alle
zwei Minuten und im Hintergrund, auch wenn sie geschlossen wurde. Lehnt der Server eine Datei ab, wird die Zeile rot und
Android zeigt die Mitteilung **Übertragung prüfen**. Unter **Synchronisation** stehen die Dateien einzeln mit dem Grund,
**Erneut senden** wiederholt den Versuch.

**Serienfotos.** Die Kamera bleibt für mehrere Aufnahmen offen. Oben wählen Sie die Art (Vorher, Einbau, Nachher, Mangel,
Detail) und den Raum oder Bereich: erst das Geschoss, dann den Raum, je mit einem Tipp auf ein Auswahlfeld (wie auf
dem iPhone, siehe **Geschoss schnell wählen** in Kapitel 4). Die Wahl gilt für alle folgenden Fotos und steht in ihrer
Beschriftung; das Geschoss schlägt die App auch bei der nächsten Messung und beim nächsten Raum vor. **Standort an** speichert die Position mit, die Uhrzeit wird immer gespeichert. Fotos werden
für das Mobilfunknetz verkleinert (längste Kante 2560 Pixel). Ausgelöst wird auch mit der Lautstärketaste.

**Schnellzugriffe.** Langes Drücken auf das App-Symbol bietet **Foto**, **Tagebuch** und **Mangel**. Die App öffnet
dafür die Bauakte des laufenden bzw. nächsten Einsatzes von heute. Ohne Einsatz wählen Sie die Baustelle. Langes Drücken
auf einen Einsatz oder eine Baustelle in den Listen bietet Route, Foto, Bautagebuch und Mangel.

**Bautagebuch erweitert.** Der Eintrag folgt dem Formular **Bautagebuch** der Stammdaten wie auf dem iPhone:
Personal aus der Einsatzplanung mit Stunden (änderbar, **Person** ergänzt), Geräte als Chips, Leistungen durch
Antippen der Räume, Behinderungen mit **Behinderungsanzeige gestellt**, eigene Baustellenwerte
(Zahlen mit Plus und Minus, Ja/Nein, Auswahl als Kacheln), optional die Unterschrift der Bauleitung und ganz am Ende
Materialeingang und Wetter, beide eingeklappt mit einer Kurzzeile (Antippen zeigt die Lieferungen bzw. Wetterlage,
Temperaturen, Niederschlag und Wind). Die Liste der Einträge zeigt weder Lieferungen noch Wetter. **Bericht** oben im Bereich Bautagebuch erstellt das PDF (Bautagebuch oder
Behinderungsprotokoll, Tag, Zeitraum oder ganze Bauakte, Elemente wählbar) und öffnet es zum Drucken oder gibt es
mit **Teilen** weiter.

**Bautagebuch ansehen und ergänzen.** Auf dem Telefon zeigt die Liste je Eintrag Datum, Verfasser, Tätigkeit,
Personen und Stunden sowie die Zahl der Aufnahmen; oben filtern Zeitraum und Verfasser. Ein Tipp öffnet den Eintrag mit
allen Angaben, Fotos und Videos, Kurzfragen und Unterschrift. Dort stehen **Ergänzen** (Fotos oder Notiz nachtragen),
**Bearbeiten** (eigener Eintrag am selben Tag) und **PDF** (Bericht des Tages teilen). **Wie im letzten Bericht**
übernimmt im neuen Eintrag Personal und Stunden des letzten Berichts.

**Materialanforderung.** Wie auf dem iPhone mit den Reitern **Anfordern** und **Stand**, Kacheln für häufiges Material, Lieferart (Lieferung
Baustelle oder Abholung Lager), Wunschtermin, Bemerkung und optionalem Foto im Blatt der Position, dazu der Verlauf
des Stands. Langes Drücken bietet **Erneut anfordern** und, solange das Büro noch nicht entschieden hat,
**Zurückziehen**.

**Fotos und Videos im Bautagebuch.** Im Eintrag nehmen Sie mit **Foto** und **Video** direkt auf oder wählen über
**Galerie** bis zu zehn Aufnahmen aus (Android-Fotoauswahl, ohne Speicherberechtigung). Videos sind höchstens 2 Minuten
lang und werden vor dem Speichern verkleinert. Die Aufnahmen liegen sofort in der Bauakte und werden im Hintergrund
übertragen; das Kreuz in der Vorschau löst sie nur aus dem Eintrag.

**Entwürfe.** Bautagebuch, Mangel, Aufgabe, Notiz, CM-Messung, Erstbegehung und Abnahme sichern Ihre Eingaben laufend.
Nach einem Abbruch, einem Anruf oder einem Neustart der App steht beim Öffnen **Entwurf wiederhergestellt**,
**Verwerfen** beginnt neu. Während der Erfassung bleibt der Bildschirm an. Diktieren können Sie in allen Textfeldern
mit dem Mikrofon.

**Abnahme mit dem Kunden.** Die Abnahme führt in drei Schritten: Leistung, Ergebnis, Vorbehalte und Fotos, dann die
Unterschriften, zuletzt die Zusammenfassung mit dem, was noch fehlt. **Kunde unterschreibt** öffnet die Kundenansicht:
Der Kunde sieht nur das Protokoll, trägt seinen Namen ein und unterschreibt mit dem Finger. Nach dem Abschluss erstellt
der Server das Protokoll als PDF. In der Abnahme stehen dann **Protokoll ansehen**, **Teilen** und **An Kunden**. Mit dem
Recht **E-Mails an Kunden senden** öffnet **An Kunden** das Blatt **Per E-Mail senden** (Firmenkonto, Signatur, Verlauf
der Bauakte, wie auf dem iPhone), sonst die E-Mail-App des Geräts mit dem PDF im Anhang. Fehlt die Unterschrift des Kunden, schickt **Freigabelink an den Kunden senden** ihm einen
befristeten Link. Die Erstbegehung zeigt vor dem Abschluss ebenfalls eine Zusammenfassung und verlangt, dass jeder
Prüfpunkt bewertet ist, das Protokoll gibt es danach als PDF zum Ansehen und Teilen.

**Per E-Mail senden.** Im Menü **⋮** der Bauakte steht **Per E-Mail senden**, in den Dokumenten hat jede übertragene
Datei rechts ein Briefsymbol. Das Blatt zeigt Empfänger, Vorlage, Betreff, Text und Anhänge wie auf dem iPhone und
funktioniert nur mit Verbindung.

**Kundenansicht für Fotos.** In den Fotos der Bauakte öffnet das Symbol **Kundenansicht** die Bilder im Vollbild zum
Durchblättern, ohne Navigation, Beschriftungen und Aktionen. So zeigen Sie dem Kunden das Gerät, ohne dass Internes zu
sehen ist.

## Unterschiede zur App für iPhone und iPad

- Pushnachrichten kommen noch nicht über Google: Die App fragt das Postfach im Hintergrund ab und zeigt Mitteilungen.
- Im Chat fehlen Gruppen anlegen, Weiterleiten, Anheften, Suche und der Ausgang ohne Verbindung.
- Einrichtung per QR-Code, Fotos je Prüfpunkt der Erstbegehung und der Verlauf der Bauakte fehlen noch.
- Ankunft und Abschluss eines Einsatzes werden nicht an den Server gemeldet, sondern für das Bautagebuch vorgeschlagen.
- Listenzeilen bieten ihre Aktionen über langes Drücken, nicht über Wischen.
- Videos nimmt die Kamera-App des Geräts auf, gescannte Seiten werden nicht automatisch zugeschnitten. Abgespielt
  werden Videos in der App mit Ton (Medienlautstärke); andere Wiedergaben wie Musik pausieren so lange.

## Installieren und aktualisieren

Die Android-App kommt von Ihrem eigenen EstrichONE-Server, nicht aus Google Play. Zur Erstinstallation zeigt die
Administration unter **App-Updates** einen QR-Code; die heruntergeladene Datei öffnen und **Installieren** wählen.
Android fragt einmal, ob der Browser Apps installieren darf.

Updates lädt die App selbst: Bei einer neuen Version erscheint oben **Version … verfügbar**. **Aktualisieren** überträgt
zuerst alle offenen Änderungen, lädt das Update vom Server (ein abgebrochener Download wird fortgesetzt), prüft die
Prüfsumme und installiert es. Beim ersten Update fragt Android, ob EstrichONE Apps installieren darf, unter
**Einstellungen** „Aus dieser Quelle zulassen“ einschalten und zurückkehren. Daten und Anmeldung bleiben erhalten.
**Mehr** → **Info** zeigt den Stand und **Nach Updates suchen**.

Meldet die App **Update nicht möglich**, ist das Update mit einem anderen Schlüssel signiert als die installierte App
(z. B. Testversion statt Release). Dann unter **Mehr** → **Synchronisation** prüfen, dass alles übertragen ist, die App
deinstallieren, neu installieren und neu anmelden, und die IT informieren.
