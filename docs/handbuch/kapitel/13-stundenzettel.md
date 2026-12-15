# Stundenzettel

Das Modul **Stundenzettel** ersetzt den bisherigen Arbeitszeitnachweis in Excel: je Mitarbeiter und Monat ein Blatt mit
allen Tagen, Uhrzeiten, Pausen, Akkord, Baustelle, Urlaub, Krankheit, Verpflegungsaufwand und Lohnarten. Das Büro pflegt
die Zeiten, eine Person der Akkordpflege trägt den Akkord ein, danach schließt das Büro ab und gibt die Unterlagen als PDF
an den Steuerberater. Sie schalten das Modul unter **Systemeinstellungen** → **Module** (Bereich Personal) ein; es braucht
das Modul **Personal**. Ab Werk ist es aus.

Die Rechenregeln entsprechen den Formeln der Excel-Vorlage; die genaue Gegenüberstellung steht in
`docs/stundenzettel-rechenregeln.md`.

## Rechte und Rollen

| Recht | Wofür |
|---|---|
| **Eigene Stundenzettel ansehen** | Mitarbeiter sehen ihre eigenen Stundenzettel und laden das PDF (Rolle Baustelle) |
| **Stundenzettel erfassen und pflegen** | Büro: Zeiten, Baustellen, Abwesenheiten, Lohnarten, Stundenlöhne, Übergabe an die Akkordpflege |
| **Akkord pflegen** | nur die Spalten Akkord, Anzahl Arbeiter und m² übergebener Stundenzettel, Rückgabe an das Büro |
| **Stundenzettel abschließen** | Abschluss und Wieder öffnen, PDF und Excel für den Steuerberater, Versand per E-Mail |

Die neue Standardrolle **Akkordpflege** enthält „Akkord pflegen“ und „Eigene Stundenzettel ansehen“. Weisen Sie sie unter
**Verwaltung** → **Benutzer** der Person zu, die bisher die Akkordspalte der Excel gepflegt hat. Bei bestehenden
Installationen ergänzen Sie die Rolle **Büro und Bauleitung** bei Bedarf um die Rechte der Stundenzettel
(**Verwaltung** → **Rollen**); neue Installationen haben sie bereits.

## Monatsübersicht

**Personal** → **Stundenzettel** zeigt für den gewählten **Monat** (Vorgabe: Vormonat) alle beschäftigten Mitarbeiter mit
Status, Stunden, Akkord, Lohn/Gehalt, Urlaubs- und Krankheitstagen (Krank und Krank mit AU) und der Person der
Akkordpflege. Der Status steht einzeilig mit Symbol und Farbe: **Nicht angelegt** (neutral), **In Bearbeitung**
(Information), **Zur Akkordpflege übergeben** (Warnung), **Akkord gepflegt** (hervorgehoben) und **Abgeschlossen** (Erfolg).

![Stundenzettel](bilder/stundenzettel.png "Monatsübersicht mit Status je Mitarbeiter")

* **Fehlende anlegen** legt für alle Mitarbeiter ohne Stundenzettel einen an. Ein Klick auf einen Mitarbeiter ohne
  Stundenzettel legt nur dessen Stundenzettel an.
* Mit Häkchen übergeben Sie mehrere Stundenzettel auf einmal an die Akkordpflege oder schließen sie ab.
* **Stundenlöhne**: Stundenlohn und optional Zuschlag je Stunde mit **gültig ab**. Ein Stundenzettel nimmt den Stundenlohn,
  der am Monatsersten gilt; ohne Eintrag den Stundensatz aus dem Personalstamm.
* **Einstellungen**: Name und E-Mail-Adresse des Steuerberaters und die Pause, die beim Übernehmen geplanter Einsätze
  vorgeschlagen wird.

## Erfassen wie in Excel

Ein Stundenzettel enthält alle Tage des Monats. Wochenenden sind grau, gesetzliche Feiertage farbig hinterlegt und mit
Namen versehen. Beim Anlegen übernimmt EstrichONE für leere Tage:

* Feiertage an Arbeitstagen,
* genehmigte Abwesenheiten aus **Urlaub und Abwesenheit** (Urlaub, auch halbe Tage, Krankheit, **Krank mit AU**,
  unbezahlter Urlaub, sonstige bezahlte Abwesenheit wie Berufsschule); diese Tage tragen unter der Art den Hinweis
  **Aus Abwesenheiten**,
* geplante Einsätze aus der Disposition mit Baustelle, Anfang und Ende, einer Pause bei mehr als sechs Stunden und dem
  Haken **Ausw.** (mehr als acht Stunden vom Wohnort abwesend) bei mehr als acht Stunden.

**Aktualisieren** holt später gepflegte Abwesenheiten, Feiertage und Einsätze in den Stundenzettel:

* Leere Tage werden wie beim Anlegen gefüllt.
* Tage mit dem Hinweis **Aus Abwesenheiten** folgen den Abwesenheiten: Wird aus „Krankheit“ eine Krankmeldung „Krank mit
  AU“, ändert sich die Art; wird die Abwesenheit gelöscht, wird die Art wieder leer.
* Alles, was Sie von Hand eingetragen haben, bleibt unverändert, auch eine von Hand gesetzte Art. Weicht sie von den
  Abwesenheiten ab, steht unter der Art „Laut Abwesenheiten: …“. Sobald Sie die Art eines übernommenen Tages ändern,
  gilt der Tag als von Hand gepflegt.

Die Tastatur arbeitet wie in Excel:

| Taste | Wirkung |
|---|---|
| Tab, Umschalt+Tab | nächste bzw. vorige Spalte |
| Enter, Pfeil nach unten | gleiche Spalte am nächsten Tag |
| Pfeil nach oben, Umschalt+Enter | gleiche Spalte am vorigen Tag |
| Strg+S | speichern |
| Strg+D | leeren Tag wie den letzten erfassten Arbeitstag füllen (Zeiten und Baustelle) |

Uhrzeiten dürfen Sie kurz tippen: „7“ wird 07:00, „1630“ wird 16:30. Die Pause tippen Sie als „0:30“, „0,5“ oder „30“
(Minuten). Dauer, Lohn und Lohn gesamt rechnen sofort mit; die Summen stehen unter der Tabelle.

Die **Baustelle** wählen Sie aus den Bauakten (Vorschläge beim Tippen oder die Suche über das Symbol im Feld) oder tragen
sie frei ein. Eine gewählte Bauakte ist blau umrandet. In der Spalte **Art** setzen Sie Urlaub, halben Urlaubstag,
Krank, **Krank mit AU** (mit Arbeitsunfähigkeitsbescheinigung), Feiertag, unbezahlten Urlaub, Schlechtwetter oder
bezahlte Abwesenheit; weicht die Art von den Abwesenheiten ab, steht ein Hinweis unter der Art.

### Zeiten auf folgende Tage übernehmen

Arbeitet ein Mitarbeiter mehrere Tage gleich, erfassen Sie nur den ersten Tag und übernehmen ihn:

1. Klicken Sie in der Zeile des erfassten Tages ganz rechts auf das Symbol **Kopieren** (Tooltip „Auf folgende Tage
   übernehmen“).
2. Unter **Übernehmen bis** steht der Freitag der Woche (am Freitag der Freitag der Folgewoche). Mit **Rest der Woche**
   bzw. **Bis Monatsende** wählen Sie schnell, oder Sie wählen ein anderes Datum.
3. Unter **Felder** legen Sie fest, was übernommen wird: **Zeiten (Anfang, Ende, Pause)**, **Baustelle** und **Ausw.**
   sind vorbelegt, **Akkord, Anzahl Arbeiter und m²** nicht.
4. **Übernehmen** füllt die Tage; Dauer, Lohn und Summen rechnen sofort mit. Gespeichert wird wie bei jeder Eingabe mit
   **Speichern** (oder Strg+S).

Übernommen wird nur auf Arbeitstage: Wochenenden, Feiertage und Tage mit einer Art (Urlaub, Krank, Krank mit AU,
Schlechtwetter usw.) werden übersprungen. Tage, an denen schon etwas eingetragen ist, bleiben unverändert, es sei denn,
Sie setzen **Vorhandene Einträge überschreiben**; dann werden nur die gewählten Felder ersetzt. Die Meldung nennt die
Anzahl der gefüllten Tage, bzw. „Keine passenden Tage“.

In leeren Arbeitstagen steht statt des Symbols Kopieren ein Pfeil nach unten, **Wie Vortag**: Er übernimmt Anfang, Ende,
Pause und Baustelle des letzten Arbeitstags mit Zeiten. Dasselbe erreichen Sie mit **Strg+D** in einem Feld des leeren
Tages. Beides sehen Sie nur, wenn Sie die Zeiten bearbeiten dürfen; die Akkordpflege und abgeschlossene Stundenzettel
zeigen es nicht.

### Krank mit AU

**Krank mit AU** zählt wie **Krank**: für die Lohnfortzahlung, die Krankheitstage der Monatsübersicht und die
Krankentage des Jahres. Zusätzlich weist EstrichONE die Tage mit AU getrennt aus: im Reiter **Urlaub, Krankheit,
Verpflegung** („Insgesamt 5 Tage, davon mit AU 5 Tage“), bei den Zeiträumen („07.06. bis 11.06.2027 mit AU“ bzw.
„davon 2 mit AU“) und in PDF und Excel für den Steuerberater (Art je Tag und Zeiträume der Krankentage).

Aus **Urlaub und Abwesenheit** kommt ein Tag als „Krank mit AU“, wenn die Krankmeldung die Art **Krank mit AU** hat oder
zur Krankmeldung eine AU-Bescheinigung hochgeladen bzw. die eAU als abgerufen markiert ist. Die Art **Krank mit AU**
(Kürzel AU) gibt es als Standardart in allen Installationen; mit ihr gilt die AU als vorliegend, die Warnung „AU fehlt“
entfällt. Ohne das Modul **Urlaub und Abwesenheit** setzen Sie die Art von Hand.

![Stundenzettel erfassen](bilder/stundenzettel-erfassen.png "Erfassung eines Monats mit Feiertagen, Urlaub und Baustellen")

## Kopfdaten und Lohnarten

Im Reiter **Kopfdaten und Lohnarten** ändern Sie bei Bedarf für diesen Monat Stundenlohn, Zuschlag, Akkordsatz je m², die
Stunden je Urlaubs-, Feiertags- und Krankheitstag (Vorgabe aus den Wochenstunden, sonst 8), Urlaubsanspruch und Anspruch
aus dem Vorjahr. Leere Felder zeigen den berechneten Wert grau an.

Die Lohnarten folgen der Vorlage: Akkordlohn (Summe der Akkordspalte), Urlaub, unbezahlter Urlaub, Feiertag,
Lohnfortzahlung, Weihnachtsgeld, schlecht Wetter und, falls vorhanden, sonstige bezahlte Abwesenheit. Die Mengen ergeben
sich aus den Tagen und lassen sich überschreiben; Weihnachtsgeld, Faktor für schlecht Wetter und **Abschlag** tragen Sie
ein. **Lohn / Gehalt** ist die Summe der Beträge; der Abschlag wird ausgewiesen, nicht abgezogen. **Zeitlohn Std** und
**Bez. Std** geben die gearbeiteten und die bezahlten Stunden an.

Der Reiter **Urlaub, Krankheit, Verpflegung** zeigt das laufende Jahr bis zum Monatsende: Anspruch, Vorjahr,
Gesamtanspruch, genommene Zeiträume mit Resturlaub, Krankheitszeiträume mit Summe und die Verpflegungstage je Monat.

## Ablauf mit der Akkordpflege

| Status | Bedeutung |
|---|---|
| **In Bearbeitung** | Das Büro pflegt den Stundenzettel. |
| **Zur Akkordpflege übergeben** | Die gewählte Person wurde benachrichtigt; sie bearbeitet nur Akkord, Anzahl Arbeiter, m² und den Akkordsatz. Das Büro kann den Stundenzettel **zurückholen**. |
| **Akkord gepflegt** | Die Akkordpflege hat ihn zurückgegeben; das Büro wurde benachrichtigt und kann weiter ändern, erneut übergeben oder abschließen. |
| **Abgeschlossen** | Gesperrt, Stundenlohn und Zuschlag sind festgeschrieben. **Wieder öffnen** geht nur mit Grund. |

Die Person der Akkordpflege findet ihre Stundenzettel unter **Personal** → **Stundenzettel**. Ist ein Akkordsatz je m²
hinterlegt, schlägt EstrichONE je Tag den Akkord vor (m² × Akkordsatz ÷ Anzahl Arbeiter); ein Klick übernimmt ihn.
Danach **Akkord gepflegt, zurück an das Büro**.

![Akkordpflege](bilder/stundenzettel-akkord.png "Akkordpflege: nur Akkord, Anzahl Arbeiter und m² sind bearbeitbar")

Jeder Schritt steht im Reiter **Verlauf** mit Zeit, Person und Hinweis.

## PDF, Excel und Steuerberater

* **PDF** im Stundenzettel: Querformat im ERP-Formularstil (Formularschrift Liberation Sans, dünne Rahmen, graue Titelleisten)
  mit dem Belegkopf aus Firmenlogo, Mitarbeiter, Personalnummer, Stundenlohn und Status. Darunter stehen die Tage des Monats
  (Wochenenden grau, Feiertage, Urlaub und Krankheit farbig), auf Seite 2 die Lohnarten, die Jahresübersicht mit Urlaub,
  Krankentagen und Verpflegungsaufwand, die Bemerkungen und die Unterschriftszeilen.
* **Excel**: Blatt im Aufbau der Vorlage mit den Formeln (Arbeitsdauer, Lohn, Resturlaub, Lohnarten).
* **PDF für den Steuerberater** in der Monatsübersicht, im selben Formularstil: eine Übersicht aller Mitarbeiter (Stunden, Akkord, Lohn/Gehalt,
  Abschlag, Urlaub, Resturlaub, Krankentage im Monat und im Jahr, Verpflegungstage) und danach jeder abgeschlossene
  Stundenzettel vollständig. Sind noch nicht alle abgeschlossen, fragt EstrichONE, ob offene als Entwurf mit hinein sollen.
* **An Steuerberater senden** verschickt dieses PDF an die Adresse aus den Einstellungen (E-Mail-Konto unter
  **Verwaltung** → **E-Mail** nötig) und vermerkt den Versand an jedem Stundenzettel.

> **Hinweis:** Mitarbeiter mit dem Recht „Eigene Stundenzettel ansehen“ sehen ihre Stundenzettel im Web unter
> **Personal** → **Stundenzettel** und laden dort das PDF. Die Apps zeigen Stundenzettel noch nicht an; eine
> Zeiterfassung in den Apps gibt es nicht.
