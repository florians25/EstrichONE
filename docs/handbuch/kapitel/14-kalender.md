# Kalender

Der **Kalender** ersetzt Google Kalender für die Planung im Betrieb: Besprechungen, Kundentermine, Lieferungen,
Werkstatt, Urlaub und private Termine stehen zusammen mit der Baustellenplanung an einem Ort, im Browser und in den
Apps für iPhone, iPad und Android. Änderungen erscheinen bei allen Beteiligten ohne Neuladen.

Sie schalten das Modul unter **Systemeinstellungen** → **Module** (Bereich Planung) ein oder aus; ab Werk ist es an.
Ist es aus, bleiben die Termine erhalten, der Eintrag **Kalender** verschwindet aus der Navigation und aus den Apps.

## Rechte

| Recht | Wofür |
|---|---|
| **Kalender nutzen** | Kalender sehen, eigene Termine anlegen, Einladungen beantworten, eigene Kalender anlegen und freigeben |
| **Gemeinsame Termine bearbeiten** | Termine in gemeinsamen Kalendern (Firma, Team, Kolonne, Fahrzeuge) anlegen und ändern |
| **Kalender verwalten** | gemeinsame Kalender anlegen, umbenennen, freigeben und löschen; Kategorien pflegen; Google Kalender einrichten |

Bei der Umstellung erhalten alle Rollen mit **Planung sehen** das Recht **Kalender nutzen**, alle mit **Planung
bearbeiten** zusätzlich **Gemeinsame Termine bearbeiten** und **Kalender verwalten**. Die Rollen passen Sie unter
**Verwaltung** → **Rollen und Rechte** an.

## Ansichten

**Kalender** in der Navigation öffnet die Woche. Oben wählen Sie die Ansicht:

- **Tag**, **3 Tage**, **Woche** und **Mo bis Fr**: Zeitraster von 0 bis 24 Uhr, beim Öffnen auf den Morgen gerollt,
  mit einer roten Linie für die aktuelle Uhrzeit. Darüber stehen ganztägige und mehrtägige Termine als durchgehende
  Balken und die Einsätze der Baustellenplanung. Die Überschrift zeigt Monat und Jahr; ein Klick darauf öffnet einen
  kleinen Kalender zur Datumswahl.
- **Monat**: Passen nicht alle Termine in einen Tag, steht dort „weitere“. Ein Klick zeigt alle Termine des Tages in
  einer Liste; **Tagesansicht öffnen** springt in den Tag.
- **Terminübersicht**: die nächsten 30 Tage als Liste, nach Tagen gruppiert. Auf dem Smartphone ist sie die Startansicht.

![Woche mit Farben](bilder/kalender-woche-farben.png "Woche mit Einsätzen je Bauakte in eigener Farbe, links Mini-Monat, Kalender und Ebenen mit Farbpunkten")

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

## Termine

- **Neuer Termin** oder ein Klick bzw. Ziehen im freien Raster legt einen Termin an: Titel, Kalender, Terminart,
  ganztägig oder mit Uhrzeit, Beginn und Ende (auch über mehrere Tage), Wiederholung, Teilnehmer, Kolonnen, Bauakte,
  Ort, Farbe und Beschreibung.
- **Wiederholung**: täglich, wöchentlich (mit Wochentagen), monatlich oder jährlich, alle n Tage, Wochen, Monate oder
  Jahre, ohne Ende, bis zu einem Datum oder nach einer Anzahl. Beim Ändern oder Löschen fragt EstrichONE, ob nur dieser
  Termin, dieser und alle folgenden oder die ganze Serie gemeint ist.
- **Verschieben**: Termin mit der Maus ziehen, die Dauer am unteren Rand ändern.
- **Erinnerung (Push)**: bis zu fünf Erinnerungen, z. B. 15 Minuten oder einen Tag vorher. Sie erscheinen als
  Pushnachricht in den Apps und im Posteingang, für alle Teilnehmer, die nicht abgesagt haben.
- **Teilnehmer** erhalten eine Einladung (Pushnachricht und Posteingang) und antworten im Termin mit **Zugesagt**,
  **Vielleicht** oder **Abgesagt**. Die Person, die den Termin angelegt hat, wird über die Antwort informiert. Wird der
  Termin verschoben oder gelöscht, erfahren es alle Teilnehmer.
- **Externe Teilnehmer**: E-Mail-Adressen, durch Komma getrennt. Sie stehen nur im Termin. Eine Einladung per E-Mail
  (mit Kalenderdatei zum Übernehmen) geht nur, wenn Sie **Einladung per E-Mail senden** ankreuzen und der E-Mail-Versand
  der Firma eingerichtet und für solche Nachrichten freigegeben ist. Andernfalls weist EstrichONE beim Speichern darauf hin.
- **Gleichzeitig bearbeitet**: Hat jemand den Termin geändert, während Sie ihn offen hatten, speichert EstrichONE nicht
  über dessen Änderung hinweg. Schließen Sie den Termin und öffnen Sie ihn neu.
- Jede Änderung steht im **Protokoll** (wer, wann, was). Im Termin sehen Sie, wer ihn zuletzt geändert hat.

**Termine suchen** (links oben) findet Termine nach Titel, Ort und Beschreibung in allen Kalendern, die Sie sehen,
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

1. **Einsatz planen** (links oben) oder **Neuer Termin** und dort bei **Art** die erste Auswahl **Einsatz (Baustelle)**.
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

Links stehen unter **Meine Kalender** alle Kalender, die Sie sehen. Das Häkchen blendet einen Kalender ein oder aus; die
Einstellung gilt für Sie auf allen Geräten. Über das Menü (drei Punkte) neben einem Kalender:

- **Nur diesen Kalender anzeigen**
- **Eigene Farbe**: Farbpunkte direkt im Menü, nur für Sie; die anderen sehen weiterhin die Farbe des Kalenders. Der
  erste Punkt stellt die Farbe des Kalenders wieder her.
- **Bearbeiten**: Name, Farbe, Beschreibung, Reihenfolge; **Löschen** entfernt den Kalender mit allen Terminen.
- **Freigeben**: siehe unten.
- **Termine importieren** und **Abonnieren**: siehe unten.

Mit **+** legen Sie einen Kalender an. Arten:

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

Unter **Ebenen** blenden Sie zusätzlich ein:

- **Baustellenplanung**: die geplanten Einsätze je Tag mit Bauakte, Tätigkeit, Kolonne, Personen, Geräten und Zeit.
  Darunter wählen Sie **Alle Einsätze**, **Meine Einsätze** oder eine **Kolonne** und die Farbe der Einsätze:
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

## Von Google Kalender umziehen

Es gibt drei Wege, die sich auch kombinieren lassen.

### 1. Einmalig importieren (.ics)

1. In Google Kalender: **Einstellungen** → **Importieren und exportieren** → **Exportieren**. Google lädt eine ZIP-Datei
   mit einer `.ics`-Datei je Kalender herunter; entpacken Sie sie.
2. In EstrichONE: **Kalender** → **Termine importieren** (links unten) oder im Menü eines Kalenders.
3. Zielkalender wählen, **Datei wählen**. Die Vorschau zeigt, wie viele Termine neu sind, aktualisiert werden,
   unverändert bleiben oder übersprungen werden (z. B. Wiederholungen, die EstrichONE nicht abbilden kann, mit Hinweis).
4. **Importieren**.

Termine erkennt EstrichONE an ihrer eindeutigen Kennung (UID): Wer dieselbe Datei später erneut importiert, erhält keine
doppelten Termine; geänderte Termine werden aktualisiert, wenn **Bereits importierte Termine aktualisieren** angekreuzt
ist. Zeitzonen rechnet EstrichONE in deutsche Ortszeit um.

### 2. Google Kalender verbinden (Abgleich)

Einmalig richtet ein Administrator die Verbindung ein (siehe unten). Danach verbindet jeder Benutzer seinen eigenen
Google-Kalender:

1. **Kalender** → **Google Kalender** → **Google Kalender verbinden**.
2. Bei Google anmelden und den Zugriff erlauben. Google leitet zurück in den Kalender.
3. Je Google-Kalender wählen: übernehmen ja oder nein, **Nur übernehmen** (Google nach EstrichONE) oder **In beide
   Richtungen**, und das Ziel in EstrichONE (ein vorhandener Kalender oder ein neuer persönlicher Kalender „Google: Name“).
4. **Übernehmen und abgleichen**.

Danach gleicht EstrichONE alle 15 Minuten ab, nur die Änderungen seit dem letzten Abgleich. Bei **In beide Richtungen**
gehen neue, geänderte und gelöschte Termine des Zielkalenders auch nach Google; hat jemand denselben Termin auf beiden
Seiten geändert, gewinnt die jüngere Änderung. **Verbindung trennen** widerruft den Zugriff bei Google; übernommene
Termine bleiben erhalten.

### 3. Abonnieren (nur lesen)

**Kalender abonnieren** erzeugt eine geheime Adresse für einen Kalender oder für **Meine Einsätze**. Diese Adresse tragen
Sie in einer anderen Kalender-App ein, z. B. in Google Kalender (**Weitere Kalender** → **Per URL**), in Apple Kalender
(**Ablage** → **Neues Kalenderabonnement**) oder in Outlook. Die App zeigt die Termine dann lesend und aktualisiert sie in
ihrem eigenen Rhythmus (bei Google mehrere Stunden). Die Adresse wird nur beim Erzeugen angezeigt. Wer sie kennt, sieht
die Termine: geben Sie sie nicht weiter und **widerrufen** Sie sie, wenn sie nicht mehr gebraucht wird.

## Google Kalender einrichten (Administrator)

Die Verbindung braucht einen eigenen OAuth-Client Ihrer Firma bei Google. EstrichONE enthält keine Zugangsdaten; ohne
Einrichtung bleiben Import und Abonnement möglich.

1. In der **Google Cloud Console** (console.cloud.google.com) ein Projekt anlegen oder wählen.
2. **APIs und Dienste** → **Bibliothek**: **Google Calendar API** aktivieren.
3. **OAuth-Zustimmungsbildschirm**: Nutzertyp **Intern**, wenn Ihre Firma Google Workspace nutzt, sonst **Extern** (dann
   die Benutzer als Testnutzer eintragen oder die App veröffentlichen). Bereiche: `openid`, `email`,
   `.../auth/calendar.readonly` und `.../auth/calendar.events`.
4. **Anmeldedaten** → **Anmeldedaten erstellen** → **OAuth-Client-ID**, Anwendungstyp **Webanwendung**. Unter
   **Autorisierte Weiterleitungs-URIs** die Adresse eintragen, die EstrichONE unter **Verwaltung** → **Google Kalender**
   anzeigt (endet auf `/api/v1/public/calendar/google/callback`).
5. In EstrichONE unter **Verwaltung** → **Google Kalender** die **Client-ID** und den **Clientschlüssel** eintragen,
   **Für Benutzer freigeben** einschalten und **Speichern**. Der Clientschlüssel wird verschlüsselt gespeichert und nicht
   wieder angezeigt.

Voraussetzung: Der Server ist unter seiner öffentlichen Adresse per HTTPS erreichbar (Systemeinstellungen, öffentliche
Adresse) und darf `accounts.google.com`, `oauth2.googleapis.com` und `www.googleapis.com` erreichen.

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
- **Kategorien:** Im Termin steht das Feld **Kategorie**; im Menü filtert der Abschnitt **Kategorien** wie in der
  Weboberfläche. Kategorien pflegen und private Kalender anlegen Sie in der Weboberfläche; private Kalender tragen
  in den Apps ein Schloss.
- **Ohne Netz:** Der zuletzt geladene Monat bleibt auf dem Gerät. Neue und geänderte Termine erscheinen sofort mit dem
  Hinweis **wird übertragen** und gehen an den Server, sobald wieder Verbindung besteht.
- **Erinnerungen** kommen als Pushnachricht auf alle Geräte der Teilnehmer.
- **Einsatz (Baustelle)** (mit dem Recht **Planung bearbeiten**): bei einem neuen Eintrag neben den Terminarten. Die App
  wechselt zu **Einsatz planen**: Baustelle wählen, Tag (vorbelegt aus dem Kalender), Mitarbeiter mit Status des Tages
  (frei, eingeteilt, abwesend), Tätigkeit und Uhrzeit. Es entsteht derselbe Einsatz wie in der Weboberfläche, sichtbar in
  Bauakte, Disposition, Tagesbesetzung und Kalender. Ohne Netz wird er vorgemerkt, erscheint im Kalender mit dem
  Hinweis **wird übertragen** und geht beim nächsten Laden an den Server.
- **Einsätze der Baustellenplanung:** ein Tippen zeigt Kolonne, Personen und Adresse und öffnet die Bauakte. Mit
  Planungsrecht stehen dort zusätzlich **Verschieben** (Tag, Beginn und Ende) und **Tagesbesetzung bearbeiten**. Die
  Farben folgen der Einstellung der Weboberfläche (Vorgabe: je Bauakte).
