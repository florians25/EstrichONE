# Planung

Die Planung beantwortet die Frage „Wer fährt wann wohin, mit welchem Gerät?“. Geplant wird je **Einsatz**: ein
Arbeitstag auf einer Baustelle, mit Tätigkeit, Uhrzeit, Geräten und der **Tagesbesetzung**, also den Personen, die an
diesem Tag dort eingeteilt sind. Personen gehören nicht fest zu einer Kolonne: Eine Kolonne ist eine Planungszeile,
z. B. ein Fahrzeug- oder Geräteteam. Wer an welchem Tag mitfährt, legen Sie je Tag bzw. Einsatz fest. Die
**Stammbesetzung** einer Kolonne ist nur ein Vorschlag für neue Einsätze. „Meine Einsätze“ in der Tagesübersicht, in
den Apps und im Arbeitsplan ergibt sich allein aus der Tagesbesetzung, ebenso die Vorbelegung der Stundenzettel.
EstrichONE bietet mehrere Ansichten auf dieselben Daten:

| Ansicht | Wofür |
|---|---|
| **Planungs-Cockpit** | Die Plantafel für die Disposition: Vorrat einplanen, ziehen, Konflikte lösen, Plan freigeben |
| **Kolonnenplanung** | Plantafel nach Kolonnen oder Mitarbeitern über Tag, Woche oder Monat, mit Wochen-PDF |
| **Teamplaner** | Zeitachse in Stunden je Kolonne bzw. Mitarbeiter, mit Terminen und Abwesenheiten |
| **Arbeitsplan** | Liste „wer ist wann wo“ für 7 oder 14 Tage, mit Navigation und Druck |

## Planungs-Cockpit {#cockpit}

**Planung** → **Planungs-Cockpit** ist der Arbeitsplatz der Disposition.

![Planungs-Cockpit](bilder/cockpit.png "Das Planungs-Cockpit in der Wochenansicht")

1. **Vorrat**: Bauvorhaben, die noch eingeplant werden müssen (**Ungeplant**) bzw. alle offenen. Sortieren Sie nach
   Dringlichkeit und suchen Sie nach Name oder Nummer. Ziehen Sie eine Karte auf eine Kolonne und einen Tag, um sie
   einzuplanen, oder klicken Sie auf **Einplanen**.
2. **Konflikte**: Doppelbelegungen, abwesende Mitarbeiter, Geräte an zwei Orten oder überlastete Kolonnen. Die
   Schaltfläche zeigt die Anzahl; ein Klick öffnet die Liste.
3. **Plan freigeben**: macht die Planung für die Mitarbeiter verbindlich.
4. **Ansicht**: **Tag**, **Woche**, **2 Wochen** oder **Monat**; **Mo bis Fr** blendet das Wochenende aus. Mit **Heute**
   und den Pfeilen wechseln Sie den Zeitraum.

Oben stehen die Kennzahlen **Ungeplant**, **Einsätze** und **Auslastung** (geplante gegen verfügbare Stunden). Jede
Kolonne zeigt die verantwortliche Person, die Stammbesetzung (als Vorschlag, „ohne feste Besetzung“, wenn keine
hinterlegt ist), das zugeordnete Fahrzeug und ihre Auslastung im Zeitraum. In den Tageszellen stehen die
Tagesbesetzung, Arbeitsstunden und Hinweise, z. B. „niemand eingeteilt“, ein rotes Dreieck bei Konflikten oder „Peter:
abwesend“.

### Personen einteilen

Im Vorrat schaltet **Personen** auf die Liste der Mitarbeiter um. Für den gewählten Tag zeigt sie, wer **frei**, schon
**eingeteilt** (mit Baustelle) oder **abwesend** (Urlaub, Schulung, abwesend) ist; die Suche grenzt die Liste ein.

- Ziehen Sie eine Person auf einen Einsatz oder eine Tageszelle einer Kolonne, um sie dort einzuteilen. Auf einer Zelle
  gilt die Einteilung für alle Einsätze der Kolonne an dem Tag; ohne Einsatz merkt EstrichONE sie als Vorbesetzung für
  den Tag.
- Ein Klick auf eine Person teilt sie im markierten Einsatz ein.
- Im Dialog **Einsatz** steht die Tagesbesetzung im Feld **Eingeteilte Personen**, mit dem Status des Tages neben jedem
  Namen. Wählen Sie eine Kolonne, schlägt EstrichONE die Besetzung des Tages bzw. die Stammbesetzung vor.
- **Besetzung übernehmen** übernimmt die Tagesbesetzung **vom Vortag** bzw. **aus der Vorwoche** in den angezeigten
  Zeitraum. **Nur leere** füllt nur Einsätze ohne Besetzung, **Alle ersetzen** überschreibt auch bestehende.
- Doppelt eingeteilte Personen (zwei Kolonnen zur gleichen Zeit) und Abwesenheiten erscheinen als Konflikt, Einsätze ohne
  Besetzung mit dem Hinweis „Noch niemand eingeteilt“.

### Personen wieder entplanen

Eingeteilte Personen stehen in der Tageszelle der Kolonne (bzw. im internen Bereich) als kleines Namensschild. Sie nehmen
eine Person mit einem Handgriff wieder heraus:

- **x** am Namensschild anklicken,
- das Namensschild markieren (Tab oder Klick) und **Entf** drücken,
- Rechtsklick auf das Namensschild und **Entplanen** wählen (im Menü eines Einsatzes unter **Person entplanen**),
- oder das Namensschild zurück in die Liste **Personen** ziehen. Ziehen Sie es auf eine andere Kolonne, einen anderen
  Tag oder einen internen Bereich, wird die Person in einem Schritt umgesetzt.

Es gibt keine Rückfrage: Unten bzw. oben rechts erscheint die Meldung „… entplant“ mit **Rückgängig** (einige Sekunden
lang, außerdem **Strg+Z**). Das Entplanen gilt für den einen Tag. Ist die Person an mehreren Tagen hintereinander auf
derselben Baustelle bzw. im selben Bereich eingeplant, fragt EstrichONE kurz **Nur dieser Tag** (Standard) oder
**Ganzer Einsatz**. Die letzte Person eines Einsatzes ohne Kolonne lässt sich nicht entplanen; entfernen Sie dann den
Einsatz. Personenzahl, Auslastung und Konflikte werden sofort neu berechnet. War der Tag freigegeben, erhält die Person
mit der nächsten Freigabe die Benachrichtigung **Nicht mehr eingeplant**.

![Person entplanen mit Rückgängig](bilder/cockpit-entplanen.png "Person per x entplant, Meldung mit Rückgängig (erfundene Beispieldaten)")

### Interne Bereiche (Bürozeit, Lager, Schulung)

Unter den Kolonnen stehen die **internen Bereiche** als eigene Zeilen, ab Werk **VERW Verwaltung**; weitere wie LAGER,
WERKST oder SCHULUNG legen Sie in den Stammdaten an (Kapitel 9). Darauf planen Sie Personen ohne Baustelle, z. B. die
Bürozeit:

- Person aus der Liste **Personen** auf die Zeile **VERW** am gewünschten Tag ziehen: ganztägig an diesem Tag.
- **+ Person** in der Zelle bzw. **Intern einplanen** in der Werkzeugleiste öffnet den Dialog: Bereich, mehrere Personen,
  Tag oder Zeitraum (von bis, ohne Wochenende, wenn es ausgeblendet ist), **Ganztägig** oder Uhrzeit von bis, Hinweis.
- Ein Klick auf den Eintrag öffnet ihn zum Ändern oder **Entfernen**.

Konflikte gelten wie bei Baustellen: Wer zur selben Zeit auf einer Baustelle und auf VERW steht, ist doppelt eingeplant;
Abwesenheiten und Termine erscheinen als Hinweis. In der Personenliste gilt die Person als **eingeteilt: VERW**. Interne
Einträge erscheinen im Wochenplan als eigene Zeile mit Kürzel und Zeit, in Plantafel und Tageseinteilung als eigene
Karte bzw. Zeile, im Kalender als Eintrag der Ebene Baustellenplanung (ohne Bauakte und Route) und in den Apps unter
Heute und Meine Woche. Stundenzettel übernehmen nur Baustelleneinsätze; interne Zeiten tragen Mitarbeitende dort bei
Bedarf selbst ein.

![Planungs-Cockpit mit VERW](bilder/planung-web-verw.png "Interner Bereich VERW im Planungs-Cockpit (erfundene Beispieldaten)")

### Planen mit der Maus

| Aktion | Wirkung |
|---|---|
| Klick | Schnellansicht mit Details und Aktionen |
| Doppelklick | Einsatz bearbeiten; in einer leeren Zelle: neuen Einsatz planen |
| Ziehen | Einsatz verschieben (Tag, Kolonne; in der Zeitachse auch die Uhrzeit) |
| <kbd>Strg</kbd> + Ziehen | Einsatz kopieren |
| Kante ziehen | Woche: auf weitere Tage ausdehnen, Zeitachse: Dauer ändern |
| <kbd>Strg</kbd> + Klick | Mehrfachauswahl (gemeinsam ziehen, verschieben, löschen) |
| Rechtsklick | Schnellaktionen für Einsatz bzw. Zelle (Tagesbesetzung, Kolonne tauschen …) |
| Person ziehen | Person aus der Liste **Personen** auf Einsatz bzw. Tag einteilen |
| Vorrat ziehen | Bauvorhaben auf Kolonne und Tag einplanen |

Jede Änderung meldet EstrichONE kurz unten am Bildschirm, mit Hinweisen, falls ein Konflikt entsteht. Mit
<kbd>Strg</kbd> + <kbd>Z</kbd> nehmen Sie sie zurück, mit <kbd>Strg</kbd> + <kbd>Y</kbd> stellen Sie sie wieder her (auch
über die Pfeilsymbole oben).

### Planen mit der Tastatur

Alle Funktionen gehen auch ohne Maus. Die vollständige Übersicht öffnet <kbd>?</kbd> im Cockpit:

![Bedienung des Cockpits](bilder/cockpit-tastatur.png "Die eingebaute Hilfe zur Bedienung (Taste ?)")

Die wichtigsten Tasten: <kbd>Enter</kbd> bearbeitet den markierten Einsatz, <kbd>Leertaste</kbd> nimmt ihn in die Auswahl
auf, <kbd>Alt</kbd> + <kbd>←</kbd>/<kbd>→</kbd> verschiebt die Auswahl um einen Tag, <kbd>N</kbd> legt sie auf den nächsten
freien Tag, <kbd>Entf</kbd> entfernt sie, <kbd>T</kbd> springt zu heute, <kbd>W</kbd> blendet das Wochenende ein oder aus und
<kbd>Bild ↑</kbd>/<kbd>Bild ↓</kbd> blättert zum vorherigen bzw. nächsten Zeitraum. Eine Liste aller Kürzel steht in
Anhang A.

### Konflikte erkennen und lösen

![Konflikte im Zeitraum](bilder/cockpit-konflikte.png "Liste der Konflikte im angezeigten Zeitraum")

Die Liste **Konflikte im Zeitraum** nennt jeden Konflikt mit Kolonne und Tag, etwa einen Mitarbeiter, der krank
gemeldet oder im Urlaub ist, aber eingeplant wurde. Ein Klick auf das Warndreieck in einer Tageszelle zeigt die
Hinweise genau dieses Tages. Lösen Sie den Konflikt, indem Sie den Einsatz verschieben, die Tagesbesetzung ändern
(Rechtsklick auf die Zelle) oder die Kolonnen tauschen. Konflikte sind Hinweise, EstrichONE verhindert die Planung
nicht, damit Sie bewusst entscheiden können.

### Plan freigeben

Solange ein Tag nicht freigegeben ist, steht im Tageskopf **Entwurf**. Mitarbeiter sehen Entwürfe nicht als verbindlich.

1. Klicken Sie auf **Plan freigeben** (nach späteren Änderungen: **Änderungen freigeben (n)**).
2. Wählen Sie den **Zeitraum**: den sichtbaren Zeitraum ab heute, heute, morgen oder die nächste Woche.
3. Optional ein **Hinweis** an die Kolonnen, z. B. „Treffpunkt 6:30 Uhr am Lager“.
4. Unter **Änderungen seit der letzten Freigabe** sehen Sie, was sich je Tag geändert hat.
5. **Freigeben**.

![Plan freigeben](bilder/cockpit-freigabe.png "Dialog Plan freigeben mit Zeitraum und Hinweis an die Kolonnen")

Die Mitarbeiter sehen freigegebene Tage in der App unter **„Wer fährt wohin“** und erhalten eine Benachrichtigung.
Spätere Änderungen werden markiert, bis Sie erneut freigeben.

### Weitere Funktionen

- **Karte** zeigt die Baustellen des Zeitraums auf der Karte.
- **Drucken** erstellt den Plan als PDF (z. B. für den Aushang im Lager): **Plantafel Woche**, **Plantafel Woche A3**,
  **Plantafel Mitarbeiter** (siehe „Plantafel drucken“), **Tageseinteilung** (siehe „Tageseinteilung drucken“) sowie
  **Wochenplan Tag**, **Wochenplan Woche** und **Wochenplan Woche A3** (siehe „Wochenplan als Zeitstrahl“).
- **Filter** und **Im Plan suchen** grenzen Kolonnen, Baustellen und Tätigkeiten ein.
- **Kolonnen tauschen**, **Tagesbesetzung** und **Reihenfolge** ändern Sie über das Kontextmenü einer Zelle.

### Plantafel drucken

Alle Planungsausdrucke (Cockpit, Kolonnenplanung, Teamplaner, Arbeitsplan) haben dasselbe Raster im Querformat:

- **Zeilen** sind die Kolonnen (Ausdruck nach Kolonnen) oder die Mitarbeiter (Ausdruck nach Mitarbeitern, Name als
  „Nachname, Vorname“). Einsätze ohne Kolonne stehen in der Zeile **Ohne Kolonne**.
- **Spalten** sind die Tage Montag bis Freitag mit Datum. Samstag und Sonntag erscheinen nur, wenn dort etwas geplant ist.
  Feiertage sind grau hinterlegt und tragen ihren Namen im Kopf. Mehrere Wochen (Arbeitsplan) stehen untereinander, je
  Woche mit Überschrift „KW“.
- Jede **Karte** zeigt Uhrzeit und Bauvorhaben-Nummer, den Namen der Baustelle, den Ort, die Art mit Kürzel und die
  Tätigkeit sowie die **Tagesbesetzung** als Personenkürzel (z. B. „AA BB CE“), darunter die Geräte und kurz die
  Baustellenbedingungen (z. B. „kein Sattelzug, Wasser ja, Strom nein“). Der farbige Balken
  links zeigt die Art (z. B. EST Estrich, CM CM-Messung, ABN Abnahme). Eine Kolonne ohne Einsatz, aber mit eingeteilten
  Personen, zeigt eine graue Karte **VB Vorbesetzung**. Interne Bereiche (z. B. **VERW Verwaltung**) stehen nach
  Kolonnen als eigene Zeile, nach Mitarbeitern als Karte mit dem Kürzel des Bereichs.
- Ein rotes **!** weist auf einen Konflikt hin (Doppelbelegung, Abwesenheit, Termin oder noch niemand eingeteilt). Lange
  Angaben werden mit „…“ gekürzt, nie abgeschnitten; passen nicht alle Karten in eine Zeile, steht dort **+n weitere**.
  Der Arbeitsplan eines einzelnen Tages zeigt die Einsätze ausführlich mit Adresse, allen Baustellenbedingungen (Zugang
  zum Gebäude, Anlieferung, Mischplatz, Wasser, Strom, Restsand), Besetzung mit vollen Namen, Geräten, Hinweisen und
  Konflikttexten.
- **Abwesenheiten** stehen nach Kolonnen in der Fußzeile **Abwesend** je Tag (z. B. „C. Eiche A“), nach Mitarbeitern
  direkt in der Zeile der Person (grau hinterlegt, „Abwesend“). Gedruckte Pläne hängen aus: Sie nennen nie den Grund
  (Urlaub, Krankheit, Schule, Gleitzeit), auch nicht als Kürzel oder Farbe, sondern nur neutral **Abwesend**. Alle
  Planausdrucke kommen ohne Kursivschrift und ohne gestrichelte Rahmen aus.
- Der Kopf jeder Seite wiederholt die Tagesspalten; die laufende Kopfzeile ab Seite 2 nennt Titel, Zeitraum und
  **Stand** (Datum und Uhrzeit des Ausdrucks). Am Ende erklärt die **Legende** Farben, Zeichen, Abwesenheitskürzel und
  die Personenkürzel.
- Format: A4 quer; im Cockpit zusätzlich **A3 quer** für den Aushang. Die Plantafel folgt dem ERP-Formularstil
  (Formularschrift Liberation Sans, Belegkopf mit Firmenname, Zeitraum grau hinterlegt, Rasterkopf grau, dünne Linien);
  Firmendaten in der Fußzeile aus **Verwaltung** → **Systemeinstellungen** → **Firma**.

![Plantafel als PDF](bilder/plantafel-pdf.png "Plantafel einer Woche nach Kolonnen (erfundene Beispieldaten)")

### Tageseinteilung drucken

**Drucken** → **Tageseinteilung** im Cockpit (bzw. **Tages-PDF** in Kolonnenplanung und Teamplaner) gibt einen Tag als
schlichtes Formular im Format A4 hoch aus. Die Tabelle hat genau fünf Spalten, eine Zeile je Einsatz, sortiert nach
Beginn:

| Spalte | Inhalt |
|---|---|
| Bauvorhaben | Bauvorhaben-Nummer (fett) und Bezeichnung |
| Adresse | Straße und Ort der Baustelle, zeilenweise |
| Zeit | z. B. „07:00 bis 16:00“, „ab 07:00“ oder „ganztags“ |
| Personen | eingeteilte Personen untereinander, ohne Einteilung „nicht besetzt“ |
| Was wird gemacht | Art und Tätigkeit, eine Notiz zum Einsatz gekürzt als „Hinweis“ |

Interne Bereiche (z. B. VERW) stehen als eigene Zeile mit Kürzel, Bezeichnung, Zeit und Personen.

Der Kopf nennt den Tag (grau hinterlegt), Erstellungsdatum, Ersteller und die Zahl der Einsätze und Personen.
Baustellenbedingungen, Geräte und Konflikte stehen bewusst nicht in der Tageseinteilung, sondern im Arbeitsplan und in
„Wer fährt wohin“.

### Wochenplan als Zeitstrahl

**Drucken** → **Wochenplan Tag**, **Wochenplan Woche** bzw. **Wochenplan Woche A3** im Cockpit druckt den
Personaleinsatz als Zeitstrahl im Aufbau klassischer Personaleinsatzpläne, schwarz auf weiß, je Tag eine Seite:

- **Kopf** auf jeder Seite: Druckdatum und Uhrzeit links, „Seite 001 von 006“ rechts (dreistellig über das ganze
  Dokument), darunter der Titel **Wochenplan** fett und linksbündig Betrieb, KW, Jahr und Bereich (**Gesamtbetrieb**
  oder die Kolonne) auf einer durchgehenden Linie. Kein Logo, kein Briefkopf und keine Fußzeile, damit gut 50 Personen
  auf eine Seite passen. Mehr Personen laufen auf einer Folgeseite mit gleichem Kopf weiter.
- **Zeilen** sind alle Mitarbeitenden des Bereichs als „Nachname,Vorname“, auch ohne Einsatz (dann
  00:00 00:00 0:00 0:00). Die erste Kopfzelle nennt Wochentag und Datum, daneben die Spalten **von**, **bis**, **Pa.**
  (Pause) und **Std.** in Stunden und Minuten (z. B. „8:30“), danach das **Stundenraster** von 06 bis 22 Uhr (früher
  oder später geplante Einsätze erweitern es) mit einer Linie je Stunde; die Stundenzahlen stehen mittig über den
  Linien, die letzte Stundenlinie ist die rechte Kante.
- Jeder **Einsatz** ist ein gerahmtes Kästchen mit Beginn links, Bauvorhaben in der Mitte und Ende rechts. Mehrere
  Einsätze am Tag stehen nebeneinander, die Lücke dazwischen bleibt leer; überlappende Einsätze stehen in
  einer weiteren Zeile. Alle Kästchen haben einen dünnen, durchgezogenen Rahmen, nichts ist gestrichelt oder kursiv.
  Ein Einsatz ohne Uhrzeit wird als 07:00 bis 15:30 gezeigt, ohne Ende bis 16:00.
- **Interne Bereiche** (z. B. Bürozeit auf VERW) erscheinen als eigenes, leicht grau hinterlegtes Kästchen mit dem
  Kürzel fett und der Bezeichnung, z. B. „07:00 **VERW** Verwaltung 15:30“; sie zählen wie Einsätze zu den Stunden.
- **Abwesenheiten** erscheinen als hellgrauer Balken über das ganze Stundenraster mit **Abwesend**, für alle Arten
  gleich und ohne Grund.
- **Pause** (Spalte **Pa.**) wird automatisch nach § 4 Arbeitszeitgesetz berechnet: bei mehr als 6 bis 9 Stunden
  Arbeitszeit mindestens 0:30, bei mehr als 9 Stunden mindestens 0:45, bis 6 Stunden keine. Maßgeblich ist die
  Arbeitszeit nach Abzug der Pause, nicht die Anwesenheit: 06:00 bis 12:30 ergibt 0:30 Pause und 6:00 Stunden, 06:00
  bis 15:30 ergibt 0:30 und 9:00, 06:00 bis 15:45 ergibt 0:45 und 9:00. Pausenabschnitte sind mindestens 15 Minuten
  lang (06:00 bis 12:10 ergibt 0:15 und 5:55). Lücken zwischen Einsätzen ab 15 Minuten zählen als Pause; ist die Lücke
  länger als die Mindestpause, gilt die Lücke. **Std.** ist bis minus von minus Pause; ohne Einsatz 0:00.
- Unter der letzten Zeile stehen fett **Soll-Std./Tag**, **Plan-Std./Tag** und **Plan - Soll Std./Tag**, auf der Seite
  des letzten gedruckten Tags einer Woche zusätzlich dieselben Werte je Woche. Das Soll kommt aus dem Arbeitszeitmodell der Personalakte (Wochenstunden und Arbeitstage); ohne
  Arbeitszeitmodell entfallen Soll und Differenz.
- Format: A4 hoch; **Wochenplan Woche A3** im Format A3 quer zum Aushang. Samstag und Sonntag werden mitgedruckt, wenn
  das Wochenende im Cockpit eingeblendet ist.

## Kolonnenplanung

**Planung** → **Kolonnenplanung** zeigt die Einsätze als Plantafel, wahlweise nach **Kolonnen** oder **Mitarbeitern**,
als **Tag**, **Woche** oder **Monat**. Oben stehen Abwesenheiten, darunter je Kolonne die Einsätze mit Uhrzeit, Art,
Baustelle, Tätigkeit, Gerät und Hinweisen (z. B. „Jonas Schmid ist im Urlaub“).

![Kolonnenplanung](bilder/kolonnenplanung.png "Die Kolonnenplanung in der Wochenansicht")

- **Einplanung** legt einen Einsatz an: Baustelle, Tag, Uhrzeit, Tätigkeit, Art (Estrich/Ausführung, Erstbegehung,
  Zweitbegehung, CM-Messung, Abnahme, Aufmaß, Kontrolle, Kundentermin, Lieferung, Sonstiges), Kolonne oder Mitarbeiter,
  Geräte und Notiz.
- Einsätze lassen sich wie im Cockpit per Ziehen verschieben; die Tagesbesetzung wandert mit dem Einsatz. In der Ansicht
  nach **Mitarbeitern** steht jede Person in der Zeile der Einsätze, für die sie an dem Tag eingeteilt ist.
- Die Filter oben grenzen nach Bauakte, Kolonne, Status und Terminart ein.
- **Wochen-PDF** druckt die Plantafel mit den Zeilen der Ansicht, **Tages-PDF** die Tageseinteilung, **Baustellen-Vorrat** zeigt noch nicht eingeplante Bauvorhaben, **Cockpit** wechselt
  in das Planungs-Cockpit.

## Teamplaner

Der **Teamplaner** zeigt Kolonnen bzw. Mitarbeiter auf einer **Zeitachse in Stunden**, ideal, um mehrere kurze Termine
an einem Tag zu planen (z. B. Erstbegehung um 8 Uhr, CM-Messung um 10:30 Uhr). Termine aus dem Kalender und
Abwesenheiten werden mit angezeigt; die Legende unten erklärt die Farben der Terminarten.

![Teamplaner](bilder/teamplaner.png "Der Teamplaner mit Stunden-Zeitachse je Kolonne")

Ansichten: **Tag (Stunden)**, **Woche**, **2 Wochen**, **Monat**. **Einplanung** legt einen Einsatz an, **Tages-PDF**
druckt die Tageseinteilung (siehe „Tageseinteilung drucken“). Ein Hinweis oben fasst Konflikte zusammen (**Anzeigen** listet sie auf). Einsätze ohne Kolonne stehen in
der Zeile **Einzelne Mitarbeiter**. In der Ansicht je Mitarbeiter zeigt jede Zeile die Kolonnen, bei denen die Person an
dem Tag eingeteilt ist; Abwesenheiten erscheinen bei einer Kolonne nur an Tagen, an denen die Person dort eingeteilt ist.

## Kalender

Termine, die keine Baustelleneinsätze sind (Besprechungen, Kundentermine, Lieferungen, Schulungen, Urlaub, Privates),
stehen im **Kalender** (eigener Eintrag in der Navigation). Dort lässt sich die Baustellenplanung als Ebene einblenden.
Alles Weitere, auch der Import aus anderen Kalendern und das Abonnieren in anderen Kalender-Apps, steht im Kapitel **Kalender**.

## Arbeitsplan

Der **Arbeitsplan** ist die Liste „wer ist wann wo“ für die nächsten **7 Tage** oder **14 Tage**, je Tag die
Abwesenheiten und alle Einsätze mit Zeit, Baustelle, Tätigkeit, Kolonne, Team und Geräten. **Navigation starten**
öffnet die Route zur Baustelle, **Nur meine Einsätze** zeigt nur Ihre eigenen. **PDF** und **Drucken** geben den Zeitraum
als Plantafel aus (je Kalenderwoche ein Raster, mit **Nur meine Einsätze** nur Ihre eigene Zeile). Im Ausdruck von
Arbeitsplan und „Wer fährt wohin“ stehen bei jeder Baustelle die erfassten **Baustellenbedingungen**
(Zugang zum Gebäude, Sattelzug, Mischplatz, Wasser und Strom mit Ort, Restsand).

![Arbeitsplan](bilder/arbeitsplan.png "Der Arbeitsplan der nächsten 7 Tage")

## Kolonnen

**Planung** → **Kolonnen** listet die Kolonnen mit verantwortlicher Person, **Stammbesetzung (Vorschlag)**,
**Auslastung (Woche)** und Status. **Kolonne anlegen** bzw. **Bearbeiten**: Name, Farbe (erscheint in allen Plantafeln),
optional **Verantwortlich** und **Stammbesetzung** sowie die Reihenfolge. Beides ist freiwillig: Eine Kolonne kann
auch nur eine Planungszeile oder ein Fahrzeugteam ohne feste Personen sein. Die Stammbesetzung schlägt EstrichONE beim
Planen vor; wer tatsächlich eingeteilt ist, steht in der Tagesbesetzung der Einsätze. **Deaktivieren** blendet eine
Kolonne aus der Planung aus, ohne ihre Einsätze zu löschen.

Bestehende feste Zuordnungen aus früheren Versionen hat EstrichONE beim Update in die Tagesbesetzung aller vorhandenen
Einsätze übernommen und als Stammbesetzung behalten; es geht keine Zuordnung verloren.

**Teams-Chat** (nur wenn Microsoft Teams eingerichtet ist): öffnet den Teams-Chat der Kolonne bzw. legt ihn an, mit
allen Mitgliedern der Kolonne, die ein Microsoft-Konto haben, und Ihnen. Ändert sich die Kolonne, passt EstrichONE die
Mitglieder im Chat automatisch an. Löschen (Recht `teams.delete`) über **…** → **Teams-Chat löschen …**. Ohne
App-Registrierung öffnet **Teams-Chat** einen Gruppenchat direkt in Teams (nicht gespeichert).

![Kolonnen](bilder/kolonnen.png "Kolonnen mit Kolonnenführer, Mitgliedern und Auslastung")

## Geräte und Fahrzeuge

**Planung** → **Geräte & Fahrzeuge** verwaltet **Fahrzeuge** sowie **Pumpen & Maschinen** (z. B.
Estrichboy, Fließestrichpumpe, Glättmaschine) mit Kennzeichen, Typ, Führerscheinklasse, **TÜV**- und **Wartungstermin**,
zugeordneter Kolonne, Bild und Dokumenten (Fahrzeugschein, Prüfberichte) sowie optional der **Tankgröße** (für die
Hinweise der Tankbelege). Mit dem Modul Tankbelege zeigt das Belegsymbol **Tankbelege und Verbrauch** des Fahrzeugs
(Kapitel 10). Geräte werden in den Einsätzen mit geplant;
EstrichONE erkennt, wenn ein Gerät an zwei Orten gleichzeitig eingeplant ist.

![Geräte und Fahrzeuge](bilder/geraete-fahrzeuge.png "Fahrzeuge mit Kennzeichen, TÜV, Wartung und Kolonne")

> **Hinweis:** Abwesenheiten (Urlaub, Krankheit, Schule) pflegen Sie im Personalbereich (Kapitel 6). Die Planung
> berücksichtigt sie automatisch und zeigt sie als Hinweis.
