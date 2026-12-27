# Kalender

Der **Kalender** ersetzt externe Kalenderdienste für die Planung im Betrieb: Besprechungen, Kundentermine, Lieferungen,
Werkstatt, Urlaub und private Termine stehen zusammen mit der Baustellenplanung an einem Ort, im Browser und in den
Apps für iPhone, iPad und Android. Änderungen erscheinen bei allen Beteiligten ohne Neuladen.

Sie schalten das Modul unter **Systemeinstellungen** → **Module** (Bereich Planung) ein oder aus; ab Werk ist es an.
Ist es aus, bleiben die Termine erhalten, der Eintrag **Kalender** verschwindet aus der Navigation und aus den Apps.

## Rechte

| Recht | Wofür |
|---|---|
| **Kalender nutzen** | Kalender sehen, eigene Termine anlegen, Einladungen beantworten (wenn eingeschaltet), eigene Kalender anlegen und freigeben |
| **Gemeinsame Termine bearbeiten** | Termine in gemeinsamen Kalendern (Firma, Team, Kolonne, Fahrzeuge) anlegen und ändern |
| **Kalender verwalten** | gemeinsame Kalender anlegen, umbenennen, freigeben und löschen; Kategorien pflegen |

Bei der Umstellung erhalten alle Rollen mit **Planung sehen** das Recht **Kalender nutzen**, alle mit **Planung
bearbeiten** zusätzlich **Gemeinsame Termine bearbeiten** und **Kalender verwalten**. Die Rollen passen Sie unter
**Verwaltung** → **Rollen und Rechte** an.

## Ansichten

**Kalender** in der Navigation öffnet die Woche. Der Kopf über dem Kalender gilt für alle Ansichten: links der Knopf
für die Seitenleiste, **Heute**, die Pfeile und Monat und Jahr (ein Klick öffnet die Datumswahl), rechts **Termine
suchen**, die Ansicht und **Darstellung** (Farben nach Kalender oder nach Terminart). Oben wählen Sie die Ansicht:

- **Tag**, **3 Tage**, **Woche** und **Mo bis Fr**: Zeitraster von 0 bis 24 Uhr, beim Öffnen auf den Morgen gerollt,
  mit einer roten Linie für die aktuelle Uhrzeit. Darüber steht die Leiste **Ganztägig** (siehe unten). Die Überschrift zeigt Monat und Jahr; ein Klick darauf öffnet einen
  kleinen Kalender zur Datumswahl.
- **Monat**: Passen nicht alle Termine in einen Tag, steht dort „weitere“. Ein Klick zeigt alle Termine des Tages in
  einer Liste; **Tagesansicht öffnen** springt in den Tag.
- **Terminübersicht**: die nächsten 30 Tage als Liste, nach Tagen gruppiert. Auf dem Smartphone ist sie die Startansicht.

![Woche mit Farben](bilder/kalender-woche-farben.png "Woche mit Einsätzen je Bauakte in eigener Farbe, links kleiner Monat, Kalender, Kategorien und Planung")

### Ganztägige und mehrtägige Termine

In Tag, 3 Tage und Woche stehen ganztägige Termine, Termine über mehrere Tage und Einsätze ohne Uhrzeit in der Leiste
**Ganztägig** über dem Zeitraster. Ein Termin über mehrere Tage ist ein durchgehender Balken. Zeigt der Balken am Rand
einen Pfeil, beginnt der Termin vor dem gezeigten Zeitraum oder geht danach weiter.

- **Alle zeigen:** Zugeklappt hat die Leiste höchstens drei Zeilen, darüber hinaus steht am Tag „+2 weitere“. Der Pfeil
  links klappt die Leiste auf und wieder zu. EstrichONE merkt sich die Einstellung in diesem Browser.
- **Anlegen:** Ein Klick auf eine freie Stelle der Leiste öffnet einen neuen ganztägigen Termin an diesem Tag.
- **Verschieben:** Ziehen Sie einen Balken mit der Maus auf einen anderen Tag. Die Dauer bleibt gleich. **Escape** bricht
  das Verschieben ab.

### Gleichzeitige Termine lesbar halten

Auch an Tagen mit vier oder fünf gleichzeitigen Terminen bleibt der Kalender übersichtlich, im Browser wie in den Apps:

- **Nebeneinander:** Termine, die etwa zur selben Zeit beginnen (weniger als 45 Minuten Abstand), teilen sich die Breite
  in Spalten. Im Browser überlappen sich diese Kacheln: Jede ist etwa anderthalbmal so breit wie ihr Anteil, die weiter
  rechts liegende liegt oben und ist durch einen hellen Rand abgegrenzt. Titel und Uhrzeit stehen im sichtbaren linken
  Teil. Zeigt die Maus auf eine Kachel oder hat sie den Fokus, kommt sie ganz nach vorn. So passen in Woche, 3 Tage und
  Tag deutlich mehr gleichzeitige Termine nebeneinander. In den Apps stehen die Spalten ohne Überlappung.
- **Verschachtelt:** Beginnt ein Termin deutlich später innerhalb eines längeren (z. B. ein kurzer Rückruf während einer
  Fahrt von 08:09 bis 13:46), liegt er leicht eingerückt über dem langen Termin und erhält die restliche Breite. Ein
  schmaler Rand in der Hintergrundfarbe trennt die beiden Kacheln; der lange Termin bleibt dahinter sichtbar.
- **+N:** Passen nicht alle Spalten in die Breite (im Browser, wenn der sichtbare Teil schmaler als etwa 28 Punkt würde;
  in den Apps bei schmalen Spalten ab etwa vier), fasst eine Kachel **+N** die
  übrigen Termine zusammen. Ein Klick zeigt alle Termine dieses Tages.
- **Text:** Der Titel steht fett und bricht nur zwischen Wörtern um, nie mitten im Wort; was nicht passt, endet mit
  „…“. Kurze Termine stehen einzeilig als „Titel, 09:00“, längere zweizeilig mit „08:00 bis 09:50“, sehr lange
  zusätzlich mit Ort. Sehr schmale Kacheln zeigen nur noch den Titel, unter etwa 24 Punkt Breite nur noch die Farbe.
- **Vollständiger Text:** Den ganzen Titel zeigen der Tooltip (Maus), die Einzelheiten nach Klick oder Tippen und der
  Screenreader.
- **Farben:** Kacheln sind vollflächig in der Kalenderfarbe; die Schrift ist je nach Helligkeit der Farbe hell oder
  dunkel, damit der Kontrast mindestens WCAG AA erreicht.
- **Tastatur (Browser):** Mit Tab erreichen Sie jede Kachel, Eingabe oder Leertaste öffnet den Termin. Termine ziehen
  Sie mit der Maus in 15-Minuten-Schritten, auch auf einen anderen Tag; der Griff am unteren Rand ändert die Dauer.

![Gleichzeitige Termine überlappend](bilder/kalender-parallel.png "Woche mit sechs bzw. vier gleichzeitigen Terminen, überlappend; weitere hinter +N")

**Heute**, die Pfeile und der kleine Monatskalender links wechseln den Zeitraum. Die Adresse der Seite enthält Ansicht
und Datum, Sie können sie also als Lesezeichen speichern oder weitergeben.

### Seitenleiste

Die Seitenleiste links ist schlicht aufgebaut:

- **Neuer Termin** oben.
- Der **kleine Monat** mit Kalenderwochen; heute ist als Kreis markiert, Tage mit Terminen tragen einen Punkt. Ein Klick
  springt zum Tag.
- **Meine Kalender** (eigene Kalender) und **Weitere Kalender** (Firma, Team, Kolonnen, Fahrzeuge und Kalender anderer):
  je Kalender ein Kontrollkästchen in der Kalenderfarbe. Das Menü (drei Punkte) erscheint, wenn Sie auf die Zeile zeigen.
- **Kategorien** mit Kontrollkästchen in der Farbe der Kategorie.
- **Planung** mit Schaltern für **Baustellenplanung** und **Abwesenheiten**.

Der Knopf links im Kopf klappt die Seitenleiste ein und aus; der Browser merkt sich die Einstellung.

### Im Browser auf dem Telefon und Tablet

Bei schmalem Fenster (Telefon, Tablet hochkant) ist die Seitenleiste eingeklappt und öffnet sich über den Knopf links
im Kopf über dem Kalender; ein Tippen daneben schließt sie wieder. Auf dem Telefon startet die **Terminübersicht**, der
Kopf steht in zwei kurzen Zeilen, die Ansicht wählen Sie aus einer Liste. Ein Tippen auf einen Termin zeigt die
Einzelheiten im Vollbild, **+** unten rechts legt einen Termin an.

## Termine

### Schnell anlegen

Ein Klick in das freie Raster (Tag, 3 Tage, Woche) legt einen Termin von einer Stunde an, Ziehen mit gedrückter
Maustaste wählt Beginn und Ende in Viertelstunden. Im Raster erscheint sofort ein Platzhalter **(Kein Titel)**, daneben
ein kleines Fenster:

- **Titel** (der Cursor steht schon darin), darunter **Termin** oder **Einsatz** (Einsatz nur mit dem Recht
  **Planung bearbeiten**, siehe unten).
- Datum, **von** und **bis**, **Ganztägig**.
- **Ort**, **Bemerkung**, **Kalender** und **Farbe**.
- **Speichern** legt den Termin an; die Meldung **Termin gespeichert** bietet **Rückgängig**.
- **Weitere Optionen** öffnet den vollständigen Termin; alles bereits Eingegebene bleibt erhalten.

Escape oder ein Klick daneben verwirft den Platzhalter. In der Monatsansicht öffnet ein Klick auf einen Tag dasselbe
Fenster für einen ganztägigen Termin. **Neuer Termin** oben in der Seitenleiste öffnet direkt den vollständigen Termin.

### Termin ansehen

Ein Klick auf einen Termin zeigt die Einzelheiten in einem Fenster neben dem Termin. Oben stehen Farbe und Titel groß,
darunter Datum und Uhrzeit und direkt darunter die Wiederholung als Text (z. B. **Alle 2 Wochen am Montag und
Mittwoch, bis 31.03.2027**). Es folgen Ort mit **Route** (öffnet die Route im Kartendienst), Kalender mit Farbpunkt,
Kategorie, Bauakte, Teilnehmer in einer Zeile, die Bemerkung mit Formatierung, die Anhänge als Links und die
Erinnerungen. Unten stehen **Bearbeiten**, **Löschen** (mit Rückfrage), **Weitere Aktionen** (Öffnen, Drucken) und
**Schließen** (immer sichtbar). Auf dem Telefon füllt das Fenster den Bildschirm, die Knöpfe bleiben unten.

Mit eingeschalteten Einladungen und Zusagen (siehe unten) steht hinter jedem Teilnehmer seine Antwort, und Eingeladene
antworten klein am Ende mit **Zugesagt**, **Vielleicht** oder **Abgesagt**.

Ein **Rechtsklick** auf einen Termin öffnet ein kurzes Menü mit **Löschen** und den zwölf Farben sowie **Standard**
(Farbe der Kategorie bzw. des Kalenders). Bei Serien gilt die Farbe für die ganze Serie.

### Termin bearbeiten

Der vollständige Termin öffnet sich als Fenster mittlerer Breite (auf dem Telefon im Vollbild). Alle Beschriftungen
stehen über den Feldern. Von oben nach unten:

1. **Titel** (groß) und **Art** (Termin, Besprechung, Kundentermin und weitere; mit dem Recht **Einsätze planen** auch
   **Einsatz (Baustelle)**).
2. **Beginn** und **Ende** mit Datum und Uhrzeit, darunter **Ganztägig** und **Wiederholen**.
3. **Ort**, **Kalender** mit Farbpunkt, **Kategorie**, **Farbe**, **Bauakte** und **Teilnehmer** (Mehrfachauswahl).
4. **Bemerkung** in voller Breite, mehrzeilig und mit Formatierung.
5. **Anhänge**.
6. **Weitere Optionen** (eingeklappt): **Erinnerungen (Push)** (mehrere, **Erinnerung hinzufügen** bzw. das Kreuz
   entfernt eine), **Anzeigen als** (**Beschäftigt** oder **Frei**), **Sichtbarkeit** und **Kolonnen**. Mit
   eingeschalteten Einladungen zusätzlich externe Teilnehmer per E-Mail und die Antworten.

Unten stehen **Speichern**, **Abbrechen** und **Weitere Aktionen**.

#### Wiederholung

**Wiederholen** steht direkt unter der Zeit. Die Vorschläge richten sich nach dem gewählten Beginn:

| Auswahl | Bedeutung (Beispiel für einen Termin am Dienstag, 15. Dezember) |
|---|---|
| Nie | keine Wiederholung |
| Täglich | jeden Tag |
| Werktags (Mo bis Fr) | Montag bis Freitag |
| Wöchentlich am Dienstag | jede Woche am Wochentag des Beginns |
| Monatlich am 15. | jeden Monat am selben Tag |
| Jährlich am 15. Dezember | jedes Jahr am selben Datum |
| Benutzerdefiniert | klappt direkt darunter auf, ohne weiteres Fenster |

**Benutzerdefiniert** bietet **Wiederholen alle** n **Tage**, **Wochen**, **Monate** oder **Jahre**, bei Wochen die
Wochentage als Umschaltknöpfe (**Mo** bis **So**, vorgeschlagen ist der Wochentag des Beginns) und **Endet**: **Nie**,
**Am** (letzter Tag, vorgeschlagen drei Monate nach Beginn) oder **Nach** einer Anzahl Terminen. Darunter steht die
Wiederholung als Satz, z. B. **Alle 2 Wochen am Montag und Mittwoch, bis 31.03.2027.**

- **Bemerkung mit Formatierung:** fett, kursiv, unterstrichen, Aufzählung, Nummerierung und Links über die Leiste
  über dem Textfeld; **Formatierung entfernen** macht daraus wieder einfachen Text. Eingefügter Text kommt ohne fremde
  Formatierung an. Der Server lässt nur diese Formatierungen zu und entfernt alles andere (z. B. Skripte, Bilder,
  fremde Stile). Die Apps zeigen die Bemerkung als einfachen Text.
- **Anzeigen als Frei:** Der Termin steht im Kalender, zählt aber in der Planung nicht als belegt (z. B. eine
  Erinnerung an einen Rückruf).
- **Sichtbarkeit Privat:** Wer den Kalender nur lesen darf und nicht Teilnehmer ist, sieht zur selben Zeit nur
  **Beschäftigt**, ohne Titel, Ort, Bemerkung, Teilnehmer und Anhänge. Das gilt auch in der Suche, in den Apps und
  im Kalenderabo. Wer den Kalender bearbeiten darf und die Teilnehmer sehen den Termin vollständig.
- **Weitere Aktionen**: **Drucken** (Termin als Seite mit allen Angaben), **Duplizieren** (neuer Termin mit
  denselben Angaben) und **Löschen**.
- Nach dem Speichern erscheint **Termin gespeichert** mit **Rückgängig**. Rückgängig löscht einen neuen Termin wieder
  bzw. stellt bei einer Änderung den vorherigen Stand her.

### Anhänge

Ein Termin hat **höchstens drei Anhänge**, z. B. einen Plan oder eine Anfahrtsskizze. **Anhang hinzufügen (n von 3)**
lädt Dateien hoch; es gelten dieselben Dateitypen und Größen wie bei anderen Dokumenten. Ein Klick auf den Namen öffnet
die Datei, das Kreuz entfernt sie aus dem Termin.

Bei einer vierten Datei nimmt EstrichONE sie nicht an und zeigt **Maximal 3 Anhänge pro Termin. Weitere Dokumente
bitte in der Bauakte ablegen.** Ist der Termin mit einer Bauakte verknüpft, öffnet **Dokumente der Bauakte öffnen** dort
direkt die Dokumente. Die Grenze prüft auch der Server.

Anhänge sieht, wer den Termin sehen darf; bei privaten Kalendern und privaten Terminen nur, wer ihn vollständig sieht.
Anhänge gehen nie in das Kalenderabo und nie in Importe.

### Weitere Regeln

- Beim Ändern oder Löschen einer Serie fragt EstrichONE, ob nur dieser Termin, dieser und alle folgenden oder die
  ganze Serie gemeint ist.
- **Verschieben**: Termin mit der Maus ziehen, die Dauer am unteren Rand ändern.
- **Erinnerung (Push)**: bis zu fünf Erinnerungen, z. B. 15 Minuten oder einen Tag vorher. Sie erscheinen als
  Pushnachricht in den Apps und im Posteingang, für alle Teilnehmer (mit Einladungen: alle, die nicht abgesagt haben).
- **Teilnehmer** (Standard): Zugeordnete Mitarbeiter und Mitglieder zugeordneter Kolonnen sehen den Termin in ihrem
  Kalender und erhalten eine Pushnachricht **Neuer Termin**. Es gibt keine Zusage oder Absage, keine gestrichelten
  Kacheln für offene Einladungen und keine Einladungs-E-Mails. Wird der Termin verschoben oder gelöscht, erfahren es
  alle Teilnehmer.
- **Einladungen und Zusagen** (nur wenn unter **Systemeinstellungen › Kalender** eingeschaltet): Teilnehmer erhalten
  eine Einladung (Pushnachricht und Posteingang) und antworten mit **Zugesagt**, **Vielleicht** oder **Abgesagt**; die
  Person, die den Termin angelegt hat, wird über die Antwort informiert. Offene Einladungen erscheinen im Raster
  gestrichelt. **Externe Teilnehmer** (E-Mail-Adressen, durch Komma getrennt) erhalten eine Einladung per E-Mail mit
  Kalenderdatei nur, wenn Sie **Einladung per E-Mail senden** ankreuzen und der E-Mail-Versand der Firma eingerichtet
  und für solche Nachrichten freigegeben ist. Beim Ausschalten bleiben gespeicherte Antworten und externe Teilnehmer
  erhalten.
- **Gleichzeitig bearbeitet**: Hat jemand den Termin geändert, während Sie ihn offen hatten, speichert EstrichONE nicht
  über dessen Änderung hinweg. Schließen Sie den Termin und öffnen Sie ihn neu.
- Jede Änderung steht im **Protokoll** (wer, wann, was). Im Termin sehen Sie, wer ihn zuletzt geändert hat.

**Termine suchen** (im Kopf, auf dem Telefon über die Lupe) findet Termine nach Titel, Ort und Bemerkung in allen Kalendern, die Sie sehen,
sechs Monate zurück und zwölf Monate voraus.

### Farben

Jeder Kalender hat eine Farbe, jeder Termin kann eine eigene haben. Zur Wahl stehen zwölf gut unterscheidbare Farben
(Rot, Koralle, Orange, Gelb, Ocker, Grün, Petrol, Blau, Dunkelblau, Violett, Magenta, Graphit) als runde Farbpunkte;
der gewählte Punkt trägt einen Haken. Im Termin steht zuerst **Farbe des Kalenders**: ohne eigene Farbe übernimmt der
Termin die Farbe seines Kalenders. Die Schrift auf einer Kachel ist automatisch hell oder dunkel, sodass der Kontrast
mindestens WCAG AA (4,5 : 1) erreicht. Dieselben zwölf Farben gibt es in den Apps.

Welche Farbe eine Kachel trägt, entscheidet diese Reihenfolge: eigene Farbe des Termins, sonst Farbe der Kategorie,
sonst Farbe des Kalenders.

### Kategorien

Kategorien ordnen Termine über alle Kalender hinweg, z. B. **Baustelle**, **Besprechung**, **Büro**,
**Kundentermin**, **Urlaub** und **Privat** (diese sechs sind ab Werk angelegt). Jede Kategorie hat eine der zwölf
Farben.

- **Im Termin:** Feld **Kategorie** über der Farbe. Ohne eigene Farbe zeigt der Termin die Farbe der Kategorie.
- **Filtern:** In der Seitenleiste stehen unter **Kategorien** alle aktiven Kategorien mit Farbpunkt. Das Häkchen
  blendet Termine dieser Kategorie aus oder ein; Termine ohne Kategorie bleiben immer sichtbar. Die Auswahl gilt nur für
  Sie, auf allen Geräten.
- **Pflegen** (Recht **Kalender verwalten**): Zahnradsymbol neben **Kategorien** öffnet **Kategorien verwalten**. Dort
  stehen alle Kategorien mit Farbe und der Zahl ihrer Termine. **Neue Kategorie** oder ein Eintrag öffnet Name,
  Farbe, Reihenfolge und **Aktiv**. Inaktive Kategorien stehen nicht mehr zur Auswahl, bestehende Termine behalten sie.
  **Löschen** entfernt die Kategorie; ihre Termine bleiben ohne Kategorie erhalten.

![Kategorien verwalten](bilder/kalender-kategorien.png "Kategorien verwalten: Name, Farbe und Zahl der Termine")

![Termin mit Kategorie](bilder/kalender-termin-kategorie.png "Termin mit Kategorie: ohne eigene Farbe übernimmt er die Farbe der Kategorie")

## Einsatz im Kalender planen

Wer das Recht **Planung bearbeiten** hat, plant Einsätze direkt im Kalender. Das Ergebnis ist ein echter Einsatz der
Baustellenplanung, keine Kopie: Er steht sofort in der Bauakte (Abschnitt **Einsätze**), im Planungs-Cockpit, in der
Kolonnenplanung, im Wochenplan der Mitarbeitenden und im Kalender.

1. **Einsatz planen** (**+** neben **Planung** in der Seitenleiste) oder **Neuer Termin** und dort bei **Art** die erste Auswahl **Einsatz (Baustelle)**.
2. **Bauakte (BV)**: Nummer oder Bauvorhaben eingeben und aus der Liste wählen.
3. **Einsatzart**, **Ganztägig** oder **Beginn** und **Ende** (Uhrzeit), **Tätigkeit** (z. B. „Estrich einbringen EG“).
4. **Mitarbeiter (wer)**: Personen der Tagesbesetzung; die Liste zeigt je Person, ob sie an dem Tag frei, schon
   eingeteilt oder abwesend ist. Alternativ oder zusätzlich eine **Kolonne**, dazu **Fahrzeuge und Geräte** und
   **Hinweise** für die Baustelle.
5. **Speichern**.

![Einsatz im Kalender planen](bilder/kalender-einsatz.png "Einsatz (Baustelle) im Kalender: Bauakte, Zeit, Tätigkeit und Mitarbeiter")

Wie in der Plantafel prüft EstrichONE beim Speichern auf Konflikte, z. B. eine Person, die am selben Tag schon
eingeplant oder abwesend ist. Der Einsatz ist dann gespeichert, das Fenster bleibt mit dem Hinweis offen, bis Sie es
schließen.

![Einsatz in der Bauakte](bilder/kalender-einsatz-bauakte.png "Der im Kalender geplante Einsatz im Abschnitt Einsätze der Bauakte")

## Kalender

Links stehen unter **Meine Kalender** Ihre eigenen Kalender, unter **Weitere Kalender** alle übrigen, die Sie sehen.
Das Häkchen blendet einen Kalender ein oder aus; die Einstellung gilt für Sie auf allen Geräten. Über das Menü (drei
Punkte) neben einem Kalender:

- **Nur diesen anzeigen**
- **Farbe**: Farbpunkte direkt im Menü, nur für Sie; die anderen sehen weiterhin die Farbe des Kalenders. Der
  erste Punkt stellt die Farbe des Kalenders wieder her.
- **Einstellungen** (mit Verwaltungsrecht): Name, Farbe, Beschreibung, Reihenfolge; **Löschen** entfernt den Kalender mit
  allen Terminen.
- **Freigeben** (mit Verwaltungsrecht): siehe unten.

**+** neben **Meine Kalender** bietet **Neuer Kalender**, **Termine importieren** und **Kalender abonnieren**. Arten:

| Art | Sichtbar für |
|---|---|
| **Persönlich** | alle mit **Kalender nutzen** lesend; bearbeiten nur Sie und Freigegebene. Mit **Privat** nur Sie |
| **Firma oder Team** | alle mit **Kalender nutzen**; mit **Nur für Freigegebene sichtbar** nur die Freigegebenen (z. B. Geschäftsleitung) |
| **Kolonne** | alle mit **Kalender nutzen**; die Mitglieder der Kolonne sehen ihn immer |
| **Fahrzeug oder Gerät** | alle mit **Kalender nutzen**, z. B. Werkstatttermine, TÜV, Verleih |

Beispiele: **Büro**, **Fahrzeuge**, **Termine Kunden**, **Kolonne Nord**. Gemeinsame Kalender legt an, wer **Kalender
verwalten** darf.

### Sichtbarkeit und private Kalender

Kalender sind grundsätzlich für alle sichtbar, damit jeder sieht, wer wann unterwegs ist. Persönliche Kalender anderer
erscheinen in Ihrer Liste zunächst ausgeblendet; ein Häkchen blendet sie ein. Sie lesen sie, ändern können Sie nur,
was Ihnen freigegeben ist.

Soll ein persönlicher Kalender niemand sonst sehen, schalten Sie beim Anlegen oder unter **Bearbeiten** **Privat**
ein. Ein privater Kalender trägt ein Schlosssymbol. Er und seine Termine erscheinen bei niemandem sonst: nicht in der
Liste, nicht in der Suche, nicht im Export, nicht in Abonnements und nicht in Live-Aktualisierungen; auch
Administratoren sehen ihn nicht. Personen, die Sie zu einem Termin einladen, sehen diesen einen Termin. Ein privater
Kalender lässt sich nicht freigeben; vorhandene Freigaben entfallen beim Umstellen auf privat. Bei der Prüfung auf
Konflikte in der Planung erscheint ein privater Termin nur als „hat zur selben Zeit einen privaten Termin“.

Bestehende Kalender wurden bei der Umstellung auf **für alle sichtbar** gesetzt.

![Privaten Kalender anlegen](bilder/kalender-privat.png "Neuer Kalender mit dem Schalter Privat: nur der Besitzer sieht ihn")

### Freigeben

**Freigeben** gibt einen Kalender einzelnen Personen, einer Rolle oder einer Kolonne frei, jeweils mit **Lesen**,
**Bearbeiten** (Termine anlegen und ändern) oder **Verwalten** (zusätzlich Name, Farbe, Freigaben, löschen). So
teilen Sie z. B. Ihren persönlichen Kalender lesend mit dem Büro oder lassen eine Kolonne in ihrem Kalender selbst
Termine eintragen.

## Baustellenplanung und Abwesenheiten

Unter **Planung** blenden Sie mit Schaltern zusätzlich ein:

- **Baustellenplanung**: die geplanten Einsätze je Tag mit Bauakte, Tätigkeit, Kolonne, Personen, Geräten und Zeit.
  Bei eingeschalteter Ebene wählen Sie darunter **Alle Einsätze**, **Meine Einsätze** oder eine **Kolonne** und die Farbe der Einsätze:
  **Farbe: Je Bauakte** (Vorgabe; jede Baustelle hat immer dieselbe Farbe aus der Palette), **Farbe: Je Kolonne**
  (Farbe der Kolonne) oder **Farbe: Eine Farbe** (Farbpunkte zur Wahl). Bei Bauakte und Kolonne steht darunter eine
  kleine Legende der sichtbaren Baustellen bzw. Kolonnen. Ein Klick auf einen Einsatz zeigt die Einzelheiten mit
  **Bauakte öffnen** und **Einsatz bearbeiten** (mit dem Recht **Planung bearbeiten**).
- **Einsätze verschieben** (mit **Planung bearbeiten**): Einsatz mit der Maus auf einen anderen Tag oder eine andere
  Uhrzeit ziehen, die Dauer am unteren Rand ändern. Das ändert den Einsatz selbst, wie in der Plantafel; Bauakte,
  Wochenplan und Apps zeigen den neuen Stand sofort. Ein ganztägiger Einsatz bleibt ganztägig, ein Einsatz ohne
  geplantes Ende behält das offene Ende. Ohne das Recht bleiben Einsätze im Kalender unverändert.
- **Abwesenheiten**: Urlaub, Krankheit und weitere Abwesenheiten (ab Werk ausgeblendet).

Beide Einstellungen gelten für Sie auf allen Geräten. Wer die Planung nicht sehen darf, sieht nur die eigenen Einsätze.

## Termine aus anderen Kalendern importieren

EstrichONE bindet keine externen Kalender ein und gleicht nicht laufend mit ihnen ab. Termine aus einem anderen Kalender
übernehmen Sie **einmalig** per Import. Danach besteht keine Verbindung zur Quelle: Übernommene Termine sind normale
Termine in EstrichONE, spätere Änderungen in der Quelle kommen nicht automatisch nach.

1. In der bisherigen Kalender-App den Kalender als iCalendar-Datei (`.ics`) exportieren, z. B. in Outlook **Datei** →
   **Kalender speichern** oder in Apple Kalender **Ablage** → **Exportieren**. Liefert die App eine ZIP-Datei, entpacken
   Sie sie.
2. In EstrichONE: **Kalender** → **+** neben **Meine Kalender** → **Termine importieren**.
3. **In Kalender**: den Zielkalender wählen. Angeboten werden nur Kalender, in die Sie Termine eintragen dürfen.
4. **Datei wählen** oder, falls die Quelle eine Adresse für ihren Kalender anbietet (`https://…` oder `webcal://…`,
   endet meist auf `.ics`), die Adresse eintragen und **Einmal abrufen**. EstrichONE ruft sie genau einmal ab und
   speichert sie nicht.
5. Die **Vorschau** zeigt die Anzahl der Termine und je Termin: **Neu**, **Wird aktualisiert**, **Schon vorhanden**
   (Dublette, wird übersprungen) oder **Übersprungen** (z. B. abgesagt), dazu Hinweise.
6. **Termine importieren**.

Dubletten erkennt EstrichONE an der eindeutigen Kennung jedes Termins (UID): Wer dieselbe Datei später erneut
importiert, erhält keine doppelten Termine. Ist **Schon vorhandene Termine (gleiche UID) mit der Quelle aktualisieren**
angekreuzt, übernimmt EstrichONE geänderte Inhalte, sonst bleiben vorhandene Termine unverändert.

| Inhalt der Datei | Ergebnis in EstrichONE |
|---|---|
| Zeiten mit Zeitzone (`TZID`, z. B. `America/New_York` oder die Windows-Zeitzone aus Outlook) oder in UTC | in deutsche Ortszeit (Europe/Berlin) umgerechnet, Sommer- und Winterzeit berücksichtigt |
| Zeiten ohne Zeitzone | unverändert als Ortszeit |
| Ganztägige Termine (auch über mehrere Tage) | ganztägig, gleicher Zeitraum |
| Wiederholungen täglich, wöchentlich (auch an mehreren Wochentagen), monatlich, jährlich, mit Ende, Anzahl und Ausnahmen | als Serie |
| Abweichend geänderte einzelne Termine einer Serie | als eigener Termin, in der Serie ausgelassen |
| Komplexe Regeln (z. B. „jeden ersten Montag im Monat“, stündlich) | vereinfacht oder nur der erste Termin, mit Hinweis in der Vorschau |
| Abgesagte Termine | übersprungen |

Adressen im internen Netz (z. B. `localhost` oder `192.168.…`) ruft der Server zum Schutz interner Dienste nicht ab.
Laden Sie die Datei in diesem Fall herunter und importieren Sie sie über **Datei wählen**. Eine früher eingerichtete
laufende Verbindung zu einem externen Kalenderdienst gibt es nicht mehr; damit übernommene Termine bleiben unverändert
erhalten.

## Kalender abonnieren (iCal)

Umgekehrt können Sie Ihre Termine aus EstrichONE in einer anderen Kalender-App anzeigen, z. B. in Outlook, Apple
Kalender oder dem Kalender auf dem Handy. Dafür erzeugt jeder Benutzer eine geheime **Abo-Adresse**:

1. **Kalender** → **+** neben **Meine Kalender** → **Kalender abonnieren**.
2. Unter **Kalender** einen oder mehrere Kalender wählen, die Sie sehen, und auf Wunsch **Meine Einsätze
   (Baustellenplanung)** ankreuzen. Eine **Bezeichnung** (z. B. „Handy“) hilft, mehrere Adressen auseinanderzuhalten.
3. **Adresse erzeugen**. Die Adresse erscheint einmal und wird in die Zwischenablage kopiert. **In Kalender-App öffnen**
   startet auf vielen Geräten direkt das Abonnieren (`webcal://`).
4. Die Adresse in der Kalender-App eintragen:

| Kalender-App | Wo |
|---|---|
| Outlook | **Kalender hinzufügen** → **Aus dem Internet abonnieren** |
| Apple Kalender (Mac) | **Ablage** → **Neues Kalenderabonnement** |
| iPhone und iPad | **Einstellungen** → **Kalender** → **Accounts** → **Account hinzufügen** → **Andere** → **Kalenderabo hinzufügen** |
| Kalender im Browser | **Weitere Kalender** bzw. **Kalender hinzufügen** → **Per URL** |

Die Kalender-App zeigt die Termine nur lesend und fragt in ihrem eigenen Rhythmus neu ab (meist stündlich, manche Dienste
nur alle paar Stunden). Das Abonnement enthält die Termine von drei Monaten zurück bis zwölf Monate voraus.

Sicherheit: Die Adresse enthält einen zufälligen Schlüssel mit 256 Bit; EstrichONE speichert nur eine Prüfsumme davon und
kann die Adresse später nicht mehr anzeigen. Bei jedem Abruf gelten Ihre aktuellen Rechte wie in der Kalenderansicht:
Private Kalender anderer erscheinen nie, und verlieren Sie den Zugriff auf einen Kalender, fehlt er ab dem nächsten
Abruf. Wer die Adresse kennt, sieht die enthaltenen Termine. Geben Sie sie deshalb nicht weiter. In der Liste **Ihre
Abo-Adressen** stehen alle Adressen mit dem letzten Abruf:

- **Neue Adresse** erzeugt eine neue Adresse; die bisherige gilt sofort nicht mehr (z. B. nach dem Verlust eines Handys).
  Die Abonnements müssen mit der neuen Adresse neu eingerichtet werden.
- **Widerrufen** beendet die Adresse; Abonnements erhalten danach keine Termine mehr.

## In den Apps

Die Apps für iPhone, iPad und Android öffnen den **Kalender** mit einem Tipp auf das Kalendersymbol oben rechts auf der
Seite **Heute**, also direkt nach dem Start der App. Zusätzlich steht er unter **Mehr**, Abschnitt **Planung**. Er zeigt
dieselben Kalender, Ebenen und Einstellungen wie die Weboberfläche.

- **Schnell da:** Der Kalender öffnet sofort mit dem zuletzt geladenen Stand, ohne Ladebildschirm. Den aktuellen Stand
  holt die App im Hintergrund; ohne Netz steht oben **Keine Verbindung** mit dem Stand.

- **Kopfzeile:** links das Menü, daneben der Monat mit Pfeil. Ein Tippen auf den Monat klappt eine Leiste mit den
  Monaten auf. Rechts **Suchen** und **Heute** (Symbol mit dem heutigen Tag). Wischen nach links oder rechts blättert.
- **Menü:** oben die Ansichten **Terminübersicht**, **Tag**, **3 Tage**, **Woche** und **Monat**, darunter die Kalender
  mit farbigen Häkchen sowie die Ebenen **Baustellenplanung** (eigene oder alle Einsätze) und **Urlaub und Krankheit**.
  Die Auswahl gilt auf allen Geräten und in der Weboberfläche.
- **Terminübersicht:** Start auf dem iPhone und Android-Telefon. Links Wochentag und Tag (heute als gefüllter Kreis),
  rechts farbige Karten; ganztägige Termine einzeilig, Termine mit Uhrzeit zweizeilig mit „08:00 bis 09:00“. Über jeder
  Woche steht der Zeitraum, z. B. „14. bis 20. Dezember“; eine Linie markiert die aktuelle Uhrzeit. Tage ohne Termine
  entfallen, **Weitere Termine anzeigen** lädt die folgenden Wochen.
- **Tag, 3 Tage und Woche:** Zeitraster mit den Regeln aus **Gleichzeitige Termine lesbar halten**. Ganztägige und
  mehrtägige Termine sowie die Baustellenplanung stehen als einzeilige Balken über dem Raster. Auf dem iPad und
  Android-Tablet startet die Woche.
- **Monat:** einzeilige Einträge, mehrtägige Termine als durchgehende Balken, bei Platzmangel **+n**. Ein Tippen auf
  einen Tag zeigt alle Termine des Tages, **Tag öffnen** springt in die Tagesansicht.
- **Suchen:** ganzer Bildschirm mit Suchfeld, die Tastatur ist sofort offen. Treffer erscheinen nach Tagen gruppiert;
  ohne Netz sucht die App in den geladenen Terminen.
- **Schriftgröße:** Die Apps folgen der eingestellten Schriftgröße des Geräts. Im Zeitraster wächst die Schrift nur bis
  etwa 130 Prozent, damit Kacheln lesbar bleiben; den vollen Text zeigen die Einzelheiten.
- **Termine:** Mit **+** unten rechts anlegen. Das Titelfeld ist sofort aktiv; darunter Terminart (Termin,
  Baustelle, Abwesenheit), **Ganztägig**, Beginn und Ende (Datum links, Uhrzeit rechts), **Weitere
  Optionen** (Kalender, Wiederholung, Privat), Ort, Erinnerungen (ab Werk 30 Minuten vorher, weitere hinzufügbar), Farbe
  (zwölf Farbpunkte wie im Web) und Beschreibung. **Speichern** steht oben rechts, das Kreuz links verwirft. Durch Antippen
  ansehen, bearbeiten, löschen und Einladungen zu- oder absagen. Bei Serien fragt die App, ob nur dieser Termin oder die
  ganze Serie gemeint ist. Teilnehmer und Einladungen per E-Mail pflegen Sie in der Weboberfläche.
- **Einzelheiten eines Termins:** wie in der Weboberfläche mit Kalender, Kategorie, Ort, Wiederholung, Erinnerungen,
  Teilnehmern, Beschreibung, **Frei** bzw. **Privat** und den **Anhängen**. Ein Tippen auf einen Anhang lädt die Datei
  und öffnet sie; dort lässt sie sich sichern oder teilen. Anhänge hinzufügen und entfernen Sie in der Weboberfläche.
- **Kategorien:** Im Termin steht das Feld **Kategorie**; im Menü filtert der Abschnitt **Kategorien** wie in der
  Weboberfläche. Kategorien pflegen und private Kalender anlegen Sie in der Weboberfläche; private Kalender tragen
  in den Apps ein Schloss.
- **Ohne Netz:** Der zuletzt geladene Monat bleibt auf dem Gerät. Neue und geänderte Termine erscheinen sofort mit dem
  Hinweis **wird übertragen** und gehen an den Server, sobald wieder Verbindung besteht.
- **Erinnerungen** kommen als Pushnachricht auf alle Geräte der Teilnehmer.
- **Pushnachricht zu einem Termin antippen:** Der Kalender öffnet sich am Tag des Termins und zeigt ihn. Wurde der
  Termin inzwischen gelöscht, erscheint ein Hinweis. Beim Zurückkehren in die App lädt der Kalender still den neuesten
  Stand; fehlt die Verbindung, steht oben **Erneut versuchen**.
- **Kalender abonnieren:** im Menü unten unter **In anderen Kalender-Apps**. Kalender und auf Wunsch **Meine Einsätze**
  wählen, **Adresse erzeugen**; die Abo-Adresse erscheint einmal und lässt sich **Teilen**, **Kopieren** oder direkt **In
  der Kalender-App abonnieren**. Darunter stehen Ihre Abo-Adressen mit **Neue Adresse** und **Widerrufen** (iPhone:
  nach links wischen oder lange drücken). Es gelten dieselben Regeln wie in der Weboberfläche.
- **Einsatz (Baustelle)** (mit dem Recht **Planung bearbeiten**): bei einem neuen Eintrag neben den Terminarten. Die App
  wechselt zu **Einsatz planen**: Baustelle wählen, Tag (vorbelegt aus dem Kalender), Mitarbeiter mit Status des Tages
  (frei, eingeteilt, abwesend), Tätigkeit und Uhrzeit. Es entsteht derselbe Einsatz wie in der Weboberfläche, sichtbar in
  Bauakte, Disposition, Tagesbesetzung und Kalender. Ohne Netz wird er vorgemerkt, erscheint im Kalender mit dem
  Hinweis **wird übertragen** und geht beim nächsten Laden an den Server.
- **Einsätze der Baustellenplanung:** ein Tippen zeigt Kolonne, Personen und Adresse und öffnet die Bauakte. Mit
  Planungsrecht stehen dort zusätzlich **Verschieben** (Tag, Beginn und Ende) und **Tagesbesetzung bearbeiten**. Die
  Farben folgen der Einstellung der Weboberfläche (Vorgabe: je Bauakte).
