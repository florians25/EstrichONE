# Tankbelege

Mit dem Modul **Tankbelege** fotografieren Mitarbeiter ihre Tankquittung direkt nach dem Tanken in der App (iPhone,
iPad, Android); das Büro prüft die Belege, gibt sie frei, erstattet private Auslagen bzw. bucht Karten-Belege und
übergibt sie als CSV an die Buchhaltung. Die Liste und ihre Ausgabe folgen dem Aufbau einer klassischen Excel-Tankliste
(Datum, Name, Menge, Preis, Ort, Uhrzeit und Literpreis, Summe, Kilometerstand und rechts daneben die Summen je
Mitarbeiter und Monat); eine bestehende Excel-Tankliste übernehmen Sie mit wenigen Klicks. Das Modul lässt sich unter
**Systemeinstellungen** → **Module** (Bereich Büro) ein- und ausschalten (Abschnitt 9.6); es braucht **Maschinen und
Fahrzeuge**. Ein Beleg gehört zu einem Fahrzeug aus **Planung** → **Geräte & Fahrzeuge**, sofern Ihr Betrieb Fahrzeuge
pflegt; sonst wird er ohne Fahrzeug erfasst.

## Was ein Tankbeleg enthält

| Angabe | Bedeutung |
|---|---|
| **Datum** und **Uhrzeit** | laut Beleg; in der App mit jetzt vorbelegt |
| **Getankt von** | der Mitarbeiter (in der App der angemeldete Benutzer) |
| **Fahrzeug** | aus **Geräte & Fahrzeuge**, falls gepflegt; sonst **Ohne Fahrzeug** |
| **Positionen** | eine oder mehrere: **Art** (Diesel, Benzin, AdBlue, Wäsche, Sonstiges), **Für** (**Fahrzeug** oder **Kanister bzw. Maschine**, z. B. Diesel für Estrichpumpe oder Kompressor), **Menge** in Litern (nicht bei der Wäsche), **Betrag brutto** und optional der **Literpreis laut Beleg** |
| **Literpreis** | berechnet aus Betrag und Menge, mit Prüfung gegen den Literpreis laut Beleg |
| **Summe** | Summe aller Positionen |
| **Kilometerstand** | Tacho beim Tanken, verglichen mit dem letzten Stand des Fahrzeugs (ohne Fahrzeug: des Mitarbeiters) |
| **Tankstelle** | Ort bzw. Tankstelle; bei der Eingabe stehen Tankstellen aus bisherigen Belegen zur Auswahl |
| **Bezahlt mit**, **Notiz**, **Belegfoto** | Tankkarte, Firmenkarte oder privat ausgelegt; Foto bzw. Scan des Belegs |

Nur der Kraftstoff, der in den Tank des Fahrzeugs geht, zählt zum Verbrauch des Fahrzeugs. Kanister, AdBlue und Wäsche
zählen zu den Kosten.

## Belege prüfen und freigeben

**Büro** → **Tankbelege** listet die Belege des gewählten Zeitraums (Standard: laufender und voriger Monat) mit Belegfoto,
Datum und Uhrzeit, Nummer, Mitarbeiter, Positionen mit Literpreis, Fahrzeug und Tankstelle, Kilometerstand, Verbrauch,
Summe, Zahlart und Status.

![Tankbelege](bilder/tankbelege.png "Tankbelege mit Filter, Positionen, Literpreis, Hinweisen und Status")

Filtern Sie nach **Zeitraum**, **Fahrzeug**, **Mitarbeiter**, **Tankstelle** (Teil des Namens genügt), **Status** (Neu,
Geprüft, Erstattet/Gebucht, Abgelehnt oder „Offen“) und **Zahlart** (Tankkarte, Firmenkarte, privat ausgelegt);
**Nur mit Hinweisen** zeigt die auffälligen Belege.

Ein Klick auf einen Beleg öffnet ihn mit dem Foto in voller Größe (Klick auf das Foto öffnet das Original), allen
Angaben, den Hinweisen und dem Verlauf der Prüfung. Je nach Stand gibt es:

| Aktion | Wirkung |
|---|---|
| **Freigeben** | Beleg ist geprüft (Status **Geprüft**) |
| **Ablehnen** | mit Grund, den der Mitarbeiter in der App sieht; korrigiert er den Beleg, liegt er wieder als **Neu** vor |
| **Erstattet** bzw. **Gebucht** | nach der Freigabe: privat ausgelegte Beträge erstattet, Karten-Belege gebucht. Danach ist der Beleg unveränderlich. |
| **Zurücknehmen** | Freigabe oder Ablehnung zurücknehmen (wieder **Neu**) |
| **Bearbeiten**, **Löschen** | Angaben korrigieren bzw. Fehlerfassung entfernen (nicht mehr nach der Erstattung/Buchung) |

Mehrere Belege entscheiden Sie auf einmal: Häkchen setzen und oben **Freigeben**, **Ablehnen** oder **Erstattet/Gebucht**
wählen. Jede Entscheidung steht im **Protokoll**.

> **Hinweis:** Für die monatliche Erstattung filtern Sie Zahlart **Privat ausgelegt** und Status **Geprüft**, markieren
> alle Belege und klicken **Erstattet/Gebucht**.

## Hinweise zur Plausibilität

EstrichONE vergleicht jeden Beleg mit den übrigen Belegen desselben Fahrzeugs (Belege ohne Fahrzeug: mit den übrigen
Belegen desselben Mitarbeiters) und markiert Auffälliges (die Hinweise blockieren nichts, Sie entscheiden):

| Hinweis | Bedeutung |
|---|---|
| **Kilometerstand rückwärts** | kleiner als bei einem früheren Beleg (oder größer als bei einem späteren), oft ein Tippfehler |
| **Kilometerstand springt** | mehr als 2.500 km seit dem vorigen Beleg: Tippfehler oder ein fehlender Beleg |
| **Literpreis weicht ab** | der Literpreis laut Beleg weicht um mehr als 2 Cent von Betrag geteilt durch Menge ab |
| **Literpreis ungewöhnlich** | Diesel oder Benzin unter 1,00 oder über 3,50 €/l, AdBlue unter 0,30 oder über 4,00 €/l |
| **Menge fehlt** | Kraftstoff ohne Liter (kommt bei übernommenen Altdaten vor) |
| **Verbrauch auffällig** | Verbrauch seit dem vorigen Tanken (voll zu voll) liegt deutlich unter der Hälfte oder über dem 1,6-Fachen des üblichen Werts dieses Fahrzeugs; ohne genug Vergleichswerte unter 3 oder über 45 l/100 km |
| **Möglicher Doppelbeleg** | gleiches Fahrzeug, gleicher Tag, gleicher Betrag |
| **Mehr als der Tank fasst** | Liter größer als die **Tankgröße** des Fahrzeugs (in **Geräte & Fahrzeuge** beim Fahrzeug pflegen; AdBlue zählt nicht) |
| **Ohne Foto** | kein Belegfoto vorhanden (nicht bei Belegen aus der übernommenen Excel-Tankliste) |

## Belege im Büro erfassen

**Beleg erfassen** trägt einen Papierbeleg im Web nach: **Getankt von** (mit dem Recht „Tankbelege prüfen“ auch für
andere), **Datum**, **Uhrzeit**, **Fahrzeug** (vorbelegt mit dem heutigen Dispo-Fahrzeug, oder **Ohne Fahrzeug**),
**Kilometerstand** (das Feld zeigt den letzten bekannten Stand; liegt der neue Stand darunter oder mehr als 2.500 km
darüber, erscheint ein Hinweis), **Tankstelle** (mit Vorschlägen aus bisherigen Belegen), **Bezahlt mit** und die
**Positionen**.

![Tankbeleg erfassen](bilder/tankbelege-erfassen.png "Tankbeleg mit zwei Positionen: Fahrzeug und Kanister")

Jede Position hat **Art**, **Für** (Fahrzeug oder Kanister bzw. Maschine), **Menge**, **Betrag brutto** und optional
den **Literpreis laut Beleg**. Daneben steht der berechnete **Literpreis**; ein auffälliger Preis ist gelb markiert.
**Position hinzufügen** ergänzt z. B. den Kanister für die Estrichpumpe oder die Wäsche, das Kreuz entfernt eine
Position. Unten steht die **Summe brutto**. **Belegfoto hinzufügen** lädt einen Scan oder ein Foto hoch. Die
**Belegnummer** vergibt EstrichONE aus dem Nummernkreis **Tankbelege** (Standard `TB-{JJJJ}-{NNNN}`); das Feld zeigt
„wird automatisch vergeben“.

## Summen je Mitarbeiter und Monat

Der Reiter **Summen je Mitarbeiter und Monat** zeigt für den Zeitraum und die Filter eine Tabelle wie der Bereich
„Einzeln berechnet“ einer Excel-Tankliste: je Mitarbeiter eine Zeile, je Monat eine Spalte mit der Summe brutto, rechts
**Gesamt** und unten die **Summe** aller Mitarbeiter. Abgelehnte Belege zählen nicht mit. Anders als in Excel muss
niemand Formeln pflegen: Jeder neue Beleg zählt sofort im richtigen Monat.

![Summen je Mitarbeiter und Monat](bilder/tankbelege-summen.png "Summen je Mitarbeiter und Monat")

## Auswertung je Fahrzeug

Der Reiter **Auswertung je Fahrzeug** zeigt für den Zeitraum je Fahrzeug Belege, Kraftstoff, AdBlue, Kosten brutto,
gefahrene Strecke und den **Ø-Verbrauch** in l/100 km, darunter dieselben Werte **je Monat**. Abgelehnte Belege zählen
nicht mit. Ein Klick auf ein Fahrzeug zeigt dessen Belege.

Auch in **Planung** → **Geräte & Fahrzeuge** öffnet das Belegsymbol bei einem Fahrzeug **Tankbelege und Verbrauch**:
Ø-Verbrauch der letzten zwölf Monate, Kraftstoff, Kosten, letzter Kilometerstand, die Monate und die letzten Belege.

## Ausgabe als Excel, CSV und PDF

**Ausgabe** gibt die Belege des aktuellen Filters (ohne abgelehnte) aus:

| Eintrag | Inhalt |
|---|---|
| **Tankliste als Excel** | Aufbau der bisherigen Liste: Kopf „Tanken ab …“, Spalten **Datum**, **Name**, **Menge**, **Preis**, **Menge**, **Preis**, **Ort**, **Zeit u. Preis /L**, **Summe**, **Kilometerstand**, dazu **Fahrzeug**, **Beleg** und **Positionen**. Ab der dritten Position eines Belegs folgen Folgezeilen. Rechts daneben **Einzeln berechnet** mit den Summen je Mitarbeiter und Monat als Formeln, die bei Änderungen in Excel mitrechnen. |
| **Tankliste als CSV** | dieselben Spalten als CSV (Semikolon, Komma als Dezimalzeichen) |
| **Tankliste als PDF** | Formular im ERP-Stil (Querformat): Kopf mit Zeitraum, Summe, Anzahl der Belege und Litern, darunter die Summen je Mitarbeiter und Monat und die Belege, zum Ablegen oder Ausdrucken |
| **CSV für die Buchhaltung (DATEV)** | siehe unten |

## Export für die Buchhaltung

**CSV für die Buchhaltung (DATEV)** lädt die Belege des aktuellen Filters (ohne abgelehnte) als CSV-Datei herunter: Semikolon getrennt,
Komma als Dezimalzeichen, UTF-8, öffnet direkt in Excel. Die ersten Spalten folgen dem DATEV-Buchungsstapel: **Umsatz
(brutto)**, **Soll/Haben-Kennzeichen**, **WKZ Umsatz**, **Belegdatum**, **Belegfeld 1** (Belegnummer), **Buchungstext**
(z. B. „Diesel 61,37 l LA-EM 214“) und **KOST1 - Kostenstelle** (Inventarnummer des Fahrzeugs); danach Steuersatz,
Fahrzeug, Kennzeichen, Kraftstoff, Liter, Preis je Liter, Kilometerstand, Zahlart, **Erstattung an** (bei privat
ausgelegten Belegen), Mitarbeiter, Tankstelle und Status. Konten ordnet Ihre Buchhaltung beim Import zu.

## Excel-Tankliste übernehmen

Führen Sie Ihre Tankbelege bisher in einer Excel-Liste, übernehmen Sie sie mit **Excel-Tankliste übernehmen**
(Recht „Tankbelege prüfen“):

1. **Datei wählen** und die Liste als .xlsx auswählen (ältere .xls-Dateien vorher in Excel als .xlsx speichern).
   EstrichONE erkennt die Spalten an den Überschriften **Datum**, **Name**, **Menge**, **Preis**, **Menge**, **Preis**,
   **Ort**, **Zeit u. Preis /L**, **Summe** und **Kilometerstand**.
2. Legen Sie fest, wofür die **zweite Spalte Menge/Preis** steht (Standard **Kanister bzw. Maschine**, sonst **Weiteres
   Fahrzeug**), welcher **Kraftstoff** gilt und womit **bezahlt** wurde. **Als geprüft übernehmen** markiert die
   Altdaten gleich als geprüft.
3. Prüfen Sie die **Vorschau**: jede Zeile mit Datum, Uhrzeit, Name, Positionen, Ort, Kilometerstand, Summe und dem
   Ergebnis der Prüfung. **Fehler und Hinweise** zeigt nur die auffälligen Zeilen.
4. **Namen zuordnen**: Jeder Name der Liste bekommt einen Benutzer (EstrichONE schlägt passende Benutzer vor) und
   optional sein **Fahrzeug**. Namen mit **Nicht übernehmen** werden übersprungen.
5. **… Belege übernehmen**. Jede Zeile wird ein Tankbeleg mit eigener Nummer; die Notiz nennt die Zeile der Liste.

![Excel-Tankliste übernehmen](bilder/tankliste-import.png "Vorschau mit Positionen, Prüfung und Hinweisen")

So liest EstrichONE die Liste:

| In der Liste | Übernahme |
|---|---|
| Menge als Text („41,20 L“) oder Zahl | Liter |
| „Wäsche“ statt einer Menge | Position **Wäsche** mit dem Preis daneben |
| „Zeit u. Preis /L“ als Text („7.15 Uhr / 2,03 €“) | **Uhrzeit** und **Literpreis laut Beleg** |
| „Ad Blue“ in dieser Spalte und nur eine Summe | Position **AdBlue** |
| Zeile ohne Datum und Name, nur mit Mengen und Preisen | weitere Positionen des Belegs darüber |
| Zeile mit Name, aber ohne Datum | Datum der Zeile darüber (mit Hinweis) |
| Kilometerstand mit Punkten oder „km“ („53.100 km“, „KM: 53.100“) | Kilometerstand |
| Text wie ein Kennzeichen in der Spalte Kilometerstand | Zuordnung zum passenden Fahrzeug, sonst als Notiz |
| Preis fehlt, Menge und Literpreis vorhanden | Preis errechnet (mit Hinweis) |
| Summe weicht von den Positionen ab | Hinweis; übernommen werden die Positionen |
| Datum nicht lesbar, Preis fehlt ganz | Fehler: Zeile wird nicht übernommen |

Der Reiter **Abgleich „Einzeln berechnet“** vergleicht die Summen rechts in Ihrer Liste mit den Zeilen. Abweichungen
entstehen meist, wenn eine Zeile in einer Formel vergessen oder doppelt gezählt wurde.

> **Hinweis:** Korrigieren Sie Zeilen mit Fehlern in Excel und laden Sie die Datei erneut hoch. Bereits übernommene
> Zeilen erkennt EstrichONE und überspringt sie; Sie können eine weiter geführte Liste also jederzeit erneut übernehmen.

## Rechte und Aufbewahrung

| Recht | Bedeutung |
|---|---|
| **Eigene Tankbelege erfassen und sehen** | App und Web; für das Belegfoto zusätzlich „Fotos, Videos und Dokumente hochladen“. Standardrollen Baustelle sowie Büro und Bauleitung |
| **Alle Tankbelege sehen, prüfen, …** | Liste aller Belege, Freigeben, Ablehnen, Erstatten/Buchen, Summen je Mitarbeiter und Monat, Auswertung, Excel-Tankliste übernehmen, Fotos aller Belege. Standardrolle Büro und Bauleitung |
| **Tankbelege exportieren** | Tankliste als Excel, CSV und PDF, CSV für die Buchhaltung. Standardrolle Büro und Bauleitung |

Belegfotos liegen wie alle Dateien im Speicher von EstrichONE (Sicherung, Auslagerung). Ist ein **Archivserver**
gekoppelt, gehen sie nach der Regel **Tankbelege** sofort nach dem Hochladen ins revisionssichere Archiv, mit
**10 Jahren** Aufbewahrung (Buchungsbelege, § 147 AO); Frist und Auslöser lassen sich unter **System** → **Archiv**
anpassen.
