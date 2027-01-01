# Bauakten

Die **Bauakte** ist das Herzstück von EstrichONE. Sie bündelt alles zu einem Bauvorhaben: Kunde und Beteiligte,
Dokumente, Fotos und Videos, Bautagebuch, Erstbegehung, Abnahme, Räume, Aufgaben, Material, Einsätze und den gesamten
Verlauf. Büro, Bauleitung und Kolonnen arbeiten an derselben Akte, im Web wie in den Apps.

## Der Lebenslauf einer Bauakte

Jede Bauakte hat einen **Status** (Phase). Er zeigt, wo der Auftrag steht, steuert, wo die Akte erscheint, und wechselt
an vielen Stellen automatisch. Die Status sind in vier Gruppen geordnet:

| Gruppe | Status | Bedeutung |
|---|---|---|
| Vor dem Auftrag | **Anfrage** | Ein Interessent hat angefragt, ein Angebot gibt es noch nicht. |
| | **Angebot erstellt** | Das Angebot ist beim Kunden. Wir warten auf die Antwort. |
| | **Beauftragt** | Der Kunde hat beauftragt (Angebot angenommen oder Auftragsbestätigung). Noch kein Einsatz geplant. |
| Ausführung | **Geplant** | Mindestens ein Einsatz ist eingeplant. |
| | **In Ausführung** | Die Kolonne arbeitet auf der Baustelle. |
| Abschluss | **Abgenommen** | Das Abnahmeprotokoll ist unterschrieben. |
| | **Abgerechnet** | Die Schlussrechnung ist gestellt. Wir warten auf die Zahlung. |
| | **Zur Abschlussprüfung** | Alle Rechnungen sind bezahlt. Bitte prüfen und abschließen. |
| | **Abgeschlossen** | Die Bauakte ist erledigt. Abschließen ist immer Ihre Entscheidung. |
| Sonderstatus | **Angebot abgelehnt** | Der Kunde hat abgelehnt. Die Bauakte zählt zu den Altakten. |
| | **Pausiert** | Vorübergehend angehalten, z. B. weil die Baustelle nicht frei ist. |
| | **Storniert** | Der Auftrag ist entfallen (mit Grund). Mit **Storno aufheben** lässt er sich wiederherstellen. |

Die Status **Trocknung** und **Belegreif** gibt es nur, wenn in **Einstellungen** → **Module** das Modul **Trocknung und
Belegreife** eingeschaltet ist (ab Werk aus). Ist es ausgeschaltet, erscheinen sie weder im Statusfluss noch in der
Statusauswahl, in den Reitern der Liste oder in den Apps; auf **In Ausführung** folgt direkt **Abgenommen**. CM-Messungen
und der Stand der Räume (eingebracht, belegreif) werden weiter erfasst und angezeigt, ändern den Status aber nicht.
Bauakten, die noch in einem dieser Status standen, stellt EstrichONE auf **In Ausführung**; im Verlauf steht dazu
„Automatisch: Status „Trocknung“ und „Belegreif“ vorerst deaktiviert“.

Abgeschlossene, stornierte und abgelehnte Bauakten heißen **Altakten**. Sie bleiben vollständig erhalten und sind über die
Suche und **Auftragsbearbeitung** → **Altakten** jederzeit erreichbar.

### Automatische Statuswechsel {#automatische-statuswechsel}

EstrichONE schaltet den Status weiter, sobald ein Ereignis eindeutig ist. Jede Regel schaltet nur vorwärts und greift je
Bauakte nur einmal: Haben Sie eine Bauakte von Hand weitergeschaltet oder zurückgesetzt, ändert die Automatik daran nichts
mehr zurück. Im Verlauf steht jeder Wechsel als **Automatisch:** mit Grund; bei wichtigen Wechseln erhält die zuständige
Person eine Benachrichtigung.

| Ereignis | Neuer Status |
|---|---|
| Angebot an Lexware Office gesendet oder aus Lexware Office zugeordnet | Angebot erstellt |
| Angebot in Lexware Office angenommen, Auftragsbestätigung erstellt oder zugeordnet | Beauftragt |
| Alle Angebote abgelehnt, keines offen oder angenommen | Angebot abgelehnt |
| Erster Einsatz eingeplant | Geplant |
| Erster Einsatztag erreicht oder Bautagebuch geschrieben | In Ausführung |
| Abnahmeprotokoll unterschrieben | Abgenommen |
| Schlussrechnung erstellt oder Rechnung aus Lexware Office zugeordnet | Abgerechnet |
| Alle Rechnungen bezahlt | Zur Abschlussprüfung |

Regeln zu Angeboten, Auftragsbestätigungen und Rechnungen wirken nur mit Lexware Office. Welche Regeln gelten, legt die
Administration unter **Verwaltung** → **Systemeinstellungen** → **Status und Statuswechsel** fest; dort lassen sich
auch einzelne Status abschalten ([Kapitel
9](09-administration.md)).

## Neue Bauakte anlegen {#bauakte-anlegen}

Eine Bauakte entsteht immer mit **Kunde**, ohne Kunde keine Bauakte. Der Assistent führt in sieben Schritten durch die
Anlage (Kunde, Baustelle, Objekt und Estrich, Baustellenbedingungen, Termine, Beteiligte, Abschluss) und verhindert
doppelte Kunden. Rechts zeigt eine **Zusammenfassung** laufend, was bisher erfasst ist. Jeder Schritt prüft seine
Pflichtfelder selbst; erst wenn sie ausgefüllt sind, geht es mit **Weiter** zum nächsten Schritt. Alle Freitexte
stehen gesammelt im letzten Schritt, damit Sie die Eckdaten zügig der Reihe nach erfassen.

1. Klicken Sie oben auf **Neue Bauakte** (oder in der Bauaktenliste auf **Neue Bauakte** bzw. **Neue Anfrage**).
2. **Kunde:** Geben Sie den Namen ein. Schon beim Tippen schlägt EstrichONE vorhandene Kunden vor; ein Klick übernimmt
   den Kunden mit allen Angaben. Für einen neuen Kunden wählen Sie **Person** oder **Firma** und ergänzen Anschrift,
   Telefon und E-Mail. Ist Lexware Office verbunden und haben Sie die Rechte **Kunden aus Lexware übernehmen**
   und **Kontakte bearbeiten**, übernimmt **Aus Lexware Office übernehmen …** einen Kontakt direkt aus Lexware Office (mit
   Dublettenprüfung; schon verknüpfte Kontakte werden einfach verwendet). Ohne Verbindung oder Recht ist die
   Schaltfläche ausgeblendet.
3. Klicken Sie auf **Weiter**. Der Server prüft jetzt auf **Dubletten**, nach Name, Telefon, E-Mail und Anschrift.

![Assistent Schritt Kunde](bilder/bauakte-neu-kunde.png "Neue Bauakte, Schritt 1: Kunde mit Anschrift und Telefon")

Findet EstrichONE ähnliche Kunden, erscheint der Hinweis „Es gibt bereits ähnliche Kunden“ mit der Liste
**Mögliche Dubletten**. Wählen Sie den vorhandenen Kunden und **Diesen Kunden verwenden**, oder setzen Sie bewusst das
Häkchen **Trotzdem als neuen Kunden anlegen**.

![Dublettenprüfung](bilder/bauakte-neu-dublette.png "Dublettenprüfung: Telefonnummer und Anschrift passen zu „Familie Oberländer“")

4. **Baustelle:** Zuerst die Adresse: **Wie Kundenanschrift** übernimmt die Anschrift des Kunden, **Abweichende Adresse**
   erfasst eine eigene. Das **Bauvorhaben** füllt sich selbst aus Nachname (bzw. Firma) und Ort, z. B. „Müller, Landshut“,
   und folgt der Adresse, bis Sie es ändern. Unter **Anlegen als** wählen Sie **Bauakte (Auftrag)** oder **Anfrage**. Eine **Vorlage**
   legt Ordner, Räume und Kennwerte gleich mit an.
   Unter **Zuständig** wählen Sie die Bauleitung im Betrieb.
5. **Objekt und Estrich:** Projektart (Neubau, Sanierung, Anbau und weitere), Objektart, Geschosse, Fläche, Estrichart, Ausgleich Bodenplatte, Dicke, Fußbodenheizung und die eigenen Felder
   Ihres Formulars. **Ausgleich Bodenplatte** gilt zusätzlich zur Estrichart, z. B. Zementestrich auf einem Ausgleich aus
   EPS-Estrich (WLG 075 oder WLG 038) oder auf einem zementären Ausgleich. Steht **Fußbodenheizung** auf **Ja**, erscheint direkt darunter **Art der Fußbodenheizung**
   (z. B. Warmwasser-Fußbodenheizung, Elektrische Fußbodenheizung, Trockensystem, Kapillarrohrsystem). Wechselt die
   Antwort später auf **Nein**, bleibt die gewählte Art gespeichert, wird aber weder angezeigt noch gedruckt.
6. **Baustellenbedingungen:** **Zugang zum Gebäude** (z. B. Schlüssel beim Nachbarn), **Mischplatz** mit
   Beschreibung und einem oder mehreren Fotos, **Anlieferung mit Sattelzug möglich** (Ja oder Nein) mit **Hinweisen
   zur Anlieferung**, **Wasser vor Ort** und **Strom vor Ort** (bei **Ja** erscheint jeweils ein Feld, wo sich der
   Anschluss befindet) sowie **Restsand** (Container, BigPack oder Bleibt vor Ort). Ja/Nein-Fragen haben hier drei
   Möglichkeiten: **Keine Angabe**, **Ja** und **Nein**. Die Fotos zum Mischplatz speichert EstrichONE nach dem Anlegen
   in der Bauakte.
7. **Termine:** **Wunschtermin** des Kunden, **Priorität** und das Vorgehen zur **Erstbegehung**: später planen, gleich
   einen **Termin** in den Kalender eintragen, direkt im Anschluss durchführen oder als **nicht erforderlich**
   vermerken (mit Begründung). Den Ausführungszeitraum erfassen Sie bei der Anlage nicht mehr: er ergibt sich aus der
   Einsatzplanung. Bei vorhandenen Bauakten bleiben eingetragene Werte für **Ausführung von** und **Ausführung bis**
   erhalten und lassen sich in den Basisdaten weiter bearbeiten.
8. **Beteiligte (optional):** Ansprechpartner vor Ort (oder **Kunde ist Ansprechpartner vor Ort**), Bauleitung des
   Auftraggebers sowie Architekt oder Planer. Sie erscheinen später unter **Kontakte** der Bauakte.
9. **Abschluss:** alle Freitexte, also **Beschreibung**, **Hinweise und Zugang**, die interne **Notiz** und eigene
   mehrzeilige Felder. Kontrollieren Sie die Zusammenfassung und klicken Sie auf **Anlegen**. Ist ein früherer Schritt
   noch unvollständig, springt der Assistent dorthin.

![Assistent Schritt Baustelle](bilder/bauakte-neu-bauvorhaben.png "Schritt 2: Baustelle, Art der Anlage, Vorlage und Anschrift")

> **Hinweis:** Sind Sie gerade beim Kunden vor Ort? Wählen Sie unter **Termine** → **Erstbegehung** die Option
> **Direkt im Anschluss durchführen**. Dann öffnet sich nach dem Anlegen sofort das Erstbegehungsprotokoll. Den Schritt
> **Erstbegehung** gibt es nur, wenn das Modul „Erstbegehung“ eingeschaltet ist (ab Werk aus, siehe Abschnitt 9).

### Anlageprotokoll

Kurz nach dem Anlegen legt EstrichONE automatisch ein **Anlageprotokoll** als PDF in der Bauakte ab, unter
**Dokumente** → **Protokolle** → **Anlage** (Dateiname „Anlageprotokoll *Nummer* *Datum*.pdf“). Das gilt für Bauakten
aus dem Web, aus den Apps und für unterwegs ohne Verbindung angelegte Bauakten (nach der Übertragung). Das Protokoll hält
fest, was bei der Anlage erfasst wurde, im ERP-Formularstil wie das Bauakte-PDF (Belegkopf mit Logo, Kästen mit grauer
Titelleiste, Fußzeile mit Ihren Firmendaten). Die Reihenfolge entspricht dem Bauakte-PDF, die Kennwerte stehen direkt unter
dem Steckbrief, die Fotos zum Mischplatz bilden den Schluss:

- Aktennummer, Bauvorhaben, Kunde, Baustellenadresse und **Angelegt als** (z. B. Anfrage oder Beauftragt),
- die **Wichtigsten Angaben** und die übrigen Basisdaten, Bemerkungen und Beteiligte,
- die **Baustellenbedingungen** mit den **Fotos zum Mischplatz**,
- wer die Bauakte wann angelegt hat.

EstrichONE wartet nach dem Anlegen einen Moment, damit die Fotos zum Mischplatz schon enthalten sind. Kommen Fotos aus
der Anlage erst später an (zum Beispiel, weil die Bauakte ohne Verbindung angelegt wurde), entsteht eine neue Fassung
des Anlageprotokolls mit den Fotos; die frühere Fassung bleibt in der Versionsliste der Datei. Fotos, die Sie erst später
zum Mischplatz hinzufügen, ändern das Anlageprotokoll nicht. Ausschalten lässt sich das Anlageprotokoll unter
**Systemeinstellungen** → **Bauakten** → **Anlageprotokoll nach dem Anlegen erzeugen** (Abschnitt 9).

Die **Aktennummer** (z. B. 2026-001) vergibt EstrichONE automatisch nach dem eingestellten Nummernkreis; von Hand
lässt sie sich weder eingeben noch ändern.

## Bauaktenliste

**Auftragsbearbeitung** → **Bauakten** zeigt alle laufenden Bauakten. Die Reiter filtern nach Status: **Laufend** (alle
offenen Bauakten), je ein Reiter für jeden Status von **Anfrage** bis **Pausiert** und **Altakten**. Darüber suchen Sie nach Nummer,
Bauvorhaben und Adresse und filtern nach **Zuständig** und **Kunde**. **Anzeigen** schaltet zwischen **Alle Bauakten**
und **Meine Baustellen** (zuständig oder als Beteiligter eingetragen) um. **Filter zurücksetzen** hebt alle Filter auf.

Alle, die Bauakten sehen dürfen, sehen **alle** Bauakten des Betriebs. Bearbeiten darf man eine Bauakte aber nur, wenn
man ihr **zugeteilt** ist: als zuständige Person, als eingetragener Beteiligter oder über einen Einsatz bzw. die
eigene Kolonne. Das Personen-Symbol hinter dem Bauvorhaben zeigt „zugeteilt“, das Augen-Symbol „nur ansehen“. Wer das
Recht „Alle Bauakten bearbeiten“ hat (Standard: Administrator, Büro und Bauleitung), darf jede Bauakte ändern.

![Bauaktenliste](bilder/bauakten-liste.png "Die Bauaktenliste mit Statusreitern, Suche und Filtern")

Weitere Möglichkeiten in der Kopfzeile der Liste:

- **Karte**: zeigt die Bauakten mit bekanntem Standort auf der Baustellenkarte.
- **Exportieren**: lädt die geladenen Bauakten als CSV-Datei für Excel herunter.
- **Neue Anfrage** / **Neue Bauakte**, startet den Assistenten.

Ein Klick auf eine Zeile öffnet die Bauakte rechts daneben. Über die Symbole oben rechts in der Akte schalten Sie auf
Vollbild oder schließen die Akte wieder. Passt die geöffnete Bauakte nicht zur gewählten Auswahl, etwa eine abgeschlossene
Akte unter **Laufend**, nennt ein Hinweis über der Liste den Grund; **Altakten anzeigen** stellt die Liste passend um.

## Die Bauakte im Überblick

![Bauakte, Übersicht](bilder/bauakte-uebersicht.png "Kopf der Bauakte mit Statusfluss und Angaben, darunter die Übersicht")

Der **Kopf** der Bauakte ist bewusst ruhig gehalten und hat zwei Ebenen:

1. **Statusfluss**: der übliche Ablauf von der Anfrage bis zum Abschluss, erledigte Schritte gedämpft, der aktuelle
   Status hervorgehoben. Er dient nur der Anzeige; im schmalen Fenster steht der aktuelle Schritt darunter
   (z. B. „Schritt 5 von 9 In Ausführung“). Geändert wird der Status über die Schaltfläche **Status**.
2. **Angaben** in gleich breiten Spalten, so viele wie das Fenster Platz bietet: Kunde, Baustelle (mit Karte),
   **Ansprechpartner** vor Ort mit Telefonnummer, Zuständig, nächster Einsatz, Wunschtermin,
   **Aufgaben und Mängel** (z. B. „2 offen, 1 Mangel“; ein Klick öffnet den Reiter **Aufgaben & Mängel**) und Fläche.
   Nur wenn es zutrifft, kommen hinzu: **Priorität** (bei hoher oder dringender Priorität), **Erstbegehung** „Offen“,
   **Belegreife** (letzte CM-Messung), ausstehende **Freigaben** und **Hinweise** (z. B. Storno mit Grund, fehlende
   Adresse, Lieferungen; ein Klick zeigt alle). Leere Angaben entfallen, große Kennzahlen gibt es im Kopf nicht.

Direkt unter dem Titel steht in einer Zeile, **wer die Bauakte wann angelegt** hat, z. B. „Angelegt am 18.12.2026 um
09:41 von Anna Admin“, daneben mit etwas Abstand „Zuletzt geändert am … von …“. Jede Angabe bleibt einzeilig: Ist das
Fenster zu schmal, rückt die zweite Angabe in die nächste Zeile, und was nicht passt, wird mit „…“ gekürzt. Fährt man mit
der Maus darüber, erscheint der volle Text mit der relativen Angabe (z. B. „vor 2 Tagen“). Bei älteren Bauakten ohne
bekannten Ersteller steht nur das Datum. Als letzte Änderung zählen Änderungen an den Angaben der Bauakte durch einen
Benutzer (im Büro oder in der App); automatische Abläufe wie die Standortermittlung ändern den genannten Bearbeiter nicht.
Diese Angaben stehen nur im Kopf, nicht noch einmal in der Übersicht.

Die Kennwerte des Bauvorhabens wie Projektart, Objektart, Estrichart, Nenndicke und Fußbodenheizung stehen nicht im Kopf, sondern in
der Übersicht unter **Wichtigste Angaben** und **Alle Basisdaten**. Welche Felder dort oben stehen, legt die Administration
unter **Verwaltung** → **Stammdaten** fest.

Fehlt die Erstbegehung, steht unter **Erstbegehung** der Hinweis **Offen**. Ein Klick darauf öffnet ein Menü mit
**Erstbegehung erfassen …**, **Nicht erforderlich …** (mit optionaler Begründung, jederzeit rückgängig) und **Zum Reiter
Erstbegehung**.

Die Schaltflächen im Kopf (bei üblicher Fensterbreite ab 1280 Pixel alle sichtbar, ohne Überlaufmenü):

- **Status**: öffnet die Statusauswahl mit allen Status in Gruppen, jeweils mit kurzer Erklärung. Auch einen Auftrag
  übernehmen (**Beauftragt**), **Pausiert** und **Abgeschlossen** wählen Sie hier. Abschließen und Stornieren führen über
  ihre eigenen Dialoge. Ist ein Archivserver eingerichtet, bietet der Abschlussdialog zusätzlich **Abschließen & Archivieren** an: Die Bauakte wird abgeschlossen
  und alle ihre Dokumente werden sofort revisionssicher archiviert (Fortschritt im Dialog, Nachweis unter
  **Aktionen** → **Archivnachweis**). Ist der Archivserver gerade nicht erreichbar, ist die Schaltfläche ausgegraut,
  dann nur abschließen und später archivieren.
- **Mich als Beteiligten eintragen**: trägt Sie als Beteiligten (Mitarbeiter) der Bauakte ein; danach dürfen Sie sie
  bearbeiten. Das Eintragen steht im Verlauf, die zuständige Person und die Disposition erhalten eine Benachrichtigung.
  Unter **Aktionen** → **Als Beteiligter austragen** tragen Sie sich wieder aus (die zuständige Person kann sich nicht
  austragen; sie übergibt zuerst die Zuständigkeit).
- **Per E-Mail senden** (Brief-Symbol): öffnet das Mailfenster mit den Beteiligten der Bauakte als Empfänger.
- **Baustellen-Chat** (Sprechblasen-Symbol, der Name steht im Tooltip): öffnet bzw. legt den Gruppenchat mit allen
  Beteiligten der Baustelle an (Abschnitt 8.2). Chattet Ihr Betrieb in Microsoft Teams, öffnet dasselbe Symbol den
  Teamchat in Teams bzw. legt ihn an.
- **Bearbeiten**: Bezeichnung, Baustelle, Termine, Bemerkungen; im großen Fenster (Basisdaten links, Baustelle rechts).
- **Material erfassen**: öffnet das Fenster zum Erfassen von Material (Kapitel 7).
- **Aktionen**: Ausdrucke und weitere Funktionen, nach Themen gegliedert, siehe Tabelle unten. Ist Microsoft Teams eingerichtet (Abschnitt 9
  „Microsoft Teams“), steht hier das Untermenü **Teamchat**:
  - **In Teams öffnen**: öffnet den verknüpften Chat bzw. Kanal in Teams.
  - **Teams-Chat anlegen …**: Name (vorbelegt mit Bauaktennummer und Bauvorhaben) und **Teilnehmer**: Das
    **Bauakten-Team** (Zuständige und Mitarbeiter) ist vorausgewählt, dazu lassen sich **Kolonnen**, **Gruppen** und
    einzelne **Personen** auswählen. Sie selbst sind immer dabei. Ein Hinweis erscheint nur, wenn ausgewählte Personen kein
    Microsoft-Konto haben. Ändern sich später Bauakten-Team oder Kolonne, passt EstrichONE die Mitglieder im Chat
    automatisch an. Ohne App-Registrierung öffnet sich der Chat direkt in Teams und wird nicht in der Bauakte gespeichert.
  - **Per Link verknüpfen …**: einen vorhandenen Chat oder Kanal aus Teams verknüpfen (in Teams **…** → **Link
    kopieren** bzw. **Link zum Kanal abrufen**).
  - **Teams-Chat löschen …** (Recht `teams.delete`), löscht den Chat in Teams nach Eintippen der Bauaktennummer;
    **Nur Verknüpfung lösen** lässt ihn in Teams bestehen. Ohne dieses Recht steht hier **Verknüpfung lösen**.

Eine eigene Funktion „Anrufen“ gibt es in der Bauakte im Web nicht; Telefonnummern (im Kopf beim Ansprechpartner, in der
Übersicht und unter **Kontakte**) sind Links, die Ihr Telefonprogramm öffnet.

![Menü Aktionen](bilder/bauakte-aktionen.png "Das Menü Aktionen der Bauakte"){halb}

| Aktion | Wirkung |
|---|---|
| **Abnahmeprotokoll erstellen …** | Startet die digitale Abnahme (Abschnitt 3.10) |
| **Drucken und PDF** | Untermenü: **Bauakte als PDF (mit Fotos)**, **Bauaktenblatt**, **Baustellenbericht**, **Erstbegehungsprotokoll** (letzte Erstbegehung), **Abnahme-Vordruck (leer)** zum Ausfüllen von Hand |
| **Teamchat** | Untermenü für Microsoft Teams (nur wenn eingerichtet, siehe oben) |
| **Route planen** | Öffnet die Navigation zur Baustelle |
| **E-Mail an Baustellenkontakt** | Öffnet Ihr E-Mail-Programm |
| **Letzte Aktivitäten …** | Wer hat zuletzt was in dieser Akte getan |
| **Archivnachweis …** | Prüfbericht, welche Dokumente revisionssicher archiviert sind |
| **Aktualisieren** | Lädt die Bauakte neu |
| **Als Beteiligter austragen** | Nur wenn Sie eingetragen sind |
| **Bauakte stornieren** / **In den Papierkorb** | Storno bzw. Löschen (nur mit Recht „Bauakten löschen“) |

**Bauakte als PDF.** Der Bericht ist im ERP-Formularstil aufgebaut, wie Materialliste, Bestellung und Abnahmeprotokoll
(Schrift Liberation Sans, dünne schwarze Rahmen, graue Titelleisten, Ränder 12 mm). Seite 1 beginnt mit dem gerahmten
Belegkopf: links Ihr Firmenlogo (ohne Logo der Firmenname) mit Anschrift und Kontakt, in der Mitte Erstellungszeitpunkt und
Umfang (vollständig oder Auszug), rechts der Titel **Bauakte** mit „Seite x von y“, der grau hinterlegten Bauvorhaben-Nr. und
dem Datum, darunter über die volle Breite das Bauvorhaben. Ab Seite 2 steht oben eine schmale Kopfzeile mit Titel,
Nummer und Bauvorhaben. Die Fußzeile jeder Seite nennt Ihre Firmendaten aus den Stammdaten, das Druckdatum und ab Seite 2
„Seite x von y“.

Jeder Abschnitt ist ein Kasten mit grauer Titelleiste. Angaben stehen als Feldraster in drei Spalten (Bezeichnung klein
und fett über dem Wert, jede zweite Zeile hellgrau), Tabellen haben einen fetten Spaltenkopf. Auf Seite 1 steht zuerst der
**Steckbrief**: die **Wichtigsten Angaben** (Verwaltung, Stammdaten, bis zu zehn), dann Status, Baustelle, Kunde,
Ansprechpartner vor Ort mit Telefon, Zuständig, Ausführungszeitraum, nächster Einsatz mit Uhrzeit, Tätigkeit und Kolonne,
Fläche, Estrich, Heizestrich, offene Punkte (Mängel und Aufgaben) und Belegreife. Direkt darunter folgen die übrigen
Abschnitte, jede Angabe nur einmal:

- **Kennwerte** mit allen weiteren Gruppen und eigenen Feldern des Formulars (Stammdaten, Formulare), je Gruppe mit
  Zwischentitel; Werte eigener Felder, die nicht mehr im Formular stehen, unter **Weitere Angaben**.
- **Flächen nach Geschoss** als Tabelle (Geschoss, Estrich, Räume, Fläche, davon Heizestrich) mit Summenzeile, darunter
  Estrich- und Dämmdicke und Stand der Räume.
- **Termine und Prüfungen**: weitere Kolonnen, Zahl der Einsätze, Erstbegehung (durchgeführt, nicht erforderlich mit
  Begründung oder noch offen), CM-Messung.
- **Baustellenbedingungen**: Zugang, Anlieferung, Mischplatz mit kleinen Fotos, Wasser, Strom, Restsand.
- **Baustelle**: E-Mail vor Ort, Koordinaten.
- **Kunde**: Kundennummer, Anschrift, alle Telefonnummern und E-Mail-Adressen, abweichende Rechnungs- und Lieferanschrift,
  Ansprechpartner beim Kunden als Tabelle.
- **Beteiligte und Kontakte** als Tabelle (Rolle, Name und Anschrift, Telefon, E-Mail); der Hauptkontakt ist
  gekennzeichnet.
- **Bauvorhaben**: Team, Bauabschnitte und die Kennwerte der Formulargruppe „Bauvorhaben“ (z. B. Projektart, Objektart, Geschosse,
  Gesamtfläche, Priorität).
- **Bemerkungen** (immer, auch leer mit „Keine Bemerkungen“): Storno- oder Prüfgrund, Hinweise und Zugang, Beschreibung
  und die mehrzeiligen Felder des Formulars.
- **Lexware Office**: verknüpfter Kontakt mit Kundennummer und eine Tabelle der zugeordneten Angebote,
  Auftragsbestätigungen, Rechnungen und Gutschriften mit Nummer und Belegdatum (ohne Beträge).
- **Erfassung**: angelegt, zuletzt geändert und Inhalt des Berichts.

Die Dokumentation (Räume und Flächen, Bautagebuch, Prüfungen, Aufgaben und Mängel, Fotodokumentation) beginnt auf einer
neuen Seite unter **Dokumentation der Bauakte**. Titelleiste und Spaltenkopf jeder Tabelle werden auf jeder Folgeseite
wiederholt; Zeilen wechseln zwischen Weiß und Hellgrau, Zahlen mit Einheit stehen rechtsbündig, Räume und Aufgaben enden
mit einer fetten Summenzeile. Eine Titelleiste steht nie allein am Seitenende. Fotos aus Tagesberichten erscheinen als
Miniaturen im Eintrag. Die **Fotodokumentation** ist ein Kasten mit den Fotos je Reihe nebeneinander (Anzahl unter
**PDF-Layout**, „Fotos je Zeile“), durch Linien getrennt und unten bündig; die Bildunterschriften beginnen darunter auf
gleicher Höhe: fett Nummer und Aufnahmezeit, darunter Raum, Aufgabe oder Mangel, Fotograf und Beschreibung. Videos und
nicht lesbare Fotos stehen als Hinweisfeld in Bildgröße. Das **Erstbegehungsprotokoll** hat denselben Aufbau.

Leere Angaben entfallen. „nicht erfasst“ steht nur dort, wo das Fehlen auf der Baustelle zählt (Baustelle, Kunde,
Ansprechpartner vor Ort). Der Bericht zeigt nur, was Sie sehen dürfen: Einsatzplanung nur mit eingeschaltetem Modul
„Disposition und Kolonnenplanung“ und dem Recht „Einsatzplanung sehen“, Lexware Office nur mit eingeschaltetem Modul Lexware Office und
dem Recht, Rechnungen und Angebote aus Lexware Office zu sehen, Erstbegehung und Belegreife nur mit eingeschaltetem Modul
„Erstbegehung“. Offene Mängel und Aufgaben
erscheinen nur mit dem Recht, Aufgaben zu sehen. Die Apps zeigen denselben Bericht vom Server.

Alle Ausdrucke erstellt der Server als PDF mit Ihrem Firmenlogo; sie werden zusätzlich automatisch in der Bauakte
abgelegt. Alle PDFs (Bestellung, Stundenzettel, Berichte, Pläne, Protokolle) haben dieselbe Gestaltung im ERP-Formularstil:
Firmenlogo im Belegkopf von Seite 1, ab Seite 2 eine schmale Kopfzeile mit dem Belegtitel, gerahmte Kästen und Tabellen mit
grauer Titelleiste, Fußzeile mit Ihren Firmendaten und „Seite x von y“, durchgehend in der Formularschrift
**Liberation Sans** (frei lizenziert, im PDF eingebettet, auch Umlaute, ß und € werden überall gleich dargestellt). Die Materialliste ist als Formular zum Ausfüllen gestaltet (Kapitel 7), das Logo steht auch dort
nur auf Seite 1.

**Nur ansehen.** Sind Sie einer Bauakte nicht zugeteilt, steht oben der Hinweis „Nur ansehen: Trag dich als
Beteiligter ein, um zu bearbeiten.“ mit dem Link **Mich als Beteiligten eintragen**. Alle Inhalte (Fotos, Dokumente,
Bautagebuch, Protokolle, Räume, Kontakte, Notizen, Verlauf) sind sichtbar, Ausdrucke und PDFs funktionieren; Knöpfe zum
Ändern sind ausgeblendet. Auch der Server lehnt Änderungen ab (Meldung „Nur ansehen“). Ausnahme: Eine Aufgabe, die Ihnen
zugewiesen ist, dürfen Sie erledigen. Chat-Nachrichten richten sich nach der Mitgliedschaft im Baustellen-Chat.

Die Bauakte ist in **Abschnitte** gegliedert, die Sie über die Reiter unter dem Kopf erreichen. Die Reiter stehen in der
Reihenfolge, in der sie meist gebraucht werden, in Gruppen mit feiner Trennlinie: **Übersicht**, **Kontakte**,
**Dokumente**, **Notizen & Verlauf**, dann **Einsätze**, **Aufgaben & Mängel**, **Fotos & Videos**, **Dokumentation**,
**Bautagebuch**, dann **Räume & Flächen**, **Aufmaß**, **Baupläne**, **Material**, zuletzt **Lexware Office** und **Subunternehmer**.
Der geöffnete Reiter ist farbig gefüllt, die Zahl am Reiter nennt die Anzahl der Einträge. Reiter ohne Recht oder mit ausgeschaltetem Modul entfallen; passen nicht alle
in die Zeile, stehen die übrigen hinter **+n** rechts. Mit dem kleinen Pfeil in der Mitte klappen Sie den Kopf ein,
damit mehr Platz für den Inhalt bleibt.

**Übersicht** fasst die Bauakte von oben nach unten zusammen:

1. **Wichtigste Angaben**: bis zu zehn Felder der Basisdaten, die Ihr Betrieb unter **Verwaltung** → **Stammdaten** →
   **Wichtigste Angaben** festlegt (ab Werk Projektart, Estrichart, Ausgleich Bodenplatte, Konstruktion, Nenndicke, Gesamtfläche, Fußbodenheizung mit Art, Festigkeitsklasse
   und Wunschtermin).
2. Die **Freitexte** als eigene Textblöcke mit Überschrift: **Hinweise und Zugang** (farbig markiert, ein Feld für
   Zufahrt, Schlüssel, Strom, Wasser, Pumpenstandort und Behinderungen, bis 3000 Zeichen), **Bemerkungen** (immer
   sichtbar, ohne Eintrag mit dem Hinweis „Keine Bemerkungen“, bis 4000 Zeichen) und eigene mehrzeilige Felder aus dem
   Formular.
3. **Baustellenbedingungen** über die ganze Breite: je Angabe eine kurze Antwort und darunter der Hinweis.
4. **Baustelle und Kontakt** (Anschrift, Ansprechpartner, Telefon, E-Mail, Standort mit **Karte** und **Standort ändern**)
   und daneben **Dokumentation** (offene Aufgaben und Mängel, Prüfungen, Erstbegehung, Dokumente, Objektbilder, Bautagebuch). Nummer, Status und
   Zuständigkeit stehen im Kopf und werden hier nicht wiederholt.
5. **Alle Basisdaten** in einem Block, je Gruppe des Formulars (z. B. **Bauvorhaben**, **Estrich**) ein Abschnitt. Felder ohne Wert und Gruppen ohne
   Werte entfallen; die Ausführungstermine stehen unter **Termine**.
6. Rechts daneben, auf schmalen Fenstern darunter: **Termine** (Ausführung, Wunschtermin, nächster Einsatz), nächste Einsätze,
   offene Aufgaben und Mängel, Freigaben, angeheftete Notizen, neueste Bilder und Dokumente.

Überall steht die Bezeichnung klein über dem Wert. Wie viele Angaben nebeneinander passen, richtet sich nach der Fensterbreite; die Seite läuft dabei nie waagerecht über.

Die **Baustellenbedingungen** sind ohne Bearbeiten lesbar und stehen immer in derselben Reihenfolge: **Zugang zum
Gebäude**, **Anlieferung** („Sattelzug möglich“ oder „Kein Sattelzug“ mit Hinweis), **Mischplatz**, **Wasser vor Ort**
und **Strom vor Ort** („Ja“ mit Ort oder farbig „Nein“) sowie **Restsand**. Leere Angaben entfallen; nur bei Wasser und Strom
steht „Nicht erfasst“, sobald etwas anderes erfasst ist. Ist noch nichts erfasst, sehen nur Bearbeiter den Block mit dem
Hinweis „Noch nichts erfasst.“ und dem Stift zum Erfassen. Die **Fotos zum Mischplatz** stehen im Block als
Vorschaubilder: ein Klick öffnet das Foto groß, mit Bearbeitungsrecht fügen Sie weitere Fotos hinzu oder lösen eines vom
Mischplatz (das Foto bleibt unter **Fotos** der Bauakte). Der **Wunschtermin** steht unter **Termine** und, wenn
gesetzt, auch im Kopf der Bauakte. Das frühere zweite Feld **Zugang / Besonderheiten** ist in **Hinweise und Zugang**
aufgegangen; vorhandene Texte wurden dorthin übernommen.

Zu den Freitexten: Zeilenumbrüche bleiben erhalten, Links, E-Mail-Adressen und Telefonnummern
sind anklickbar, lange Texte zeigen zuerst den Anfang (**Mehr anzeigen**). Der Stift am Block öffnet einen großen,
mehrzeiligen Editor, der mit dem Text mitwächst. **Kennwerte bearbeiten** ändert Projektart, Objektart, Estrichart, Ausgleich Bodenplatte, Fläche, Dicke, Dämmung, Heizung usw. im großen,
zweispaltigen Fenster.

**Standort.** EstrichONE ermittelt den Kartenstandort automatisch aus der **Baustellenadresse**, sobald eine Bauakte
angelegt oder ihre Adresse geändert wird, ob im Web, in den Apps, über den Abgleich oder aus Lexware Office. Das
geschieht im Hintergrund und dauert meist nur wenige Sekunden; solange steht unter dem Standort **Standort wird aus der
Adresse ermittelt.** Danach erscheint die Baustelle auf der Baustellenkarte, in der Übersicht der Bauakte und in den
Apps, und **Route** bzw. die Navigation führen zu den Koordinaten (ohne Standort weiter zur Adresse). Voraussetzung ist
eine Adresse mit Straße und PLZ oder Ort. Ändern Sie später die Adresse, wird der Standort neu ermittelt.

Liegt die Baustelle anders, als die Adresse vermuten lässt (Neubaugebiet, Zufahrt über eine Nebenstraße), klicken Sie
auf **Standort festlegen** bzw. **Standort ändern**, klicken in die Karte und speichern. Ein so von Hand gesetzter
Standort (ebenso ein Standort, den die App beim Anlegen vor Ort übernommen hat) bleibt auch bei Adressänderungen
erhalten; die Übersicht zeigt dann **Von Hand festgelegt** und bietet **Standort aus Adresse übernehmen** an.

Hinweise in der Übersicht:

| Hinweis | Bedeutung und Abhilfe |
|---|---|
| **Der Kartendienst hat die Baustellenadresse nicht gefunden** | Adresse prüfen (Schreibweise, PLZ) oder den Standort in der Karte festlegen |
| **Der Standort konnte nicht aus der Adresse ermittelt werden** | Der Kartendienst war nicht erreichbar. EstrichONE versucht es automatisch erneut (nach 5 Minuten, dann mit wachsendem Abstand, höchstens einmal täglich); **Erneut versuchen** fragt sofort |
| **Die automatische Standortermittlung ist ausgeschaltet** | Ihr Administrator hat sie unter **Einstellungen**, **Darstellung und Karte** ausgeschaltet; nach dem Einschalten holt EstrichONE die Standorte nach |

Bauakten aus der Zeit vor dieser Funktion, die eine Adresse, aber keinen Standort haben, ermittelt EstrichONE nach dem
Update einmalig im Hintergrund nach (etwa eine Bauakte je Sekunde).

## Kontakte und Beteiligte

Im Abschnitt **Kontakte** stehen der **Kunde (Auftraggeber)**, der **Ansprechpartner vor Ort**, die **Bauleitung** und
weitere Beteiligte wie Architekt, Planer, Generalunternehmer, Lieferanten und Subunternehmer, mit Telefon und E-Mail
griffbereit für Büro und Baustelle.

![Kontakte der Bauakte](bilder/bauakte-kontakte.png "Kunde, Baustelle und Bauleitung im Abschnitt Kontakte")

- **Kontakt hinzufügen** → **Bestehenden Kontakt suchen …** übernimmt einen Kontakt aus dem Kundenstamm,
  **Neuen Kontakt erfassen …** legt ihn neu an.
- Über das Menü einer Karte ändern Sie die **Rolle**, machen den Kontakt zum **Hauptkontakt**, öffnen ihn **im
  Kundenstamm** oder entfernen ihn aus der Bauakte.
- Gibt es noch keine weiteren Beteiligten, zeigt eine schmale Zeile direkt die beiden Wege **Bestehenden Kontakt suchen**
  und **Neuen Kontakt erfassen**.
- **Team im Betrieb** zeigt die zuständige Person und die zugewiesenen Mitarbeiter als Karten in derselben Optik wie die
  Kontakte: Avatar, Name, Rolle (**Zuständig**, **Mitarbeiter**, **Gesperrt**), die Kolonne aus den Einsätzen der Akte
  sowie E-Mail und **Kontaktdaten kopieren**. **Mitarbeiter zuweisen** rechts in der Überschrift ändert die Zuweisung.
  Zugewiesene dürfen die Bauakte bearbeiten und haben sie in der App offline dabei. Andere Mitarbeiter zuweisen darf, wer
  der Bauakte selbst zugeteilt ist oder das Recht „Kollegen einer Bauakte zuordnen“ hat.

## Dokumente

Der Abschnitt **Dokumente** ist die Ablage der Bauakte. Links steht der Ordnerbaum **Kunde → Bauakte → Dokumentart**
(Angebote, Aufträge, Pläne, Protokolle, Abnahmen, Rechnungen, Lieferscheine, Kundenschreiben, Büro, Sonstiges), rechts die
Dateien des gewählten Ordners mit Name, Typ, Ablage, Größe, Datum und wer hochgeladen hat. Die Zahl rechts neben einem
Ordner nennt die Dokumente darin; leere Ordner erscheinen grau und ohne Zahl.

Ist zu wenig Platz für Ordnerbaum und Liste nebeneinander (etwa mit eingeblendeter Bauaktenliste oder auf dem Tablet),
wählen Sie den Ordner über das Auswahlfeld **Ablage** oberhalb der Liste; die Liste nutzt dann die volle Breite. Spalten,
für die die Breite nicht reicht, blendet EstrichONE aus; alle Angaben stehen in der Dateivorschau.

![Dokumente der Bauakte](bilder/bauakte-dokumente.png "Ordnerbaum und Dokumentliste mit Fassungen und Freigabestand")

### Hochladen

Klicken Sie auf **Hochladen** oder ziehen Sie eine oder mehrere Dateien aus dem Explorer in die Liste. EstrichONE
überträgt große Dateien in Teilen von 4 MB; bricht die Verbindung ab, wird der Upload beim nächsten Versuch fortgesetzt.
Im Dialog wählen Sie die **Dokumentart**, auf Wunsch einen **Unterordner** (z. B. „Pläne/EG“) und ergänzen eine
**Beschreibung**.

### Fassungen

Lädt jemand eine überarbeitete Datei hoch, entsteht keine Kopie, sondern eine neue **Fassung** (v1, v2 …): Menü der
Zeile → **Neue Fassung hochladen …**. Die Liste zeigt immer die aktuelle Fassung; **Alle Fassungen** blendet frühere ein.
Frühere Fassungen bleiben unverändert erhalten.

### Weitere Aktionen

- **Vorschau**: zeigt PDFs und Bilder direkt im Browser, mit den Pfeiltasten blättern Sie zur nächsten Datei.
  **Details** öffnet die Datei ganzseitig: links die Datei (PDFs in voller Breite, ohne Seitenleiste), rechts Angaben,
  Freigaben und Fassungen. Oben stehen **Freigabe anfordern**, **Datei herunterladen** und **In neuem Tab**, weitere
  Aktionen wie **Archivnachweis …** im Menü **…**. Die Pfeile oben rechts blättern zur vorherigen oder nächsten Datei der
  Bauakte, **Schließen** führt zurück zu den Dokumenten.
- **Auswahl herunterladen**: mehrere markierte Dateien als ZIP.
- **Verschieben**: in einen anderen Ordner oder eine andere Dokumentart.
- **Umbenennen …**, **Löschen** (nur mit Recht „Fotos, Videos und Dokumente löschen“).
- **Archivnachweis …**: zeigt, ob und wann das Dokument revisionssicher archiviert wurde.
- **Neuer Unterordner**: eigene Ordner innerhalb einer Dokumentart.
- **Per E-Mail senden**: markierte Dokumente oder das Menü der Zeile öffnen den Dialog **Per E-Mail senden** mit den
  Dokumenten als Anhang (siehe [E-Mail an Kunde und Beteiligte](#kundenmail)).

### Freigaben (Genehmigungen) {#freigaben}

Pläne, Angebote oder Protokolle lassen sich von Kollegen **freigeben**, bevor sie weitergegeben oder ausgeführt werden:

1. Menü der Zeile → **Freigabe anfordern**.
2. Wählen Sie eine Person oder eine Rolle, eine Frist und schreiben Sie einen kurzen Hinweis.
3. Die angefragte Person erhält eine Benachrichtigung und sieht das Dokument in der Card **Warten auf Genehmigung**.
4. Sie öffnet das Dokument, prüft es und klickt auf **Freigeben** oder **Ablehnen**, auf Wunsch mit Kommentar.

Bis zur Entscheidung zeigt das Dokument die Marke **Wartet auf Freigabe**. Eine Anfrage lässt sich mit **Zurückziehen**
zurücknehmen. Alle Freigaben über alle Bauakten finden Sie unter **Auftragsbearbeitung** → **Dokumente** im Reiter
**Freigaben**.

![Freigaben](bilder/freigaben.png "Zentrale Übersicht der Freigaben: Warten auf meine Freigabe und Von mir angefragt")

### Bestätigung per E-Mail anfordern {#bestaetigungen}

Mit dem Modul **Bestätigungen per E-Mail** lassen Sie ein PDF der Bauakte vom Kunden oder einem Beteiligten bestätigen,
etwa das Abnahmeprotokoll, eine Auftrags- oder Leistungsbestätigung, Regieberichte oder einen Bautagebuch-Bericht. Der
Empfänger braucht kein Konto: Er erhält eine E-Mail mit den Schaltflächen **Bestätigen** und **Ablehnen oder Rückfrage**.

1. Menü der Zeile → **Bestätigung anfordern** (nur bei PDFs in der aktuellen Fassung, Recht „Bestätigungen anfordern“).
2. **Empfänger** wählen: Kunde, Ansprechpartner und Beteiligte mit E-Mail-Adresse stehen zur Auswahl; weitere Adressen
   tragen Sie darunter ein. Jeder Empfänger erhält einen eigenen Link.
3. Optional eine **Nachricht**, dann **Antwort bis** (Vorgabe 14 Tage) und **Senden**.

Der Empfänger öffnet den Link auf Telefon oder Computer, sieht genau dieses Dokument, setzt das Häkchen „Ich habe das
Dokument gelesen und bestätige es“, prüft seinen Namen und klickt auf **Verbindlich bestätigen**. Zum Ablehnen schreibt
er einen Grund oder eine Rückfrage. Danach:

- Die Dokumentzeile zeigt den Stand (**Bestätigung offen**, **Bestätigt**, **Bestätigung abgelehnt**, **abgelaufen**,
  **widerrufen**, **Ungültig**).
- Unter der Dokumentliste stehen alle Bestätigungen der Bauakte mit Empfänger, Zeitpunkt und Kommentar.
- Der **Bestätigungsnachweis** liegt als PDF unter **Protokolle**, Ordner **Bestätigungen**: Dokument mit Prüfsumme,
  Name, E-Mail-Adresse, Zeitpunkt, IP-Adresse, Browser und Protokoll der Zugriffe. Der Nachweis ist im ERP-Formularstil
  gesetzt; die Prüfsumme (SHA-256) bindet ihn an genau das bestätigte Dokument.
- Sie erhalten eine Benachrichtigung, der **Verlauf** nennt jeden Schritt.

**Widerrufen** macht den Link sofort ungültig. **Erneut senden** schickt einen neuen Link (der alte gilt dann nicht mehr),
etwa wenn die E-Mail nicht angekommen ist; abgelaufene Anfragen erhalten dabei eine neue Frist. Ändert sich das Dokument
oder wird es gelöscht, wird die Anfrage **ungültig**; senden Sie dann die neue Fassung. Antworten auf die E-Mail selbst
wertet EstrichONE nicht aus, gültig ist nur die Antwort über den Link.

Alle Bitten um Bestätigung über alle Bauakten finden Sie unter **Auftragsbearbeitung** → **Dokumente** im Reiter
**Bestätigungen** (offen, beantwortet, alle).

> **Rechtlicher Hinweis:** Die Bestätigung ist eine **einfache elektronische Signatur** nach eIDAS. Sie belegt die
> Kenntnisnahme und Zustimmung des Empfängers, ist aber keine qualifizierte elektronische Signatur und ersetzt keine
> gesetzlich vorgeschriebene Schriftform.

### Zentrale Dokumentverwaltung

**Auftragsbearbeitung** → **Dokumente** zeigt die Ablage **aller** Bauakten in einem Baum nach Kunde und Bauakte. Hier
suchen Sie nach Dateiname, Beschreibung oder Bauakte und filtern nach Freigabestand (**Wartet auf Freigabe**,
**Freigegeben**, **Abgelehnt**, **Ohne Freigabe**).

![Zentrale Dokumente](bilder/dokumente.png "Die zentrale Dokumentverwaltung über alle Bauakten")

## Fotos und Videos

Fotos und Videos der Baustelle kommen meist aus der App, mit Aufnahmezeit und Standort. Im Web laden Sie sie mit
**Hochladen** oder per Ziehen hoch.

![Fotos und Videos](bilder/bauakte-fotos.png "Fotos der Bauakte im Zeitstrahl, nach Tagen gruppiert")

- **Zeitstrahl** gruppiert die Bilder nach Aufnahmetag, **Raster** zeigt sie als Kacheln.
- Filtern Sie nach **Beschriftung**, **Raum** und **Bezug** (z. B. zu einer Aufgabe oder einem Mangel).
- Ein Klick öffnet die **Großansicht**; mit <kbd>←</kbd> und <kbd>→</kbd> blättern Sie.
- **Auswählen** markiert mehrere Bilder für **Herunterladen (ZIP)**, **Zuordnen …** (zu Raum, Aufgabe oder Mangel) und
  **Löschen**.

> **Hinweis:** EstrichONE speichert Fotos platzsparend (JPEG neu kodiert, nach Bedarf verkleinert), Aufnahmezeit und
> GPS bleiben erhalten. Die Einstellungen dazu stehen unter **Systemeinstellungen** → **Speicher** (Abschnitt 9.6).

## Bautagebuch

Das **Bautagebuch** hat in der Bauakte einen eigenen Abschnitt (Adresse `?abschnitt=bautagebuch`, aus der Übersicht
über den Eintrag **Bautagebuch**). Der Tagesbericht ist bewusst kurz gehalten, damit die Kolonne ihn auf der Baustelle
in unter einer Minute auf einem Bildschirm ausfüllt: drei Texte, Fotos und Videos und höchstens drei Kurzfragen. Welche
Felder die Erfassung zeigt, legt die Verwaltung unter **Stammdaten** → **Tagesbericht** fest (Kapitel 9). Die Kolonnen
erfassen ihre Tagesberichte meist in der App; im Web sehen Büro und Bauleitung alle Tage im Überblick und ergänzen sie.

![Bautagebuch](bilder/bautagebuch-web.png "Abschnitt Bautagebuch mit Tagesberichten und Filtern")

1. Klicken Sie auf **Tagesbericht erfassen** und wählen Sie bei Bedarf den **Tag**.
2. **Was wurde gemacht?** (Pflicht): kurz in eigenen Worten, z. B. „Estrich im EG eingebracht, 65 mm“. Direkt
   darunter verknüpfen Sie Fotos und Videos der Bauakte oder laden mit **Foto oder Video hinzufügen** neue vom Rechner
   hoch (Fotos sowie Videos als MP4 oder MOV bis 200 MB). Sie werden in der Bauakte mit der Beschriftung „Bautagebuch“
   abgelegt und gleich ausgewählt. Je Bericht sind bis zu 50 Fotos und 10 Videos möglich.
3. **Was ist noch zu tun?**: was für den nächsten Tag oder den nächsten Einsatz offen bleibt, z. B. „Bad OG: Folie
   verlegen“.
4. **Sonstige Anmerkungen**: optional, z. B. „Bauherr war um 10 Uhr vor Ort“.
5. **Kurzfragen**: höchstens drei kleine Fragen mit Ja oder Nein, einer Zahl oder einer kurzen Auswahl. Welche Fragen
   erscheinen, legt die Verwaltung unter **Stammdaten** → **Kurzfragen im Tagesbericht** fest (siehe Kapitel 9). Ab
   Werk sind das „Baustelle besenrein hinterlassen?“ und „Behinderungen?“; bei „Ja“ auf die Behinderung fragt der
   Bericht in einer Zeile nach, welche Behinderung vorlag.
6. **Speichern** (oder <kbd>Strg</kbd> + <kbd>Enter</kbd>). Fehlt der Text oder eine Pflichtangabe, nennt der Dialog
   sie.

![Tagesbericht erfassen](bilder/bautagebuch-dialog.png "Dialog Tagesbericht erfassen")

**Noch zu tun gut sichtbar.** Das „Noch zu tun“ des neuesten Tagesberichts steht im Abschnitt Bautagebuch über der
Tabelle in einem farbig abgesetzten Kasten, mit Datum und Verfasser. Die Apps zeigen es zusätzlich in der Bauakte und
auf **Heute** am nächsten Einsatz dieser Baustelle, damit die Kolonne am Folgetag sofort weiß, wo es weitergeht. Steht
im neuesten Bericht nichts unter „Noch zu tun“, entfällt der Kasten.

**Ältere Einträge.** Arbeitszeit, Personal, Geräte, Leistungen, Materialeingang, Lieferscheine und Wetter fragt der
Tagesbericht nicht mehr ab. Bereits erfasste Angaben bleiben vollständig erhalten, stehen weiter in der Chronik und im
PDF und gehen beim Bearbeiten eines älteren Eintrags nicht verloren; der Dialog weist in diesem Fall darauf hin.

**Übersicht.** Die Tabelle **Tagesberichte** zeigt alle Tage, den neuesten zuerst, mit Datum, **Erfasst von**,
**Kolonne und Personal**, **Was wurde gemacht** (gekürzt), **Noch zu tun**, Anzahl der Fotos und Videos und dem
**Status**: **Übertragen**, **Unterschrieben**, **Geprüft** oder **Bitte prüfen** (Tage mit Behinderungen oder besonderen
Vorkommnissen, die noch niemand geprüft hat). Darüber grenzen **Suche**, **Von** und **Bis**, **Alle Personen**, **Alle
Status** und **Nur Behinderungen** die Liste ein; **Zurücksetzen** hebt alle Filter auf.

**Tag im Detail.** Ein Klick auf eine Zeile öffnet den Tag in einem eigenen Fenster; die Tabelle behält ihre volle
Breite. Das Fenster zeigt alle Angaben des Tages: Erfassung, Texte, Kurzfragen, Personal und Stunden, Leistungen, Fotos
und Videos als Miniaturen (ein Klick öffnet die Großansicht), Anhänge, Unterschrift, Ergänzungen und Prüfvermerk;
Materialeingang und Wetter stehen eingeklappt darunter. Mit den Pfeilen oben rechts wechseln Sie zum vorherigen bzw.
nächsten Tag der Liste, <kbd>Esc</kbd> oder **Schließen** schließt das Fenster. Die Adresse enthält den Tag
(`&tag=JJJJ-MM-TT`), ein solcher Link öffnet das Fenster direkt. In der Fußleiste:

- **Bearbeiten** (Büro und Bauleitung, Recht „Alle Bauakten bearbeiten“, sowie der Verfasser): Personal mit Stunden je
  Person, Leistungen und Tätigkeiten, Behinderungen, Bedenken und Mängel, Anordnungen und Besonderheiten, besondere
  Vorkommnisse und Bemerkungen im selben Fenster nachtragen, auch bei Berichten anderer. Wetter und Materialeingang sind
  optional und eingeklappt. Welche Zusatzangaben erscheinen, legt **Stammdaten** → **Tagesbericht** fest. **Speichern**
  übernimmt die Angaben, **Abbrechen** verwirft sie; vor dem Verwerfen ungespeicherter Änderungen (auch mit
  <kbd>Esc</kbd>) fragt EstrichONE nach. Der Tag zeigt danach „Ergänzt“.
- **Als geprüft markieren** bzw. **Prüfvermerk aufheben** (Büro und Bauleitung). Der Vermerk steht mit Name und Datum im
  Tag und im PDF.
- **Drucken** erstellt den Bericht dieses Tages als PDF.
- **Texte bearbeiten** (eigene Berichte) und **Löschen** (nur durch den Verfasser).

### Bautagebuch drucken

**Drucken** über der Tabelle erstellt ein PDF
im ERP-Formularstil wie das Bauakte-PDF (Belegkopf mit Logo, Bauvorhaben-Nr. und Zeitraum, je Tag ein Kasten mit grauer
Titelleiste, Personal und Leistungen als Tabellen mit Summenzeile, Fotos im Kasten mit Bildunterschrift):

- **Bericht**: **Bautagebuch** (Tagesberichte) oder **Behinderungsprotokoll** (alle Tage mit Behinderungen oder
  Bedenken als Tabelle, mit Hinweis auf § 6 VOB/B und Feldern für die Unterschriften). Die Schaltfläche
  **Behinderungsprotokoll** neben **Drucken** erstellt es direkt für den gefilterten Zeitraum.
- **Umfang**: ein Tag, ein Zeitraum oder die ganze Bauakte. Mehrere Tage beginnen mit einer Übersicht und Summen
  (Personenstunden, Fläche).
- **Elemente**: Je Tag stehen zuerst die drei Texte „Was wurde gemacht?“, „Was ist noch zu tun?“ und „Sonstige
  Anmerkungen“, darunter die beantworteten **Kurzfragen** und die Fotos. Die übrigen Angaben (Arbeitszeit, Personal,
  Geräte, Leistungen, Behinderungen, Vorkommnisse, Anordnungen, Besucher, Unterschrift, Materialeingang und Wetter) sowie
  „Ergänzt von“ und „Geprüft“ folgen danach und sind ebenfalls einzeln wählbar; die Schnellwahl **Alles**, **Nur Texte und Kurzfragen**, **Nur
  Personal und Leistungen** oder **Ohne Fotos** setzt mehrere auf einmal.
  Materialeingang und Wetter stehen kompakt in je einer Zeile am Ende jedes Tages (z. B. „Materialeingang: 2,50 t
  Zement CEM II 32,5, Baustoff Brandl, Lieferschein LS 44817“; das Wetter bei Zeiträumen zusätzlich als letzte Spalte
  der Übersicht); **Nur Personal und Leistungen** lässt beide weg.
- **Jeden Tag auf neuer Seite** und **In der Bauakte ablegen**: Abgelegte Berichte stehen unter **Protokolle** im
  Ordner **Bautagebuch**.

Dasselbe PDF erstellen die Apps (Bereich Bautagebuch, **Bericht** bzw. **Drucken**) zum Ansehen, Drucken und Teilen.

## Erstbegehung

Bei der **Erstbegehung** prüft die Bauleitung vor Beginn, ob die Baustelle bereit ist. Das Protokoll ist ein Nachweis:
Es wird nicht überschrieben, sondern bei Bedarf **korrigiert** (eine neue Prüfung mit Verweis auf die alte).

> **Hinweis:** Das Modul „Erstbegehung“ ist ab Werk ausgeschaltet; nach dem Anlegen entsteht stattdessen das
> Anlageprotokoll (Abschnitt „Anlageprotokoll“). Wer die Erstbegehung nutzen möchte, schaltet sie unter
> **Einstellungen** → **Module** ein. Erst dann erscheinen der Reiter **Erstbegehung**, der Hinweis „Erstbegehung: Offen“
> und das automatische Erstbegehungsprotokoll.

Alles zur Erstbegehung steht im eigenen Reiter **Dokumentation** → **Erstbegehung**:

- Oben der **Status** (**Offen**, **Geplant**, **Durchgeführt** oder **Nicht erforderlich**) und die Eckdaten
  **Termin**, **Durchgeführt** (wann, von wem), **Ergebnis** und Anzahl der **Protokolle**.
- **Termin planen** legt einen Einsatz mit der Terminart **Erstbegehung** an (vorbelegt mit der zuständigen Person, die
  Kolonne lässt sich ergänzen). Steht schon ein Termin, aus der Planung oder ein Kalendertermin „Erstbegehung: …“ aus
  dem Anlage-Assistenten, heißt die Schaltfläche **Termin ändern** und öffnet ihn.
- **Erstbegehung durchführen** öffnet den Assistenten (siehe unten). Danach zeigt der Reiter das
  **Erstbegehungsprotokoll** mit Prüfpunkten, Bemerkungen und Notizen, **Protokoll (PDF)** und **Korrigieren**.
- **Fotos und Dokumente** zeigt die Fotos der Erstbegehung und die vom Server abgelegten Protokoll-PDFs (Ordner
  „Erstbegehung“ unter **Protokolle**). Bei mehreren Begehungen listet **Alle Protokolle** jede einzeln mit eigenem PDF.
- **Nicht erforderlich** vermerkt, dass keine Erstbegehung nötig ist (mit optionaler Begründung); **Vermerk aufheben**
  macht das rückgängig.

Ist in **Einstellungen** → **Module** „Erstbegehung“ ausgeschaltet, entfallen die Reiter **Erstbegehung** und
**CM-Messungen**, der Hinweis „Erstbegehung: Offen“ im Kopf, das Erstbegehungsprotokoll als PDF und die Terminart
**Erstbegehung** in der Planung. Bereits erfasste Erstbegehungen und geplante Termine bleiben gespeichert und erscheinen
nach dem Einschalten wieder.

So führen Sie die Erstbegehung durch:

1. Klicken Sie im Reiter **Erstbegehung** auf **Erstbegehung durchführen**.
2. **Begehung:** Zeitpunkt und freie Notizen (Gespräch mit dem Kunden, Zufahrt, Besonderheiten). Ist keine Begehung
   nötig, schalten Sie **Erstbegehung nicht notwendig** ein und nennen den Grund.
3. **Prüfpunkte:** Je Punkt **In Ordnung**, **Mangel** oder **Entfällt**, auf Wunsch mit Bemerkung, z. B. „Untergrund
   tragfähig, eben und sauber“, „Randdämmstreifen vorhanden“, „Fußbodenheizung abgedrückt“, „Zufahrt und
   Pumpenstandort“, „Wasser und Strom vorhanden“. Dazu kommen die Messwerte und Felder aus Ihrem Formular.
4. **Fotos:** Fotos der Bauakte auswählen.
5. **Mängel:** Für jeden Prüfpunkt mit Mangel kann direkt ein Mangel in **Aufgaben & Mängel** entstehen.
6. **Speichern**. Das Protokoll steht anschließend als PDF bereit.

![Erstbegehung erfassen](bilder/erstbegehung-dialog.png "Der Assistent Erstbegehung erfassen")

![Erstbegehungsprotokoll](bilder/bauakte-pruefungen.png "Reiter Erstbegehung mit Status, Eckdaten und Protokoll")

Welche Prüfpunkte und Felder erscheinen, legt die Administration unter **Verwaltung** → **Stammdaten** → **Formulare**
→ **Erstbegehung** fest. **CM-Messungen** (Messstelle, Estrich, Dicke, CM-Wert, Ergebnis) erfassen Sie im Reiter
**Dokumentation** → **CM-Messungen** mit **CM-Messung erfassen**.

## Abnahme mit Unterschrift {#abnahme}

Das digitale **Abnahmeprotokoll** wird vor Ort auf dem Tablet oder im Büro ausgefüllt und von beiden Seiten
unterschrieben.

1. **Dokumentation** → **Abnahmen** → **Abnahmeprotokoll erstellen** (oder **Aktionen** → **Abnahmeprotokoll erstellen …**).
2. **Termin:** Datum und Uhrzeit, Ort, Name des Auftraggebers und des Auftragnehmers.
3. **Leistung:** Umfang der Leistung und die abgenommenen Räume.
4. **Ergebnis:** **Abgenommen**, **Abgenommen mit Vorbehalt** oder **Abnahme verweigert**; festgestellte Mängel mit Frist werden
   direkt als Mängel der Bauakte angelegt.
5. **Fotos** und **Notizen** ergänzen.
6. **Unterschriften:** Auftraggeber und Auftragnehmer unterschreiben mit Finger, Stift oder Maus im jeweiligen Feld.
   **Löschen** setzt ein Feld zurück.
7. **Abnahme speichern**.

![Abnahmeprotokoll](bilder/abnahme-dialog.png "Abnahmeprotokoll, Schritt Termin")

![Unterschriften](bilder/abnahme-unterschrift.png "Schritt Unterschriften: Auftraggeber und Auftragnehmer unterschreiben")

Ist der Auftraggeber nicht vor Ort, setzen Sie das Häkchen **Auftraggeber nicht vor Ort: Freigabe per Link an den
Kunden**. Der Kunde erhält einen Link (auf Wunsch per E-Mail) und bestätigt die Abnahme auf einer eigenen Seite, ohne
Konto in EstrichONE. Wie lange der Link gilt, stellt die Administration ein. Links steht das Protokoll mit Gesamtfläche,
Mängeln und Fotos, rechts die Antwort und der Kontakt zu Ihrem Betrieb. Nach der Antwort zeigt die Seite Name und
Zeitpunkt und lässt sich drucken.

![Freigabe durch den Kunden](bilder/freigabe-abnahme.png "Freigabeseite des Kunden am Rechner, am Handy ebenso nutzbar")

Das unterschriebene Protokoll legt EstrichONE als PDF unter der Dokumentart **Abnahmen** ab. Ist die Automatik
eingeschaltet, wechselt die Bauakte danach auf **Abgeschlossen**.

![Abnahmen](bilder/bauakte-abnahmen.png "Abgeschlossene Abnahme mit PDF in einer Altakte")

## Aufgaben und Mängel

Im Abschnitt **Aufgaben & Mängel** halten Sie fest, was zu tun ist. Eine **Aufgabe** ist ein To-do (z. B. „CM-Messung
abstimmen“), ein **Mangel** eine Beanstandung (z. B. „Haarriss an der Türschwelle“).

![Aufgaben und Mängel](bilder/bauakte-aufgaben.png "Aufgaben und Mängel mit Fälligkeit, Zuständigen und Status")

- Neu: Art wählen (**Aufgabe** oder **Mangel**), in **Was ist zu tun?** schreiben, **Fällig am** und Zuständigen wählen,
  **Hinzufügen**.
- Status: **Offen**, **In Arbeit**, **Erledigt**. Überfällige Einträge sind rot markiert.
- Filter: **Offen**, **Mängel**, **Überfällig**, **Alle**.
- Fotos lassen sich einem Eintrag zuordnen (Abschnitt Fotos → **Zuordnen …**), z. B. das Foto eines Mangels.

Ihre eigenen offenen Aufgaben aus allen Bauakten sehen Sie in der Card **Meine Aufgaben** und in der Tagesübersicht.

## Räume und Flächen

**Räume & Flächen** listet die Räume mit Geschoss, Fläche, Estrich, Dicke, Dämmung, Heizung und Status (**Geplant**,
**Eingebracht**, **Belegreif**). Oben stehen die Summen: Fläche gesamt, davon beheizt, Zahl der Räume und das
**Estrichvolumen** (Fläche × Dicke, netto).

![Räume und Flächen](bilder/bauakte-raeume.png "Räume mit Flächen, Aufbau und Status")

**Raum hinzufügen** legt einen Raum an; mit **Bereiche** gliedern Sie größere Objekte (z. B. Haus A, Haus B). Die Räume
sind Grundlage für den **Materialbedarf** und die Abnahme. Das **Geschoss** wählen Sie aus einer Liste: zuerst die Geschosse der Bauakte (Kennwert
**Geschosse** und bereits erfasste Räume), dann die üblichen (KG, EG, OG, 1. bis 3. OG, DG, Spitzboden, Tiefgarage, Garage,
Außenbereich). Fehlt ein Geschoss, nehmen Sie **Weitere …** am Ende der Liste. Der Browser merkt sich das zuletzt
gewählte Geschoss je Bauakte für den nächsten Raum. Auch den Kennwert **Geschosse** wählen Sie unter **Kennwerte
bearbeiten** als Mehrfachauswahl aus; gespeichert wird er wie bisher als „KG, EG, OG“.

## Baupläne {#bauplaene}

Der Reiter **Baupläne** öffnet Pläne der Bauakte (PDF, JPEG, PNG) direkt im Browser. Das Dokument selbst bleibt
unverändert; Messungen speichert EstrichONE getrennt dazu.

1. **Plan hochladen** oder ein vorhandenes Dokument aus der Liste öffnen. **Alle Dokumente** zeigt auch andere Ablagen.
2. **Maßstab** wählen und Anfang und Ende einer bekannten Strecke anklicken, z. B. eine Maßkette, dann die Länge in Metern
   eingeben. Bei PDFs in Originalgröße geht auch **Maßstab wählen** (z. B. 1:100). Der Maßstab gilt je Seite.
3. **Fläche**: Ecken nacheinander anklicken, mit Doppelklick oder Klick auf die erste Ecke abschließen und benennen.
   **Strecke** misst Längen, **Markierung** setzt einen Punkt mit Bemerkung, z. B. einen Bodenablauf.
4. **Ins Aufmaß übernehmen** schreibt gewählte Flächen in ein neues oder offenes Aufmaß, auf Wunsch mit dem Umfang als
   Randdämmstreifen.

Mausrad oder zwei Finger vergrößern, Ziehen verschiebt den Plan. Mit gedrückter Umschalttaste rasten Linien auf 45 Grad ein.
**Rückgängig** nimmt die letzten Änderungen zurück. Kommt eine neue Fassung des Plans hinzu, lassen sich die Messungen der
Vorfassung übernehmen. Bitte danach prüfen, ob sie noch passen.

Ansehen darf jeder mit **Dokumente sehen**, messen nur mit **In Bauplänen messen**. Gemessene Werte hängen von der Qualität des
Plans ab; maßgeblich für die Abrechnung bleibt das Aufmaß.

## Aufmaß {#aufmass}

Der Reiter **Aufmaß** rechnet nach **ATV DIN 18353**. **Aufmaß anlegen** übernimmt auf Wunsch die Räume der Bauakte mit
Fläche und Aufbau als Vorlage. Je Fläche tragen Sie Zeilen mit einem Rechenansatz ein, z. B. `8,00 * 5,00 + 2`:
Flächen, Aussparungen, Randdämmstreifen, Fugen, Profile, Kanten, Unterbrechungen, Stufen, CM-Messstellen und Einbauteile.
EstrichONE speichert laufend und zeigt Bruttofläche, Abzüge, Nettofläche, mittlere Dicke und Volumen.

- **Aussparungen** bis 0,10 m² je Stück werden übermessen, größere voll abgezogen.
- **Fugen** werden übermessen.
- **Unterbrechungen** bei Längen bis 1,00 m werden übermessen, größere abgezogen.
- Die in anderen Gewerken übliche Grenze von 2,50 m² gilt für Estrich nicht und wird nicht verwendet.

Jede Zeile zeigt, ob und warum abgezogen wurde. **Ausgeben** liefert das Aufmaßblatt als PDF und Excel. **In Räume
übernehmen** schreibt die ermittelten Flächen zurück. **Abschließen** sperrt das Aufmaß und legt das PDF bei den Dokumenten
ab; **Wieder öffnen** hebt die Sperre auf und steht im Verlauf. Ein Austauschformat für Ausschreibungsprogramme (GAEB X31)
gibt es noch nicht.

**Normenverzeichnis.** Unter **Verwaltung** → **Normenverzeichnis** stehen die Ausgaben der Normen mit Stand (gültig,
Entwurf, zurückgezogen). Neue Aufmaße verwenden die neueste gültige Ausgabe; bestehende behalten ihre.

## Material und Einsätze

Der Abschnitt **Material** berechnet aus Räumen und Flächen den **Materialbedarf** (Volumen = Fläche × Estrichdicke,
aufgerundet auf 0,5 m³; Dämmung auf volle m²) mit einstellbarer **Reserve** in Prozent. **In den Materialbedarf übernehmen** setzt die
gewählten Positionen auf die Liste; daneben steht der **Materialbedarf** mit dem Stand je Position, die **Materialliste (PDF)** und die **Bestellungen für diese Baustelle** (Kapitel 7). Oben in der Bauakte öffnet **Material erfassen** dieselbe Erfassung.

Unter **Einsätze** sehen Sie alle geplanten Einsätze der Baustelle mit Tag, Zeit, Tätigkeit, Kolonne und Geräten.
**Einsatz planen** legt einen neuen Einsatz an, **Zur Plantafel** springt in die Planung (Kapitel 5).

## Notizen und Verlauf

**Notizen & Verlauf** vereint freie Notizen und die lückenlose Historie der Akte: Wer hat wann was geändert, vom Anlegen
über Statuswechsel bis zu jedem hochgeladenen Dokument.

![Notizen und Verlauf](bilder/bauakte-verlauf.png "Notizen und Verlauf mit Systemänderungen")

- **Neue Notiz**: Text schreiben, optional **Textbaustein einfügen**, einfärben (Gelb, Rot, Grün, Blau) und
  **Anheften**, angeheftete Notizen erscheinen auch in der Übersicht. <kbd>Strg</kbd> + <kbd>Enter</kbd> speichert.
- **Mit Systemänderungen** zeigt den vollständigen Verlauf, **Nur Notizen** blendet die Systemeinträge aus.

## E-Mail an Kunde und Beteiligte {#kundenmail}

Protokolle, Dokumente und Nachrichten senden Sie direkt aus EstrichONE an den Kunden und die Beteiligten, über das
E-Mail-Konto der Firma und mit Ihrer Signatur. Voraussetzung: Ein E-Mail-Konto ist eingerichtet (siehe
[E-Mail](#e-mail)) und Sie haben das Recht **E-Mails an Kunden senden** (ab Werk für Büro und Bauleitung).

Sie öffnen den Dialog über das Brief-Symbol **Per E-Mail senden** im Kopf der Bauakte, über **E-Mail senden** in **Notizen &
Verlauf**, über die Dokumente (siehe oben) oder auf der Kundenseite über **E-Mail**.

![Per E-Mail senden](bilder/bauakte-email.png "Dialog Per E-Mail senden mit Empfängern, Vorlage und Anhängen")

Das Mailfenster ist groß und auf schmalen Bildschirmen bildschirmfüllend: oben die Kopfzeilen wie in einem
Mailprogramm, darunter der Text, der mit dem Inhalt mitwächst, rechts die Anhänge aus der Bauakte.

1. **Senden als**: Absender aus der Liste, die die Verwaltung freigegeben hat (siehe [Absender](#absender));
   vorausgewählt ist der Standard-Absender. Darunter steht, wohin Antworten gehen. Als Name erscheint immer der Betrieb.
2. **An**: Vorgeschlagen sind die E-Mail-Adressen des Kunden, seiner Ansprechpartner, des Ansprechpartners auf der
   Baustelle und der Beteiligten; der Kunde ist vorausgewählt. Weitere Adressen tippen Sie ein und übernehmen sie mit
   <kbd>Enter</kbd>. **Kopie (Cc)** für weitere Empfänger, die mitlesen sollen, **Blindkopie (Bcc) hinzufügen** für
   verdeckte Empfänger.
3. **Vorlage**: **Unterlagen zum Bauvorhaben** (Standard), **Nachricht zum Bauvorhaben** oder **Protokoll**. Betreff
   und Text kommen mit Anrede, Bauvorhaben und Baustelle aus der Vorlage und lassen sich frei ändern. Die Vorlagen pflegt
   die Verwaltung unter **E-Mail** → **Vorlagen**.
4. **Anhänge**: alle Dokumente der Bauakte (jeweils die aktuelle Fassung) sowie unter **Neu erzeugen** die **Bauakte als
   PDF** (mit Anlageprotokoll und Fotos) und der **Bautagebuch-Bericht**, die beim Senden frisch erzeugt und unter
   **Berichte** abgelegt werden. Der Platzhalter
   `{{dokumente}}` im Text wird durch die Liste der Anhänge ersetzt. Zusammen höchstens 20 MB.
5. Optional **Kopie an mich** (Blindkopie) und **Antworten an mich**.
6. **Vorschau** zeigt die E-Mail so, wie der Kunde sie erhält, mit Signatur. **Senden** stellt sie in den Versand.

Jede E-Mail steht im **Verlauf** der Bauakte (wer, an wen, Betreff, Anhänge) und unter **Notizen & Verlauf** im Bereich
**E-Mails** mit Status: **Wird gesendet**, **Gesendet**, **Fehlgeschlagen** (mit Grund) oder **Nicht gesendet**.
Fehlgeschlagene E-Mails senden Sie dort mit **Erneut senden**. Ist kein E-Mail-Konto eingerichtet, weist der Dialog
darauf hin und es wird nichts verschickt.

## Lexware Office in der Bauakte

Arbeitet Ihr Betrieb mit Lexware Office und haben Sie das Recht **Belege und Beträge sehen**, steht hinter **Notizen &
Verlauf** der Reiter **Lexware Office** (vor **Subunternehmer**, das immer der letzte Reiter ist). Er zeigt oben den
Kontakt des Kunden in Lexware Office mit Abgleichstand und den Links **In Lexware öffnen** und **Zum Kunden**, darunter den
**Rechnungsplan**, die zugeordneten **Belege** mit **Aktualisieren** und **Beleg zuordnen** sowie **Eingangsbelege und
Kosten**. Ein Klick auf einen Beleg zeigt ihn als PDF; **Weitere Aktionen** am Zeilenende bietet Herunterladen, In Lexware
Office öffnen und Zuordnung lösen. Einzelheiten stehen in Kapitel 11 „Lexware Office“.

## Tagesübersicht und Baustellenkarte

**Auftragsbearbeitung** → **Tagesübersicht** zeigt, was an einem Tag ansteht, standardmäßig heute. Mit den Pfeilen
neben dem Titel (oder <kbd>Alt</kbd> + <kbd>←</kbd> / <kbd>→</kbd>) blättern Sie tageweise, über das Datumsfeld springen
Sie zu einem beliebigen Tag, **Heute** führt zurück. Die Adresse merkt sich den Tag, so lässt er sich als Link
weitergeben.

- **Meine Einsätze heute** steht oben links: alle Einsätze, für die Sie an dem Tag eingeteilt sind (Tagesbesetzung,
  nicht die Kolonne). Je Einsatz Uhrzeit, Bauakte, Art, Adresse mit **Route** (öffnet die Navigation),
  Ansprechpartner vor Ort, wer mit Ihnen eingeteilt ist, Notiz und Hinweise; Kolonne bzw. Fahrzeugteam und Geräte stehen
  als Nebeninfo darunter. Sind Sie an dem Tag abwesend oder ist ein Feiertag, steht das als Hinweis darüber.
- **Nächste Einsätze** zeigt Ihre Einsätze der folgenden 14 Tage mit Tag, Uhrzeit, Baustelle und Mitarbeitenden.
- **Alle Einsätze** (nur mit dem Recht zur Planung, z. B. Disposition und Bauleitung): alle Einsätze des Tages nach
  Uhrzeit mit Tagesbesetzung. **Niemand eingeteilt** ist rot markiert, Konflikte (doppelt eingeteilt, abwesend, Termin)
  orange. Darunter stehen die Mitarbeiter **ohne Einsatz** und die **Abwesenden** des Tages. **Cockpit** und
  **Kolonnenplanung** öffnen denselben Tag dort; ist nichts eingeplant, bietet die Karte **Einsatz planen** an.
- **Rechts** die offenen Punkte (Stand jetzt): Lieferungen des Tages, Wiedervorlagen (mit **Erledigt**), Freigaben,
  Aufgaben und Mängel, neue Tickets, offene Anfragen. Leere Bereiche fasst eine grüne Zeile „Nichts offen: …“
  zusammen. Es folgen die zuletzt geänderten Bauakten und (für Administratoren) der **Systemstatus** (Sicherung,
  Archiv, E-Mail).
- **Drucken** gibt die Tagesübersicht ohne Navigation auf A4 aus, z. B. als Aushang für die Kolonnen.

![Tagesübersicht](bilder/tagesuebersicht.png "Die Tagesübersicht für den heutigen Tag")

Die **Baustellenkarte** zeigt alle Bauakten mit Standort auf einer Karte (OpenStreetMap). Filtern Sie nach Status,
suchen Sie nach Nummer, Bauvorhaben oder Ort und blenden Sie bei Bedarf **auch abgeschlossene** Baustellen ein. **Als
Liste** wechselt zurück zur Bauaktenliste.

## Altakten

Abgeschlossene und stornierte Bauakten finden Sie unter **Auftragsbearbeitung** → **Altakten** bzw. im Reiter
**Altakten** der Bauaktenliste. Sie lassen sich weiter öffnen, durchsuchen und drucken. Werden Bauakten nach einer
Frist komplett auf den Archivserver ausgelagert, erscheinen sie im **Aktenarchiv** (Abschnitt 9.10). Ihre Fotos und
Dokumente lassen sich weiter ansehen: Vorschaubilder erscheinen wie gewohnt, Dateien mit dem Hinweis **Im Archiv** werden
beim Öffnen vom Archivserver geladen.

![Altakten](bilder/altakten.png "Altakten: abgeschlossene und stornierte Bauakten")
