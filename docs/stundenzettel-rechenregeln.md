# Stundenzettel: Rechenregeln

Das Modul **Stundenzettel** bildet die bisherige Excel-Vorlage „Arbeitszeitnachweis“ (ein Blatt je Mitarbeiter und Monat)
nach. Dieses Dokument hält fest, welche Formel der Vorlage welcher Regel in EstrichONE entspricht, und wo EstrichONE
bewusst abweicht. Umsetzung: `backend/src/EstrichOne.Api/Modules/Timesheets/TimesheetCalculator.cs`, Tests mit
synthetischen Werten: `backend/tests/EstrichOne.Api.Tests/Timesheets/TimesheetCalculatorTests.cs`. Die Weboberfläche rechnet
beim Tippen mit denselben Regeln vor (`web/webapp/util/timesheets.ts`), maßgeblich ist die Berechnung des Servers.

## Aufbau der Vorlage

| Bereich | Zellen der Vorlage | EstrichONE |
|---|---|---|
| Monat | `F1` (Datum, Format „Monat Jahr“) | Jahr und Monat des Stundenzettels |
| Stundenlohn | `M6` | Stundenlohn mit „gültig ab“ (Stundenzettel › Stundenlöhne), sonst Stundensatz aus dem Personalstamm; im Stundenzettel änderbar |
| Zuschlag je Stunde | `M7` (in der Vorlage leer, Spalte K rechnet damit) | Zuschlag des Stundenlohns, im Stundenzettel änderbar |
| Tage | Zeilen 9 bis 39, Spalten A bis M | ein Eintrag je Kalendertag des Monats |
| Urlaub des Jahres | `P8` bis `R25` | Jahresübersicht „Urlaub“ |
| Verpflegungsaufwand | `T8` bis `W20` | Jahresübersicht „Verpflegungsaufwand“ |
| Krankentage des Jahres | `P26` bis `R39` | Jahresübersicht „Krankentage“ |
| Lohnarten | Zeilen 40 bis 48 | Lohnarten |

## Tageszeilen

| Spalte | Formel der Vorlage | Regel in EstrichONE |
|---|---|---|
| A Datum | `A9 = F1`, `A10 = A9+1` | alle Tage des Monats (nicht über das Monatsende hinaus) |
| B Tag | `=+WENN(A9=0;" ";+A9)` mit Format „TTT“ | Wochentag kurz; Wochenenden und gesetzliche Feiertage (Bundesland aus den Personaleinstellungen) werden markiert |
| C, D, E | Eingabe (Uhrzeit Anfang, Ende, Pause) | Eingabe; Pause in Minuten gespeichert |
| F Arbeitsdauer | `=REST(D9-C9-E9;1)` | `((Ende − Anfang − Pause) mod 24 h)`; über Mitternacht ergibt sich wie in Excel der Rest des Tages |
| G Akkord | Eingabe in Euro | Eingabe (nur Büro und Akkordpflege) |
| H Anzahl Arbeiter | Eingabe | Eingabe (1 bis 99) |
| I m² | Eingabe | Eingabe |
| J Lohn | `=F9*24*$M$6` | Dauer in Stunden × Stundenlohn |
| K (ohne Überschrift) | `=F9*24*$M$7` | Dauer in Stunden × Zuschlag je Stunde („Zuschlag“) |
| L Lohn | `=J9+K9` | Lohn gesamt = Lohn + Zuschlag |
| M Baustelle | Freitext | Bauakte aus EstrichONE oder Freitext; dazu die Tagesart (Urlaub, Krank, Feiertag …) und „auswärts“ |

Werte werden wie in Excel ungerundet gerechnet und erst in Anzeige, PDF und Summen auf zwei Nachkommastellen gerundet.

**Abweichung:** Fehlt Anfang oder Ende, ist die Arbeitsdauer 0. Excel würde eine leere Zelle als 0:00 werten und z. B. aus
„Anfang 7:00, Ende leer, Pause 0:30“ 16:30 Stunden machen. Der Excel-Export verwendet deshalb
`=WENN(ODER(C9="";D9="");0;REST(D9-C9-E9;1))`.

**Akkord:** Die Vorlage enthält für die Akkordspalte keine Formel; die Person der Akkordpflege trägt den Betrag ein und
nutzt dafür m² und Anzahl Arbeiter. EstrichONE bietet zusätzlich einen **Akkordsatz je m²** im Stundenzettel an; ist er
gesetzt, erscheint je Tag der Vorschlag `m² × Akkordsatz ÷ Anzahl Arbeiter` (auf Cent gerundet, ohne Arbeiterzahl ÷ 1),
der per Klick übernommen werden kann. Gespeichert wird immer der eingetragene Akkordbetrag.

**Summenzeile:** Die Vorlage hat keine Summenzeile. EstrichONE zeigt die Summen von Arbeitsdauer, Akkord, m², Lohn,
Zuschlag, Lohn gesamt und die Zahl der Tage „auswärts“ unter der Tabelle (Excel-Export: Zeile 40).

## Tagesarten und Vorbelegung

Jeder Tag hat neben den Zeiten eine Art: keine, Urlaub, Urlaub (halber Tag), Krank, Feiertag, Unbezahlt, Schlechtwetter
oder Bezahlt abwesend. Beim Anlegen (und mit **Übernehmen** für leere Tage) wird vorbelegt:

1. Gesetzlicher Feiertag an einem Arbeitstag des Mitarbeiters: **Feiertag**.
2. Genehmigte Abwesenheit aus „Urlaub und Abwesenheit“ (falls eingeschaltet): Urlaubsarten (zählen vom Urlaubskonto) →
   **Urlaub**, Krankheit mit Entgelt → **Krank**, unbezahlte Arten (unbezahlter Urlaub, Kind krank) → **Unbezahlt**, übrige
   bezahlte Arten (Berufsschule, Fortbildung, Sonderurlaub, Überstundenabbau) → **Bezahlt abwesend**. Krankheit geht vor
   Urlaub (§ 9 BUrlG). Halbe Tage bleiben halbe Tage.
3. Geplante Einsätze (Disposition, falls eingeschaltet): Baustelle (Bauakte), Anfang und Ende des Einsatzes, eine Pause
   (Vorgabe 30 Minuten, Einstellungen) bei mehr als sechs Stunden und „auswärts“ bei mehr als acht Stunden Anwesenheit.

Tage mit Eingaben werden dabei nie überschrieben. Weicht die Tagesart von „Urlaub und Abwesenheit“ ab, zeigt die Tabelle
einen Hinweis.

## Lohnarten (Zeilen 40 bis 48)

Stunden je Urlaubs-, Feiertags- und Krankheitstag: im Stundenzettel änderbar, sonst Wochenstunden ÷ Arbeitstage laut
Personalstamm, sonst 8 (wie die Vorlage mit „Feiertag 8 Stunden“).

| Lohnart | Einheit | Menge (F) | Faktor (I) | Betrag (K) |
|---|---|---|---|---|
| Akkordlohn | Stunden | `=SUMME(G9:G39)` (Euro, wie in der Vorlage) | 0 | `=SUMME(G9:G39)` |
| Urlaub | Stunden | Urlaubstage × Stunden je Tag, änderbar | Stundenlohn (`M6`) | `=F42*I42` |
| unbezahlter Urlaub | Tag | Tage „Unbezahlt“, änderbar | 0 | `=F43*I43` (immer 0) |
| Feiertag | Stunden | Feiertage × Stunden je Tag, änderbar | Stundenlohn | `=F44*I44` |
| Lohnfortzahlung | Stunden | Krankheitstage × Stunden je Tag, änderbar | Stundenlohn | `=F45*I45` |
| Weihnachtsgeld | Pauschal | leer | 0 | Betrag (Eingabe) |
| schlecht Wetter | Stunden | Schlechtwettertage × Stunden je Tag, änderbar | Eingabe (Vorlage: leer = 0) | `=F47*I47` |
| Sonstige bezahlte Abwesenheit | Stunden | Tage „Bezahlt abwesend“ × Stunden je Tag | Stundenlohn | Menge × Faktor; nur aufgeführt, wenn es solche Tage gibt (nicht in der Vorlage) |

* **Lohn / Gehalt** (`M48`) = `SUMME(K41:L47)`, also die Summe der Beträge der Lohnarten.
* **Abschlag** (`F48`) wird nur ausgewiesen und **nicht** abgezogen, wie in der Vorlage.
* Der Zeitlohn der Tageszeilen (Spalte J) geht wie in der Vorlage **nicht** in „Lohn / Gehalt“ ein. Für den Steuerberater
  stehen daneben **Zeitlohn Std** = Summe der Arbeitsdauer und **Bez. Std** = Zeitlohn Std + Stunden aus Urlaub, Feiertag,
  Lohnfortzahlung, schlecht Wetter und sonstiger bezahlter Abwesenheit (in der Vorlage leere Spalten `M40`, `N40`).
* Der Faktor „Urlaub“, „Feiertag“ und „Lohnfortzahlung“ ist in der Vorlage als Zahl eingetragen und entspricht dem
  Stundenlohn; EstrichONE verwendet den Stundenlohn des Stundenzettels (Excel-Export: `=$M$6`).

## Urlaub des Jahres (P8 bis R25)

* **Urlaubanspruch** (`P10`): Anspruch aus dem Urlaubskonto (inklusive Korrektur, anteilig bei Ein- oder Austritt), ohne
  das Modul „Urlaub und Abwesenheit“ aus dem Personalstamm; im Stundenzettel änderbar.
* **Anspruch Vorjahr** (`Q10`): Übertrag aus dem Urlaubskonto bzw. Personalstamm; änderbar.
* **Gesamtanspruch** (`R10`) = `P10+Q10`.
* **Zeiträume** (`P13` ff.): aufeinanderfolgende Urlaubstage, auch über Wochenenden und Feiertage hinweg, bilden einen
  Zeitraum („04.01. bis 11.01.2027“); **Anzahl Tage** = Summe der Tage (halbe Tage 0,5).
* **Resturlaub** (`R13` ff.): `R13 = R10-Q13`, danach `R14 = R13-Q14` usw.
* Berücksichtigt wird das laufende Jahr bis zum Ende des Monats des Stundenzettels: Monate mit Stundenzettel nach dessen
  Tagen, Monate ohne Stundenzettel nach „Urlaub und Abwesenheit“.

## Krankentage des Jahres (P26 bis R39)

* Zeiträume wie beim Urlaub (Arbeitstage), **Anzahl Tage** je Zeitraum.
* **Insgesamt**: `R31 = Q31`, danach `R32 = R31+Q32` usw.

## Verpflegungsaufwand (T8 bis W20)

* Je Monat die Zahl der Tage, an denen der Mitarbeiter mehr als acht Stunden von seinem Wohnort abwesend war: in
  EstrichONE die Tage mit Haken **auswärts** im Stundenzettel des Monats (Monate ohne Stundenzettel: 0).
* **Gesamt-Anzahl** (`V20`) = `U12+U13+U14+U15+U16+U17+W12+W13+W14+W15+W16+W17`.

## Ablauf je Mitarbeiter und Monat

| Status | Wer bearbeitet | Nächste Schritte |
|---|---|---|
| In Bearbeitung | Büro (Recht „Stundenzettel erfassen und pflegen“): alle Spalten und Kopfwerte | Zur Akkordpflege übergeben, Abschließen |
| Zur Akkordpflege übergeben | Akkordpflege (Recht „Akkord pflegen“): nur Akkord, Anzahl Arbeiter, m², Akkordsatz | Akkord gepflegt (zurück ans Büro); Büro kann zurückholen |
| Akkord gepflegt | Büro: alle Spalten | erneut übergeben, Abschließen |
| Abgeschlossen | niemand; Stundenlohn und Zuschlag sind festgeschrieben | PDF, Excel, Versand an den Steuerberater; Wieder öffnen nur mit Grund |

Übergabe und Rückgabe benachrichtigen die Beteiligten (Ereignisse „Stundenzettel zur Akkordpflege“ und „Akkord gepflegt“).
Jeder Schritt steht im Verlauf des Stundenzettels.
