# Administration

Dieses Kapitel richtet sich an Inhaber und Administratoren. Alle Verwaltungsseiten erreichen Sie über **Verwaltung**
unten in der Seitennavigation; sie brauchen besondere Rechte (z. B. „Benutzer verwalten“, „Einstellungen verwalten“,
„Backups verwalten“). Ohne solche Rechte erscheint **Verwaltung** nicht. Jede Änderung wird im **Protokoll** festgehalten
(Abschnitt 9.14).

Die Übersichtsseite **Verwaltung** ordnet die Bereiche nach Themen:

| Gruppe | Seiten |
|---|---|
| **Organisation** | Systemeinstellungen |
| **Stammdaten und Module** | Stammdaten, Module, Status und Statuswechsel |
| **Benutzer & Geräte** | Benutzer, Rollen und Rechte, Geräte, App-Updates |
| **IT-Service/Helpdesk** | Helpdesk, Helpdesk-Einstellungen, Wissensdatenbank, Fehler & Wünsche (auch unten in der Seitennavigation) |
| **Datensicherung & Archiv** | Sicherung (Backup Center), Backup-Ziele, Archiv, Aktenarchiv |
| **System & Betrieb** | Überwachung, Speicher, Speicher-Auslagerung, Hinweise & Wartung, Protokoll |
| **Integrationen** | E-Mail, Pushnachrichten, Microsoft Teams |

Auf jeder Verwaltungsseite steht über dem Titel der Pfad **Verwaltung / Seite**; ein Klick auf **Verwaltung** führt
zurück zur Übersicht. In der Seitennavigation bleibt dabei **Verwaltung** markiert. Bookmarks und Links auf einzelne
Verwaltungsseiten (z. B. `/system/sicherung`) funktionieren unverändert.

**Verwaltung** zeigt alle Bereiche, die Sie sehen dürfen, als Karten, je Bereich mit kurzer
Beschreibung und, wo sinnvoll, dem Zustand (z. B. Sicherung „aktuell“, Archiv „verbunden“, Helpdesk „2 neu“). Das
Suchfeld findet Bereiche auch über Stichwörter: „Logo“ führt zu den Systemeinstellungen, „Push“ zu den
Pushnachrichten, „Passwort“ zu den Benutzern. Mit <kbd>Enter</kbd> öffnet sich der Bereich, wenn genau einer passt.
Auch die Suche oben in der Kopfzeile schlägt passende Verwaltungsbereiche vor. Steht bei **Benutzer** „Sicherheit
prüfen“, nennt die Benutzerverwaltung oben die Konten mit Verwaltungsrechten ohne Zwei-Faktor-Anmeldung und Konten, die
seit über 180 Tagen nicht online waren.

![Verwaltung](bilder/verwaltung.png "Verwaltungsübersicht mit Suche, Gruppen und Zustand je Bereich")

Alle Verwaltungsseiten folgen demselben Aufbau: Titel mit Kurzbeschreibung, die Hauptaktion oben rechts, darunter die
**Statuszeile**, grün „Alles in Ordnung“ mit einer kurzen Zusammenfassung, gelb oder rot „Handlungsbedarf“ mit den
offenen Punkten (z. B. „Noch kein Backup-Ziel gekoppelt“, „Letzte Testmail fehlgeschlagen“). Aktionen mit großer
Tragweite (Archivserver entkoppeln, Wartungsmodus starten) stehen getrennt am Seitenende unter **Gefährliche
Aktionen** bzw. in einem rot umrandeten Abschnitt. Lange Seiten wie das Archiv bieten oben Sprungmarken.

> **Wichtig:** Für Konten mit Verwaltungsrechten sollte die Zwei-Faktor-Anmeldung eingerichtet sein. Erst recht, wenn
> EstrichONE aus dem Internet erreichbar ist. Richten Sie sie für sich selbst ein (Abschnitt 2.2), bevor Sie sie unter
> **Anmeldung** zur Pflicht machen.

## Benutzer

**Verwaltung** → **Benutzer** verwaltet die Konten, ihre Rollen und Zugänge.

![Benutzer](bilder/benutzer.png "Benutzerliste mit Rollen, Status, letzter Anmeldung und Aktionen")

### Benutzer anlegen

1. **Benutzer anlegen**.
2. **Name**, **Anmeldename** (für Mitarbeiter ohne E-Mail-Adresse z. B. „m.huber“), optional **E-Mail** und **Telefon**.
3. Eine oder mehrere **Rollen** wählen.
4. **Anlegen**. EstrichONE erzeugt ein **Einmalpasswort** und zeigt es an: **Kopieren** übernimmt es in die
   Zwischenablage, **Zugangsbrief (PDF)** erstellt einen Brief nach DIN 5008 mit Anmeldedaten und Anleitung. Ist ein
   E-Mail-Konto eingerichtet, geht der Zugangsbrief zusätzlich per E-Mail an den Benutzer.

![Benutzer anlegen](bilder/benutzer-anlegen.png "Dialog Benutzer anlegen")

Beim ersten Anmelden muss der Benutzer ein eigenes Passwort festlegen.

### Aktionen je Benutzer

| Aktion | Wirkung |
|---|---|
| **Bearbeiten** | Name, Anmeldename, E-Mail, Telefon, Rollen |
| **Passwort zurücksetzen** | Neues Einmalpasswort mit Zugangsbrief, z. B. wenn jemand sein Passwort vergessen hat |
| **Zwei-Faktor-Anmeldung zurücksetzen (Handy verloren)** | Schaltet die Zwei-Faktor-Anmeldung des Benutzers ab, damit er sie neu einrichten kann |
| **Entsperren** | Nur bei automatisch gesperrten Benutzern: hebt die Sperre nach zu vielen Fehlversuchen sofort auf und setzt den Zähler der Fehlversuche zurück |
| **Deaktivieren** / **Aktivieren** | Schaltet das Konto bewusst ab (z. B. beim Ausscheiden) bzw. wieder ein; die Daten bleiben erhalten |
| **Chatdaten (Auskunft, Löschung)** | Datenschutz-Auskunft und Löschung der Chatdaten einer Person |

Das Schild **2FA** zeigt, wer die Zwei-Faktor-Anmeldung eingeschaltet hat. Benutzer werden nicht gelöscht, sondern
deaktiviert. So bleiben Verlauf und Protokoll nachvollziehbar.

### Wer ist online {#zuletzt-online}

Die Spalte **Zuletzt online** zeigt je Benutzer, ob er gerade aktiv ist (**Jetzt online**) oder wann er zuletzt in
EstrichONE war, z. B. „vor 12 Minuten“ oder „gestern, 16:02 Uhr“. Darunter steht, womit: Browser, Windows-Programm, iPhone oder
iPad, Android. Der Filter **Jetzt online** zeigt nur die aktiven Benutzer, ihre Anzahl steht rechts über der Liste. Die Angaben
aktualisieren sich jede Minute.

Als online gilt, wer in den letzten fünf Minuten auf EstrichONE zugegriffen hat. Gespeichert wird nur der letzte Zeitpunkt,
kein Verlauf; zur Erfassung oder Kontrolle der Arbeitszeit ist die Angabe nicht gedacht. Sehen können sie nur Personen mit dem Recht, Benutzer zu verwalten.

### Gesperrte und deaktivierte Benutzer

Nach fünf falschen Anmeldungen innerhalb von 15 Minuten sperrt EstrichONE das Konto automatisch für 15 Minuten. Die
Spalte **Status** zeigt dann **Gesperrt bis** mit Uhrzeit und darunter den Grund (zu viele Fehlversuche). Die
Statuszeile der Benutzerverwaltung und der Startseite der Verwaltung weist auf gesperrte Benutzer hin. Mit dem Filter
**Gesperrt** sehen Sie nur diese Benutzer.

Stammen die Fehlversuche von der Person selbst (z. B. Feststelltaste), wählen Sie **Entsperren** in der Liste oder im
Dialog **Bearbeiten** und bestätigen die Abfrage. Die Sperre und der Zähler der Fehlversuche werden sofort
zurückgesetzt, die Person kann sich gleich wieder anmelden. Der Vorgang steht im Audit-Protokoll als **Sperre nach
Fehlversuchen aufgehoben**. Dafür ist das Recht der Benutzerverwaltung nötig. Wenn Sie die Fehlversuche nicht
zuordnen können, warten Sie die Sperrzeit ab und prüfen das Audit-Protokoll.

Ein **deaktiviertes** Konto ist etwas anderes: Es wurde bewusst abgeschaltet, bleibt ohne Ablaufzeit aus und wird nur
mit **Aktivieren** wieder eingeschaltet. Der Filter **Deaktiviert** zeigt diese Konten.

## Rollen und Rechte

**Verwaltung** → **Rollen und Rechte** zeigt die **Rechtematrix**: Zeilen sind die Rechte, Spalten die Rollen. Die
Rechte sind nach **Bereichen** gruppiert (Bauakten, Kontakte, Dokumentation, Aufgaben, Planung, Personal,
Stundenzettel, Material, Tankbelege, Lexware Office, Verkauf, Eingangsbelege, Chat, Subunternehmerportal, Verwaltung,
IT Center, System). Jeder Bereich hat eine Überschrift mit der Zahl seiner Rechte; jedes Recht zeigt einen kurzen Namen,
darunter die Beschreibung und das Kürzel.

![Rollen und Rechte](bilder/rollen.png "Die Rechtematrix mit dem Bereich Lexware Office und der Zeile Ganzer Bereich")

- Setzen oder entfernen Sie Häkchen und übernehmen Sie die Änderungen mit **Änderungen speichern**, oder **Verwerfen**.
- Die Zeile **Ganzer Bereich** unter jeder Überschrift vergibt oder entzieht einer Rolle alle Rechte des Bereichs mit
  einem Klick. Ist nur ein Teil vergeben, zeigt das Kästchen einen Strich.
- **Rolle anlegen** erstellt eine eigene Rolle, z. B. „Disposition“ oder „Buchhaltung“. Als **Ausgangspunkt** wählen
  Sie eine Vorlage oder eine vorhandene Rolle; die Rechte passen Sie danach in der Matrix an. Der Stift über einer
  Spalte ändert Name und Beschreibung.
- **Recht suchen** findet ein Recht nach Name, Beschreibung oder Kürzel (z. B. `documents.approve`), die Auswahl
  daneben zeigt nur einen Bereich.

| Vorlage | Gedacht für |
|---|---|
| Bauleitung | Bauakten planen und führen, Dokumentation und Freigaben, Belege und Beträge aus Lexware Office sehen |
| Büro | Kunden, Bauakten, Planung, Personal und Lexware Office mit Zuordnen und Übernehmen |
| Kolonnenführer | Baustellenrechte, dazu Bauakten anlegen, Kollegen zuordnen, Erstbegehung und Akkordspalten, ohne Lexware Office |
| Mitarbeiter Baustelle | Zugeteilte Bauakten dokumentieren, eigene Stunden, Tankbelege und Material erfassen, ohne Lexware Office |
| Bauarbeiter | Nur eingeplante Bauakten lesen, Tagesberichte mit Fotos schreiben, Material erfassen, Chat nutzen (wie die Standardrolle Baustelle) |
- Die Rolle **Administrator** hat immer alle Rechte.

### Bauarbeiter (Standardrolle „Baustelle“)

Die Standardrolle **Baustelle** ist für Bauarbeiter bewusst eng gefasst. Sie enthält genau diese Rechte:

| Recht | Kürzel | Wirkung |
|---|---|---|
| Bauakten sehen | `bauakten.read` | Nur Bauakten, für die die Person eingeplant ist (Einsätze der letzten 30 Tage und alle künftigen), zuständig ist oder als Beteiligter eingetragen wurde |
| Tagesberichte schreiben | `diary.write` | Bautagebuch erfassen |
| Dateien hochladen | `files.upload` | Fotos und Videos zum Tagesbericht und zur Bauakte |
| Material erfassen | `materials.request` | Materialbedarf der Bauakte melden, ohne Preise |
| Eigene Einsätze sehen | `planning.own` | Meine Einsätze und Tagesübersicht, nicht die Plantafeln anderer |
| Chat nutzen | `chat.use` | Chat im Team und Chat der Baustelle (ohne Chat verwalten) |
| Gerät selbst anmelden | `devices.self_enroll` | Eigenes Handy oder Tablet einrichten |

Damit gilt für Bauarbeiter auf dem Server, im Web und in den Apps:

- **Nicht erlaubt:** Stammdaten der Bauakte ändern (Basisdaten, Abschnitte, Status, Adresse), Bauakten anlegen oder
  löschen, sich selbst bei fremden Bauakten eintragen, Notizen, Aufgaben, Mängel, Prüfungen und Abnahmen, Dokumente
  löschen, Planung, Kunden, Materialstamm und Bestellungen, Verwaltung. Der Server antwortet mit 403; Web und Apps
  blenden die Schaltflächen aus und zeigen eine verständliche Meldung, falls doch etwas abgelehnt wird.
- **Nicht sichtbar:** Bauakten ohne Einsatz, Kunden und Kontaktdaten, Dokumente (Pläne, Protokolle, Lieferscheine),
  Preise im Materialkatalog, Lexware Office, Verkauf, Eingangsbelege und Personal. Im Kalender erscheinen nur die eigenen
  Einsätze.
- **Sichtbar:** Übersicht und Tagesübersicht, die eingeplanten Bauakten mit Baustelle, Hinweisen und Zugang,
  Baustellenbedingungen, Bemerkungen, Fotos und Videos, Bautagebuch, Räume und Material, dazu der Chat.

Wer mehr braucht (z. B. Kolonnenführer), erhält eine eigene Rolle aus der Vorlage **Kolonnenführer** oder
**Mitarbeiter Baustelle**. Die Rechte der Standardrolle lassen sich in der Matrix erweitern; ein Update setzt sie nicht
zurück.

> **Umstellung:** Mit dieser Version erhält die Standardrolle **Baustelle** einmalig genau die Rechte oben. Alle anderen
> Rollen, die bisher Bauakten sehen durften, bekommen automatisch **Alle Bauakten sehen** und **Dokumente sehen** und
> verhalten sich wie bisher. Ein späteres Update ergänzt bei der Rolle **Baustelle** einmalig **Chat nutzen**; andere
> Änderungen an der Rolle bleiben erhalten.

Wichtige Rechte im Überblick:

| Recht | Bedeutung |
|---|---|
| Bauakten sehen | Zugeteilte Bauakten sehen: zuständig, Beteiligter oder eingeplant |
| Alle Bauakten sehen | Auch Bauakten ohne Zuteilung (Liste, Suche, Karte) und sich selbst als Beteiligter eintragen |
| Dokumente sehen | Dokumente der Bauakten (Pläne, Protokolle, Lieferscheine) und die Dokumentensuche; eigene Uploads sieht jeder |
| Eigene Einsätze sehen | Meine Einsätze und Tagesübersicht ohne Plantafeln; in **Planung sehen** enthalten |
| Alle Bauakten offline speichern | Auf Handy und Tablet alle Bauakten statt nur der zugeteilten (mehr Speicher) |
| Bauakten anlegen, bearbeiten, löschen, Kollegen zuordnen | Arbeiten an Bauakten, bearbeiten nur, wenn zugeteilt |
| Alle Bauakten bearbeiten | Jede Bauakte ändern, auch ohne Zuteilung (Standard: Büro und Bauleitung) |
| Fotos, Videos und Dokumente hochladen bzw. löschen | Ablage |
| Über alle Dokumentfreigaben entscheiden | Auch fremde Freigaben erledigen |
| Planung sehen bzw. planen | Plantafeln, Cockpit, Freigabe des Plans |
| Personal sehen / verwalten, Urlaub beantragen / genehmigen | Personalbereich |
| Benutzer verwalten, Rollen und Rechte verwalten | Benutzerverwaltung |
| Geräte sehen / verwalten / sperren | Benutzer & Geräte → Geräte |
| Einstellungen verwalten, Backups verwalten, Protokoll lesen | System |
| Chat nutzen / Chat verwalten | Chat |
| Eigene Tankbelege erfassen / alle prüfen / exportieren | Tankbelege (Kapitel 10) |
| Belege und Beträge sehen, Beleg-PDF öffnen, Belege zuordnen, Kunden aus Lexware übernehmen, Lexware Office einrichten | Lexware Office (Kapitel 11) |

## Stammdaten

**Verwaltung** → **Stammdaten** pflegt die Grundlagen, auf denen Formulare und Listen aufbauen. Die Seite ist zweigeteilt:
links die Übersicht aller Stammdaten, rechts die gewählte Liste zum Bearbeiten.

**Übersicht und Suche.** Die Übersicht ordnet die Stammdaten in Gruppen, jeweils mit kurzer Beschreibung und Anzahl der
Einträge:

| Gruppe | Inhalt |
|---|---|
| **Auswahllisten** | Estricharten, Ausgleich Bodenplatte, Projektarten, Objektarten, Konstruktionen, Festigkeitsklassen, Heizungsarten, Dämmungen, Materialgruppen, Prioritäten, Dokumentarten und eigene Listen |
| **Formulare der Bauakte** | Basisdaten, Wichtigste Angaben, Bautagebuch, Kurzfragen im Tagesbericht und, wenn das Modul eingeschaltet ist, Erstbegehung |
| **Vorlagen und Texte** | Textbausteine, Ordnervorlagen, Bauakten-Vorlagen |
| **Planung** | **Interne Planbereiche** wie VERW (Verwaltung), Lager, Werkstatt oder Schulung |
| **Stammdaten in anderen Bereichen** | Verweise auf Materialstamm, Lieferanten, Artikel, Kolonnen, Geräte, Status der Bauakte und Module |

Das Suchfeld durchsucht alle Stammdaten, auch die Einträge der Listen: „Zement“ findet die Liste **Estricharten**, in der
die Treffer dann gleich hervorgehoben sind. Ein Klick öffnet die Liste rechts daneben; mit der Vollbild-Schaltfläche
nutzen Sie die ganze Breite, das Kreuz schließt sie wieder. Die Adresse merkt sich die gewählte Liste (z. B.
`/verwaltung/stammdaten?bereich=liste-screedType`), Lesezeichen und Links führen direkt dorthin.

**Interne Planbereiche.** Damit planen Sie Zeit, die nicht auf einer Baustelle anfällt, zum Beispiel Bürozeit,
Lager oder Schulung. Jeder Bereich hat einen **Code** (höchstens sechs Zeichen, etwa VERW), einen **Namen**, eine
**Farbe**, die Kennzeichnung **Aktiv** und eine Reihenfolge. **VERW Verwaltung** ist von Anfang an angelegt, weitere
Bereiche legen Sie mit **Bereich anlegen** an. Die Änderungen gelten sofort und brauchen das Recht
`settings.manage`. Löschen lässt sich ein Bereich erst nach dem Deaktivieren und nur, solange niemand auf ihn eingeplant ist; inaktive Bereiche stehen
nicht mehr zur Auswahl, bestehende Einplanungen bleiben sichtbar. Wie Personen auf einen Bereich geplant werden,
beschreibt Kapitel 5 („Interne Bereiche“).

![Interne Planbereiche](bilder/stammdaten-bereiche.png "Stammdaten: Interne Planbereiche mit Code, Name, Farbe und Aktiv")

**Bearbeiten direkt in der Tabelle.** Bezeichnung und Kurzform ändern Sie direkt in der Zeile, **Eintrag hinzufügen**
hängt eine neue Zeile an. Die Reihenfolge ändern Sie mit den Pfeilen oder indem Sie eine Zeile an die neue Stelle
ziehen. Sobald etwas geändert ist, erscheint unten die Leiste **Ungespeicherte Änderungen** mit **Speichern** und
**Verwerfen**. Wechseln Sie mit ungespeicherten Änderungen zu einer anderen Liste oder verlassen die Seite, fragt
EstrichONE vorher nach.

**Inaktiv oder löschen.** Einträge von Wertelisten schalten Sie mit dem Schalter **Aktiv** aus: Inaktive Einträge
stehen nicht mehr zur Auswahl, Bauakten, die sie bereits verwenden, zeigen sie weiter an. Einen Eintrag, den Sie nicht
mehr brauchen, löschen Sie mit dem Papierkorb am Ende der Zeile; EstrichONE fragt vorher nach. Wird der Eintrag noch in den
Kennwerten einer Bauakte (auch einer gelöschten oder archivierten) oder als Dokumentart einer Datei verwendet, lehnt
EstrichONE das Löschen mit einem Hinweis ab, z. B. „wird noch in 3 Bauakten verwendet“. Schalten Sie ihn dann auf
inaktiv: Die Bauakten speichern den Schlüssel des Eintrags, nicht die Bezeichnung, und behalten so ihre Angaben.
Textbausteine, Ordnervorlagen und Bauakten-Vorlagen haben ebenfalls einen Schalter **Aktiv**, der sofort gilt; löschen
lässt sich dort nur ein inaktiver Eintrag.

- **Auswahllisten** (Wertelisten): mit Bezeichnung, Kurzform, Schlüssel, Reihenfolge und Aktiv-Schalter. Den Schlüssel
  vergibt EstrichONE beim ersten Speichern aus der Bezeichnung; er bleibt danach fest. **Neue Werteliste** legt eine
  eigene Liste an.
- **Formulare**: die Felder der **Basisdaten** (Kennwerte der Bauakte) und der **Erstbegehung** (Prüfpunkte,
  Messwerte). Beschriftungen ändern Sie direkt in der Tabelle, **Feld hinzufügen** und **Gruppe anlegen** ergänzen das
  Formular, Pfeile und Ziehen ändern die Reihenfolge.
- **Formular Bautagebuch** (wenn das Modul Bautagebuch eingeschaltet ist): die eigenen Felder für den Tagesbericht.
  Die drei Texte „Was wurde gemacht?“, „Was ist noch zu tun?“ und „Sonstige Anmerkungen“ sowie Fotos und Videos sind
  fest und erscheinen hier nicht. **Feld hinzufügen** → **Eigenes Feld** legt ein Feld an: Beschriftung, Typ (Text,
  Zahl mit Einheit, Ja/Nein, Auswahl aus einer Werteliste, Datum, Uhrzeit, Foto), Pflichtfeld, Hinweis, Gruppe, auf
  Wunsch **Nur für Objektarten** und **Nur bei Ja**: Ein Feld mit „Nur bei Ja“ erscheint im Tagesbericht nur, wenn die
  gewählte Ja/Nein-Frage mit Ja beantwortet ist (z. B. „Welche Behinderung?“ nach „Behinderungen?“). Ausgeblendete
  Felder werden nicht mehr abgefragt, erfasste Werte bleiben erhalten.
- **Tagesbericht** (wenn das Modul Bautagebuch eingeschaltet ist): wie die Kolonnen den Tagesbericht in der App und im
  Web unter **Tagesbericht erfassen** ausfüllen. Je Feld (**Was wurde gemacht?**, **Fotos und Videos**, **Was ist noch zu
  tun?**, **Sonstige Anmerkungen**, **Personal und Stunden**, **Behinderungen**, **Wetter**) legen Sie fest, ob es
  **angezeigt** wird und **Pflicht** ist, und ändern **Bezeichnung** und **Platzhalter**. „Was wurde gemacht?“ ist immer
  dabei; Personal, Behinderungen und Wetter sind ab Werk aus. Die **Textbausteine** (Schnellknöpfe unter „Was wurde
  gemacht?“) legen Sie an, benennen sie um, sortieren sie mit Pfeilen oder durch Ziehen und löschen sie. Unter
  **Zusatzangaben im Web-Bautagebuch** wählen Sie, was Büro und Bauleitung beim **Ergänzen** eines Tages sehen.
  **Vorgabe wiederherstellen** kehrt zum Auslieferungsstand zurück. Die Apps übernehmen die Einstellung beim nächsten
  Abgleich; ohne Einstellung gilt die Vorgabe.
- **Kurzfragen im Tagesbericht**: höchstens drei Felder aus dem Formular Bautagebuch, die der Tagesbericht unter den
  drei Texten abfragt, in Web und Apps in der hier festgelegten Reihenfolge. Wählbar sind eigene Felder der Typen
  Ja/Nein, Zahl, Auswahl und kurzer Text; Felder mit „Nur bei Ja“ erscheinen automatisch mit ihrer Frage. Ab Werk
  legt EstrichONE je Mandant einmalig „Baustelle besenrein hinterlassen?“ und „Behinderungen?“ (mit Nachfrage „Welche
  Behinderung?“) an; **Vorgabe wiederherstellen** kehrt zu dieser Auswahl zurück. Die Antworten stehen im Bericht und
  im PDF unter **Kurzfragen**; Werte älterer eigener Felder erscheinen weiter unter **Baustellenwerte**.
- **Wichtigste Angaben**: bis zu zehn Felder der Basisdaten, die jede Bauakte ganz oben zeigt, im Web wie in der
  iPhone- und Android-App, in der hier festgelegten Reihenfolge. **Feld hinzufügen** wählt ein Feld aus dem Formular
  Basisdaten, Pfeile und Ziehen ändern die Reihenfolge, das Kreuz entfernt ein Feld; **Speichern** übernimmt die
  Auswahl für alle. Alle übrigen Felder stehen in der Bauakte unter **Alle Basisdaten**. Ab Werk gilt die Vorgabe
  Projektart, Estrichart, Ausgleich Bodenplatte, Konstruktion, Nenndicke, Gesamtfläche, Fußbodenheizung mit Art, Festigkeitsklasse und Wunschtermin; **Vorgabe wiederherstellen** kehrt dorthin
  zurück. Die **Bemerkungen** sind kein wählbares Feld: Sie stehen in jeder Bauakte immer sichtbar, auch wenn noch
  nichts eingetragen ist.
- **Textbausteine**: wiederkehrende Texte für Notizen, Helpdesk-Antworten und Schreiben.
- **Ordnervorlagen**: Unterordner, die in jeder neuen Bauakte angelegt werden.
- **Bauakten-Vorlagen**: Vorlagen mit Ordnern, Räumen und Kennwerten für typische Objekte (z. B. „Einfamilienhaus mit
  Fußbodenheizung“), auswählbar im Assistenten Neue Bauakte.

![Stammdaten](bilder/stammdaten.png "Stammdaten: Auswahllisten, Formulare, Vorlagen und Texte")

## Geräte und App-Einrichtung (QR-Code) {#geraete}

**Verwaltung** → **Geräte** listet alle iPhones, iPads, Android-Geräte und Windows-Arbeitsplätze, die mit EstrichONE
verbunden sind, mit Nutzung, Status, App-Version und Betriebssystem sowie dem Zeitpunkt der letzten Verbindung.

So richten Sie ein neues Gerät ein:

1. Klicken Sie auf **Gerät einrichten**.
2. Wählen Sie die **Nutzung**:
   - **Persönliches Gerät**: gehört einer Person; sie meldet sich mit ihrem eigenen Konto an.
   - **Poolgerät (mehrere Personen)**: z. B. das iPad einer Kolonne; mehrere Mitarbeiter melden sich nacheinander an
     und entsperren mit ihrer Pool-PIN.
3. Optional einen **Gerätenamen** (z. B. „iPad Kolonne Huber“) und **Code erzeugen**.
4. In der App **QR-Code scannen** wählen und den angezeigten Code scannen, oder den **Code zum Abtippen** eingeben.
   Der Code gilt nur kurz und nur einmal; die Uhrzeit steht darunter.

![Gerät einrichten](bilder/geraet-einrichten.png "Gerät einrichten: Nutzung wählen")

![QR-Code zur Einrichtung](bilder/geraet-qr.png "QR-Code und Code zum Abtippen für die App"){halb}

Ein mit diesem Code eingerichtetes Gerät ist sofort freigegeben. Geräte, die sich selbst angemeldet haben, geben Sie mit
**Freigeben** frei. **Sperren** sperrt ein verlorenes oder gestohlenes Gerät sofort, **Entsperren** hebt das auf, **Entfernen** meldet es endgültig ab, **Neu einrichten** erzeugt einen
neuen Code für dasselbe Gerät.

> **Hinweis:** Für den QR-Code muss die öffentliche Serveradresse konfiguriert sein (`ESTRICHONE_DOMAIN`). Fehlt sie,
> zeigt der Dialog einen Hinweis. Den QR-Code mit Zugangsdaten enthält auch das Onboarding-PDF neuer Mitarbeiter
> (Kapitel 6).

## App-Updates {#app-updates}

**Verwaltung** → **App-Updates** (auch unter Systemeinstellungen → Weitere Bereiche) zeigt, welche App-Versionen
bereitstehen, welche Regeln gelten und welche Geräte eine ältere App haben.

**Verfügbare Versionen.** Die Android-App liefert der Server selbst aus. Sie ist im Server-Update enthalten und hat
immer dieselbe Version wie der Server. Die Seite zeigt Version, Signatur (Release oder Testversion) und die geprüfte
Prüfsumme. **Android-App laden** zeigt einen QR-Code mit dem Download-Link für die Erstinstallation. iPhone und iPad
aktualisieren über App Store, TestFlight oder die Geräteverwaltung Ihres Betriebs (MDM).

**Regeln:**

- **Hinweis „Update verfügbar“**: die Apps zeigen oben einen Hinweis, sobald eine neuere Version bereitsteht.
- **Mindestversion erzwingen**: ältere Apps zeigen nur noch den Bildschirm „Update erforderlich“. Leer gelassen gilt
  die Version des Servers. Die Seite nennt vorab, wie viele Geräte das sofort betrifft. Nicht übertragene Änderungen
  bleiben auf den Geräten und werden nach dem Update gesendet.
- **Hinweis an die Benutzer**: eigener Text, z. B. „Bitte bis Freitag aktualisieren“.
- **iPhone und iPad: Link zum Update**: App-Store-, TestFlight- oder MDM-Link. **Dort verfügbare Version**: die Version,
  die über diesen Link tatsächlich bereitsteht (leer = Serverversion). Die Mindestversion liegt nie darüber.
- **Android: Eigener Download**: nur für eine Geräteverwaltung; ohne Eintrag lädt die App das Update vom Server.

**Geräte.** Die Liste zeigt je Gerät Person, App-Version, Stand (**Aktuell**, **Update verfügbar**, **Gesperrt, Update
nötig**, **Neuer als der Server**) und letzte Verbindung. **Zum Update auffordern** schickt der Person eine
Benachrichtigung (einmal je Version). Steht dort **Neuer als der Server**, aktualisieren Sie den Server (Abschnitt
„Updates und Sicherheitsupdates“).

> **Hinweis:** Android installiert ein Update nur, wenn es mit demselben Schlüssel signiert ist wie die installierte App.
> Zeigt die Seite „Testversion (Debug-Signatur)“, fehlt beim Herausgeber der Signaturschlüssel; Updates sind dann nur
> nach Deinstallation möglich.

## Firmendaten und Logo

**Verwaltung** → **Systemeinstellungen** → **Firma** enthält die Firmendaten für den Briefkopf: Firmenname, Straße, PLZ, Ort,
Telefon, E-Mail und Website.

![Firmendaten](bilder/systemeinstellungen.png "Systemeinstellungen, Reiter Firma mit Firmenlogo")

Unter **Firmenlogo** laden Sie Ihr Logo hoch (**Logo hochladen …**; PNG, JPEG, WebP oder SVG, am besten quer mit
transparentem Hintergrund). Es erscheint auf allen PDFs und Ausdrucken im Kopf und auf dem Deckblatt, unverzerrt und
höchstens 1,4 cm hoch. Ohne Firmenlogo steht dort Ihr Firmenname als Text. Ein neues Logo gilt sofort für den
nächsten Ausdruck. **Entfernen** nimmt es wieder heraus. Änderungen übernehmen Sie mit **Speichern** oben
rechts.

### Lager {#lager}

Das Lager kann an einem anderen Ort liegen als der Firmensitz. Unter **Firma** → **Lager** legen Sie fest, wo
kommissioniert, abgeholt und angeliefert wird:

- **Anschrift wie Firmensitz** (Standard): Das Lager liegt an der Firmenanschrift oben. So arbeiten bestehende
  Installationen unverändert weiter.
- Ausgeschaltet geben Sie die eigene Anschrift des Lagers an (**Straße**, **PLZ**, **Ort**).
- **Bezeichnung** (leer: „Lager“), **Telefon** (leer und wie Firmensitz: Telefon der Firma), **Ansprechpartner** und
  **Öffnungs- und Ladezeiten**, z. B. „Mo bis Fr 6:30 bis 16:00 Uhr“.
- **Standort**: Koordinaten des Lagers. **Standort ermitteln** fragt denselben Kartendienst wie bei den Baustellen
  (Darstellung und Karte). Fehlt der Standort oder ändert sich die Anschrift, wird er nach dem Speichern im Hintergrund
  ermittelt.

![Lager in den Systemeinstellungen](bilder/stammdaten-lager.png "Bereich Firma, Lager mit eigener Anschrift, Ladezeiten und Standort")

| Wo | Was gilt |
|---|---|
| Briefkopf, Fußzeile, Absenderzeile, Impressum, Rechtliches | Firmensitz |
| Kommissionierliste (Kopf **Lager**) | Lager |
| Bestellung mit **Liefern an: Lager** (Lieferadresse, Warenannahme, Ansprechpartner) | Lager |
| Baustellenkarte und Karte der Tageseinteilung im Cockpit (Ausgangspunkt als Quadrat) | Lager, sofern der Standort bekannt ist |

Routen in den Apps beginnen weiter am aktuellen Standort des Geräts.

## Systemeinstellungen {#systemeinstellungen}

Die **Systemeinstellungen** gelten für alle Benutzer. Links stehen die Bereiche in vier Gruppen (Firma & Auftritt,
Arbeitsweise, Zugang & Meldungen, Technik), rechts die Einstellungen des gewählten Bereichs mit Überschrift und
Kurzbeschreibung. **Speichern** oben rechts übernimmt die Änderungen aller Bereiche. Die Statuszeile meldet fehlende
Angaben für den Briefkopf (Anschrift, Telefon oder E-Mail) und weist auf ein fehlendes Logo oder Apple Push hin.
Speicher, Module und Pushnachrichten haben zusätzlich eine eigene Karte auf der Übersichtsseite **Verwaltung**.

| Bereich | Einstellungen |
|---|---|
| **Firma** | Firmendaten (Briefkopf) und Firmenlogo |
| **Bauakten** | **Anlageprotokoll nach dem Anlegen erzeugen** (ab Werk an, Abschnitt 3), Hinweis „Erstbegehung fehlt“ (nur mit Modul „Erstbegehung“), vorgeschlagene Vorlage, Gültigkeit des Freigabelinks für Kunden |
| **Status und Statuswechsel** | Welche Status Bauakten haben können, dazu die automatischen Statuswechsel, jede Regel einzeln mit Schalter und Erklärung (siehe unten) |
| **Nummernkreise** | Nummern aller Datensätze in einer Tabelle (Datensatz, Muster, nächste Nummer, Bereich, Vorschau, verbleibend mit Warnung): Bauakten `{JJJJ}-{NNN}`, Kunden `60{NNNN}`, Lieferanten `70{NNNN}`, Personal `10{NNN}`, Maschinen und Fahrzeuge `20{NNN}`, Kolonnen `K{NN}`, Material `50{NNNN}`, Bestellungen `B-{JJJJ}-{NNNN}`, Anfragen `A-{JJJJ}-{NNNN}`, Aufgaben `AU-{JJJJ}-{NNNN}`, Mängel `M-{JJJJ}-{NNNN}`, Helpdesk-Tickets `T-{JJJJ}-{NNNN}`, Fehler und Wünsche `F-{JJJJ}-{NNNN}`, Tankbelege `TB-{JJJJ}-{NNNN}`. Muster mit Jahr zählen jedes Jahr neu. Die Nummer vergibt der Server beim Anlegen (Web, App, Import); vergebene Nummern werden übersprungen, vorhandene nie geändert. Von Hand lassen sich Nummern nicht eingeben oder ändern, auch nicht von Administratoren; Nummernfelder in den Formularen sind schreibgeschützt („wird automatisch vergeben“). Nur der **Kunden-Import** übernimmt vorhandene Kundennummern aus der Datei. Änderungen stehen im Protokoll. |
| **Dokumente und Freigaben** | Vorgeschlagene Frist und Rolle für Freigaben, Kommentar beim Freigeben verlangen, Verweis auf Ordner- und Bauakten-Vorlagen und Aufbewahrungsfristen |
| **Kalender** | **Einladungen und Zusagen verwenden** (ab Werk aus, siehe unten) |
| **Planung** | **Standard-Tagesarbeitszeit** (Arbeitsbeginn und Arbeitsende, ab Werk 06:30 bis 15:00 Uhr), die beim Einplanen ohne eigene Uhrzeit automatisch eingetragen wird (Planungs-Cockpit, Kolonnenplanung, Apps); Pausenregel „Gesetzliches Minimum (§ 4 ArbZG)“. Dauereinsätze einzelner Personen pflegen Sie im Planungs-Cockpit (Kapitel 5) |
| **Anmeldung** | Sitzungen im Browser (Abmelden nach Leerlauf, Dauer von „Angemeldet bleiben“), Zwei-Faktor-Pflicht für Administratoren, wie lange Apps auf Smartphones und Tablets ohne Nutzung angemeldet bleiben |
| **Benachrichtigungen** | Welche E-Mails verschickt werden, nach wie vielen Minuten ein Ausfall von Archivserver bzw. Backup-Ziel gemeldet wird, Web Push, Inhalt in Pushnachrichten, Apple Push (APNs) für die iOS-App |
| **Darstellung und Karte** | Farbschema und Dichte als Vorgabe für neue Benutzer (ab Werk **Systemeinstellung folgen** mit Quartz hell oder dunkel; Horizon und alle übrigen Themes wählbar, eigene Auswahl der Benutzer bleibt erhalten), Kachelserver und Quellenangabe der Karte, Standort aus der Baustellenadresse (siehe unten) |
| **PDF-Layout** | Hinweis „Erstellt mit EstrichONE“ in der Fußzeile (Text, ausgeschaltet), Akzentfarbe, zusätzliche Fußzeile (z. B. Registergericht), Fotos je Zeile. Unter **Briefbogen**: Absenderzeile über der Anschrift (ein), Strichcode auf Formularen (ein), Telefax, USt-IdNr., Steuernummer, Bank, IBAN, BIC, Registergericht, Registernummer und Geschäftsführung |
| **Speicher** | Speicherschonende Ablage von Fotos und PDFs, Belegung, Nachverdichten |
| **Module** | Alle Fachmodule (Planung, Material, Personal, Urlaub, Anrufe, Protokolle, Abnahmen, Aufgaben, Mängel, Helpdesk, Chat …) ein- und ausschalten; Materialstamm trotz Lexware Office zeigen |
| **Weitere Bereiche** | Sprungziele zu Sicherung, Backup-Zielen, Archiv, E-Mail und Protokoll |

**Standort aus der Baustellenadresse.** Unter **Darstellung und Karte** legen Sie fest, ob der Server den Kartenstandort
neuer und geänderter Baustellenadressen automatisch ermittelt (ab Werk eingeschaltet). Dafür übermittelt der Server
Straße, PLZ und Ort an einen Dienst mit Nominatim-Schnittstelle; ab Werk ist das der öffentliche Dienst von
OpenStreetMap (`https://nominatim.openstreetmap.org`), passend zu den Kartenkacheln. Dieser Dienst ist für geringe
Nutzung gedacht: EstrichONE stellt höchstens eine Anfrage je Sekunde, nacheinander, kennzeichnet sich als
„EstrichONE-Server“ und merkt sich die Ergebnisse (gefundene Adressen 180 Tage, unbekannte 7 Tage), sodass gleiche
Adressen nicht erneut angefragt werden. Wer EstrichONE selbst betreibt und viele Bauakten anlegt oder keine Adressen an
Dritte übermitteln möchte, trägt unter **Dienst (Nominatim)** einen eigenen Nominatim-Server ein (HTTPS, im eigenen Netz
auch HTTP). **Länder** begrenzt die Suche (Kürzel, kommagetrennt, ab Werk `de,at,ch`; leer bedeutet weltweit). Ist die
Ermittlung ausgeschaltet, bleiben vorhandene Standorte erhalten und neue setzen Sie von Hand. Für Betreiber gibt es
zusätzlich die Servereinstellungen `EstrichOne:Geocoding:MinIntervalMs` (Mindestabstand der Anfragen in Millisekunden,
ab Werk 1100; nur für eigene Dienste verringern) und `EstrichOne:Geocoding:BatchSize` (Bauakten je Durchlauf, ab Werk 25).

**Wetter in den Apps.** Die Startseite der Apps zeigt klein das Wetter von heute an der Baustelle des laufenden bzw.
nächsten Einsatzes, sonst am Lager (dafür muss dort der **Standort** gesetzt sein). Die Daten stammen vom Deutschen
Wetterdienst und werden über den freien Dienst Bright Sky (`https://api.brightsky.dev`) abgerufen. Der Abruf läuft über
Ihren Server und enthält nur auf etwa einen Kilometer gerundete Koordinaten, keine Namen oder Adressen. Unter
**Darstellung und Karte** schalten Sie das Wetter ab. Der Server braucht dafür ausgehend HTTPS zu diesem Dienst;
`EstrichOne:Weather:ServiceUrl` trägt einen eigenen Bright-Sky-Server ein.

**Briefbogen.** Alle Ausdrucke (Bauakte, Berichte, Protokolle, Stundenzettel, Listen, Bestellung und Schreiben) zeigen
kein Firmenlogo: im Kopf von Seite 1 steht der Firmenname fett mit Anschrift und Telefon, ohne E-Mail-Adresse und Website.
Ab Seite 2 steht eine schmale Kopfzeile mit Belegtitel und „Seite x von y“. Kopf, Fußzeile und Tabellen folgen dem
ERP-Stil (siehe unten).

**Formulare im ERP-Stil.** Bauakte-PDF, Anlageprotokoll, Erstbegehungsprotokoll, Bautagebuch-Bericht,
Behinderungsprotokoll, Stundenzettel und Lohnunterlagen, Tankliste, Notfallblatt, Bestätigungsnachweis, Materialliste, Kommissionierliste, Bestellung, Abnahmeprotokoll, Tageseinteilung,
Plantafel und Arbeitsplan, „Wer fährt wohin“, Teamkalender, Urlaubskonten und die Briefe an Externe verwenden die Formularschrift Liberation Sans, dünne schwarze Rahmen, graue Titelleisten und
Ränder von 12 mm. Der Wochenplan als Zeitstrahl ist bewusst schlicht schwarz auf weiß gehalten (siehe Planung). Ihre Fußzeile steht im Satzspiegel des Inhalts unter einer dünnen Linie: links die Angaben aus den
Stammdaten (Firmenname fett mit Anschrift, Kontakt, Steuerdaten, Bankverbindung, **Handelsregister** und
**Geschäftsführung**), rechts bündig das Druckdatum und ab Seite 2 „Seite x von y“. Nicht hinterlegte Angaben entfallen.

**Briefe an Externe (DIN 5008 Form B).** Die Bestellung, das Schreiben an Kunden sowie der Zugangs- und Onboardingbrief
passen ins Fensterkuvert DIN lang mit Fenster links: Anschriftfeld 85 x 45 mm, 20 mm von links und 45 mm von oben (oben die
Zusatz- und Vermerkzone von 17,7 mm mit der Absenderzeile, darunter 27,3 mm für die Anschrift), Informationsblock ab
125 mm auf Höhe des Anschriftfelds mit „Seite x von y“, Betreff ab 98,46 mm, Falzmarken bei 105 und 210 mm, Lochmarke bei
148,5 mm, linker Rand 25 mm, rechter Rand 20 mm. Im Fensterbereich steht nur die Anschrift. Folgeseiten haben kein
Anschriftfeld, sondern einen kompakten Kopf mit Belegtitel und Seitenzahl.

**Strichcode auf Formularen.** Formulare mit Bauvorhaben tragen die Bauvorhaben-Nr. zusätzlich als Strichcode (Code 128),
damit Lager und Büro sie mit einem handelsüblichen Handscanner erfassen können: Bauakte-PDF, Erstbegehungs-, Anlage-,
Abnahme- und Behinderungsprotokoll, Bautagebuch-Bericht, Bestätigungsnachweis und Schreiben an Kunden. Er steht rechts in
der Bauvorhaben-Zeile, die Bezeichnung bricht vorher um; in der Materialliste rechts im Kopf unter dem Datum, in der
Kommissionierliste je Bauvorhaben rechts im Blockkopf. Die Bestellung trägt die Bestell-Nr. rechts neben dem Bauvorhaben
unter dem Betreff; Anschriftfeld und Informationsblock bleiben unverändert. Der Code ist als Vektorgrafik gezeichnet und
druckt in jeder Auflösung scharf: Modulbreite 0,375 mm (mindestens 0,33 mm), Strichhöhe 12 mm, Ruhezone links und rechts
je 10 Module, darunter die Nummer in Klarschrift. Für eine Nummer wie „2026-041“ ist er knapp 50 mm breit. Ohne Nummer
entfällt der Code. Abschalten lässt er sich unter **Systemeinstellungen > PDF-Layout > Briefbogen** mit **Strichcode auf
Formularen**.

### Status und Statuswechsel

**Status der Bauakte:** Jeder Status hat einen Schalter (Vorgabe: alle aktiviert). Deaktivierte Status erscheinen nicht mehr in
der Statusauswahl, im Statusfluss der Bauakte, in den Reitern der Bauaktenliste, in den Filtern von Planung und Karte und in
den Apps. **Beauftragt**, **In Ausführung**, **Abgeschlossen** und **Storniert** sind Pflicht und lassen sich nicht
abschalten: Sie sind Ziel von „Übernehmen“ und „Reaktivieren“, der grobe Status vieler Phasen für ältere Apps, Abschluss
und Archiv bzw. das Stornieren mit Grund. Bauakten, die bereits in einem deaktivierten Status stehen, behalten ihn und
zeigen ihn weiter an. Ist **Anfrage** deaktiviert, legt der Assistent nur Bauakten als Auftrag an. **Trocknung** und
**Belegreif** gibt es nur mit dem Modul **Trocknung und Belegreife** (Abschnitt Module). Ist es ausgeschaltet,
erscheinen sie hier weder als Schalter noch als Regel; ihre Auswahl bleibt gespeichert und gilt wieder, sobald das Modul
eingeschaltet wird.

**Automatische Statuswechsel:** Die Liste enthält alle Regeln der automatischen Statuswechsel mit Schalter und kurzer Erklärung. Vorgabe: an für
alle eindeutigen Regeln; **Geplant auch aus Anfrage** und **In Ausführung bei Fotos und Erstbegehung** sind zunächst aus,
weil eine Erstbegehung oder ein Aufmaß oft vor dem Auftrag stattfindet. Regeln mit dem Hinweis **Lexware Office** wirken nur
mit eingeschaltetem und eingerichtetem Modul Lexware Office. Jede Regel schaltet nur vorwärts und je Bauakte nur einmal;
Abschließen bleibt eine Handlung im Büro. Ist der Zielstatus einer Regel deaktiviert, steht an der Regel **Nicht wirksam**:
Sie schaltet dann nicht, auch nicht auf einen späteren Status, weil der etwas behaupten würde, das nicht eingetreten ist.
Die frühere Einstellung „Nach Abnahme abschließen“ gibt es nicht mehr: Eine
unterschriebene Abnahme setzt den Status **Abgenommen**. Die einzelnen Regeln beschreibt [Kapitel
3](03-bauakten.md#automatische-statuswechsel).

### Automatisierungen {#automatisierungen}

**Verwaltung** → **Automatisierungen** erledigt wiederkehrende Schritte nach eigenen Regeln. Ab Werk ist keine Regel
vorhanden. Nötig ist das Recht **Automatisierungen verwalten**.

Eine Regel besteht aus **Wenn** und **Dann**:

- **Wenn**: ein Ereignis (Bauakte angelegt, Status geändert, Mangel erfasst, Abnahme abgeschlossen, Kunde bestätigt oder
  lehnt ab, Material erfasst, Aufmaß abgeschlossen, Subunternehmer meldet sich, E-Mail fehlgeschlagen) oder ein Zeitpunkt
  (Tage vor Ausführungsbeginn, Tage im selben Status, Tage ohne Änderung), auf Wunsch nur in bestimmten Status.
- **Dann**: bis zu fünf Aktionen: Aufgabe anlegen, benachrichtigen, Status weiterschalten, E-Mail an den Kunden.

**Vorlagen** wie „Angebot nachfassen“ oder „Baustelle vorbereiten“ sind ein guter Anfang. **Probelauf** zeigt, welche
Bauakten die Regel treffen würde, ohne etwas auszuführen. Eine Regel gilt ab dem Einschalten; Früheres wird nicht
nachgeholt. Jede Regel greift je Anlass genau einmal, und Änderungen durch eine Regel lösen keine weitere aus.

Ereignisse prüft der Server jede Minute, Zeitpunkte stündlich ab 6 Uhr. Regeln schalten den Status nur vorwärts;
abschließen, ablehnen und stornieren bleiben eine Handlung im Büro. Kundenmails gehen erst hinaus, wenn unter **E-Mail** →
**Automatische E-Mails** die Art **Automatisierungen** freigegeben ist. Das **Protokoll** zeigt jede Ausführung mit Ergebnis.

### Materialstamm und Lexware Office

Ist Lexware Office mit **Artikel** (Artikelabgleich) oder **Verkauf** eingeschaltet, sind **Artikel und Leistungen** der
Katalog für Angebote und Rechnungen. Der Eintrag **Materialstamm** verschwindet dann aus Navigation, Startseite und Suche
(im Desktop zeigt das Menüband **Artikel und Leistungen**). Die Materialien bleiben erhalten; Bestellungen und das Material
der Bauakte lesen und wählen sie weiter. Unter **Module** blendet **Materialstamm trotz Lexware Office zeigen** den Eintrag
wieder ein (nach dem Speichern). Die Anschrift des Lagers pflegen Sie unter **Firma** → **Lager** (siehe oben).

### Kalender: Einladungen und Zusagen

Ab Werk arbeitet der Kalender ohne Einladungen: Teilnehmer eines Termins sind zugeordnete Personen. Sie sehen den Termin
in ihrem Kalender und erhalten eine Pushnachricht, antworten aber nicht mit Zusage oder Absage, und EstrichONE verschickt
keine Einladungs-E-Mails. Wer mit Einladungen arbeiten möchte, schaltet unter **Kalender** den Schalter **Einladungen und
Zusagen verwenden** ein (Recht **Einstellungen verwalten**). Dann erhalten Teilnehmer eine Einladung, antworten mit
**Zugesagt**, **Vielleicht** oder **Abgesagt**, offene Einladungen erscheinen im Kalender gestrichelt und externe
Teilnehmer lassen sich per E-Mail einladen. Beim Ausschalten bleiben gespeicherte Antworten erhalten; sie erscheinen nach
dem erneuten Einschalten wieder. Die Einstellung gilt nach dem nächsten Laden der Seite bzw. der App. Einzelheiten im
[Kapitel Kalender](14-kalender.md).

### Anmeldung

![Anmeldung](bilder/einstellungen-anmeldung.png "Reiter Anmeldung: Sitzungen, Zwei-Faktor-Pflicht, Apps")

Bei Aktivität verlängert sich eine Sitzung von selbst. Läuft sie ab, erscheint ein Anmeldedialog, Eingaben bleiben
erhalten. **Pflicht für Administratoren** bewirkt, dass Konten mit Verwaltungsrechten (Benutzer, Rollen, Einstellungen,
Backup, Geräte, Protokoll, Archiv) diese Rechte erst nutzen, wenn sie eine Authenticator-App eingerichtet haben.
Registrierte Apps bleiben angemeldet, solange sie innerhalb der eingestellten Frist genutzt werden; entsperrt wird mit
Face ID/Touch ID, Gerätecode oder Pool-PIN.

### Benachrichtigungen und Push (APNs) {#push}

Jede Benachrichtigung landet im Postfach (Glocke). Zusätzlich erscheint sie als Pushnachricht im Browser (**Web Push**)
und in der iOS-App über den Apple Push Notification Service (**APNs**). Mit **Inhalt in Pushnachrichten zeigen** = aus
steht auf dem Sperrbildschirm nur „Neue Benachrichtigung“.

**Ausfall von Archivserver und Backup-Zielen › Melden nach** (Standard **3 Minuten**, 0 = sofort, höchstens 60):
EstrichONE prüft Archivserver und Backup-Ziele jede Minute. Ein Ausfall wird erst dann gemeldet (als Banner, Warnung in der Überwachung und
Benachrichtigung), wenn der Server so lange **ununterbrochen** nicht erreichbar ist. Kurze Aussetzer (Neustart,
Netzwackler) bleiben still; jeder erfolgreiche Kontakt setzt die Frist zurück. „Wieder erreichbar“ kommt nur, wenn vorher ein
Ausfall gemeldet wurde.

![Benachrichtigungen und Push](bilder/einstellungen-push.png "Reiter Benachrichtigungen: E-Mails, Web Push und APNs")

Damit die iOS-App Pushnachrichten erhält, tragen Sie unter **Apple Push (APNs) für die iOS-App** ein:

1. **APNs verwenden** einschalten.
2. **Key-ID** und **Team-ID** (je 10 Zeichen) aus dem Apple-Developer-Konto.
3. **Bundle-ID der App** (Standard `de.estrichone.EstrichONE`).
4. **Umgebung**: **Produktion (App Store, TestFlight)** oder **Sandbox (Xcode)**.
5. Den **Schlüssel (.p8)** hochladen (**.p8-Datei wählen …**). Er wird verschlüsselt gespeichert.
6. **Speichern** und mit **Testnachricht an mich** prüfen.

Unter **Registrierte Geräte** sehen Sie, wie viele Browser, iPhones/iPads und Android-Geräte Pushnachrichten
empfangen. Eine ausführliche Anleitung liegt im Repository unter `docs/benachrichtigungen.md`.

### Speicher

![Speicher](bilder/einstellungen-speicher.png "Reiter Speicher: Bildqualität, längste Kante, PDF-Verdichtung und Belegung")

**Fotos und Dokumente speicherschonend ablegen** gilt für alle Uploads aus Web und Apps: Fotos werden als JPEG neu
kodiert, nach EXIF gedreht und bei Bedarf verkleinert (**Längste Kante**, empfohlen 4096 px für Druck A4); Aufnahmezeit
und GPS bleiben erhalten. **PDFs verlustfrei verdichten** packt unkomprimierte Inhalte; signierte oder verschlüsselte
PDFs und Office-Dateien bleiben bitgenau. **Fotos unverändert speichern** schaltet die Verdichtung für Fotos ab.

Die **Belegung** zeigt gespeicherte Größe, Ersparnis, Dubletten und den Platz auf dem Datenträger je Dateiart. **Bestehende
Dateien nachverdichten** wendet die Einstellungen nachträglich auf ältere Dateien an.

### Module

![Module](bilder/einstellungen-module.png "Reiter Module: Karten je Bereich mit Schalter")

Jedes Fachmodul hat eine Karte mit Schalter, gruppiert nach Bereichen (Büro, Planung, Material, Personal, Baustelle und
Dokumentation, Kommunikation und Service). Die Schalter wirken **sofort** für alle Benutzer in Web und Apps:

- **Ausschalten** fragt nach. Das Modul verschwindet aus Navigation, Startseite, Suche, Bauakte, Tagesübersicht und den
  Apps; seine Benachrichtigungen (Postfach, Push, E-Mail) entfallen. Wer eine Seite eines abgeschalteten Moduls direkt
  aufruft (Lesezeichen, alter Link), sieht „Modul deaktiviert“. Die Schnittstelle antwortet mit `MODULE_DISABLED`.
  **Die Daten bleiben erhalten** und sind nach dem Einschalten wieder da. Administratoren können vorhandene Daten weiter lesen.
- **Abhängigkeiten** stehen auf der Karte („Benötigt: …“, „Wird benötigt von: …“): *Urlaub und Abwesenheit* braucht
  *Personal*, *Bestellungen* braucht *Material und Lieferanten*, *Maschinen und Fahrzeuge* braucht *Disposition und
  Kolonnenplanung*, *Tankbelege* braucht *Maschinen und Fahrzeuge*. Abhängige Module gehen beim Ausschalten mit aus; beim Einschalten kommen fehlende Voraussetzungen
  nach Rückfrage mit.
- **Erstbegehung** (Baustelle und Dokumentation, ab Werk aus): Ausgeschaltet entfallen der Hinweis „Erstbegehung: Offen“ im Kopf der
  Bauakte, der Reiter **Erstbegehung** mit Erfassen, Planen und „Nicht erforderlich“, das Erstbegehungsprotokoll als PDF
  und die Terminart **Erstbegehung** in Planung, Disposition und Kalender, im Web wie in den Apps. Bereits geplante
  Erstbegehungstermine werden ausgeblendet, neue lassen sich nicht anlegen. Erfasste Erstbegehungen, Vermerke und
  Termine bleiben gespeichert und sind nach dem Einschalten wieder da. Nach dem Anlegen einer Bauakte entsteht stattdessen
  das Anlageprotokoll. Bestehende Installationen, in denen der Schalter schon gespeichert war, behalten ihren Stand;
  wurde er nie gespeichert, ist das Modul nach dem Update aus. Der Serverschalter `EstrichOne:Bauakten:InitialInspection`
  legt die Vorgabe fest, solange hier nichts gespeichert ist.
- **Trocknung und Belegreife** (Baustelle und Dokumentation, ab Werk aus): schaltet die Status **Trocknung** und
  **Belegreif** samt Belegreifheizen und den zugehörigen automatischen Statuswechseln frei. Ausgeschaltet stehen
  Bauakten in diesen Status wieder auf **In Ausführung**; nach dem Einschalten sind die Status wieder wählbar. Der
  frühere Serverschalter `EstrichOne:Bauakten:DryingPhases` gilt nur noch als Vorgabe, solange der Schalter hier nie
  betätigt wurde.
- **Bestätigungen per E-Mail** (Baustelle und Dokumentation, ab Werk aus): Kunden und Beteiligte bestätigen PDFs der
  Bauakte über einen persönlichen Link (Kapitel „Bauakten“, Abschnitt „Bestätigung per E-Mail anfordern“). Setzt ein
  eingerichtetes E-Mail-Konto voraus. Das Recht **Bestätigungen anfordern** (Bereich Bauakten) erhalten Büro-Rollen mit
  „Alle Bauakten bearbeiten“. Die Einstellungen stehen unter **Dokumente**, Reiter **Bestätigungen**, Zahnrad (ändern mit
  „Einstellungen ändern“): **Gültigkeit des Links** (Vorgabe 14 Tage, höchstens 90), **Dokument als PDF anhängen** (bis
  8 MB) und **Code per E-Mail verlangen** (ab Werk aus; der Empfänger fordert vor dem Bestätigen einen 6-stelligen Code an
  dieselbe Adresse an). Die Seite `/bestaetigen/…` ist ohne Anmeldung erreichbar; der Server lässt nur Links zu offenen,
  nicht abgelaufenen Anfragen mit unverändertem Dokument zu, alles andere wird abgelehnt und im **Protokoll** vermerkt
  („confirmation.link_denied“). Hinter einem eigenen Reverse Proxy muss nichts freigeschaltet werden; die Ratenbegrenzung
  steuert `ESTRICHONE_RATE_CONFIRM` (Vorgabe 60 je Minute und Adresse). Die Bestätigung ist eine einfache elektronische
  Signatur nach eIDAS, keine qualifizierte.
- **Webformulare für Anfragen** (Teil des Moduls Anrufe und Anfragen): Die Seiten `/formular/…` und `/anfrage/…` sind ohne
  Anmeldung erreichbar. Eingaben werden geprüft, Programme durch ein verstecktes Feld und eine Mindestzeit abgewiesen, Dateien
  auf ihren tatsächlichen Inhalt geprüft. Einbetten dürfen nur die im Formular eingetragenen Websites. Die Ratenbegrenzung
  steuert `ESTRICHONE_RATE_INQUIRY` (Vorgabe 60 je Minute und Adresse).
- **Immer aktiv** sind Bauakten, Kunden und Kontakte, Benutzer und Rechte, Einstellungen und Sicherung.
- **Lexware Office** ist nach der Installation ausgeschaltet und wird erst mit hinterlegtem API-Schlüssel eingeschaltet
  (Kapitel „Lexware Office“).
- Jede Änderung steht im **Protokoll** („settings.modules_changed“).
- Bei gehosteten Instanzen sieht der Betreiber in der Hosting-Konsole, welche Module eingeschaltet sind, nur lesend,
  über eine eigene, mit dem Instanz-Schlüssel gesicherte Schnittstelle. Ein- und ausschalten können Module nur Sie.
- **Chat**: Schalter auf der Karte unter „Kommunikation und Service“; darunter **Löschfrist (Tage)**, **Vorschau in
  Pushnachrichten** (aus empfohlen: nur „Neue Nachricht von …“), **Mitarbeiter untereinander** (aus: Mitarbeiter ohne
  Recht „Chat verwalten“ können Einzelchats nur mit dem Büro beginnen). **Bestand** zeigt Umfang und letzte Löschung;
  Auskunft und Löschung je Person erledigen Sie in der Benutzerverwaltung.

## E-Mail {#e-mail}

**Verwaltung** → **E-Mail** richtet das E-Mail-Konto ein, über das EstrichONE Benachrichtigungen (Freigaben, Helpdesk),
Zugangsbriefe, Fehlermeldungen und E-Mails an Kunden verschickt. Ohne eingerichtetes Konto verschickt EstrichONE keine
E-Mails; Benachrichtigungen erscheinen dann im Versandprotokoll als **Nicht gesendet** mit Grund.

![E-Mail](bilder/e-mail.png "E-Mail-Konto mit SMTP-Server, Verschlüsselung und Testmail")

Im Reiter **Konto** wählen Sie den **Versandweg**:

- **SMTP-Server**: jeder Mailserver mit Benutzername und Passwort (z. B. IONOS, Strato, eigener Server).
- **Microsoft 365 / Exchange Online**: Versand aus einem Sammelpostfach (z. B. buero@ihre-firma.de) über Microsoft Graph,
  ohne Passwort eines Benutzers. Empfohlen, wenn Ihre Firma Microsoft 365 nutzt.

### SMTP einrichten

1. **E-Mail-Versand** einschalten.
2. **SMTP-Server**, **Port** und **Verschlüsselung** (STARTTLS auf Port 587 ist üblich, SSL/TLS auf Port 465, „Keine“ nur
   für ein internes Relay).
3. **Benutzername** (meist die E-Mail-Adresse) und **Passwort**. Es wird verschlüsselt gespeichert und nie wieder
   angezeigt.
4. **Absenderadresse**, optional **Absendername** und **Standard-Antwortadresse**. Leer gelassen erscheint als
   Absendername der Firmenname aus den Firmendaten; der Produktname ist als Absendername nicht möglich.
5. **Speichern** und mit **Testmail senden** prüfen.

> Hinweis zu smtp.office365.com: Microsoft schaltet die Anmeldung mit Benutzername und Passwort (Basic Auth) für SMTP in
> Exchange Online schrittweise ab; sie muss je Postfach freigeschaltet sein und funktioniert mit Mehrstufiger
> Authentifizierung nicht. EstrichONE meldet sich per SMTP nur mit Benutzername und Passwort an, nicht per OAuth. Für
> Microsoft 365 daher **Microsoft 365 / Exchange Online** wählen.

### Microsoft 365 / Exchange Online einrichten {#exchange-online}

Einmalig im Microsoft Entra Admin Center (Rolle Anwendungsadministrator) und im Exchange Admin Center:

1. **Sammelpostfach** anlegen bzw. auswählen (Exchange Admin Center → **Empfänger** → **Postfächer** → **Freigegebenes
   Postfach hinzufügen**), z. B. buero@ihre-firma.de. Ein freigegebenes Postfach braucht keine Lizenz.
2. **App registrieren**: Entra Admin Center → **Identität** → **Anwendungen** → **App-Registrierungen** → **Neue
   Registrierung**, Name z. B. „EstrichONE E-Mail“, nur Konten in diesem Organisationsverzeichnis. Notieren Sie die
   **Anwendungs-ID (Client)** und die **Verzeichnis-ID (Mandant)**.
3. **API-Berechtigung**: **API-Berechtigungen** → **Berechtigung hinzufügen** → **Microsoft Graph** →
   **Anwendungsberechtigungen** → **Mail.Send**. Danach **Administratorzustimmung erteilen**.
4. **Geheimer Clientschlüssel** (**Zertifikate & Geheimnisse** → **Neuer geheimer Clientschlüssel**) und den **Wert**
   kopieren. Alternativ ein **Zertifikat** hochladen; EstrichONE braucht dann das Zertifikat mit privatem Schlüssel als
   PEM. Das Ablaufdatum des Schlüssels vormerken.
5. **Zugriff auf das Sammelpostfach beschränken** (dringend empfohlen): Mail.Send als Anwendungsberechtigung erlaubt sonst
   das Senden aus jedem Postfach der Organisation. In der Exchange Online PowerShell entweder mit RBAC für Anwendungen:

   ```
   New-ServicePrincipal -AppId <Anwendungs-ID> -ObjectId <Objekt-ID der Unternehmensanwendung> -DisplayName "EstrichONE E-Mail"
   New-ManagementScope -Name "EstrichONE Sammelpostfach" -RecipientRestrictionFilter "PrimarySmtpAddress -eq 'buero@ihre-firma.de'"
   New-ManagementRoleAssignment -App <Anwendungs-ID> -Role "Application Mail.Send" -CustomResourceScope "EstrichONE Sammelpostfach"
   ```

   In diesem Fall die Graph-Berechtigung **Mail.Send** aus Schritt 3 wieder entfernen, die Rechte kommen dann aus
   Exchange. Oder mit einer Anwendungszugriffsrichtlinie (älteres Verfahren) über eine E-Mail-aktivierte
   Sicherheitsgruppe, die nur das Sammelpostfach enthält:

   ```
   New-ApplicationAccessPolicy -AppId <Anwendungs-ID> -PolicyScopeGroupId estrichone-versand@ihre-firma.de -AccessRight RestrictAccess -Description "EstrichONE nur Sammelpostfach"
   Test-ApplicationAccessPolicy -AppId <Anwendungs-ID> -Identity buero@ihre-firma.de
   ```

   Änderungen können bis zu einer Stunde dauern.

In EstrichONE (**Verwaltung** → **E-Mail** → **Konto**):

1. **Versandweg** auf **Microsoft 365 / Exchange Online** stellen und **E-Mail-Versand** einschalten.
2. **Verzeichnis-ID (Mandant)**, **Anwendungs-ID (Client)**, **Anmeldung** (**Geheimer Clientschlüssel** oder **Zertifikat**)
   und den Schlüssel bzw. das Zertifikat (PEM) eintragen. Beides wird verschlüsselt gespeichert und nie wieder angezeigt; leer
   lassen behält den gespeicherten Wert.
3. **Postfach (Absender)**, also das Sammelpostfach, und optional **Absendername**. **In „Gesendete Elemente“ ablegen** legt jede
   E-Mail im Sammelpostfach ab, so sieht das Büro in Outlook, was verschickt wurde. Exchange Online zeigt beim Empfänger in
   der Regel den Anzeigenamen des Postfachs. Tragen Sie dort im Exchange Admin Center den Firmennamen ein, nicht den Namen
   der Software.
4. **Speichern**, dann **Verbindung testen**: EstrichONE meldet sich an und prüft, ob die Berechtigung Mail.Send
   vorhanden ist. Die Meldung nennt die Ursache, z. B. falscher Schlüssel, fehlende Administratorzustimmung oder Postfach
   nicht freigegeben.
5. Mit **Testmail senden** einen echten Versand prüfen.

![Exchange Online](bilder/e-mail-exchange.png "Versand über Microsoft 365 mit Sammelpostfach und Verbindungstest")

### Absender und „Senden als“ {#absender}

Jede E-Mail trägt als Absendernamen den **Betrieb**: den Firmennamen aus den Firmendaten (oder den Absendernamen im
Reiter **Konto**). Das gilt für alle Arten, also E-Mails an Kunden, Protokolle, Bestellungen, Bestätigungsanfragen,
Einladungen ins Subunternehmerportal und Systemmails an eigene Mitarbeiter. Der Produktname erscheint nie als Absender.

Im Reiter **Absender** legen Sie fest, mit welchen Adressen gesendet werden darf:

![Absender](bilder/e-mail-absender.png "Erlaubte Absenderadressen mit Standard-Absender und Testknopf")

- **Anzeigename**: **Firmenname** (Vorgabe) oder **Benutzer und Firma**, z. B. „Max Muster, Estrichbau Muster GmbH“.
  Systemmails und Bestätigungsanfragen tragen immer nur den Firmennamen.
- **Erlaubte Absenderadressen**: z. B. info@, buero@ oder persönliche Adressen, jeweils mit eigenem Anzeigenamen
  (leer = Firmenname) und einer von zwei Versandarten:
  - **Nur als Antwortadresse**: Die E-Mail kommt aus dem technischen Postfach des Kontos mit dem Firmennamen, Antworten
    gehen an die gewählte Adresse. Funktioniert ohne weitere Einrichtung.
  - **Senden als (eigenes Postfach)**: Die E-Mail kommt tatsächlich von dieser Adresse. Bei Microsoft 365 braucht die
    App-Registrierung Zugriff auf dieses Postfach (Mail.Send und Zugriffsrichtlinie, siehe oben, die Adresse in die
    Gruppe bzw. den Bereich aufnehmen). Bei SMTP muss der Anbieter das Senden mit dieser Adresse erlauben.
- **Standard-Absender**: vorausgewählt im Mailfenster und verwendet für Benachrichtigungen ohne Auswahl.
- **Eigene Adresse erlauben**: Benutzer können ihre Adresse aus dem Benutzerkonto wählen; Antworten gehen dann an sie
  persönlich, gesendet wird über das technische Postfach.
- **Standard-Antwortadresse** (Reiter **Konto**): Ohne gewählte Adresse gehen Antworten hierhin statt an das technische
  Postfach.

Das Brief-Symbol in der Zeile sendet sofort eine Testmail mit diesem Absender an den **Testempfänger**. Ist „Senden als“
nicht erlaubt, nennt die Meldung die Ursache, z. B. „Senden als info@example.com ist bei Microsoft 365 nicht
berechtigt“. Wählen Sie dann **Nur als Antwortadresse** oder ergänzen Sie die Berechtigung.

Der Server nimmt nur Adressen aus dieser Liste an (bzw. die eigene Adresse, wenn erlaubt); eine andere Absenderadresse
wird abgelehnt. **Bestätigungsanfragen** (Sign and Confirm) kommen immer aus dem Postfach des Kontos mit dem Firmennamen
und ohne abweichende Antwortadresse; im Dialog ist **Senden als** dort gesperrt. Gültig ist bei diesen Anfragen nur die
Antwort über den persönlichen Link.

### Automatische E-Mails an Kunden {#automatische-e-mails}

Im Reiter **Automatische E-Mails** legen Sie fest, ob EstrichONE ohne Klick auf **Senden** E-Mails an Kunden und andere
Externe verschickt. Der Schalter ist ab Werk **aus**: Ohne Ihre Freigabe geht keine automatische E-Mail an Kunden,
auch nicht bei eingerichtetem Konto. Je Art lässt sich der Versand einzeln einschalten:

- **Subunternehmerportal**: Einladung, neue Freigaben, neue Dokumente und Antworten an Nachunternehmer.
- **Bestätigungen und Erinnerungen**: automatische Erinnerungen an offene Bestätigungen durch den Kunden.
- **Automatisierungen**: E-Mails an Kunden aus eigenen Regeln.
- **Anfragen**: Eingangsbestätigung mit Link zum Kundenportal nach dem Absenden eines Webformulars.

Ausgeschaltete E-Mails erscheinen im **Versandprotokoll** als **Nicht gesendet** mit Grund. E-Mails, die Sie selbst
senden (z. B. **Per E-Mail senden** in der Bauakte), brauchen nur ein eingerichtetes Konto. Interne E-Mails
(Freigaben, Helpdesk, Systemmeldungen) gehen an Mitarbeiter und hängen nicht an diesem Schalter.

### Signatur {#signatur}

Im Reiter **Signatur** gestalten Sie die Signatur aller E-Mails an Kunden, als HTML und als reinen Text. Platzhalter
werden beim Senden ersetzt (**Signatur anhängen** schaltet sie ganz ab):

| Platzhalter | Inhalt |
|---|---|
| `{{benutzer.name}}`, `{{benutzer.funktion}}` | Name und Funktion des sendenden Benutzers (Personal) |
| `{{benutzer.telefon}}`, `{{benutzer.mobil}}`, `{{benutzer.email}}` | Kontaktdaten des sendenden Benutzers |
| `{{firma.name}}`, `{{firma.strasse}}`, `{{firma.plz}}`, `{{firma.ort}}` | Firmendaten (**Verwaltung** → **Firmendaten**) |
| `{{firma.telefon}}`, `{{firma.fax}}`, `{{firma.email}}`, `{{firma.web}}` | Kontakt der Firma |
| `{{firma.registergericht}}`, `{{firma.registernummer}}`, `{{firma.geschaeftsfuehrer}}`, `{{firma.ustid}}`, `{{firma.steuernummer}}` | Pflichtangaben (**Firmendaten und Briefbogen**) |
| `{{logo}}` | Firmenlogo (nur HTML, wenn **Firmenlogo zeigen** an ist) |

Zeilen, deren Platzhalter alle leer sind, entfallen. Die **Vorschau** zeigt die Signatur mit Ihren eigenen Daten.
Ist **Eigene Signaturen erlauben** an, kann jeder Benutzer im Dialog **Per E-Mail senden** über
**Meine Signatur bearbeiten** eine eigene Fassung hinterlegen.

### Vorlagen

Im Reiter **Vorlagen** passen Sie Betreff und Text jeder E-Mail an (**Standardtext wiederherstellen** setzt zurück),
auch die Vorlagen für E-Mails an Kunden (Nachricht, Unterlagen, Protokoll).

### Versandprotokoll {#versandprotokoll}

**Verwaltung** → **Versandprotokoll** zeigt jede E-Mail mit Empfänger, Betreff, Art und Stand (**Wartet**, **Gesendet**,
**Fehlgeschlagen**, **Nicht gesendet**). Suchen Sie nach Empfänger, Betreff oder Anhang und grenzen Sie nach Zeitraum, Art und Stand ein.
Nötig ist das Recht **Einstellungen verwalten**.

![Versandprotokoll](bilder/versandprotokoll.png "Versandprotokoll mit Filtern und Aktionen")

- **Einzelheiten:** Ein Klick auf die Zeile zeigt alle Angaben, auch den Grund eines Fehlers und wer die E-Mail ausgelöst hat.
- **Erneut senden:** für fehlgeschlagene E-Mails, zum Beispiel nach einer Störung des Postfachs. Wartende gehen sofort hinaus.
- **Versand abbrechen:** für wartende E-Mails. Sie werden nicht mehr gesendet.
- **Löschen** und **Aufräumen:** entfernt einzelne oder alle älteren Einträge. Damit entfällt der Nachweis über den Versand.

Der Inhalt einer E-Mail wird nach dem Versand nicht aufbewahrt und hier nie angezeigt, weil er Zugangsdaten enthalten kann. Aktionen
stehen im **Protokoll**.

## Microsoft Teams {#teams}

**Verwaltung** → **Microsoft Teams** verlagert Unterhaltungen nach Microsoft Teams: je Bauakte ein Kanal im Team
„Baustellen“ oder ein Gruppenchat mit dem Bauakten-Team, **In Teams öffnen** in Web und Apps und (auf Wunsch) Karten bei
neuen Mängeln, Abnahmen und Terminänderungen. Ohne Einrichtung ändert sich nichts. Recht: **Integrationen einrichten**
(`settings.integrations`, ab Werk nur Administrator).

### Chat-Modus

- **EstrichONE-Chat** (Standard): wie bisher, keine Teams-Knöpfe.
- **Beides**: eingebauter Chat wie bisher, zusätzlich **Microsoft Teams** in der Navigation, auf der Startseite und
  **In Teams öffnen** an jeder verknüpften Bauakte.
- **Microsoft Teams**: Der eingebaute Chat wird zum **Chat-Archiv**, alle Verläufe bleiben lesbar und lassen sich
  exportieren (Symbol **Herunterladen** im Chat-Archiv), neue Nachrichten und Chats gibt es nur noch in Teams. Es wird
  nichts gelöscht; die eingestellte Löschfrist läuft weiter. Zurückschalten ist jederzeit möglich.

### Ohne App-Registrierung

1. Chat-Modus **Beides** oder **Microsoft Teams** wählen und **Speichern**.
2. In der Bauakte **Teams-Chat anlegen …** (öffnet den Chat direkt in Teams) oder **Per Link verknüpfen …**. Den Link
   holen Sie in Teams beim Kanal über **…** → **Link zum Kanal abrufen** bzw. beim Chat über **…** → **Link kopieren**.
3. Optional Karten: In Teams beim Zielkanal **…** → **Workflows** → **Beim Empfang einer Webhookanforderung in einem
   Kanal posten** → Team und Kanal wählen → die angezeigte URL kopieren. In EstrichONE unter **Nachrichten** „Senden über:
   Teams-Workflows-Webhook“, URL einfügen, **Testkarte senden**. Die URL ist geheim und wird verschlüsselt gespeichert.

### Mit App-Registrierung (Kanäle und Chats automatisch, Mitglieder abgleichen)

Im **Microsoft Entra Admin Center** (entra.microsoft.com) mit einem Konto „Anwendungsadministrator“ oder
„Globaler Administrator“:

1. **Identität** → **Anwendungen** → **App-Registrierungen** → **Neue Registrierung**. Name „EstrichONE“, Kontotyp
   **Nur Konten in diesem Organisationsverzeichnis (einzelner Mandant)**, keine Umleitungs-URI → **Registrieren**.
2. Auf der Übersichtsseite **Anwendungs-ID (Client)** und **Verzeichnis-ID (Mandant)** kopieren und in EstrichONE als
   **Client-ID** und **Tenant-ID** eintragen.
3. **Zertifikate & Geheimnisse**:
   - empfohlen **Zertifikate** → **Zertifikat hochladen** (öffentlicher Teil, .cer/.pem). In EstrichONE „Anmeldung der
     App: Zertifikat“ und Zertifikat **mit privatem Schlüssel** im PEM-Format einfügen. Erzeugen z. B. mit
     `openssl req -x509 -newkey rsa:2048 -nodes -days 730 -subj "/CN=EstrichONE" -keyout key.pem -out cert.pem`
     (in EstrichONE den Inhalt von cert.pem und key.pem untereinander einfügen, in Entra nur cert.pem hochladen);
   - oder **Geheime Clientschlüssel** → **Neuer geheimer Clientschlüssel** (Ablauf höchstens 24 Monate). Den **Wert**
     sofort kopieren (er ist nur einmal sichtbar) und in EstrichONE eintragen. Ablaufdatum im Kalender notieren.
4. **API-Berechtigungen** → **Berechtigung hinzufügen** → **Microsoft Graph** → **Anwendungsberechtigungen**:
   `User.Read.All` und `Team.ReadBasic.All` (immer), dazu je nach Nutzung `Channel.Create` und
   `TeamMember.ReadWrite.All` (Kanäle) bzw. `Chat.Create` und `ChatMember.ReadWrite.All` (Gruppenchats), zum
   Archivieren `ChannelSettings.ReadWrite.All`, zum Löschen `Channel.Delete.All` und `Chat.ManageDeletion.All`.
   Die Liste mit Begründung zeigt EstrichONE im Reiter **Berechtigungen**.
5. **Administratorzustimmung für … erteilen** wählen und bestätigen. Alle Einträge zeigen danach „Gewährt“.
6. In Teams ein Team **Baustellen** anlegen (oder ein vorhandenes nehmen), beim Team **…** → **Link zum Team abrufen**
   und den Link in EstrichONE unter **Team „Baustellen“** einfügen.
7. **Speichern** und **Verbindung testen**. Jeder Schritt wird einzeln bewertet; bei fehlender Berechtigung nennt
   EstrichONE ihren Namen.
8. Reiter **Benutzer** → **Alle automatisch zuordnen**: Benutzer werden über ihre E-Mail-Adresse bzw. den
   Anmeldenamen (UPN) ihrem Microsoft-Konto zugeordnet. Abweichungen korrigieren Sie mit dem Stift (UPN, E-Mail oder
   Objekt-ID); von Hand gesetzte Zuordnungen bleiben beim nächsten Abgleich erhalten.

Weitere Einstellungen: **Neue Unterhaltung als** (Kanal oder Gruppenchat), **Neue Bauakten automatisch verknüpfen**
und **Mitglieder abgleichen**. Zuständige und Mitglieder der Bauakte werden aufgenommen; im Gruppenchat entfernt
EstrichONE nur Personen, die es selbst hinzugefügt hat, aus dem Team „Baustellen“ niemanden. Hinweise zum Abgleich (z. B.
Person ohne Microsoft-Konto) zeigt die Bauakte als Tooltip am Untermenü **Aktionen** → **Teamchat**.

**Teams-Chats anlegen** (Anwendungsberechtigung `Chat.Create`, für den Abgleich `ChatMember.ReadWrite.All`): In der
Bauakte **Teams-Chat anlegen …** mit frei gewählten Teilnehmern (Bauakten-Team, Kolonnen, Gruppen = Benutzerrollen,
Personen) und unter **Kolonnen** je Kolonne **Teams-Chat**. Microsoft legt Gruppenchats erst ab **drei Personen mit
Microsoft-Konto** an; bei weniger öffnet EstrichONE stattdessen einen Einzelchat direkt in Teams. Ein neuer Chat erscheint
in der Teams-Chatliste erst nach der ersten Nachricht, mit verbundenem Dienstkonto schreibt EstrichONE sie selbst,
sonst bitte gleich über **In Teams öffnen** die erste Nachricht schreiben. Antwortet Microsoft beim Anlegen nicht
rechtzeitig, wiederholt EstrichONE das Anlegen bewusst nicht (sonst entstünde der Chat doppelt) und bittet, in Teams
nachzusehen.

**Karten über Microsoft Graph** (in den verknüpften Kanal bzw. Chat statt per Webhook): Zusätzlich die **delegierten**
Berechtigungen `ChannelMessage.Send`, `ChatMessage.Send` und `offline_access` hinzufügen und zustimmen, unter
**Authentifizierung** „Öffentliche Clientflows zulassen“ auf **Ja** stellen. Dann unter **Nachrichten** → **Dienstkonto
verbinden** mit einem eigenen Konto (z. B. estrichone@firma.de, Teams-Lizenz nötig) anmelden: Seite öffnen, Code
eingeben. Microsoft erlaubt Anwendungen kein Senden ohne angemeldetes Konto. Daher das Dienstkonto.

**Archivieren und Löschen** (zusätzliche Anwendungsberechtigungen `ChannelSettings.ReadWrite.All`, `Channel.Delete.All`
und `Chat.ManageDeletion.All`; Recht **Teams-Unterhaltungen archivieren und löschen**, `teams.delete`, ab Werk nur
Administrator, mit Zwei-Faktor-Pflicht): In der Bauakte im Menü des Knopfs **In Teams öffnen** steht **Teams-Chat
löschen …**, bei Kolonnen **…** → **Teams-Chat löschen …**. Zum Löschen in der Bauakte tippen Sie die Bauaktennummer
ein; gelöschte Kanäle kann ein Teambesitzer 30 Tage lang in Teams wiederherstellen. **Nur Verknüpfung lösen** lässt alles
in Teams bestehen. Kanäle archiviert EstrichONE automatisch beim Abschließen der Bauakte (siehe unten). Unter **Verbindung** →
**Beim Abschließen der Bauakte** legen Sie fest, was mit von EstrichONE angelegten Unterhaltungen geschieht, wenn eine
Bauakte abgeschlossen oder storniert wird: **Kanal archivieren** (Standard), **Nichts tun** oder **löschen**. Welche
Berechtigungen fehlen, zeigt **Verbindung testen** im Schritt „Berechtigungen (Anwendung)“.

**Einzel- und Gruppenchats:** Bei Personen erscheint ein Teams-Symbol (**Chat in Teams**): in der Bauakte unter
Kontakte › Team im Betrieb und in der Personalakte; im Menü der Bauakte **Chat mit dem ganzen Bauakten-Team**, in der
Kopfzeile **Chat in Teams starten …**. Personen ohne Microsoft-Konto bekommen kein Symbol. Ohne App-Registrierung
verwendet EstrichONE die E-Mail-Adresse als Teams-Konto. Mit **Einzelchats über Microsoft Graph anlegen** (Verbindung,
braucht `Chat.Create`) entsteht ein fester Chat-Link. Der Helpdesk bleibt bewusst ohne Teams.

**Umstellung** (Reiter): zeigt, wie viele Benutzer einem Microsoft-Konto zugeordnet sind und wie viele offene Bauakten
noch nicht verknüpft sind. **Alle offenen Bauakten ohne Teams jetzt verknüpfen** läuft im Hintergrund, der Fortschritt
erscheint darunter (die Seite darf offen bleiben oder geschlossen werden). Mit **Hinweis „Ab sofort chatten wir in
Teams“** sehen alle einmal einen Hinweis auf der Startseite und in den Apps, mit Link zum Installieren von Teams.

> **Server ohne Internet:** Für Teams braucht der EstrichONE-Server HTTPS-Zugang zu login.microsoftonline.com und
> graph.microsoft.com. Ist er nicht erreichbar, meldet EstrichONE „Microsoft 365 ist vom Server aus nicht erreichbar“;
> der eingebaute Chat und alle anderen Funktionen arbeiten weiter.

> **Datenschutz:** Vor der Umstellung mit dem Betriebsrat regeln und die Beschäftigten informieren (Vorlage für den
> Datenschutzhinweis: `docs/microsoft-teams.md`). EstrichONE übermittelt nur Kontozuordnung, Mitgliedschaften und, falls
> eingeschaltet, kurze Ereigniskarten ohne Namen, Kommentare oder Kundendaten; es liest keine Nachrichten aus Teams.

## Lexware Office {#lexware}

**Verwaltung** → **Integrationen** → **Lexware Office** (Recht „Lexware Office einrichten“): API-Schlüssel, Verbindungstest,
Vorgabe für neue Kunden und der Kundenabgleich mit Dublettenprüfung. Rechnungen und Angebote zeigt EstrichONE nur an. Einrichtung und Arbeitsweise beschreibt das Kapitel
„Lexware Office“.

## Backup Center {#backup}

**Verwaltung** → **Sicherung** ist das **Backup Center**. EstrichONE sichert täglich vollständig: Datenbank (alle Bauakten,
Kontakte, Planung, Zeiten, Benutzer, Archiv-Nachweise), alle Dateien (Fotos, Dokumente, Videos, Pläne; Originale und
Vorschaubilder) und die Einstellungen (Konfiguration des Servers, Zeitplan, Backup-Ziele, Schlüsselbund). Die Sicherung
ist mit AES-256 verschlüsselt, jeder Block hat eine Prüfsumme; wöchentlich wird geprüft und probeweise wiederhergestellt.

![Backup Center](bilder/sicherung.png "Backup Center, Übersicht: letzte Sicherung, Prüfungen, Zeitplan und Inhalt")

Die **Übersicht** zeigt letzte Sicherung, letzte erfolgreiche Sicherung, Integritätsprüfung, Wiederherstellungstest und
Zeitplan. **Jetzt sichern** startet sofort eine zusätzliche Vollsicherung.

### Sicherungen und Wiederherstellen

Der Reiter **Sicherungen** listet alle Stände mit Zeitpunkt, Art, Umfang und Kennung, je **Quelle** (Hauptziel auf
diesem Server oder ein Backup-Ziel).

![Sicherungen](bilder/sicherung-staende.png "Alle Sicherungsstände mit Umfang und Kennung")

- Das Dokumentsymbol holt eine **einzelne Datei** (Foto, Dokument) aus dieser Sicherung zurück, ohne den Rest zu
  verändern.
- **Wiederherstellen** setzt das **ganze System** auf diesen Stand zurück: Datenbank, Fotos, Dokumente, Videos und
  Einstellungen. Zur Sicherheit tippen Sie `WIEDERHERSTELLEN` ein.

![System wiederherstellen](bilder/sicherung-wiederherstellen.png "Sicherheitsabfrage vor der vollständigen Wiederherstellung")

> **Achtung:** Änderungen nach dem gewählten Stand gehen verloren; die bisherige Datenbank bleibt als Reserve auf dem
> Server. Während der Wiederherstellung ist EstrichONE für alle gesperrt (Wartungsmodus). Die Apps behalten ungesendete
> Eingaben und gleichen danach neu ab. Alle müssen sich neu anmelden.

### Zeitplan und Meldungen

![Zeitplan und Meldungen](bilder/sicherung-zeitplan.png "Zeitplan, Aufbewahrung und Meldungen der Sicherung")

- **Tägliche Vollsicherung um** (Standard 22:30 Uhr) und **Zusätzlich inkrementell** (aus, stündlich, alle 2/4/6/12
  Stunden).
- **Wöchentliche Probe-Wiederherstellung** in eine temporäre Datenbank.
- **Aufbewahrung** des lokalen Hauptziels: tägliche, wöchentliche, monatliche und jährliche Stände. Gekoppelte
  Backup-Ziele sind „nur anhängen“ und behalten alles.
- **Pushnachrichten an Administratoren**: Fehler, Ausfall des Backup- oder Archivservers und „wieder in Ordnung“ werden
  gemeldet; auf Wunsch **auch erfolgreiche Sicherungen**.

### Notfallblatt {#notfallblatt}

Der Reiter **Notfall** erklärt die Neuinstallation nach einem Totalausfall und bietet das **Notfallblatt (PDF)** an. Das
Notfallblatt ist ein Formular im ERP-Stil: Kopf mit Server und Erstellungsdatum, darunter der Wiederherstellungsschlüssel,
die Sicherungsziele und die Schritte der Wiederherstellung.

![Notfall](bilder/sicherung-notfall.png "Reiter Notfall mit Notfallblatt und Befehl für die Neuinstallation")

> **Wichtig:** Drucken Sie das Notfallblatt **jetzt** aus und bewahren Sie es getrennt vom Server auf (Tresor). Es
> enthält den **Wiederherstellungsschlüssel**, ohne ihn sind die Sicherungen wertlos.

Server komplett ausgefallen? 1. Neuen Linux-Server mit Docker bereitstellen und die Domain auf ihn zeigen lassen.
2. Den Befehl aus dem Reiter Notfall ausführen (**Befehl kopieren**). 3. Quelle (Ordner oder Zugang vom Notfallblatt)
und Wiederherstellungsschlüssel eingeben, der Installer holt die letzte Sicherung, stellt alles her und startet
EstrichONE.

## Backup-Ziele {#backup-ziele}

**Verwaltung** → **Backup-Ziele** richtet eine zusätzliche Sicherung auf einem **anderen Rechner** ein (NAS, alter PC,
Raspberry Pi). Die Ziele arbeiten „nur anhängen“: Löschen ist dort unmöglich, Schutz vor Brand, Diebstahl und
Verschlüsselungstrojanern.

![Backup-Ziele](bilder/backup-ziele.png "Backup-Ziele: koppeln, Ziele, die ziehen, und Aktualisierung der Zusatzserver")

1. Auf dem Zielrechner (Linux mit Docker) einmal ausführen:
   `sudo docker run --rm -v /var/run/docker.sock:/var/run/docker.sock ghcr.io/florians25/estrichone-installer:latest backup-ziel`.
   Er zeigt Adresse und Kopplungscode.
2. In EstrichONE **Backup-Ziel koppeln** wählen und Adresse und Code eingeben.
3. **Notfallzugang** herunterladen und zusammen mit dem Backup-Passwort getrennt vom Server aufbewahren, nur damit lässt
   sich nach einem Totalverlust vom Backup-Ziel wiederherstellen.

**Backup-Ziele, die ziehen** sind für Ziele ohne feste Adresse (zuhause hinter dem Router), wenn dieser Server öffentlich
erreichbar ist (z. B. im Rechenzentrum): Das Ziel verbindet sich selbst und holt die verschlüsselten Sicherungen, keine
Portfreigabe nötig (**Ziel, das zieht, hinzufügen**).

### Kombiserver: Backup-Ziel und Archiv auf einem Rechner {#kombiserver}

Wer nur einen weiteren Rechner hat, richtet dort **Backup-Ziel und Archivserver zusammen** ein, mit einem Befehl und
einem Kopplungscode. Beide Dienste laufen getrennt (eigene Container, eigene Daten), teilen sich aber den Rechner.

1. Auf dem Kombiserver (Linux mit Docker) einmal ausführen:
   `sudo docker run --rm -v /var/run/docker.sock:/var/run/docker.sock -v /opt/estrichone-kombi:/opt/estrichone-kombi ghcr.io/florians25/estrichone-installer:latest backup-archiv`.
   Er zeigt Adresse, Ports (Backup-Ziel 8444, Archiv 8443), **einen** Kopplungscode und beide Fingerabdrücke.
2. In EstrichONE unter **Backup-Ziele** **Kombiserver koppeln** wählen, Adresse und Code eingeben. EstrichONE koppelt
   beide Dienste; bereits gekoppelte (z. B. ein vorhandenes Backup-Ziel, das um das Archiv erweitert wurde) werden
   übersprungen.
3. Fingerabdrücke vergleichen und den **Notfallzugang** des Backup-Ziels aufbewahren.

Steht der Kombiserver zuhause hinter dem Router und dieser Server im Rechenzentrum, wählen Sie **Kombiserver, der zieht**:
EstrichONE zeigt den Befehl mit Code; das Backup-Ziel holt die Sicherungen selbst, das Archiv koppeln Sie im zweiten
Schritt über eine weitergeleitete Adresse (Port 8443) oder eine Tunnel-Adresse, mit demselben Code.

Wichtig: Backup und Archiv auf demselben Rechner spart einen Rechner, ist aber **kein zweiter Standort für das Archiv**. Stellen Sie
den Kombiserver räumlich getrennt vom EstrichONE-Server auf (anderes Gebäude, zuhause, Rechenzentrum). Status-Banner
(rot Backup, gelb Archiv) und Aktualisierung gelten für beide Dienste getrennt.

### Zusatzserver aktualisieren {#zusatzserver}

Backup-Ziele und Archivserver sind **Zusatzserver** mit eigener Version. Unter **Aktualisierung der Zusatzserver** (auf
den Seiten Backup-Ziele und Archiv) sehen Sie je Zusatzserver die installierte und die verfügbare Version.

- **Aktualisieren** bzw. **Alle aktualisieren** bringt die Zusatzserver per Fernaktualisierung auf die Version dieses
  Servers. Die Daten bleiben erhalten; bei Problemen springt der Rechner automatisch auf die bisherige Version zurück.
- **Automatisch mitaktualisieren**: nach Updates dieses Servers werden die Zusatzserver automatisch nachgezogen.
- Zusatzserver ohne Updater aktualisieren Sie einmal am Rechner mit dem aktuellen Installer (**Befehl für den
  Rechner**), danach geht es per Knopfdruck.

## Archiv (revisionssicher) {#archiv}

**Verwaltung** → **Archiv** bewahrt Dokumente revisionssicher nach GoBD auf: unveränderbar, mit Prüfsummen, Hash-Kette und
Löschsperre bis zum Fristende, auf einem eigenen **Archivserver**.

![Archiv](bilder/archiv.png "Archiv: gekoppelter Archivserver, Bestand, Einstellungen und Zusatzserver")

1. Auf dem Archivrechner einmal ausführen:
   `sudo docker run --rm -v /var/run/docker.sock:/var/run/docker.sock ghcr.io/florians25/estrichone-installer:latest archiv`.
2. **Archivserver koppeln** wählen und Adresse und Kopplungscode eingeben.

Danach zeigt die Seite Verbindung, Fingerabdruck, Bestand (Dokumente, Speicher, Journal), letzte Prüfung und
Warteschlange. **Archiv prüfen** kontrolliert die Unversehrtheit, **Export für Betriebsprüfer** erstellt einen Export für
die Außenprüfung.

Unter **Aufbewahrung je Dokumentart** legen Sie fest, ob und wann archiviert wird (**Sofort nach dem Hochladen**,
**Nach der Freigabe**, **Wenn die Bauakte abgeschlossen ist** oder **Nur manuell**) und wie lange die Frist läuft. Die
Vorschläge folgen § 147 AO und § 257 HGB (6 bzw. 10 Jahre ab Jahresende), maßgeblich ist Ihre steuerliche Beratung.
**Regeln speichern** übernimmt sie. Unter **Archivierte Dokumente (Nachweis)** sehen Sie jedes Dokument mit Stand
(wartend, Fehler, archiviert).

In den **Einstellungen** schalten Sie **Automatisch archivieren** ein, legen fest, nach wie vielen Monaten
abgeschlossene Bauakten komplett ausgelagert werden (**Akten auslagern nach**, 0 = nur manuell), und wer bei Fehlern
benachrichtigt wird.

### Aktenarchiv

**Verwaltung** → **Aktenarchiv** zeigt komplett ausgelagerte Bauakten. Sie liegen dauerhaft auf dem Archivserver; beim
**Abrufen** stehen sie 5 Tage im System zur Ansicht bereit. Änderungen sind erst nach **Entsperren** mit Passwort
möglich, danach archivieren Sie sie mit **Jetzt neu archivieren** wieder. **Bauakte archivieren …** lagert eine Akte von
Hand aus.

#### Dateien ausgelagerter Akten ansehen

Auch ohne **Abrufen** bleiben Fotos, Videos und Dokumente einer ausgelagerten Akte in Web und Apps sichtbar:

- Die **Vorschaubilder** bleiben im Produktivsystem. Galerie, Fotoraster und Listen zeigen sie wie gewohnt.
- Archivierte Dateien tragen ein kleines Archiv-Symbol mit dem Hinweis **Im Archiv**.
- Beim **Öffnen**, Herunterladen, Teilen oder im ZIP-Download holt EstrichONE das Original auf Anforderung vom
  Archivserver. Das dauert etwas länger, in der Vorschau steht dabei „Wird aus dem Archiv geladen …“. Videos lassen sich
  wie gewohnt abspielen und vorspulen.
- Jedes Original wird gegen seine Prüfsumme geprüft. Bereits abgerufene Originale hält der Server eine Zeit lang im
  Zwischenspeicher bereit (Standard 2 GB, Einstellung `EstrichOne:Archive:CacheLimitMb`, Ordner
  `.offload-cache/archive`, nicht Teil der Sicherung).
- Ist der Archivserver nicht erreichbar, erscheint „Die Datei liegt im Archiv. Der Archivserver ist gerade nicht
  erreichbar. Es gehen keine Daten verloren. Bitte versuchen Sie es später erneut.“ Die Vorschaubilder bleiben trotzdem
  sichtbar.
- Ändern lässt sich die Akte weiterhin erst nach **Abrufen** und **Entsperren**.

## Überwachung

**Verwaltung** → **Überwachung** zeigt den Zustand aller Systeme: Produktivsystem (Platte, Datenbank, Sicherung,
Archiv-Warteschlange), Archivserver und Backup-Ziele. Warnschwellen: Platte ab 85 % (kritisch ab 95 % oder wenn sie in
weniger als 14 Tagen voll wäre), Sicherung älter als 36 Stunden, Archivserver bzw. Backup-Ziel länger als die eingestellte
Frist (Standard 3 Minuten) nicht erreichbar. Davor steht dort nur „kurzzeitig nicht erreichbar. Wird weiter geprüft …“.

![Überwachung](bilder/ueberwachung.png "Überwachung von Produktivsystem, Archivserver und Backup-Ziel")

Ist alles in Ordnung, steht oben „Alle Systeme in Ordnung“. Warnungen erscheinen zusätzlich in der Card **Sicherung**
der Startseite und als Pushnachricht an die Administratoren.

## Hinweise und Wartung {#wartung}

**Verwaltung** → **Hinweise & Wartung** verwaltet Ankündigungen und den Wartungsmodus dieser Instanz.

![Hinweise und Wartung](bilder/hinweise-wartung.png "Wartungsmodus und Ankündigungen")

- **Neue Ankündigung**: Titel, Text, Art, Zeitraum und Zielgruppe. Ankündigungen erscheinen als Banner im Web, als
  Hinweis in den Apps und optional per E-Mail.
- **Wartung planen …**: Nachricht an die Benutzer, Beginn und Ende. Die geplante Wartung wird vorab angekündigt (Banner)
  und sperrt zum Beginn die Anmeldung. Mit **Administratoren dürfen während der Wartung weiterarbeiten** bleiben Sie
  selbst handlungsfähig.
- **Apps auf iPhone, iPad und Android während der Wartung sperren**: Eingeschaltet (Standard) zeigen die Apps bis zum Ende
  nur den Bildschirm „Wartungsarbeiten“. Ausgeschaltet arbeiten sie mit den Daten auf dem Gerät weiter und übertragen
  danach. Bei einem **Update** sind die Apps immer gesperrt, unabhängig von dieser Einstellung.
- **Jetzt starten …** beginnt die Wartung sofort.

![Wartung planen](bilder/wartung-planen.png "Dialog Wartung planen")

Während der Wartung sehen Benutzer die Seite „Wartungsarbeiten“. Sie prüft alle 30 Sekunden, ob es weitergeht.
Hinweise des Betreibers (bei gehosteten Instanzen aus der Hosting-Konsole) erscheinen hier zusätzlich zum Lesen. Kunden sehen in Webformularen und im Kundenportal eine eigene Seite mit E-Mail und
Telefon des Betriebs (Kapitel Kunden, „Wartung und Update“).

### Kundenportal sperren {#kundenportal-sperren}

Der Bereich **Kundenportal** auf derselben Seite sperrt nur die Seiten für Kunden. Büro und Apps arbeiten normal weiter.

![Kundenportal sperren](bilder/kundenportal-sperren.png "Bereich Kundenportal mit laufender Sperre")

- **Sperre planen …**: Beginn und Ende wählen. Ohne Ende gilt die Sperre, bis Sie sie aufheben.
- **Jetzt sperren …** beginnt sofort.
- **Gesperrte Bereiche**: Webformulare, Kundenportal, Freigabelinks und Subunternehmerportal einzeln wählbar.
- **Überschrift**: „Wartungsarbeiten“ oder „Vorübergehend geschlossen“, zum Beispiel bei Betriebsurlaub.
- **Nachricht an die Kunden**: eigener Text. Dazu zeigt die Seite das Ende der Sperre, E-Mail und Telefon des Betriebs.
- **Sperre aufheben** öffnet alles sofort wieder.

Webformular und Kundenportal kündigen eine geplante Sperre eine Stunde vorher an. Die Vorschau eines Formulars im Büro
funktioniert auch während der Sperre.

### Eigene Domain für das Kundenportal {#kundenportal-domain}

Webformular, Kundenportal und Freigabelinks können unter einer eigenen Adresse laufen, zum Beispiel
`firma-kd.estrichone.de`. Dort gibt es keine Anmeldung und keinen Zugang zum Programm.

1. Beim Anbieter der Domain einen DNS-Eintrag auf den Server anlegen.
2. Bei Betrieb hinter Nginx Proxy Manager: weiteren Proxy Host mit dieser Domain anlegen, gleiches Ziel und gleicher Port
   wie bei EstrichONE, mit SSL-Zertifikat.
3. Auf dem Server ausführen:

```bash
sudo /opt/estrichone/update.sh --kundenportal firma-kd.estrichone.de
```

Links in E-Mails und der Code für Ihre Website verwenden die neue Adresse danach von selbst. Bereits verschickte Links
bleiben gültig. Mit `--kundenportal aus` läuft wieder alles unter der Hauptadresse. In der Hosting-Konsole richtet sich
die Adresse je Mandant von selbst ein („Kürzel-kd“ und Basis-Domain).

### Störungsseite und Wartungsmodus auf dem Server {#stoerungsseite}

Ist EstrichONE selbst nicht erreichbar (Neustart, Update, Fehler beim Start), sehen Benutzer im Browser die Seite
„EstrichONE ist gerade nicht erreichbar“ statt einer leeren Fehlerseite. Während eines Updates heißt sie „Update wird
eingespielt, bitte einen Moment Geduld“, nach einem fehlgeschlagenen Update „Update konnte nicht abgeschlossen werden“.
Die Seite prüft regelmäßig und öffnet EstrichONE von selbst wieder; technische Einzelheiten zeigt sie nicht, die
stehen im Server-Protokoll (`docker compose logs api`). Die Apps zeigen in diesen Fällen „Server nicht erreichbar“:
Gespeichertes bleibt auf dem Gerät nutzbar und wird später übertragen.

Läuft der Server, meldet aber selbst einen Fehler (z. B. weil die Datenbank ausgefallen ist), erscheint im Browser und in
den Apps die Seite **Technische Störung**. In den Apps geht es mit **Offline weiterarbeiten** weiter. Betrifft der Fehler
nur eine einzelne Funktion, bleibt es bei einer Meldung mit Fehlernummer. Kunden sehen im Kundenportal und in den
Webformularen ebenfalls **Technische Störung**, dazu Telefon und E-Mail Ihres Betriebs.

Für Arbeiten am Server, bei denen EstrichONE ganz gesperrt sein soll (Umzug, Arbeiten an der Datenbank), gibt es den
**Wartungsmodus auf dem Server**:

```bash
sudo /opt/estrichone/update.sh --wartung-an "Umzug auf neue Hardware, bis etwa 14 Uhr"
sudo /opt/estrichone/update.sh --wartung-aus
```

Alle sehen dann die Seite „Wartungsarbeiten“ mit Ihrem Text. Auch die Apps sind gesperrt; sie behalten Eingaben, bis die
Wartung endet.
Installation aus dem Quellcode: Datei `data/backup-status/wartung.json` anlegen bzw. löschen (Einzelheiten in
deploy/README.md, „Störungsseite und Wartungsmodus“).

Fehlerseiten in der Weboberfläche: Eine unbekannte Adresse zeigt „Seite nicht gefunden“ mit dem Weg zur Startseite,
eine Seite ohne passende Rechte „Keine Berechtigung“. Bei Serverfehlern nennt die Meldung eine **Fehlernummer**;
„Details kopieren“ legt Zeitpunkt, Fehlernummer und Seite in die Zwischenablage. Mit dieser Nummer findet die
Administration den Eintrag im Server-Protokoll (`docker compose logs api | grep <Fehlernummer>`).

## Updates und Sicherheitsupdates {#updates}

EstrichONE prüft regelmäßig, ob eine neue Version verfügbar ist. Administratoren (Recht „Backups verwalten“) sehen
dann oben einen Hinweis:

- **Update verfügbar** (blau), eine neue Version derselben Versionslinie. Lässt sich je Version ausblenden.
- **Sicherheitsupdate verfügbar** (rot). Bitte zeitnah einspielen. Der Hinweis lässt sich nur für die laufende Sitzung
  ausblenden.
- **Automatisches Update fehlgeschlagen** (gelb), das Ergebnis der Automatik, mit Verweis auf das Protokoll.

Der Hinweis nennt den Befehl für den Server und verlinkt die **Versionshinweise**. Aktualisiert wird auf dem Server:

`sudo /opt/estrichone/update.sh 0.1.2` (Versionsnummer wie im Hinweis)

`update.sh` sichert vorher, wartet auf gesunde Dienste und prüft die gemeldete Version. Sicherheitsupdates lassen sich
automatisch einspielen:

| Befehl | Wirkung |
|---|---|
| `sudo /opt/estrichone/update.sh --automatik sicherheit` | nur Sicherheitsupdates, nachts 02:00 bis 05:00 Uhr |
| `sudo /opt/estrichone/update.sh --automatik patch 01:00-04:00` | alle Fehlerbehebungen der Versionslinie im gewählten Zeitfenster |
| `sudo /opt/estrichone/update.sh --automatik aus` | Automatik ausschalten |
| `sudo /opt/estrichone/update.sh --pruefen` | nur prüfen |

Neue Versionslinien (z. B. von 0.1 auf 0.2) werden nie automatisch eingespielt. Nach einem Update des Hauptservers
ziehen Sie die Zusatzserver nach (Abschnitt 9.9).

### Ablauf eines Updates für die Benutzer {#update-ablauf}

Ein Update dauert mindestens zweieinhalb Minuten und läuft immer gleich ab, egal ob per `update.sh`, automatisch nachts oder
über die Hosting-Konsole:

1. **Ankündigung (1 Minute):** Alle Angemeldeten sehen oben eine gelbe Leiste „Update auf Version X beginnt in 0:59. Bitte
   speichern Sie Ihre Arbeit.“. Die Apps übertragen offene Änderungen sofort. Neue Anmeldungen sind in dieser Minute gesperrt.
2. **Update (mindestens 1 Minute):** Alle werden abgemeldet, auch Administratoren. Web und Apps zeigen den
   Wartungsbildschirm mit Phase, Zielversion und Fortschritt; er bleibt auch stehen, solange der Server neu startet.
3. **Abschluss (30 Sekunden):** Die neue Version läuft, der Bildschirm zeigt „Freigabe in 0:29“. Danach lädt das Web neu
   und zeigt die Anmeldung mit „EstrichONE wurde auf Version X aktualisiert“; die Apps führen zur Anmeldung. Auf dem
   Gerät erfasste Daten bleiben erhalten und werden nach der Anmeldung übertragen.

Schlägt das Update fehl und läuft die bisherige Version weiter, sehen die Benutzer kurz „Update fehlgeschlagen“ und
werden danach wieder freigegeben. Startet EstrichONE nicht mehr, bleibt der Wartungsbildschirm stehen, bis das Problem
behoben ist; freigeben mit `sudo /opt/estrichone/update.sh --wartung-beenden`. Planen Sie Updates daher außerhalb der
Arbeitszeit oder kündigen Sie sie zusätzlich unter „Hinweise und Wartung“ an.

Mit dem Server-Update steht auch die neue Android-App bereit: Die Apps zeigen den Hinweis „Update verfügbar“ von selbst
(siehe „App-Updates“). Für iPhone und iPad die neue Version über App Store, TestFlight oder MDM verteilen und unter
App-Updates eintragen.

### Installation, Reparatur und Prüfung {#installation}

Ein neuer Server wird mit einem Befehl eingerichtet:

`curl -fsSL https://raw.githubusercontent.com/florians25/EstrichONE/main/install.sh | sudo bash`

Das Skript prüft zuerst den Server (Arbeitsspeicher, Speicherplatz, Docker, Ports, DNS-Eintrag, Firewall) und nennt zu
jedem Befund die Abhilfe. Beim DNS-Eintrag vergleicht es auch mit der öffentlichen Adresse des Servers: Steht der Server
hinter einem Router (NAT), ist ein Eintrag auf die Adresse des Routers richtig. Es erinnert dann nur daran, die Ports
80 und 443 am Router auf den Server weiterzuleiten. Fehlt Docker, installiert es Docker nach Rückfrage (Debian und
Ubuntu). Läuft auf dem Server bereits Caddy, trägt es EstrichONE dort auf Wunsch als eigene Website ein; vorhandene
Websites bleiben unverändert (Sicherungskopie `/etc/caddy/Caddyfile.vor-estrichone`). Danach fragt es nur die Adresse und den
Firmennamen ab, wählt die Betriebsart selbst (eigenes Zertifikat über Let's Encrypt oder hinter einem vorhandenen
Proxy) und zeigt am Ende Adresse, Backup-Passwort und Einrichtungscode (Kapitel 2, „Ersteinrichtung“).

| Befehl (an `… \| sudo bash -s --` angehängt) | Wirkung |
|---|---|
| (nichts) | installieren; erneut ausgeführt: reparieren, ohne Rückfragen, Daten bleiben |
| `pruefen` | nur prüfen, nichts verändern, z. B. vor einem Umzug oder bei Störungen |
| `aktualisieren` | wie `update.sh`: sichern, aktualisieren, Dienste prüfen |
| `wiederherstellen` | neuer Server aus einer Sicherung (Notfallblatt bereithalten) |
| `archiv`, `backup-ziel`, `kombi` | Zusatzserver einrichten (siehe „Backup-Ziele“ und „Archiv“) |

Das Backup-Passwort aus der Abschlussausgabe gehört außerhalb des Servers in den Passwortmanager.

## Protokoll

**Verwaltung** → **Protokoll** zeigt nachvollziehbar, wer wann was getan hat: Zeitpunkt, Ereignis mit Details, Bereich,
Person, Objekt und IP-Adresse. Einträge lassen sich nicht ändern oder löschen. Filtern Sie nach Bereich, Person und
Zeitraum; **Bauakte öffnen** springt zum betroffenen Objekt, **Weitere laden** holt ältere Einträge. Ereignisse, Details
und Werte stehen auf Deutsch, Personen mit Namen statt interner Kennung.

![Protokoll](bilder/protokoll.png "Das Protokoll mit Ereignissen, Personen und IP-Adressen")
