# Material, Bestellungen und Lieferanten

Das Modul **Material** lässt sich unter **Systemeinstellungen** → **Module** ein- und ausschalten (Abschnitt 9.6).
Ausgeschaltet verschwinden Bestellungen, Materialstamm und Lieferanten aus Navigation und Bauakte; die Daten bleiben
erhalten.

## Materialstamm

**Material** → **Materialstamm** enthält die Artikel, die Sie verbauen und bestellen: Bezeichnung, Artikelnummer,
**Kategorie** (Estrichmörtel, Bindemittel, Zuschlag, Dämmung, Folie/Abdeckung, Randdämmstreifen, Zusatzmittel,
Sonstiges), **Einheit**, Standardlieferant und Einkaufspreis je Einheit.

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

Auf der Baustelle steht oft nicht fest, ob Material im Lager liegt und wer es bestellt. Deshalb wird in der Bauakte
nicht direkt bestellt, sondern **Material angefordert**. Das Büro entscheidet danach je Position: **aus dem Lager**
bereitstellen oder **bestellen**.

### Materialbedarf der Bauakte (Web und Apps)

Jede Bauakte hat unter **Material** eine fortlaufende Liste **Materialbedarf**. Oben in der Bauakte führt **Material anfordern**
direkt dorthin, die Eingabezeile ist sofort bereit.

![Materialbedarf](bilder/einkaufsliste.png "Materialbedarf der Bauakte mit Stand je Zeile, Mengen und Bemerkungen")

- **Hinzufügen**: In die Eingabezeile tippen. Passende Artikel (Bezeichnung, Artikelnummer, Lieferant) erscheinen zur
  Auswahl; ohne Auswahl wird der Text als freie Zeile übernommen. Menge und Einheit daneben, **Enter** übernimmt, die
  nächste Zeile ist sofort bereit. Ist **Material ausschließlich aus Lexware Office** eingeschaltet, stehen nur die mit
  Lexware Office abgeglichenen Artikel zur Wahl (freie Zeilen nur, wenn erlaubt).
- **Ändern**: Bezeichnung, **Menge** (Plus und Minus), **Einheit**, **Benötigt bis** und **Bemerkung** direkt in der Zeile.
- **Abhaken**: Über den Stand links: **Auf Lager**, **Bestellt**, **Erhalten**, **Erledigt** oder zurück auf
  **Angefordert**.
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

In den Apps (iOS und Android) steht der Materialbedarf in der Bauakte unter **Materialbedarf**: Eingabezeile mit Return,
Lupe für die Artikelsuche, Mengen mit Plus und Minus, Kreis links zum Abhaken, Antippen der Zeile zum Bearbeiten,
Wischen (iOS) bzw. Menü (Android) zum Entfernen. Alles funktioniert auch ohne Verbindung und wird übertragen, sobald
das Netz wieder da ist.

### Disposition im Büro

**Material** → **Materialanforderungen** zeigt die angeforderten Positionen aller Bauakten, gruppiert nach Bauakte und
sortiert nach dem Bedarfstermin. Filtern Sie nach **Status**, **Benötigt bis** und Suche (Artikel, Artikelnummer,
Bauakte). Positionen mit überschrittenem Termin sind rot markiert.

![Materialanforderungen](bilder/materialanforderungen.png "Disposition der Materialanforderungen über alle Bauakten")

- **Aus Lager**: Die gewählten Positionen werden bereitgestellt; optional vermerken Sie die Lagerentnahme.
- **Bestellen**: Die gewählten Positionen, auch aus verschiedenen Bauakten, werden zu einer **Bestellung** bei einem
  Lieferanten. Lieferung auf die **Baustelle** (nur bei Positionen einer Bauakte), ins **Lager** oder an eine **andere
  Adresse**. Es entsteht ein Entwurf, der mit den Anforderungen verknüpft bleibt.
- **Weitere**: **Erledigt**, **Ablehnen** oder **Zurück auf angefordert**.
- **Kommissionierliste (PDF)**: die gefilterten Positionen als Formular fürs Lager, gestaltet wie die Materialliste. Oben stehen
  Betrieb, Ladetag / Datum, Erstellt von und die Auswahl (Stand, Suche, Zahl der Bauakten und Positionen); Fahrzeug / Kolonne und
  Listen-Nr. bleiben zum Ausfüllen frei. Je Bauakte folgt ein gerahmter Block mit Bauvorhaben, Liefertermin (frühester Termin der
  Zeilen, rechts daneben die Bauvorhaben-Nr. als Strichcode zum Scannen beim Verladen), Lieferadresse, Ansprechpartner vor Ort, Hinweisen (Notizen der Anforderungen, Hinweise und Zugang der Baustelle) und
  **Anlieferung und Baustelle** (Zugang zum Gebäude, Sattelzug, Mischplatz, Restsand, soweit erfasst),
  darunter die Positionen mit Nr., Bezeichnung (klein darunter Stand, Lagerhinweis der Disposition, Bemerkung), Art.-Nr., Menge,
  Einheit und der Ankreuzspalte **Gepackt**. Geht ein Block über das Blattende, stehen seine Angaben und der Tabellenkopf auch oben
  auf dem nächsten Blatt. Am Ende fasst die **Zusammenstellung** gleiches Material über alle Bauakten zusammen (Gesamtmenge je
  Artikel und Einheit, Zahl der Bauakten, Ankreuzspalte **Bereit**). Danach folgen das Hinweisfeld und die Unterschriften
  „Kommissioniert durch“ und „Geprüft / verladen durch“, unten rechts „Blatt x von y“.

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
2. **Liefern an**: **Baustelle** (Adresse der Bauakte), **Lager** (Lageradresse aus den Einstellungen, sonst die
   Firmenanschrift) oder **Andere Adresse**; dazu **Ansprechpartner vor Ort**.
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
ohne Lexware Office gilt der Materialstamm wie bisher. Dort hinterlegen Sie auch die **Lageradresse**.

Einkaufspreise kommen nur aus dem Materialstamm; Verkaufspreise aus Lexware Office werden nicht in Bestellungen übernommen.

### Rechte

| Recht | Wofür |
|---|---|
| **Material anfordern** | Materialbedarf der Bauakten pflegen (Web und Apps), Materialliste ansehen |
| **Material sehen** | Bestellungen, Materialanforderungen und Lieferanten sehen |
| **Material bestellen** | Materialstamm pflegen, Anforderungen disponieren, bestellen, Wareneingang |

Die Standardrolle **Baustelle** erhält **Material anfordern**, **Büro und Bauleitung** alle drei Rechte.
