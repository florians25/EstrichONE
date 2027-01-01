# Material, Bestellungen und Lieferanten

Das Modul **Material** lässt sich unter **Systemeinstellungen** → **Module** ein- und ausschalten (Abschnitt 9.6).
Ausgeschaltet verschwinden Bestellungen, Materialstamm und Lieferanten aus Navigation und Bauakte; die Daten bleiben
erhalten.

## Materialstamm

**Material** → **Materialstamm** enthält die Artikel, die Sie verbauen und bestellen: Bezeichnung, Artikelnummer,
**Kategorie** (Estrichmörtel, Bindemittel, Zuschlag, Dämmung, Folie/Abdeckung, Randdämmstreifen, Zusatzmittel,
Sonstiges), **Einheit**, **Lagerplatz** (z. B. „A1-02“ oder „Halle 2, Regal 4“), Standardlieferant und Einkaufspreis je
Einheit. Nach dem Lagerplatz ordnet die Kommissionierliste ihre Positionen.

![Materialstamm](bilder/material.png "Der Materialstamm mit Kategorie, Einheit, Lieferant und Preis")

**Artikel anlegen** erfasst einen neuen Artikel. Nicht mehr benötigte Artikel setzen Sie auf inaktiv statt sie zu
löschen; **Inaktive anzeigen** blendet sie wieder ein.

### Mehrere Artikel löschen

Mit dem Recht **Material verwalten** wählen Sie Artikel über die Häkchen in der Tabelle aus. **Alle auswählen** wählt
alle Artikel der gefilterten Liste aus, auch die noch nicht nachgeladenen; ein zweiter Klick hebt die Auswahl auf.
**Löschen** zeigt vorher die Anzahl, zum Beispiel „25 Artikel löschen?“. Gelöscht werden nur Artikel, die nirgends
verwendet werden. Artikel aus Bestellungen, Materialanforderungen oder unter **Artikel und Leistungen** bleiben erhalten
und werden stattdessen inaktiv gesetzt, damit Bestellungen und Belege vollständig bleiben. Das Ergebnis nennt beides,
zum Beispiel „20 Artikel gelöscht, 5 Artikel inaktiv gesetzt (in Verwendung)“, mit dem Grund je Artikel. In Lexware
Office wird nichts gelöscht. Die Aktion steht im Protokoll.

Unter **Verkauf** hinterlegen Sie zusätzlich Verkaufspreis je Einheit (netto), Steuersatz und Beschreibung. Mit Lexware
Office gleicht EstrichONE diese Angaben auf Wunsch mit den Waren dort ab; **Aus Lexware übernehmen** übernimmt Waren aus
Lexware Office in den Materialstamm (Kapitel 11, Materialstamm abgleichen).

## Lieferanten

**Material** → **Lieferanten** verwaltet Ihre Lieferanten mit Kundennummer (Ihre Nummer beim Lieferanten),
Ansprechpartner, Telefon, E-Mail, Anschrift und **Bestellhinweisen** wie Bestellschluss oder Mindestmengen.

![Lieferanten](bilder/lieferanten.png "Lieferanten mit Kundennummer und Kontakt")

## Materialanforderungen

Auf der Baustelle steht oft nicht fest, wer Material bestellt. Deshalb wird in der Bauakte **Material angefordert**. Das
Büro bestellt wie gewohnt und hakt die Position als **Bestellt** an, auf Wunsch mit dem Händler; damit ist sie erledigt. Liegt etwas im
Lager, gibt es dafür **Aus Lager**. Lieferant und Wareneingang müssen dafür nicht erfasst werden.

### Materialbedarf der Bauakte (Web und Apps)

Jede Bauakte hat unter **Material** eine fortlaufende Liste **Materialbedarf**. **Material anfordern** oben in
der Bauakte oder über der Liste öffnet im Web ein eigenes Fenster.

![Materialbedarf](bilder/einkaufsliste.png "Materialbedarf der Bauakte mit Stand je Zeile, Mengen und Bemerkungen")

![Material anfordern](bilder/material-anfordern.png "Gruppen, freies Textfeld und Bestellt mit Händler")

- **Gruppe wählen**: Oben im Fenster stehen die Reiter **Sand**, **Zement**, **Dämmung** und **Sonstiges**. Unter **Sand**
  genügt „5 t 0/8“, daraus wird „Sand 0/8“ mit 5 t; unter **Zement** reicht „20“ für 20 Sack. **Sonstiges** übernimmt den Text
  so, wie Sie ihn schreiben. Die Reiter pflegen Sie in den Stammdaten unter **Materialgruppen**.
- **Auf die Liste setzen**: Text eintippen und **Enter** oder **Auf die Liste**. EstrichONE erkennt Menge und Einheit; mehrere
  Positionen in einem Satz („10 Rollen Folie, 5 Sack Zement“) werden zu eigenen Zeilen. Darunter lassen sich Menge, Einheit,
  Bemerkung und Foto je Zeile anpassen, **Benötigt bis** und **Lieferart** gelten für alle. **Anfordern** speichert die Positionen
  gemeinsam.
- **Aus Artikeln wählen** (bei Bedarf) öffnet die Suche in Materialstamm und Lexware Office. Ist **Material
  ausschließlich aus Lexware Office** eingeschaltet, stehen nur die abgeglichenen Artikel zur Wahl (freie Zeilen nur, wenn
  erlaubt).
- **Ändern**: Bezeichnung, **Menge** (Plus und Minus), **Einheit**, **Benötigt bis** und **Bemerkung** direkt in der Zeile.
- **Bestellt** (Recht **Material verwalten**): Kästchen in der Zeile anhaken. Darunter erscheint das Feld **Bestellt bei** für den
  Händler, frei ausfüllbar und freiwillig; zuletzt eingetragene Händler und Ihre Lieferanten werden vorgeschlagen. Ohne Haken
  ist die Position wieder offen. Das Kästchen gibt es auch schon im Fenster **Material anfordern**. Bei **Aus Lager** wird
  nicht bestellt, das Material kommt aus dem Lager.
- **Entfernen**: Papierkorb am Zeilenende.
- **Anzeige**: **Nach Stand** gruppiert (offene oben) oder **In Reihenfolge** der Erfassung.

Jeder mit dem Recht **Material anfordern** ergänzt die Liste; Lieferant und Lager müssen Sie nicht kennen. Sobald das
Büro eine Zeile in eine Bestellung übernommen hat, ist sie gesperrt (Hinweis „In Bestellung …, Änderungen nur durch das
Büro“); ihr Stand folgt dann dem Wareneingang.

**Materialliste (PDF)** erstellt den Materialbedarf als Formular zum Ausdrucken (A4 hoch, im ERP-Formularstil mit der
Formularschrift Liberation Sans): oben **MATERIALLISTE** mit Ihrem Firmenlogo (ohne Logo der Firmenname) und rechts der
Bauvorhaben-Nr. als Strichcode (Kapitel 9, Strichcode auf Formularen), darunter die Felder Betrieb, Bauvorhaben,
Listen-Nr., Gewerk / Abschnitt, Datum und Erstellt von. Die Tabelle **Material** zeigt je Zeile Nr., Bezeichnung (darunter klein
Bemerkung, Bestellung oder Lager), Art.-Nr. und Lieferant (aus der Zeile, der Bestellung oder dem Materialstamm), Menge und Einheit
sowie ein Kreuz in **Bestellt** bzw. **Geliefert** je nach Stand. Unter den Kopffeldern steht **Anlieferung und Baustelle**
mit Zugang zum Gebäude, Sattelzug, Mischplatz und Restsand, soweit in der Bauakte erfasst. Leere Zeilen füllen die Seite zum handschriftlichen Ergänzen.
Darunter stehen Liefertermin (frühester Termin der offenen Zeilen), Lieferadresse (Anschrift der Baustelle), Ansprechpartner vor
Ort, das Feld **Hinweise** (Notizen der Anforderungen sowie Hinweise und Zugang der Baustelle) und die Unterschriftslinien
„Erstellt durch“ und „Geprüft / bestellt durch“. Felder ohne Angabe bleiben zum Ausfüllen frei. Bei vielen Zeilen folgen weitere
Blätter mit dem Tabellenkopf; Hinweise und Unterschriften stehen auf dem letzten Blatt, unten rechts „Blatt x von y“. Hat die
Bauakte noch keinen Materialbedarf, erhalten Sie ein leeres Formular mit den Angaben der Bauakte. Die
Vorschau öffnet sich in einem Dialog mit **Herunterladen** und **In neuem Tab öffnen**. Eine eben geänderte Zeile wird vorher
gespeichert, damit sie im PDF steht.

In den Apps (iOS und Android) öffnet **Material** oben in der Bauakte die Erfassung: hinschreiben oder diktieren, Mengen mit
Plus und Minus anpassen, **Anfordern**. Das funktioniert auch ohne Verbindung. Die Liste aller Baustellen steht in den Apps
unter **Mehr** (App-Handbuch, Kapitel 9).

### Disposition im Büro

**Material** → **Materialanforderungen** zeigt die angeforderten Positionen aller Bauakten, gruppiert nach Bauakte und
sortiert nach dem Bedarfstermin. Filtern Sie nach **Status** (**Offen**, **Bestellt**, **Aus Lager**, **Abgelehnt**, **Alle**),
**Benötigt bis** und Suche (Material, Bauakte oder Händler). Positionen mit überschrittenem Termin sind rot markiert.

![Materialanforderungen](bilder/materialanforderungen.png "Disposition der Materialanforderungen über alle Bauakten")

- **Bestellt**: Kästchen in der Zeile anhaken und bei Bedarf unter **Bestellt bei** den Händler eintragen. Die Zeile bleibt dafür
  stehen und verschwindet beim nächsten Laden aus **Offen**. Für mehrere Positionen wählen Sie die Zeilen links aus und klicken
  auf **Bestellt** über der Liste; der Händler gilt dann für alle. Haken entfernen nimmt den Schritt zurück.
- **Aus Lager**: Die Position wird nicht bestellt, das Material kommt aus dem Lager; optional vermerken Sie die Lagerentnahme.
- **Weitere**: **Wieder öffnen**, **Ablehnen** und **Bestellung beim Lieferanten anlegen**. Letzteres macht aus den gewählten
  Positionen, auch aus verschiedenen Bauakten, den Entwurf einer Bestellung mit PDF und E-Mail an den Lieferanten. Lieferung
  auf die **Baustelle** (nur bei Positionen einer Bauakte), ins **Lager** oder an eine **andere Adresse**.
- **Kommissionierliste (PDF)**: die gefilterten Positionen zum schnellen Zusammensuchen im Lager. Das Blatt enthält nur, was
  dafür nötig ist; Anschriften, Ansprechpartner und Preise stehen auf Materialliste, Bestellung und Lieferschein.
  - **Kopf**: Titel, rechts der Firmenname fett, darunter **Liefer- / Abholtermin** (frühester Termin der Positionen), **Lager**
    (Bezeichnung und Anschrift, siehe Kapitel 9, Lager) und **Blatt x von y**, klein Umfang und Erstellung.
  - **Je Bauvorhaben ein Block**: grau hinterlegter Kopf mit Bauvorhaben-Nr. und Bezeichnung groß, dahinter klein Ort,
    abweichender Termin und Notizen der Anforderungen sowie, falls in der Bauakte gepflegt, **Anlieferung und Baustelle**
    (Fahrzeug, Zugang, Mischplatz, Restsand), rechts die Bauvorhaben-Nr. als Strichcode zum Scannen beim Verladen.
    Darunter je Artikel eine Zeile: **Kästchen zum Abhaken**, **Menge** und **Einheit** groß und fett, **Artikel** mit
    Artikelnummer und Lagerhinweis klein darunter und, sobald im Materialstamm gepflegt, der **Lagerplatz**.
  - **Reihenfolge**: gleiche Artikel eines Bauvorhabens stehen in einer Zeile (Mengen addiert). Sortiert wird nach
    Lagerplatz, Artikel ohne Lagerplatz danach nach Kategorie und Bezeichnung, damit Sie das Lager in einem Weg ablaufen.
  - **Seiten**: Ein Block bleibt auf einem Blatt, solange er darauf passt; der nächste beginnt dann auf einem neuen Blatt.
    Längere Blöcke wiederholen Kopf und Spaltenkopf auf dem Folgeblatt.
  - **Abschluss**: unter dem letzten Bauvorhaben „Kommissioniert von …“ mit Datum und „Geladen von …“.
  - **Sammelliste**: Bei mehreren Bauvorhaben folgt zum Schluss die Gesamtmenge je Artikel über alle Bauvorhaben,
    darunter die Aufteilung je Bauvorhaben-Nr. So holen Sie jeden Artikel nur einmal aus dem Regal.

![Kommissionierliste](bilder/kommissionierliste.png "Kommissionierliste: Block je Bauvorhaben mit Abhakkästchen, Menge groß, Lagerplatz und Strichcode")

Der Wareneingang einer Bestellung setzt die Anforderung auf **Geliefert**. Wird eine Bestellung storniert oder gelöscht,
sind die Positionen wieder **angefordert**. Alle Schritte stehen im Verlauf der Bauakte.

## Bestellungen

**Material** → **Bestellungen** ist der List Report aller Bestellungen, gruppiert **je Lieferant**. Filtern Sie nach
**Status**, **Lieferant** und **Liefertermin ab**, suchen Sie nach Nummer, Artikel, Lieferant oder Ort. Ein Klick öffnet
die **Objektseite** der Bestellung.

![Bestellungen](bilder/bestellungen.png "Bestellungen je Lieferant mit Liefertermin, Lieferadresse, Summe und Status")

### Bestellung anlegen

Bestellungen entstehen aus Materialanforderungen (siehe oben) oder über **Material bestellen** in der Liste:

1. **Lieferant**, optional **Ihr Zeichen** (z. B. Angebotsnummer des Lieferanten) und **Bauakte**.
2. **Liefern an**: **Baustelle** (Adresse der Bauakte), **Lager** (Anschrift des Lagers aus den Systemeinstellungen,
   Firma, Lager; wie Firmensitz oder eigene Anschrift) oder **Andere Adresse**; dazu **Ansprechpartner vor Ort**. Beim
   Lager sind Ansprechpartner und Telefon des Lagers vorbelegt, im Bestell-PDF stehen Bezeichnung und Warenannahmezeiten
   des Lagers über bzw. unter der Lieferadresse.
3. **Liefertermin**, **Zeitfenster** und **Versandart** (z. B. „Lieferung frei Baustelle“, „Abholung“).
4. **Artikel hinzufügen** übernimmt Artikel aus der Suche; mit eingeschalteter Einstellung auch **Freie Position**.
5. **Hinweise an den Lieferanten**, dann **Weiter zur Vorschau** oder **Als Entwurf speichern**.

### Vorschau und bestellen

**Vorschau und bestellen** zeigt links das echte Bestell-PDF und rechts die E-Mail an den Lieferanten: Empfänger aus dem
Lieferanten (änderbar), Betreff und Text aus der Vorlage **Bestellung an Lieferanten** (Einstellungen, E-Mail,
Vorlagen). Das PDF hängt immer an, mit sprechendem Dateinamen wie „Bestellung B-2026-0012 Baustoffhandel Isartal KG.pdf“.
**Bestellen und senden** verschickt die Mail über das E-Mail-Konto der Installation, setzt die Bestellung auf
**Bestellt** und legt das PDF in der Bauakte unter Büro, Bestellungen ab. Ohne E-Mail-Konto oder bei telefonischer
Bestellung wählen Sie **Nur als bestellt markieren**. **Weitere** → **Erneut per E-Mail senden** schickt eine bestellte
Bestellung noch einmal.

Das Bestell-PDF ist ein Geschäftsformular nach DIN 5008: Ihr Logo oben auf Seite 1, Anschrift des Lieferanten im Fenster,
rechts Bestell-Nr. und Datum, Ihr Zeichen, Kundennummer, Ansprechpartner, Durchwahl und Versand, darunter Lieferadresse
und Liefertermin, die Positionen mit Artikelnummer, Menge und Einheit sowie ein Hinweiskasten.

![Bestellung als PDF](bilder/bestellung-pdf.png "Bestellung im Briefstil mit Logo, Informationsblock und Positionen")

### Objektseite und Wareneingang

Die Objektseite zeigt Status, Lieferant, Liefertermin, Lieferziel und Bauakte, die **Positionen** (mit Herkunft
Lexware Office, Materialstamm oder frei und der Bauakte der Anforderung), **Lieferung**, **Lieferant** und den
**Verlauf** (angelegt, gesendet an wen, Statuswechsel, Wareneingang).

**Wareneingang erfassen** bucht die gelieferten Mengen je Position (vorbelegt mit der offenen Menge). Danach ist die
Bestellung **Teilweise geliefert** oder **Geliefert**; auf Wunsch schließen Sie sie trotz fehlender Mengen ab.

| Status | Bedeutung |
|---|---|
| **Entwurf** | Angelegt, noch nicht an den Lieferanten geschickt |
| **Bestellt** | An den Lieferanten verschickt |
| **Bestätigt** | Der Lieferant hat bestätigt |
| **Teilweise geliefert** | Ein Teil ist angekommen |
| **Geliefert** | Ware ist vollständig angekommen |
| **Storniert** | Bestellung entfällt |

Anstehende Lieferungen erscheinen auch im Kopf der Bauakte.

### Material ausschließlich aus Lexware Office

Unter **Systemeinstellungen** → **Module** → **Materialstamm, Lexware Office und Bestellungen** schalten Sie
**Material ausschließlich aus Lexware Office** ein. Dann kommen Positionen in Anforderungen und Bestellungen nur aus den
mit Lexware Office abgeglichenen Artikeln (Artikel und Leistungen, Art „Material“), der Materialstamm ist ausgeblendet.
**Freie Positionen erlauben** lässt zusätzlich Positionen ohne Artikel zu. Bestehende Bestellungen mit Positionen aus dem
Materialstamm bleiben lesbar. Der Schalter wirkt nur mit den Modulen **Lexware Office** und **Lexware Office: Artikel**;
ohne Lexware Office gilt der Materialstamm wie bisher. Die **Lageradresse** pflegen Sie unter **Firma** → **Lager**.

Einkaufspreise kommen nur aus dem Materialstamm; Verkaufspreise aus Lexware Office werden nicht in Bestellungen übernommen.

### Rechte

| Recht | Wofür |
|---|---|
| **Material anfordern** | Materialbedarf der Bauakten pflegen (Web und Apps), Materialliste ansehen |
| **Material sehen** | Bestellungen, Materialanforderungen und Lieferanten sehen |
| **Material bestellen** | Materialstamm pflegen, Anforderungen disponieren, bestellen, Wareneingang |

Die Standardrolle **Baustelle** erhält **Material anfordern** (der Katalog zeigt ihr keine Preise), **Büro und Bauleitung** alle drei Rechte.
