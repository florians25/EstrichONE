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
| **Planungs-Cockpit** | Der Arbeitsplatz der Disposition: Baustellen und Personen in der Zeitachse einplanen, Konflikte lösen, Plan freigeben |
| **Kolonnenplanung** | Plantafel nach Kolonnen oder Mitarbeitern über Tag, Woche oder Monat, mit Wochen-PDF |
| **Arbeitsplan** | Liste „wer ist wann wo“ für 7 oder 14 Tage, mit Navigation und Druck |

## Planungs-Cockpit {#cockpit}

**Planung** → **Planungs-Cockpit** ist der Arbeitsplatz der Disposition. Es öffnet mit dem heutigen Tag in der
**Zeitachse**: je Kolonne eine Zeile, von links nach rechts die Uhrzeit.

![Planungs-Cockpit](bilder/cockpit.png "Das Planungs-Cockpit mit der Zeitachse des Tages (erfundene Beispieldaten)")

1. **Baustellen**: **Ungeplant** zeigt alles ohne kommenden Einsatz, **Alle offenen** daneben auch schon geplante Baustellen,
   nach Dringlichkeit sortiert. Die Auswahl bleibt gespeichert. Daneben schaltet **Personen** auf
   die Mitarbeiterliste um. Das Suchfeld gilt für die angezeigte Liste, das Filtersymbol wählt Anzeige, Termin und
   Sortierung.
2. **Wochentage**: ein Klick öffnet den Tag. Rechts daneben steht, ob der Tag freigegeben ist.
3. **Zeitachse**: Einsätze als Balken mit Baustelle, Uhrzeit und den eingeteilten Personen.
4. **Noch frei**: alle Personen, die an diesem Tag noch keinen Einsatz haben. Abwesende stehen am Ende.
5. **Plan freigeben**: macht die Planung für die Mitarbeiter verbindlich.

In der Kopfzeile stehen außerdem **Heute** und die Pfeile zum Blättern, die Ansichten **Tag**, **Woche**, **2 Wochen**
und **Monat** sowie **Einsatz planen**. **Konflikte** sowie **Rückgängig** und **Wiederholen** erscheinen nur, wenn es
etwas zu zeigen oder zurückzunehmen gibt. Unter **Mehr** finden Sie die seltener gebrauchten Funktionen: **Besetzung
übernehmen**, **Drucken**, **Karte und Fahrtreihenfolge**, **Intern einplanen**, **Dauereinsätze**, **Suchen und
filtern**, **Darstellung**, **Legende**, **Bedienung** und **Neu laden**.

### In der Zeitachse planen

Zum Planen genügt Klicken. Ziehen geht ebenso, ist aber nicht nötig.

**Baustelle einplanen**

1. Klicken Sie bei der Kolonne in den freien Bereich. Ein gestrichelter Rahmen zeigt vorher, welche Zeit belegt wird: in
   einer leeren Zeile die ganze Tagesarbeitszeit, sonst die Lücke zwischen zwei Einsätzen.
2. Wählen Sie die Baustelle aus der Liste. Der Einsatz ist damit geplant, mit der Besetzung der Kolonne als Vorschlag.
   **Mit allen Angaben** öffnet stattdessen den vollständigen Dialog mit Tätigkeit, Geräten und Hinweisen.

Umgekehrt geht es auch: Klicken Sie links die Baustelle an und danach die Stelle in der Zeitachse. <kbd>Esc</kbd> legt
die Baustelle wieder zurück.

**Personen einteilen**

- **+ Person** im Balken öffnet eine Liste mit Suche. Freie Personen stehen oben, eingeteilte und abwesende sind
  gekennzeichnet. Wer schon woanders eingeplant oder abwesend ist, wird vor dem Speichern genannt; erst ein zweiter Klick
  auf **Trotzdem einplanen** teilt ein.
- Oder klicken Sie unter **Noch frei** eine Person an und danach den Einsatz.
- **x** am Namen nimmt die Person wieder heraus.

**Zeit und Tag ändern**

- Balken ziehen verschiebt Uhrzeit oder Kolonne, am linken oder rechten Rand ziehen ändert Beginn oder Ende.
- Balken auf einen **Wochentag** oben ziehen verschiebt den Einsatz auf diesen Tag, mit <kbd>Strg</kbd> wird er kopiert.
- Ein Klick auf den Balken öffnet die Schnellansicht mit allen Aktionen, darunter **Auf weitere Tage kopieren**.

Ist an einem Tag noch nichts geplant, übernimmt **Vortag übernehmen** alle Baustellen samt Personen vom vorherigen
Arbeitstag. Die drei Punkte neben dem Namen der Kolonne enthalten die Aktionen für die Kolonne an diesem Tag
(Tagesbesetzung, Tag auf die Woche kopieren, Kolonnen tauschen, Karte). Jede Änderung lässt sich in der Meldung unten
rechts mit **Rückgängig** zurücknehmen.

Unter den Kolonnen folgen die internen Bereiche, z. B. VERW. Ein Klick in die Zeile öffnet die Personenauswahl.

![Baustelle wählen](bilder/cockpit-tag.png "Klick in den freien Bereich, dann die Baustelle wählen (erfundene Beispieldaten)")

### Woche, 2 Wochen und Monat

Diese Ansichten zeigen Kolonnen und Tage als Tabelle. Neben jeder Kolonne stehen das Fahrzeug und die geplanten gegen
die verfügbaren Stunden, rot bei Überlastung. **Baustelle** in einer Tageszelle plant dort ein, ein Klick auf den
Tageskopf öffnet die Zeitachse dieses Tages. Auch hier genügt es, links eine Baustelle anzuklicken und danach die Zelle.

![Wochenansicht](bilder/cockpit-woche.png "Wochenansicht mit Auslastung je Kolonne (erfundene Beispieldaten)")

### Darstellung

**Mehr** → **Darstellung** blendet das Wochenende ein oder aus, schaltet kompakte Karten und zeigt den Tag auf Wunsch mit
**großen Karten** statt der Zeitachse: je Kolonne ein Abschnitt, jede Baustelle als große Karte mit Adresse, Personen und
beschrifteten Schaltflächen (**Person hinzufügen**, **Weitere Tage**, **Bearbeiten**, **Entfernen**). Die Wahl bleibt
gespeichert.

### Baustellen an mehreren Tagen

Viele Baustellen laufen mehrmals in der Woche. Dafür gibt es drei Wege, jeweils mit Konfliktprüfung vor dem Speichern:

- Im Dialog **Einsatz planen** unter **Auch an diesen Tagen** weitere Wochentage ankreuzen (Mo bis Sa der Woche), auf
  Wunsch **Auch nächste Woche**. Gespeichert wird je Tag ein eigener Einsatz mit denselben Personen.
- Den Einsatz anklicken und in der Schnellansicht unter **Weitere** die Funktion **Auf weitere Tage kopieren** wählen.
- **Mehr** → **Besetzung übernehmen** → **Vortag übernehmen: Baustellen samt Personen** kopiert alle Einsätze des vorherigen
  Arbeitstages auf den gewählten Tag; Personen, die dann abwesend oder schon eingeplant sind, werden vorher genannt.

### Standard-Arbeitszeit

Neue Einsätze ohne eigene Uhrzeit beginnen und enden zur **Tagesarbeitszeit** der Firma, ab Werk **06:30 bis
15:00 Uhr**. Das gilt im Cockpit (Zeitachse, Einsatz planen, interne Bereiche), in der Kolonnenplanung und in
den Apps. Die Zeit stellen Sie unter **Verwaltung** → **Firma** → **Planung** ein (Kapitel 9). Die Pausenregel bleibt das
gesetzliche Minimum nach § 4 ArbZG.

### Dauereinsätze (feste Zeiten der Verwaltung)

Für Mitarbeitende mit festen Tagen, etwa „arbeitet montags und mittwochs von 09:00 bis 15:00 Uhr in der Verwaltung“,
legen Sie einen **Dauereinsatz** an. Er gilt jede Woche, bis Sie ihn ändern oder beenden.

- **Anlegen**: **Mehr** → **Dauereinsätze** → **Dauereinsatz anlegen**. Oder in jedem Dialog **Intern einplanen** (**+ Person**
  in der Zeile des Bereichs) unter **Wiederholung** auf **Jede Woche** stellen. Personen wählen, Wochentage antippen,
  Uhrzeit eintragen, fertig. Mehrere Personen gehen in einem Schritt. **Gültig bis** bleibt leer, wenn der Einsatz
  unbefristet gilt.
- **Zeiten ändern**: Eintrag im Cockpit anklicken, Uhrzeit ändern, speichern. EstrichONE fragt **Ab jetzt immer** oder **Nur
  dieser Tag**. **Ab jetzt immer** ändert alle folgenden Wochen, frühere Tage bleiben, wie sie waren.
- Neue Zeiten ersetzen die bisherigen, auch an Tagen, die vorher von Hand geändert wurden. Der nächste Wochenplan (PDF)
  zeigt sofort den neuen Stand.
- Die Einträge erscheinen ohne weiteres Planen im Cockpit (mit der Kennzeichnung **Standard**), im Wochenplan, in der
  Tageseinteilung, im Arbeitsplan, unter Heute und in den Apps.
- **Vorrang**: Urlaub, Krankheit und andere Abwesenheiten, Feiertage sowie Einsätze auf Baustellen gehen vor. Wer an einem
  dieser Tage auf eine Baustelle eingeplant wird, erscheint an dem Tag nur dort, ohne Konflikt.
- Entplanen Sie einen Eintrag (x, Entf, Ziehen), fragt EstrichONE **Nur dieser Tag** oder **Dauerhaft beenden**. Beides lässt
  sich mit **Rückgängig** zurücknehmen.

![Dauereinsätze](bilder/standardplan.png "Dauereinsätze pflegen: feste Tage und Zeiten je Person und Bereich (erfundene Beispieldaten)")

### Personen einteilen

Links schaltet **Personen** auf die Liste der Mitarbeiter um. Für den gewählten Tag zeigt sie drei Gruppen: **Frei**,
**Eingeteilt** (mit Baustelle bzw. Kolonne) und **Abwesend**; die Suche grenzt die Liste ein.

- Klicken Sie eine Person an und danach den Einsatz, die Tageszelle oder den internen Bereich.
- Ziehen Sie eine Person auf einen Einsatz oder eine Tageszelle einer Kolonne, um sie dort einzuteilen. Auf einer Zelle
  gilt die Einteilung für alle Einsätze der Kolonne an dem Tag; ohne Einsatz merkt EstrichONE sie als Vorbesetzung für
  den Tag.
- Im Dialog **Einsatz** steht die Tagesbesetzung im Feld **Eingeteilte Personen**, mit dem Status des Tages neben jedem
  Namen. Wählen Sie eine Kolonne, schlägt EstrichONE die Besetzung des Tages bzw. die Stammbesetzung vor.
- **Mehr** → **Besetzung übernehmen** übernimmt die Tagesbesetzung **vom Vortag** bzw. **aus der Vorwoche** in den angezeigten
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

- Person aus der Liste **Personen** auf die Zeile **VERW** am gewünschten Tag ziehen: zur Tagesarbeitszeit an diesem Tag.
- In der Zeitachse in die Zeile des Bereichs klicken und Personen wählen: ebenfalls zur Tagesarbeitszeit.
- **+ Person** in der Zelle bzw. **Mehr** → **Intern einplanen** öffnet den Dialog: Bereich, mehrere Personen,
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
| Klick auf einen Einsatz | Schnellansicht mit Details und Aktionen |
| Klick in den freien Bereich der Zeitachse | Baustelle wählen und einplanen |
| Klick auf Baustelle oder Person, dann in den Plan | Baustelle bzw. Person dort einplanen |
| Doppelklick | Einsatz bearbeiten; in einer leeren Zelle: neuen Einsatz planen |
| Ziehen | Einsatz verschieben (Tag, Kolonne; in der Zeitachse auch die Uhrzeit; auf einen Wochentag oben: anderer Tag) |
| <kbd>Strg</kbd> + Ziehen | Einsatz kopieren |
| Kante ziehen | Woche: auf weitere Tage ausdehnen, Zeitachse: Dauer ändern |
| <kbd>Strg</kbd> + Klick | Mehrfachauswahl (gemeinsam ziehen, verschieben, löschen) |
| Rechtsklick | Schnellaktionen für Einsatz bzw. Zelle (Tagesbesetzung, Kolonne tauschen …); dieselben Aktionen stehen in der Schnellansicht unter **Weitere** und bei der Kolonne unter den drei Punkten |
| Person ziehen | Person aus der Liste **Personen** auf Einsatz bzw. Tag einteilen |
| Baustelle ziehen | Bauvorhaben auf Kolonne und Tag einplanen |

Keine Funktion setzt Ziehen, Rechtsklick oder Tastatur voraus: Jede Aktion ist auch über eine beschriftete Schaltfläche
erreichbar. Jede Änderung meldet EstrichONE kurz unten rechts, mit **Rückgängig** und mit Hinweisen, falls ein Konflikt
entsteht. Mit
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

Solange ein Tag nicht freigegeben ist, steht in der Tagesansicht **Noch nicht freigegeben**, in den übrigen Ansichten
im Tageskopf **Entwurf**. Mitarbeiter sehen Entwürfe nicht als verbindlich.

1. Klicken Sie auf **Plan freigeben** (nach späteren Änderungen: **Änderungen freigeben (n)**).
2. Wählen Sie den **Zeitraum**: den sichtbaren Zeitraum ab heute, heute, morgen oder die nächste Woche.
3. Optional ein **Hinweis** an die Kolonnen, z. B. „Treffpunkt 6:30 Uhr am Lager“.
4. Unter **Änderungen seit der letzten Freigabe** sehen Sie, was sich je Tag geändert hat.
5. **Freigeben**.

![Plan freigeben](bilder/cockpit-freigabe.png "Dialog Plan freigeben mit Zeitraum und Hinweis an die Kolonnen")

Die Mitarbeiter sehen freigegebene Tage in der App unter **„Wer fährt wohin“** und erhalten eine Benachrichtigung.
Spätere Änderungen werden markiert, bis Sie erneut freigeben.

### Weitere Funktionen

- **Mehr** → **Karte und Fahrtreihenfolge** zeigt die Baustellen des Tages auf der Karte.
- **Drucken** erstellt den Plan als PDF (z. B. für den Aushang im Lager): **Plantafel Woche**, **Plantafel Woche A3**,
  **Plantafel Mitarbeiter** (siehe „Plantafel drucken“), **Tageseinteilung** (siehe „Tageseinteilung drucken“) sowie
  **Wochenplan Tag**, **Wochenplan Woche** und **Wochenplan Woche A3** (siehe „Wochenplan als Zeitstrahl“).
- **Filter** und **Im Plan suchen** grenzen Kolonnen, Baustellen und Tätigkeiten ein.
- **Kolonnen tauschen**, **Tagesbesetzung** und **Reihenfolge** ändern Sie über das Kontextmenü einer Zelle.

### Plantafel drucken

Alle Planungsausdrucke (Cockpit, Kolonnenplanung, Arbeitsplan) haben dasselbe Raster im Querformat:

- **Zeilen** sind die Kolonnen (Ausdruck nach Kolonnen) oder die Mitarbeiter (Ausdruck nach Mitarbeitern, Name als
  „Nachname, Vorname“). Einsätze ohne Kolonne stehen in der Zeile **Ohne Kolonne**.
- **Spalten** sind die Tage Montag bis Freitag mit Datum. Samstag und Sonntag erscheinen nur, wenn dort etwas geplant ist.
  Feiertage sind grau hinterlegt und tragen ihren Namen im Kopf. Mehrere Wochen (Arbeitsplan) stehen untereinander, je
  Woche mit Überschrift „KW“.
- Jede **Karte** zeigt Uhrzeit und Bauvorhaben-Nummer, den Namen der Baustelle, den Ort, die Art mit Kürzel und die
  Tätigkeit sowie die **Tagesbesetzung** mit Namen (z. B. „A. Ahorn, B. Birke“), darunter die Geräte und kurz die
  Baustellenbedingungen (z. B. „kein Sattelzug, Wasser ja, Strom nein“). Der farbige Balken
  links zeigt die Art (z. B. EST Estrich, CM CM-Messung, ABN Abnahme). Eine Kolonne ohne Einsatz, aber mit eingeteilten
  Personen, zeigt eine graue Karte **VB Vorbesetzung**. Interne Bereiche (z. B. **VERW Verwaltung**) stehen nach
  Kolonnen als eigene Zeile, nach Mitarbeitern als Karte mit dem Kürzel des Bereichs.
- Ein rotes **!** weist auf einen Konflikt hin (Doppelbelegung, Abwesenheit, Termin oder noch niemand eingeteilt). Lange
  Angaben werden mit „…“ gekürzt, nie abgeschnitten; passen nicht alle Karten in eine Zeile, steht dort **+n weitere**.
  Der Arbeitsplan eines einzelnen Tages zeigt die Einsätze ausführlich mit Adresse, allen Baustellenbedingungen (Zugang
  zum Gebäude, Anlieferung, Mischplatz, Wasser, Strom, Restsand), Besetzung, Geräten, Hinweisen und
  Konflikttexten.
- **Abwesenheiten** stehen nach Kolonnen in der Fußzeile **Abwesend** je Tag (z. B. „C. Eiche A“), nach Mitarbeitern
  direkt in der Zeile der Person (grau hinterlegt, „Abwesend“). Gedruckte Pläne hängen aus: Sie nennen nie den Grund
  (Urlaub, Krankheit, Schule, Gleitzeit), auch nicht als Kürzel oder Farbe, sondern nur neutral **Abwesend**. Alle
  Planausdrucke kommen ohne Kursivschrift und ohne gestrichelte Rahmen aus.
- Der Kopf jeder Seite wiederholt die Tagesspalten; die laufende Kopfzeile ab Seite 2 nennt Titel, Zeitraum und
  **Stand** (Datum und Uhrzeit des Ausdrucks). Am Ende erklärt die **Legende** Farben, Zeichen und
  Abwesenheitskürzel.
- Format: A4 quer; im Cockpit zusätzlich **A3 quer** für den Aushang. Die Plantafel folgt dem ERP-Formularstil
  (Formularschrift Liberation Sans, Belegkopf mit Firmenname, Zeitraum grau hinterlegt, Rasterkopf grau, dünne Linien);
  Firmendaten in der Fußzeile aus **Verwaltung** → **Systemeinstellungen** → **Firma**.

![Plantafel als PDF](bilder/plantafel-pdf.png "Plantafel einer Woche nach Kolonnen (erfundene Beispieldaten)")

### Tageseinteilung drucken

**Drucken** → **Tageseinteilung** im Cockpit (bzw. **Tages-PDF** in der Kolonnenplanung) gibt einen Tag als
schlichtes Formular im Format A4 hoch aus. Die Einsätze stehen nach **Kolonnen** gegliedert: je Kolonne ein grauer
Zwischentitel mit der Zahl der Personen, darunter eine Zeile je Einsatz, sortiert nach Beginn:

| Spalte | Inhalt |
|---|---|
| Zeit | z. B. „07:00 bis 16:00“, „ab 07:00“ oder „ganztags“ |
| Bauvorhaben | Bezeichnung (fett), darunter die Bauvorhaben-Nummer |
| Adresse | Straße mit Hausnummer, darunter Postleitzahl und Ort |
| Personen | eingeteilte Personen untereinander als „M. Huber“, ohne Einteilung „nicht besetzt“; hilft jemand aus einer anderen Kolonne aus, steht „aus Kolonne …“ darunter |
| Was wird gemacht | Art und Tätigkeit, eine Notiz zum Einsatz gekürzt als „Hinweis“ |

Ist beim Einsatz keine Kolonne eingetragen, zählt die gemeinsame Stammkolonne der Eingeteilten. Gibt es keine, steht der
Einsatz unter **Ohne Kolonne**. Interne Bereiche (z. B. VERW) folgen am Ende unter **Interne Bereiche**.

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
- **Abwesenheiten** erscheinen als grauer Balken über das ganze Stundenraster mit **Abwesend**, für alle Arten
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
