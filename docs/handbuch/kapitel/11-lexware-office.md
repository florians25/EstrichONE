# Lexware Office

Mit dem Modul **Lexware Office** arbeiten EstrichONE und Lexware Office (früher lexoffice) zusammen. Die Aufgaben sind
klar getrennt:

- **Verkauf:** Angebote, Auftragsbestätigungen, Rechnungen (auch Abschlags- und Schlussrechnungen) und Gutschriften
  erfassen Sie mit dem Modul „Verkauf“ in EstrichONE, passend zur Bauakte, und senden sie an Lexware Office. Lexware
  Office bleibt Buchhaltung, Nummernkreis und Belegarchiv; dort versenden und buchen Sie die Belege (siehe „Verkauf“).
- **Artikel und Leistungen** gleicht EstrichONE mit den Artikeln in Lexware Office ab (Modul „Lexware Office: Artikel“).
- **Status der Bauakte** folgt dem Angebots- und Rechnungsstatus (automatische Statuswechsel, Einstellungen ›
  Statuswechsel).
- **EstrichONE zeigt die Belege an**: am Kunden alle Rechnungen und Angebote, in der Bauakte die zugeordneten, jeweils
  mit Nummer, Datum, Betrag und Status. Abgeschlossene Belege öffnen Sie direkt als PDF; ein Klick führt zum Beleg in
  Lexware Office.
- **Kunden werden abgeglichen**: Sie verknüpfen Kunden mit ihren Kontakten in Lexware Office oder legen sie dort an,
  immer mit Prüfung auf doppelte Einträge. Spätere Änderungen an Name, Anschrift, E-Mail-Adresse und Telefon gleicht
  EstrichONE zwischen beiden Systemen ab.

Voraussetzung ist ein Tarif von Lexware Office mit Public API (im Tarif XL enthalten).

## Einrichten

1. Erzeugen Sie in Lexware Office unter **Einstellungen** → **Erweiterungen** → **Public API** einen API-Schlüssel
   (direkt: app.lexware.de/addons/public-api).
2. Öffnen Sie in EstrichONE **Verwaltung** → **Integrationen** → **Lexware Office**, fügen Sie den Schlüssel ein und
   wählen Sie **Verbindung testen**. Bei Erfolg zeigt EstrichONE den Firmennamen Ihrer Organisation in Lexware Office.
3. Schalten Sie **Lexware Office verwenden** ein. Derselbe Schalter steht unter **Systemeinstellungen** → **Module**.
4. Geben Sie den zuständigen Rollen unter **Rollen und Rechte** die Rechte des Bereichs **Lexware Office**.

Der Schlüssel wird verschlüsselt gespeichert und nie wieder angezeigt. Die **Basis-URL** ändern Sie nur, wenn Lexware
eine andere Adresse vorgibt. Unter **Kunden** legen Sie fest, ob neue Kunden abgeglichen werden und in welche Richtung
spätere Änderungen laufen (siehe „Spätere Änderungen abgleichen“).

![Lexware Office einrichten](bilder/lexware-einstellungen.png "Verwaltung, Integrationen, Lexware Office")

Die Rechte stehen unter **Rollen und Rechte** im Bereich **Lexware Office**. Sie bauen aufeinander auf: Ohne
**Belege und Beträge sehen** zeigt EstrichONE nichts aus Lexware Office an, auch wenn andere Rechte vergeben sind.

| Recht | Erlaubt |
|---|---|
| Belege und Beträge sehen | Belege, Beträge und den Stand des Abgleichs am Kunden und in der Bauakte ansehen, auch im PDF der Bauakte |
| Beleg-PDF öffnen | Belege als PDF anzeigen und herunterladen |
| Belege zuordnen und Kunden verknüpfen | Belege Bauakten zuordnen, Kunden verknüpfen und anlegen, Abweichungen entscheiden |
| Belegvorschläge prüfen | Belege ohne sichere Zuordnung bestätigen oder ablehnen; ab Werk nur in der Rolle **Administrator** |
| Kunden aus Lexware übernehmen | Kontakte aus Lexware Office als Kunden anlegen, einzeln oder alle auf einmal (zusätzlich ist das Recht nötig, Kunden zu bearbeiten) |
| Lexware Office einrichten | Schlüssel, Vorgaben und den Kundenabgleich in der Verwaltung |

Die Standardrolle **Büro und Bauleitung** hat alle Rechte außer der Einrichtung. Die Vorlage **Bauleitung** für neue
Rollen sieht Belege und Beträge und öffnet PDFs. Die Rolle **Baustelle**, die Vorlagen **Kolonnenführer** und
**Mitarbeiter Baustelle** sowie Rollen, die nur Baustellenrechte haben, erhalten kein Recht aus diesem Bereich. Für
Mitarbeiter auf der Baustelle ist Lexware Office damit ganz ausgeblendet: keine Schaltfläche in der Bauakte, kein
Abschnitt am Kunden, keine Beträge in den Apps und im PDF der Bauakte. Der Server prüft jedes Recht selbst, auch bei
Zugriffen aus den Apps.

> **Hinweis:** Beim Update auf diese Version erhalten Rollen, die bisher Rechnungen sehen durften, zusätzlich **Beleg-PDF
> öffnen**; Rollen mit dem Recht, Belege zuzuordnen und Kunden zu bearbeiten, zusätzlich **Kunden aus Lexware
> übernehmen**; Rollen mit dem Recht, Integrationen einzurichten, zusätzlich **Lexware Office einrichten**. Reine
> Baustellenrollen verlieren alle Rechte aus Lexware Office. Das Recht **Integrationen einrichten** umfasst danach nur
> noch Microsoft Teams.

## Welche Kunden abgeglichen werden

Nicht jeder Kunde muss nach Lexware Office. Jeder Kunde hat den Schalter **Mit Lexware Office abgleichen**:

- **Ein**: Der Kunde darf mit Lexware Office verknüpft oder dort angelegt werden.
- **Aus**: Der Kunde bleibt nur in EstrichONE. Er wird weder verknüpft noch angelegt und erscheint im Kundenabgleich
  unter **Bewusst nur in EstrichONE**, nicht als fehlend.

Der Schalter steht im Dialog **Neuer Kunde**, in **Kunde bearbeiten** und in der Kundenansicht im Abschnitt **Lexware
Office**, außerdem in den Apps (iPhone, iPad, Android) im Kunden-Formular. Er ist nur sichtbar, solange das Modul
eingeschaltet ist.

Die Vorgabe für neue Kunden legen Sie unter **Verwaltung** → **Integrationen** → **Lexware Office** mit **Neue Kunden
standardmäßig mit Lexware Office abgleichen** fest. Kunden, die es vor dem Einschalten des Moduls schon gab, stehen auf
**Aus**, damit nichts ungefragt übertragen wird. Im Kundenabgleich schalten Sie den Abgleich für ausgewählte Kunden
gesammelt ein. Vorher sehen Sie, wie viele dieser Kunden dadurch in Lexware Office neu angelegt würden.

## Neue Kunden anlegen

### Warnung, wenn es den Kunden in Lexware Office schon gibt

Während Sie im Dialog **Neuer Kunde** Name, Anschrift oder E-Mail-Adresse eingeben, sucht EstrichONE in Lexware Office
nach passenden Kontakten. Gibt es Treffer, erscheint die Warnung **Achtung: Dieser Kunde ist bereits in Lexware Office
vorhanden.** mit Name, Kundennummer, Anschrift und dem Grund der Übereinstimmung. Die Warnung kommt auch, wenn der
Schalter **Mit Lexware Office abgleichen** aus ist.

- **Aus Lexware Office übernehmen** legt den Kunden mit den Daten aus Lexware Office an, verknüpft ihn und schaltet den
  Abgleich ein. Dafür benötigen Sie das Recht, Kunden zu verknüpfen.
- **Trotzdem neu anlegen** legt den Kunden bewusst ohne Verknüpfung an. Er erscheint danach im Kundenabgleich unter
  **Mögliche Dubletten**.
- Ist der Kontakt schon mit einem anderen Kunden in EstrichONE verknüpft, führt ein Link zu diesem Kunden.

![Warnung beim Anlegen eines Kunden](bilder/lexware-neuer-kunde.png "Neuer Kunde: Der Kunde ist bereits in Lexware Office vorhanden")

### Prüfung beim Klick auf Anlegen

Maßgeblich ist die Prüfung beim Klick auf **Kunde anlegen**: EstrichONE fragt erst Lexware Office mit den endgültigen
Angaben und legt den Kunden erst danach an. Solange steht im Dialog **Prüfung in Lexware Office läuft** und die
Schaltflächen sind gesperrt.

- **Kein Treffer:** Der Kunde wird angelegt.
- **Treffer:** Der Kunde wird nicht angelegt. Der Dialog zeigt die Treffer; Sie übernehmen den Kunden aus Lexware Office
  oder wählen **Trotzdem neu anlegen** und klicken erneut.
- **Prüfung nicht möglich** (Lexware Office nicht erreichbar): Der Kunde wird nicht stillschweigend angelegt. EstrichONE
  fragt nach; mit **Ohne Prüfung anlegen** legen Sie ihn bewusst an.

Das gilt an jeder Stelle, an der Sie im Web einen Kunden neu anlegen, auch im Assistenten für neue Bauakten und bei den
Beteiligten einer Bauakte. Außerhalb des Dialogs **Neuer Kunde** erscheinen die Treffer in einer Rückfrage.

![Prüfung in Lexware Office nicht möglich](bilder/lexware-pruefung-nicht-moeglich.png "Rückfrage, wenn die Prüfung in Lexware Office nicht möglich ist")

### Automatisch in Lexware Office anlegen

Legen Sie einen Kunden mit eingeschaltetem **Mit Lexware Office abgleichen** an und gibt es in Lexware Office keinen
ähnlichen Kontakt, legt EstrichONE ihn dort kurz darauf im Hintergrund an und verknüpft ihn. Das gilt für Web und
Apps, auch für Kunden, die in der App ohne Verbindung angelegt wurden, und für Kunden, bei denen Sie den Schalter später
einschalten.

- Gibt es einen ähnlichen Kontakt, legt EstrichONE nichts an. Der Kunde steht im Kundenabgleich unter **Mögliche
  Dubletten**, dort verknüpfen Sie ihn oder legen ihn bewusst neu an.
- Mit ausgeschaltetem Schalter wird nichts angelegt.
- Kunden, die es beim Update schon gab, werden nicht nachträglich angelegt.
- Der Abschnitt **Lexware Office** am Kunden nennt den Stand: **Anlage ausstehend**, angelegt mit Datum oder **Anlage
  fehlgeschlagen** mit Grund und **Erneut versuchen**. Vor jedem Versuch prüft EstrichONE erneut auf ähnliche Kontakte,
  damit nichts doppelt entsteht.

Die automatische Anlage schalten Sie unter **Verwaltung** → **Integrationen** → **Lexware Office** mit **Neue Kunden ohne
Treffer automatisch in Lexware Office anlegen** aus. Dann legen Sie Kunden wie bisher einzeln an.

Schalten Sie den Abgleich bei einem bereits verknüpften Kunden aus, bleibt die Verknüpfung bestehen, bis Sie sie lösen.
Der Kontakt und seine Belege liegen ja bereits in Lexware Office und werden weiter angezeigt; die Kundenansicht weist
darauf hin. Änderungen werden für diesen Kunden dann nicht mehr abgeglichen.

## Kunden verknüpfen

Jeder Kunde, dessen Belege Sie in EstrichONE sehen möchten, wird einmal mit seinem Kontakt in Lexware Office verknüpft. Ein Kunde gehört zu
genau einem Lexware-Kontakt und umgekehrt.

Öffnen Sie den Kunden und dort den Abschnitt **Lexware Office**. **Kontakt suchen und verknüpfen** prüft zuerst, ob es
den Kunden in Lexware Office schon gibt. Die Prüfung vergleicht Name (ohne Rücksicht auf Schreibweise, Rechtsform und
Anrede), E-Mail-Adresse, Telefonnummer, Anschrift, Kundennummer und USt-ID und nennt zu jedem Treffer den Grund, zum
Beispiel „gleiche E-Mail-Adresse“ oder „gleicher Name und PLZ“.

- **Mit Auswahl verknüpfen** verbindet den Kunden mit dem gewählten Treffer.
- Über das Suchfeld finden Sie einen Kontakt gezielt nach Name, E-Mail-Adresse oder Kundennummer.
- **In Lexware anlegen** legt den Kunden als neuen Kontakt an. Gibt es mögliche doppelte Einträge, fragt EstrichONE
  ausdrücklich nach, bevor es anlegt.

**In Lexware öffnen** zeigt den Kontakt in Lexware Office. **Verknüpfung lösen** trennt die Verbindung; in Lexware
Office bleibt alles erhalten.

Darunter stehen die **Rechnungen und Angebote** des Kunden aus Lexware Office (auch Gutschriften und
Auftragsbestätigungen) mit Art, Nummer, Datum, Fälligkeit bzw. Gültigkeit, Betrag und Status. Ist ein Beleg einer
Bauakte zugeordnet, führt der Link dorthin. Unter der Tabelle steht eine Zeile mit den Summen. **Aktualisieren** lädt
die Liste neu. **PDF anzeigen** und das Symbol zum Herunterladen stehen in jeder Zeile (siehe „Beleg als PDF“).

Bei verknüpften Kunden nennt die Zeile **Änderungsabgleich** den Stand und den Zeitpunkt des letzten Abgleichs. **Jetzt
abgleichen** vergleicht Kunde und Kontakt sofort.

![Kunde mit Lexware Office verknüpft](bilder/lexware-kunde.png "Abschnitt Lexware Office beim Kunden mit Rechnungen und Angeboten")

## Spätere Änderungen abgleichen

Ist ein Kunde verknüpft und **Mit Lexware Office abgleichen** eingeschaltet, hält EstrichONE diese Angaben in beiden
Systemen gleich: Name (bei Personen Anrede, Vor- und Nachname), Rechnungsanschrift mit Straße, PLZ und Ort,
E-Mail-Adresse, Telefon und bei Firmen die USt-ID. Alle anderen Angaben des Kontakts in Lexware Office bleiben
unberührt. **Kundennummern werden nie überschrieben**, jedes System behält seine eigene.

- **Änderung in EstrichONE** (Web oder App): Der Kontakt in Lexware Office wird im Hintergrund aktualisiert, mit der
  Grundeinstellung **Sofort bei Änderungen** wenige Sekunden nach dem Speichern, mit **Alle 2 Stunden** beim nächsten
  Lauf. Das Speichern in EstrichONE wartet nicht auf Lexware Office. Ist Lexware Office gerade nicht erreichbar, holt
  EstrichONE die Änderung nach.
- **Änderung in Lexware Office**: EstrichONE vergleicht alle Verknüpfungen regelmäßig mit Lexware Office (mit
  **Sofort bei Änderungen** etwa alle 15 Minuten, sonst alle 2 Stunden) und übernimmt die Änderung in den Kunden. Sofort geht es mit **Jetzt abgleichen** am Kunden oder **Aktualisieren** im
  Kundenabgleich.
- **Beide Seiten haben dasselbe Feld unterschiedlich geändert**: EstrichONE überschreibt nichts. Das Feld erscheint
  als **Abweichung** und Sie entscheiden.

Auch beim ersten Abgleich einer Verknüpfung überschreibt EstrichONE nichts. Unterscheiden sich Kunde und Kontakt schon
beim Verknüpfen, zum Beispiel in der Schreibweise des Namens, stehen diese Felder als Abweichungen zur Entscheidung.

### Abweichungen entscheiden

Offene Abweichungen sehen Sie an zwei Stellen: am Kunden im Abschnitt **Lexware Office** und gesammelt unter
**Verwaltung** → **Integrationen** → **Lexware Office** → **Kundenabgleich** in der Liste **Abweichungen**. Zu jedem Feld
stehen beide Werte nebeneinander.

- **Je Feld entscheiden** öffnet die Felder einzeln. Wählen Sie je Feld **EstrichONE** oder **Lexware** oder lassen Sie
  es offen, dann **Auswahl übernehmen**.
- **EstrichONE übernehmen** schreibt alle abweichenden Werte aus EstrichONE in den Kontakt in Lexware Office.
- **Lexware übernehmen** schreibt alle abweichenden Werte aus Lexware Office in den Kunden. Dafür benötigen Sie
  zusätzlich das Recht, Kunden zu bearbeiten.

![Abweichungen im Kundenabgleich](bilder/lexware-abweichungen.png "Kundenabgleich, Liste Abweichungen mit beiden Werten je Feld")

Jede übernommene Änderung steht im Protokoll, mit Richtung und Feldern.

### Richtung des Abgleichs

Unter **Verwaltung** → **Integrationen** → **Lexware Office** wählen Sie bei **Änderungen an verknüpften Kunden
abgleichen** die Richtung:

| Einstellung | Wirkung |
|---|---|
| Beide Richtungen (Vorgabe) | Änderungen einer Seite werden auf der anderen übernommen |
| Nur von EstrichONE nach Lexware Office | Änderungen aus Lexware Office erscheinen als Abweichung |
| Nur von Lexware Office nach EstrichONE | Änderungen aus EstrichONE erscheinen als Abweichung |
| Aus | kein Abgleich späterer Änderungen |

Schalten Sie den Abgleich nach einer Pause wieder ein, zeigt EstrichONE die Unterschiede aus der Zwischenzeit als
Abweichungen und übernimmt sie nicht von selbst. Dasselbe gilt, wenn Sie **Mit Lexware Office abgleichen** bei einem
Kunden aus- und später wieder einschalten.

### Kundenabgleich als Grundeinstellung

Unter **Verwaltung** → **Integrationen** → **Lexware Office** legen Sie bei **Kundenabgleich** fest, wann EstrichONE
die Kunden mit Lexware Office abgleicht:

| Einstellung | Wirkung |
|---|---|
| Sofort bei Änderungen (Vorgabe) | Angelegte und geänderte Kunden gehen wenige Sekunden nach dem Speichern nach Lexware Office. Etwa alle 15 Minuten folgt zusätzlich ein vollständiger Abgleich, der auch Änderungen aus Lexware Office holt. |
| Alle 2 Stunden | Ein vollständiger Abgleich alle 2 Stunden im Hintergrund, auch über einen Neustart des Servers hinweg |
| Aus | kein Abgleich von selbst; **Jetzt abgleichen** startet ihn von Hand |

Ein vollständiger Abgleich lädt die Kontaktliste aus Lexware Office neu, gleicht alle verknüpften Kunden in der
eingestellten Richtung ab und legt neue Kunden aus EstrichONE in Lexware Office an, wenn **Neue Kunden ohne Treffer
automatisch in Lexware Office anlegen** eingeschaltet ist. Ist zusätzlich **Neue Kontakte aus Lexware Office
übernehmen** eingeschaltet (zunächst aus), legt EstrichONE neue Kunden aus Lexware Office als Kunden an und verknüpft
sie. Ein neuer Kontakt, zu dem es in EstrichONE schon einen ähnlichen Kunden gibt, wird dabei weder angelegt noch
verknüpft; er bleibt unter **Kunden aus Lexware übernehmen** als mögliche Dublette zur Entscheidung stehen. Jeder Kontakt
wird nur einmal übernommen, auch wenn der Abgleich mehrfach läuft.

Für Konflikte gilt:

- Hat nur eine Seite ein Feld geändert, gilt diese Änderung, in der eingestellten Richtung.
- Haben beide Seiten dasselbe Feld unterschiedlich geändert, entscheidet die Einstellung **Bei Konflikten**:
  **Lexware Office hat Vorrang** (Vorgabe) übernimmt den Wert aus Lexware Office in EstrichONE.
  **Abweichung zur Entscheidung anzeigen** überschreibt nichts; das Feld erscheint als **Abweichung** und Sie entscheiden.
- Beim ersten Abgleich nach dem Verknüpfen überschreibt EstrichONE nichts; Unterschiede stehen als Abweichungen da.
- Gelöscht oder archiviert wird nie etwas, weder in EstrichONE noch in Lexware Office.

### Nächtlicher Kundenabgleich

Jede Nacht gleicht EstrichONE alle verknüpften Kunden vollständig mit Lexware Office ab, zunächst um **02:30 Uhr**
(deutsche Zeit). Der nächtliche Abgleich ist eingeschaltet, sobald Lexware Office verbunden ist, und läuft auch, wenn der
Kundenabgleich als Grundeinstellung aus ist. Dabei hat **Lexware Office immer Vorrang**: Unterscheidet sich ein
abgeglichenes Feld (Name, Anrede, Rechnungsanschrift, E-Mail-Adresse, Telefon, USt-ID), übernimmt EstrichONE den Wert
aus Lexware Office, auch bei offenen Abweichungen. Änderungen, die nur in EstrichONE gemacht und noch nicht übertragen
wurden, gehen in der eingestellten Richtung nach Lexware Office. Ein leerer Wert in Lexware Office überschreibt nur einen
bereits abgeglichenen Wert; ist ein Feld nur in EstrichONE gefüllt und noch nie abgeglichen, bleibt es als Abweichung
offen, und der nächtliche Lauf schreibt es nicht nach Lexware Office. Wie im laufenden Abgleich werden in Lexware
Office gelöschte Kunden ohne Bauakte entfernt (siehe „In Lexware Office gelöschte Kunden“).

Unter **Verwaltung** → **Integrationen** → **Lexware Office** schalten Sie bei **Nächtlicher Kundenabgleich** den Lauf
aus oder ändern die Uhrzeit. Darunter stehen der letzte Lauf mit Ergebnis, zum Beispiel „120 Kunden geprüft, 3 Kunden
aus Lexware Office aktualisiert“, und der nächste geplante Lauf. Jeder nächtliche Lauf steht mit dieser Zusammenfassung
im Protokoll (Aktion „Kunden nächtlich abgeglichen“, technisch `lexware.customers_reconciled`), die einzelnen Änderungen je
Kunde wie gewohnt am Kunden. War der Server zur geplanten Zeit nicht erreichbar, holt EstrichONE den Lauf bis zu drei
Stunden später nach, sonst in der nächsten Nacht.

Unter der Auswahl steht **Letzter Abgleich** mit Zeitpunkt und Ergebnis, zum Beispiel „Letzter Abgleich 08.12.2026,
14:05: 3 Kunden übernommen, 2 Kunden aktualisiert, 1 mögliche Dublette offen“. Ist ein Abgleich fehlgeschlagen, steht
dort der Grund; der nächste Lauf versucht es erneut. **Jetzt abgleichen** speichert die Einstellungen und startet einen
vollständigen Abgleich im Hintergrund. Es läuft höchstens ein Abgleich zugleich. Jeder Abgleich von Hand und jeder, der
etwas übernommen oder angelegt hat oder fehlgeschlagen ist, steht im Protokoll.

Bei eingeschaltetem Kundenabgleich hält EstrichONE eine Kopie der Kontaktliste aus Lexware Office. Kundenabgleich,
Vorschau der Übernahme und die Prüfung beim Anlegen eines Kunden lesen diese Kopie, statt die ganze Liste jedes Mal
seitenweise aus Lexware Office zu laden. Das spart bei vielen Kontakten mehrere Sekunden je Aufruf. Die Prüfung beim
Anlegen fragt zur Sicherheit zusätzlich gezielt nach Name und E-Mail-Adresse in Lexware Office. Die Kopie gilt höchstens
drei Stunden; ist der Kundenabgleich aus, lädt EstrichONE die Liste wie bisher direkt.

Dafür benötigen Sie das Recht **Lexware Office einrichten**.

![Kundenabgleich in den Einstellungen](bilder/lexware-kundenabgleich-einstellung.png "Kundenabgleich alle 2 Stunden mit letztem Abgleich und Jetzt abgleichen")

### In Lexware Office gelöschte Kunden

Wird ein verknüpfter Kontakt in Lexware Office gelöscht oder archiviert, übernimmt EstrichONE das beim nächsten Abgleich
(laufend und nächtlich), aber nur, wenn es zu dem Kunden **keine Bauakte** gibt, auch keine archivierte und keine im
Papierkorb:

| Kunde in EstrichONE | Was geschieht |
|---|---|
| keine Bezüge | Der Kunde wird gelöscht wie mit **Löschen** (Protokoll „Kunde gelöscht“ mit Grund). |
| keine Bauakte, aber andere Bezüge (z. B. Anrufe, Projektbeteiligungen) | Der Kunde wird archiviert; alle Bezüge bleiben. |
| mit Bauakten | Nichts wird gelöscht. Der Kunde erhält die Markierung **In Lexware gelöscht** (Kundenliste und Kunde) und steht im Reiter **Kundenabgleich** bei den Abweichungen zur Entscheidung: **Verknüpfung lösen** oder **Kunden archivieren**. |

EstrichONE löscht nur, wenn Lexware Office den Kontakt beim gezielten Abruf als gelöscht (nicht gefunden) oder
archiviert meldet. Ist Lexware Office nicht erreichbar oder liefert es eine leere Kontaktliste, wird nie etwas gelöscht.

**Sicherheitsgrenze:** Würde ein Lauf mehr als 20 Kunden oder mehr als 10 Prozent der abgeglichenen Kunden entfernen (die
Prozentgrenze gilt ab drei Kunden), löscht er nichts. Unter **Verwaltung** → **Integrationen** → **Lexware Office** steht
dann bei **In Lexware gelöschte Kunden** eine Warnung, und das Protokoll enthält „Löschungen aus Lexware Office wegen der
Sicherheitsgrenze angehalten“. Prüfen Sie Lexware Office; sobald ein Lauf wieder unter der Grenze liegt, verschwindet
die Warnung.

### Was nicht geschieht

- EstrichONE archiviert oder löscht in Lexware Office keinen Kontakt. Löschen Sie einen Kunden in EstrichONE, endet nur
  die Verknüpfung. Archivierte Kunden werden nicht abgeglichen; ihr Kontakt in Lexware Office bleibt unverändert.
- Hat der Kunde mehrere E-Mail-Adressen oder Telefonnummern, wird jeweils die erste abgeglichen. Weitere Einträge
  bleiben in beiden Systemen, wie sie sind.

### Kunden aus Lexware Office übernehmen

In der Kundenliste öffnet **Kunden aus Lexware übernehmen** eine Vorschau aller Kunden aus Lexware Office. EstrichONE
lädt die Kontakte seitenweise (auch bei mehreren tausend Kunden) und vergleicht jeden mit den vorhandenen Kunden:

- **Neu**: Es gibt keinen passenden Kunden. Diese Zeilen sind vorausgewählt.
- **Mögliche Dublette**: Ein vorhandener Kunde passt (der Grund steht daneben, zum Beispiel „gleiche Anschrift“). Diese
  Zeilen sind nicht vorausgewählt. Unter **Übernehmen als** wählen Sie **Mit Treffer verknüpfen** (dafür benötigen Sie
  das Recht, Belege zuzuordnen und Kunden zu verknüpfen) oder **Trotzdem neu anlegen**.
- **Bereits verknüpft**: Der Kontakt gehört schon zu einem Kunden und wird nicht noch einmal übernommen.

Die Schaltflächen oben filtern nach diesen Gruppen, das Suchfeld nach Name, Anschrift und E-Mail-Adresse. **Alle
auswählen** und **Auswahl aufheben** wirken auf die angezeigten Zeilen, ebenso das Häkchen im Tabellenkopf (auch auf
Zeilen, die erst beim Blättern nachgeladen werden). **Kunden übernehmen** (mit der Anzahl) übernimmt die ausgewählten
Zeilen. **Alle übernehmen** (mit der Anzahl) legt mit einem Klick alle neuen Kunden an, unabhängig von Auswahl, Filter
und Suche. Mögliche Dubletten bleiben dabei sicherheitshalber stehen und werden weder verknüpft noch angelegt; über sie
entscheiden Sie einzeln. Beide Schaltflächen starten die Übernahme auf dem Server. Ein Fortschrittsbalken zeigt den Stand; Sie können das Fenster schließen, die Übernahme
läuft weiter, und beim erneuten Öffnen sehen Sie den Stand. Am Ende nennt EstrichONE, wie viele Kunden angelegt,
verknüpft und übersprungen wurden, mit dem Grund je übersprungenem Kontakt. **Vorschau neu laden** vergleicht danach die
eben geladene Kontaktliste erneut mit Ihren Kunden, ohne Lexware Office noch einmal abzufragen; die Schaltfläche
**Liste neu aus Lexware Office laden** über der Tabelle holt die Kontakte frisch aus Lexware Office.

Die Übernahme lässt sich gefahrlos wiederholen: EstrichONE erkennt jeden Kontakt an seiner Kennung in Lexware Office.
Ein bereits verknüpfter Kontakt wird übersprungen, und ein als neu gewählter Kontakt, zu dem es inzwischen einen
passenden Kunden gibt, wird nicht angelegt, sondern mit Grund übersprungen. Die Kundennummer in EstrichONE wird
automatisch vergeben, die übernommenen Kunden werden abgeglichen. Es läuft höchstens eine Übernahme zugleich.

Dafür benötigen Sie die Rechte **Kunden aus Lexware übernehmen** und Kunden zu bearbeiten.

![Kunden aus Lexware übernehmen](bilder/lexware-kunden-uebernehmen.png "Vorschau mit neuen Kunden, möglichen Dubletten und bereits verknüpften Kontakten")

### Kundenabgleich in der Verwaltung

**Verwaltung** → **Integrationen** → **Lexware Office** → **Kundenabgleich** zeigt den Stand beider Systeme:

| Liste | Inhalt | Aktion je Zeile |
|---|---|---|
| Abweichungen | verknüpfte Kunden mit unterschiedlichen Angaben, beide Werte je Feld | Je Feld entscheiden, EstrichONE übernehmen, Lexware übernehmen |
| Mögliche Dubletten | Kunde und Lexware-Kontakt könnten zusammengehören, mit Grund | Verknüpfen |
| Nur in EstrichONE | Kunden mit eingeschaltetem Abgleich ohne Kontakt in Lexware Office | Prüfen und verknüpfen |
| Bewusst nur in EstrichONE | Kunden mit ausgeschaltetem Abgleich | Auswählen und **Abgleich einschalten** |
| Nur in Lexware | Kontakte ohne Kunden in EstrichONE | Prüfen und übernehmen |
| Verknüpft | zusammengehörige Einträge | Verknüpfung lösen |

Unter den möglichen Dubletten stehen als Hinweis auch doppelte Einträge innerhalb eines Systems. EstrichONE führt
nichts automatisch zusammen. Gelöscht wird nur ein Kunde ohne Bauakte, dessen Kontakt in Lexware Office gelöscht wurde
(siehe „In Lexware Office gelöschte Kunden“), in Lexware Office nie etwas. **Eindeutige Treffer verknüpfen** zeigt eine Vorschau und verknüpft dann
nur Paare, bei denen es auf beiden Seiten genau ein Gegenstück mit gleicher E-Mail-Adresse oder gleicher Kundennummer
gibt. **Aktualisieren** lädt die Kontaktliste neu aus Lexware Office und gleicht die Änderungen aller verknüpften
Kunden ab; sonst liest EstrichONE die abgeglichene Kopie der Kontaktliste (siehe Kundenabgleich als Grundeinstellung).

## Lexware Office in der Bauakte

Mit eingeschaltetem Modul und dem Recht **Belege und Beträge sehen** hat die Bauakte den Reiter **Lexware Office**. Er
steht hinter **Notizen & Verlauf** und vor **Subunternehmer**, das immer der letzte Reiter bleibt. Auf schmalen Bildschirmen
liegt er im Überlauf der Reiterleiste (**+3** oder ähnlich). Die Adresse der Bauakte mit `?abschnitt=rechnungen` öffnet den
Reiter direkt, zum Beispiel nach dem Senden eines Belegs aus dem Belegeditor; ältere Links auf das frühere Fenster führen
ebenfalls dorthin. Ist Lexware Office noch nicht eingerichtet, nennt ein Hinweis oben im Reiter, wo der API-Schlüssel
hinterlegt wird.

Der Reiter ist von oben nach unten gegliedert:

- **Kontakt in Lexware Office**: Name und Kundennummer des Kontakts, Rechnungsanschrift und E-Mail-Adresse aus Lexware
  Office, der Stand des Abgleichs und eine Zeile mit den Summen der zugeordneten Belege, zum Beispiel „4 Rechnungen:
  offen 15.767,50 €, davon überfällig 5.176,50 €“. Weicht eine Angabe von EstrichONE ab, steht das dezent darunter.
  Rechts in der Titelzeile führen **In Lexware öffnen** zum Kontakt in Lexware Office und **Zum Kunden** zum Kunden in
  EstrichONE. Ohne Verknüpfung entfällt dieser Teil; wer Kunden verknüpfen darf, sieht stattdessen einen Hinweis mit Link
  zum Kunden.
- **Rechnungsplan** (siehe unten).
- **Belege**: die zugeordneten Belege mit **Aktualisieren** und **Beleg zuordnen** in der Titelzeile der Tabelle.
- **Belege in Vorbereitung** (nur mit Modul Verkauf) und **Eingangsbelege und Kosten** (nur mit Modul Eingangsbelege).

![Reiter Lexware Office der Bauakte](bilder/lexware-bauakte-block.png "Reiter Lexware Office mit Kontakt, Abgleichstand und Rechnungsplan")

## Belege der Bauakte

Die Tabelle **Belege** im Reiter **Lexware Office** zeigt die Belege, die Sie dieser Bauakte zugeordnet haben. Die
Zuordnung liegt nur in EstrichONE; in Lexware Office ändert sich dadurch nichts.

**Beleg zuordnen** öffnet die Belege des Kunden der Bauakte. Ist der Kunde nicht mit Lexware Office verknüpft, sucht
EstrichONE unter den neuesten Belegen aus Lexware Office.

- Oben unter **Vorschläge** stehen die Belege, die zu dieser Bauakte passen, jeweils mit einem kurzen Grund:
  **Nennt diese Bauakte** (Bauaktennummer im Beleg), **Adresse stimmt überein** (Straße und Hausnummer der Baustelle),
  **Straße stimmt überein**, **PLZ und Ort stimmen überein**, **Kunde stimmt überein** (verknüpfter Lexware-Kontakt),
  **Kundenname stimmt überein** und **Bauvorhaben im Text**. Es lohnt sich deshalb, die Bauaktennummer oder die
  Baustellenadresse in Lexware Office in den Beleg zu schreiben. Zugeordnet wird trotzdem erst mit Ihrem Klick auf
  **Zuordnen**.
- Darunter folgen die übrigen Belege des Kunden. Belege, die bereits einer Bauakte zugeordnet sind, schlägt EstrichONE
  nicht vor.
- Über das Suchfeld finden Sie einen Beleg mit seiner Belegnummer, auch wenn er zu einem anderen Kontakt gehört.
- Ein Beleg gehört zu genau einer Bauakte. **Weitere Aktionen** am Zeilenende → **Zuordnung zur Bauakte lösen** löst die
  Zuordnung wieder.

**In den Apps** (iPhone, iPad, Android) ordnen Benutzer mit dem Recht **Belege zuordnen und Kunden verknüpfen** Belege
ebenfalls zu: Zeile **Lexware Office** der Bauakte antippen, dann **Beleg zuordnen**. Die Vorschläge stehen oben mit
ihrem Grund, das Suchfeld findet Belege über die Nummer. Die Zuordnung lösen Sie auf dem iPhone und iPad durch Wischen
nach links über den Beleg, unter Android mit dem Symbol am Zeilenende. Dafür braucht die App eine Verbindung zum Server.

**Automatisch zuordnen:** Ist unter **Verwaltung › Integrationen › Lexware Office** der Schalter **Belege automatisch
zuordnen** an (Vorgabe), ordnet EstrichONE sichere Belege selbst zu: Belege, die Sie in EstrichONE erstellt haben, Belege
mit der Bauaktennummer im Text, wenn der Kunde dieser Bauakte verknüpft ist, und Belege, die an einem bereits zugeordneten
Beleg hängen (zum Beispiel die Gutschrift zur Rechnung). Mit dem zweiten Schalter **Einzige offene Bauakte des Kunden**
(Vorgabe aus) ordnet EstrichONE auch zu, wenn der Kunde genau eine offene Bauakte hat und das Belegdatum passt. Kommen
mehrere Bauakten in Frage, ordnet EstrichONE nie selbst zu, sondern zeigt den Beleg weiter als Vorschlag. Automatisch
zugeordnete Belege tragen in der Tabelle den Grund. Heben Sie eine solche Zuordnung auf, merkt sich EstrichONE das und
ordnet den Beleg nicht erneut zu. Die zuletzt automatisch zugeordneten Belege sehen Sie in den Einstellungen.

### Belegvorschläge prüfen {#belegvorschlaege}

Hat ein Kunde gerade eine offene Bauakte und liegt in Lexware Office ein neuer Beleg für ihn vor, bei dem die
Bauaktennummer oder ein anderer sicherer Bezug fehlt, ordnet EstrichONE ihn nicht selbst zu. Der Beleg erscheint unter
**Auftragsbearbeitung** → **Belegvorschläge**. Die Zahl im Menü nennt die Belege, die noch zu prüfen sind.

![Belegvorschläge](bilder/belegvorschlaege.png "Belege ohne sicheren Bezug mit vorgeschlagener Bauakte und Grund")

- EstrichONE wählt die Bauakte vor, die am besten passt, und nennt den Grund, zum Beispiel **Adresse stimmt überein** oder
  **Einzige offene Bauakte des Kunden**. Passen mehrere gleich gut, wählen Sie die Bauakte selbst.
- **Übernehmen** ordnet den Beleg der gewählten Bauakte zu. Vorher geschieht nichts. Ein Klick auf den Beleg zeigt ihn als PDF.
- **Ablehnen** nimmt den Beleg aus der Liste. Er wird nicht mehr vorgeschlagen und nicht automatisch zugeordnet. Unter
  **Abgelehnt** holt **Wieder vorschlagen** ihn zurück.
- **Jetzt prüfen** holt neue Belege sofort, sonst geschieht das regelmäßig im Hintergrund. Je Lauf prüft EstrichONE höchstens
  20 Belege einzeln, bei vielen Belegen dauert es deshalb mehrere Läufe.

Vorgeschlagen werden Belege von Kunden, die mit Lexware Office verknüpft sind. Entwürfe und stornierte Belege bleiben außen
vor, ebenso Belege, die mehr als 90 Tage älter als die Bauakte sind, außer Adresse oder Bauvorhaben passen. Ist **Belege
automatisch zuordnen** ausgeschaltet, erscheinen auch sichere Belege hier.

In der Bauakte weist der Reiter **Lexware Office** auf offene Vorschläge des Kunden hin.

**Wer sieht das?** Ab Werk nur Administratoren. Sollen weitere Personen prüfen, geben Sie ihrer Rolle unter **Verwaltung** →
**Rollen** das Recht **Belegvorschläge prüfen**.

![Belege im Reiter Lexware Office](bilder/lexware-rechnungen.png "Tabelle Belege mit Status und Aktionen")

Die Tabelle zeigt je Beleg Art, Nummer, Betreff, Datum, Fälligkeit bzw. Gültigkeit, Netto- und Bruttobetrag und den
Status, jeweils in einer Zeile. Lange Angaben werden gekürzt, der volle Text steht im Hinweis. Ist wenig Platz, entfällt
zuerst der Betreff (er steht dann im Hinweis an der Nummer), bei sehr schmaler Ansicht rücken Netto, Frist und Datum in
eine zweite Zeile. Hinweise wie „automatisch zugeordnet“ oder ein Fehler beim Abgleich erscheinen als Symbol neben dem
Status. Die Aktionen stehen immer vollständig sichtbar in der letzten Spalte:

- Das PDF-Symbol oder ein Klick auf die Zeile zeigt den Beleg als PDF (nicht bei Entwürfen).
- **Weitere Aktionen** (Symbol mit drei Punkten) bietet **PDF herunterladen**, **In Lexware Office öffnen** und, mit dem
  Recht **Belege zuordnen und Kunden verknüpfen**, **Zuordnung zur Bauakte lösen**.

Die Status bedeuten:

| Status | Bedeutung |
|---|---|
| Entwurf | in Lexware Office noch nicht abgeschlossen |
| Offen | abgeschlossen, Rechnung noch nicht bezahlt bzw. Angebot noch nicht entschieden |
| Überfällig | Rechnung offen und die Fälligkeit ist überschritten |
| Bezahlt | Zahlung in Lexware Office verbucht |
| Angenommen, Abgelehnt | Entscheidung zum Angebot in Lexware Office |
| Storniert | in Lexware Office storniert |
| Erstellt | Auftragsbestätigung bzw. Lieferschein ist in Lexware Office festgeschrieben (ohne Zahlungsbedeutung) |

„Offen“, „Überfällig“ und „Bezahlt“ gibt es nur bei Rechnungen und Gutschriften, „Offen“ beim Angebot heißt: noch nicht
angenommen. Auftragsbestätigungen und Lieferscheine zählen nie zu offenen Beträgen. Lieferscheine aus Lexware Office
erscheinen als eigene Belegart **Lieferschein** (nur Anzeige).

Unter der Tabelle fasst eine Zeile die Summen zusammen, zum Beispiel offene und bezahlte Rechnungen.

EstrichONE gleicht den Status beim Öffnen des Reiters mit Lexware Office ab, frühestens wieder nach einigen Minuten.
**Aktualisieren** gleicht sofort ab. Ist Lexware Office nicht erreichbar, sehen Sie den zuletzt gespeicherten Stand mit
einem Hinweis. **In Lexware Office öffnen** führt zum Beleg; dort bearbeiten, versenden und buchen Sie ihn.

## Beleg als PDF

Am Kunden, in der Bauakte, bei den Eingangsbelegen und im Belegeditor des Verkaufs (**Vorschau**) zeigt **PDF anzeigen** den
Beleg direkt in EstrichONE, so wie Lexware Office ihn erzeugt hat. In der Vorschau stehen wie bei der Materialliste
**Herunterladen**, **In neuem Tab öffnen**, **In Lexware öffnen** und **Schließen**. Am Kunden lädt das Symbol neben
**PDF anzeigen** die Datei ohne Vorschau herunter, in der Bauakte **Weitere Aktionen** → **PDF herunterladen**. In den Apps öffnet ein Tipp auf den Beleg im Abschnitt Lexware Office der Bauakte das PDF.

![Beleg als PDF](bilder/lexware-beleg-pdf.png "Rechnung aus Lexware Office als PDF in der Vorschau")

- Das gilt für alle Belegarten (Angebote, Auftragsbestätigungen, Rechnungen, Gutschriften, Lieferscheine und
  Eingangsbelege) und auch dann, wenn Belege in Lexware Office statt in EstrichONE erstellt werden.
- Für Entwürfe stellt Lexware Office kein PDF bereit. Die Schaltflächen sind dann nicht wählbar.
- Ohne das Recht **Beleg-PDF öffnen** fehlen die Schaltflächen für das PDF; in den Apps erscheint beim Tippen ein Hinweis.
- EstrichONE holt das PDF bei jedem Öffnen aus Lexware Office und speichert es nicht. Sie sehen also immer den
  aktuellen Stand.
- Eingangsbelege, die in Lexware Office als Foto oder Scan (JPG, PNG) oder aus mehreren Dateien bestehen, zeigt
  EstrichONE als ein PDF mit allen Seiten an. E-Rechnungen (XML) erscheinen in der Darstellung von Lexware Office.
- **In neuem Tab öffnen** funktioniert auch nach längerer Pause: EstrichONE erneuert die Anmeldung vorher still.
  Blockiert der Browser den Tab, erscheint ein Hinweis; erlauben Sie dann Pop-ups für EstrichONE.
- Kann das PDF nicht abgerufen werden, nennt eine Meldung den Grund. **In Lexware öffnen** führt weiterhin zum Beleg.

![Beleg zuordnen](bilder/lexware-beleg-zuordnen.png "Dialog Beleg zuordnen mit Vorschlägen und Grund")

## Artikel und Leistungen

Unter **Material** → **Artikel und Leistungen** pflegen Sie die Verkaufsartikel und Leistungen, die in Angeboten stehen:
Bezeichnung, Art (Leistung oder Material), Artikelnummer, Einheit, Preis netto und Steuersatz. Ein Eintrag lässt sich
mit einem Artikel des Materialstamms verknüpfen; der Materialstamm selbst führt weiter Einkaufspreise und Lieferanten.

Die Liste hat oben eine Filterleiste: Suche, Art, Einheit, Abgleich mit Lexware Office und Aktiv (Vorgabe: nur aktive
Einträge). **Sortieren** sortiert nach jeder Spalte, auch nach dem Preis brutto. Ein Klick auf eine Zeile öffnet die
Objektseite mit Preis netto, Umsatzsteuer und brutto und dem Abgleichstand; dort finden Sie **Bearbeiten**,
**Duplizieren** und **Inaktiv setzen**. Gelöscht wird ein Eintrag nicht: Inaktive Einträge bleiben erhalten und werden in
Belegen nicht mehr vorgeschlagen.

- **Anlegen:** Einheit m² und 19 Prozent Umsatzsteuer sind vorbelegt. Den Preis geben Sie netto oder brutto ein; der
  andere Wert wird sofort umgerechnet, gespeichert wird netto.
- **Preise ändern:** Wählen Sie in der Liste mehrere Einträge aus und ändern Sie die Preise um einen Prozentsatz, auf
  Cent, 10 Cent oder ganze Euro gerundet. Eine Vorschau zeigt alten und neuen Preis, bevor Sie übernehmen.

Mit dem Modul **Lexware Office: Artikel** (Systemeinstellungen, Module; setzt Lexware Office voraus, nach der
Installation aus) gleicht EstrichONE diese Einträge mit den Artikeln in Lexware Office ab. Die Richtung wählen Sie unter
**Verwaltung** → **Integrationen** → **Lexware Office** bei **Artikel abgleichen**:

| Richtung | Wirkung |
|---|---|
| Aus Lexware Office nach EstrichONE (Vorgabe) | Neue Artikel aus Lexware Office werden übernommen, Änderungen dort nachgezogen. In Lexware Office ändert EstrichONE nichts. |
| Beide Richtungen | Zusätzlich legt EstrichONE neue Einträge in Lexware Office an und überträgt Änderungen dorthin. |
| Aus | Kein Abgleich. Artikel und Leistungen bleiben in EstrichONE nutzbar. |

Der Abgleich läuft regelmäßig im Hintergrund; mit **Jetzt abgleichen** sofort. Gelöscht wird nie, weder in EstrichONE
noch in Lexware Office. Ein Artikel, den es in Lexware Office nicht mehr gibt, bleibt in EstrichONE und ist gekennzeichnet.

- **Mögliche Dubletten:** Hat ein Artikel aus Lexware Office dieselbe Artikelnummer oder dieselbe Bezeichnung wie ein
  Eintrag in EstrichONE, übernimmt EstrichONE ihn nicht automatisch. Er steht unter der Liste zur Entscheidung:
  **Verknüpfen** oder **Trotzdem übernehmen**.
- **Abweichungen:** Haben beide Seiten ein Feld unterschiedlich geändert, oder geht eine Änderung wegen der Richtung
  nicht nach Lexware Office, zeigt die Spalte „Abgleich mit Lexware Office“ **Abweichungen**. Über die Schaltfläche
  entscheiden Sie je Feld.

![Artikel und Leistungen](bilder/lexware-artikel.png "Material, Artikel und Leistungen mit Abgleichstand")

## Materialstamm abgleichen

Neben **Artikel und Leistungen** lässt sich auch der Materialstamm (**Material** → **Materialstamm**) direkt mit den
Artikeln der Art **Ware** in Lexware Office abgleichen. Leistungen gehören nicht in den Materialstamm; sie pflegen Sie
weiter unter **Artikel und Leistungen**. Die Verknüpfung erfolgt über die Kennung des Artikels in Lexware Office.

### Welche Felder abgeglichen werden

| Material in EstrichONE | Artikel in Lexware Office |
|---|---|
| Bezeichnung | Bezeichnung |
| Beschreibung (mehrzeilig) | Beschreibung |
| Artikelnummer | Artikelnummer |
| Einheit | Einheit |
| Verkaufspreis je Einheit (netto) | Preis netto |
| Steuersatz | Steuersatz |

Die Art ist immer **Ware**. Einkaufspreis, Lieferant, Kategorie und Hinweise bleiben nur in EstrichONE; der
Einkaufspreis geht nie nach Lexware Office. Den Verkaufspreis, den Steuersatz und die Beschreibung pflegen Sie im
Material unter **Verkauf**.

Die **Artikelnummer** des Materials ist die Artikelnummer in Lexware Office: Übernommene Artikel bringen ihre Nummer
mit, und spätere Änderungen gehen wie die übrigen Felder in beide Richtungen. Ist die Artikelnummer auf beiden Seiten
leer, trägt EstrichONE die Materialnummer auf beiden Seiten ein. Die Materialnummer selbst vergibt EstrichONE immer aus
dem Nummernkreis; sie wird nie aus Lexware Office überschrieben.

**Beschreibungen mit Zeilenumbrüchen** bleiben erhalten, in beiden Richtungen. Zeilenumbrüche aus Lexware Office (auch
als HTML-Umbruch) erscheinen in EstrichONE als eigene Zeilen, in der Liste, im Formular und in Dokumenten. Nur
Leerzeichen am Zeilenende und mehrere Leerzeilen hintereinander fasst EstrichONE zusammen; ein Unterschied allein darin
gilt nicht als Änderung.

### Materialabgleich als Grundeinstellung

Unter **Verwaltung** → **Integrationen** → **Lexware Office** legen Sie im Abschnitt **Material** bei
**Materialabgleich** fest, wann EstrichONE abgleicht:

| Einstellung | Wirkung |
|---|---|
| Aus (Vorgabe) | kein Abgleich von selbst; **Jetzt abgleichen** startet ihn von Hand |
| Alle 2 Stunden | ein vollständiger Abgleich alle 2 Stunden im Hintergrund |
| Sofort bei Änderungen | Geänderte Materialien gehen wenige Sekunden nach dem Speichern nach Lexware Office. Etwa alle 15 Minuten folgt ein vollständiger Abgleich, der auch Änderungen aus Lexware Office holt. |

Es gilt dieselbe Regel wie beim Kundenabgleich: Hat nur eine Seite ein Feld geändert, gilt diese Änderung. Haben beide
Seiten dasselbe Feld unterschiedlich geändert, gewinnt keine Seite; das Feld erscheint am Material als **Abweichung**,
und Sie entscheiden. Ist ein Feld auf einer Seite leer (zum Beispiel noch kein Verkaufspreis in EstrichONE), füllt der
Abgleich es mit dem Wert der anderen Seite. Gelöscht oder archiviert wird nie etwas, weder in EstrichONE noch in Lexware
Office. Ist ein Artikel in Lexware Office archiviert oder nicht mehr vorhanden, zeigt das Material das an, und es wird
nichts geschrieben.

Mit **Neue Materialien in Lexware Office anlegen** (zunächst aus) legt der Abgleich Materialien, die nach dem Einschalten
angelegt werden, in Lexware Office als Ware an und verknüpft sie. Vorhandene Materialien werden nicht nachträglich
angelegt. Gibt es in Lexware Office schon einen Artikel mit gleicher Artikelnummer oder Bezeichnung, wird nichts
angelegt; das zählt im Ergebnis als mögliche Dublette, und Sie entscheiden am Material.

Unter der Auswahl stehen **Letzter Abgleich** mit Zeitpunkt und Ergebnis (zum Beispiel „2 Artikel aktualisiert,
1 Abweichung offen“), die Zahl der verknüpften Materialien, der nächste vollständige Abgleich und der Stand der lokalen
Artikelliste. **Jetzt abgleichen** speichert die Einstellungen und startet einen vollständigen Abgleich im Hintergrund;
es läuft höchstens einer zugleich. Ist der Materialabgleich eingeschaltet, hält EstrichONE eine Kopie der Artikelliste aus
Lexware Office (höchstens drei Stunden alt), damit Übernahme und Prüfungen nicht jedes Mal die ganze Liste laden. Jeder
Abgleich von Hand und jeder, der etwas geändert hat oder fehlgeschlagen ist, steht im Protokoll.

Dafür benötigen Sie das Recht **Lexware Office einrichten**.

![Materialabgleich in den Einstellungen](bilder/lexware-materialabgleich.png "Materialabgleich alle 2 Stunden mit letztem Abgleich und Jetzt abgleichen")

### Material aus Lexware Office übernehmen

Im Materialstamm öffnet **Aus Lexware übernehmen** eine Vorschau aller Waren aus Lexware Office. EstrichONE vergleicht
jede Ware mit dem Materialstamm (gleiche Artikelnummer oder Bezeichnung):

- **Neu**: kein passendes Material. Diese Zeilen sind vorausgewählt.
- **Mögliche Dublette**: Ein Material passt (der Grund steht daneben). Unter **Übernehmen als** wählen Sie **Mit Treffer
  verknüpfen** oder **Trotzdem neu anlegen**.
- **Bereits verknüpft**: wird nicht noch einmal übernommen.

Das Häkchen im Tabellenkopf wählt alle angezeigten Zeilen aus oder ab. **Ausgewählte übernehmen** übernimmt die Auswahl.
**Alle übernehmen** legt mit einem Klick alle neuen Waren als Material an, unabhängig von der Auswahl; mögliche Dubletten
bleiben dabei stehen. Übernommene Materialien erhalten eine Nummer aus dem Nummernkreis, die Kategorie „Sonstiges“ und
Bezeichnung, Beschreibung, Einheit, Verkaufspreis und Steuersatz aus Lexware Office. Die Übernahme lässt sich gefahrlos
wiederholen; nichts wird doppelt angelegt.

### Am Material

Ist Lexware Office eingeschaltet, zeigt der Materialstamm in der Spalte **Lexware Office** den Stand je Material. Ein
Klick darauf öffnet den Abgleich des Materials: Abweichungen je Feld mit **EstrichONE** oder **Lexware** entscheiden,
mit einer vorhandenen Ware verknüpfen, **In Lexware Office anlegen** (bei einem ähnlichen Artikel erst nach Rückfrage)
oder **Verknüpfung lösen**. Beim Verknüpfen überschreibt EstrichONE nichts: Unterschiedliche Werte stehen danach als
Abweichung zur Entscheidung, leere Felder werden gefüllt.

Übernehmen, verknüpfen, anlegen und Abweichungen entscheiden erfordern die Rechte **Material mit Lexware abgleichen**
und **Material bestellen**. Bestehende Rollen, die Material verwalten und Kunden aus Lexware übernehmen durften, erhalten
das neue Recht beim Update automatisch.

Hinweis: Ist zusätzlich das Modul **Lexware Office: Artikel** eingeschaltet, kann derselbe Artikel in Lexware Office mit
einem Eintrag unter **Artikel und Leistungen** und mit einem Material verknüpft sein. Beide Abgleiche schreiben nur nach
frischem Lesen mit Versionsprüfung und nach derselben Regel; Änderungen kommen so in beiden an. Gelöscht wird über die
Schnittstelle nie ein Artikel.

## Verkauf

Mit dem Modul **Verkauf** (setzt Lexware Office voraus, nach dem Update aus) erfassen Sie Belege in EstrichONE und senden
sie an Lexware Office. Die Belegarten schalten Sie unter **Verwaltung › Module** einzeln zu: **Verkauf: Angebote**,
**Verkauf: Auftragsbestätigungen**, **Verkauf: Rechnungen** (auch Abschlags- und Schlussrechnungen), **Verkauf:
Gutschriften**, **Verkauf: Zahlungen und Mahnstufe** und **Verkauf: Festschreiben aus EstrichONE**. Das frühere Modul
„Angebote (Beta)“ ist darin aufgegangen; vorhandene Angebote bleiben erhalten.

Rechte gibt es je Belegart: **ansehen**, **erfassen** und **festschreiben** (Gruppe Verkauf unter Benutzer und Rechte).
Festschreiben ist zusätzlich an das Modul gebunden und standardmäßig aus.

### Übersicht

Unter **Verkauf** in der Seitennavigation stehen alle Belege wie in Lexware Office: Reiter je Belegart, darüber Umschalter
für den Status (Entwurf, Offen, Überfällig, Bezahlt, Angenommen, Abgelehnt), eine Suche und die Filter Kunde und Bauakte.
Die Tabelle zeigt Nummer, Kunde, Bauakte, Datum, Fälligkeit, netto, brutto, offenen Betrag und Status; darunter steht die
Summe der Auswahl als Textzeile. Ein Klick öffnet den Beleg im Belegeditor, Belege, die nur in Lexware Office erfasst
wurden, öffnen sich dort. **Neuer Beleg** fragt nach Kunde und optional Bauakte.

![Übersicht Verkauf](bilder/verkauf-uebersicht.png "Übersicht mit Reitern, Status und Summenzeile")

### Belegeditor

Der Belegeditor ist eine Objektseite mit festem Kopf (Belegart, Status, Kunde, Bauakte, Beträge) und den Abschnitten:

- **Kopfdaten:** Kunde mit Anschrift und Kundennummer, Bauakte, Nummer („wird automatisch vergeben“, die Nummer vergibt
  Lexware Office), Belegdatum (leer heißt Tag des Sendens), beim Angebot **Gültig bis**, sonst **Leistungsdatum bzw.
  Beginn** und **Ende des Leistungszeitraums**, Titel, Zahlungsbedingung und Steuerart. Pflichtfelder sind markiert.
- **Positionen:** Bearbeitung direkt in der Zeile (Bezeichnung mit Beschreibung, Menge, Einheit, Einzelpreis netto,
  Umsatzsteuer, Rabatt, Betrag). Unter der Tabelle steht die Eingabezeile **Artikel suchen oder neue Position eingeben**:
  Tippen zeigt passende Artikel und Leistungen, Enter übernimmt die Eingabe als neue Position. Die Leiste darüber bietet
  **Vorschläge aus der Bauakte** (Fläche aus „Räume und Flächen“ bzw. Kennwerten, Regiestunden aus den Einsätzen),
  **Artikel suchen**, **Position hinzufügen**, **Textposition**, **Zwischensumme** sowie Nach oben, Nach unten und Löschen
  für die ausgewählten Positionen.
- **Texte:** Einleitungstext und Schlusstext.
- **Summen:** netto je Steuersatz, Umsatzsteuer und brutto, live gerechnet.
- **Belegkette und Zahlungen:** Angebot, Auftragsbestätigung, Abschläge, Schlussrechnung und Gutschrift mit Stand; bei
  Rechnungen der offene Betrag aus Lexware Office.

In der Fußleiste: **Speichern** (auch mit Strg und S), **Vorschau** (PDF aus Lexware Office, sobald der Beleg dort
festgeschrieben ist), **An Lexware Office senden** (als Entwurf), **Festschreiben** (mit Modul und Recht, nach
ausdrücklicher Bestätigung; Lexware Office vergibt dann die Nummer) und **Weitere**: Duplizieren, in Auftragsbestätigung
oder Rechnung umwandeln, Gutschrift zur Rechnung, Verwerfen.

Nach dem Senden gilt der Beleg in Lexware Office. Lexware Office erlaubt keine Änderung über die Schnittstelle; ändern
Sie den Beleg dort (**In Lexware öffnen**). Mehrfaches Senden legt keinen zweiten Beleg an.

![Belegeditor Angebot](bilder/verkauf-angebot.png "Angebot im Belegeditor")

### Rechnungsplan in der Bauakte

In der Bauakte zeigt der Reiter **Lexware Office** unter dem Kontakt den **Rechnungsplan**: Auftragssumme (aus der
Auftragsbestätigung bzw. dem angenommenen Angebot), Abschläge, bezahlt, offen und noch nicht berechnet als Textzeile und
als schlichter Balken. Daneben:

- **Angebot erstellen** öffnet ein neues Angebot zur Bauakte.
- **Abschlag erstellen** schlägt den Prozentsatz nach Leistungsstand vor (eingebrachte Fläche laut „Räume und Flächen“
  abzüglich bisheriger Abschläge). Sie können einen anderen Prozentsatz oder einen festen Betrag wählen.
- **Schlussrechnung erstellen** übernimmt alle Positionen des Auftrags und zieht bisherige Abschläge als eigene Zeilen mit
  Nummer und Datum ab.

Abschlags- und Schlussrechnungen sind in Lexware Office normale Rechnungen mit klarer Bezeichnung; Lexware Office legt
über die Schnittstelle keine eigenen Abschlagsrechnungen an. Der Kunde der Bauakte muss mit Lexware Office verknüpft
sein; sonst nennt EstrichONE den Weg zum Verknüpfen.

![Rechnungsplan](bilder/verkauf-rechnungsplan.png "Rechnungsplan der Bauakte")

![Schlussrechnung mit Abzügen](bilder/verkauf-schlussrechnung.png "Schlussrechnung mit Abzug des Abschlags")

### Wenn Lexware Office einen Beleg ablehnt

Lehnt Lexware Office Angaben ab, zeigt EstrichONE eine verständliche Meldung auf Deutsch, wo möglich mit dem betroffenen
Feld bzw. der Position (zum Beispiel „Position 3: Die Einheit fehlt.“). Den Originaltext von Lexware Office sehen Sie bei
Bedarf unter **Technische Einzelheiten**. Danach können Sie den Entwurf bearbeiten und erneut senden; ein bereits
angelegtes Angebot wird nicht doppelt angelegt.

Für bekannte Fälle bietet EstrichONE die Behebung direkt an. Lässt Lexware Office die Steuerart Bauleistung nach § 13b
UStG für Ihr Unternehmen nicht zu, lautet die Meldung: „Lexware Office lässt die Steuerart Bauleistung nach § 13b UStG
für Ihr Unternehmen nicht zu. Prüfen Sie die Steuereinstellungen in Lexware Office oder senden Sie das Angebot mit der
Steuerart Netto.“ Die Schaltfläche **Steuerart Netto übernehmen und erneut senden** ändert die Steuerart, speichert und
sendet in einem Schritt.

EstrichONE merkt sich die Ablehnung je Belegart. Die Steuerart erscheint danach in der Auswahl ausgegraut, mit einem
Hinweis darunter. Haben Sie die Steuereinstellungen in Lexware Office geändert, wählen Sie unter **Verwaltung ›
Integrationen › Lexware Office** im Abschnitt **Steuerarten** die Schaltfläche **Erlaubte Steuerarten erneut prüfen**.
EstrichONE liest dabei das Profil Ihres Unternehmens und bietet alle Steuerarten wieder an.

![Fehler beheben](bilder/lexware-fehler-13b.png "Ablehnung der Steuerart § 13b mit direkter Behebung")

## Eingangsbelege

Unter **Büro › Eingangsbelege** sehen Sie die Rechnungen und Gutschriften Ihrer Lieferanten aus Lexware Office. Das Modul
schalten Sie unter **Verwaltung › Module** ein; dafür muss Lexware Office eingerichtet sein. Wer Belege hochladen und
zuordnen darf, legen Sie mit dem Recht **Eingangsbelege hochladen, an Lexware Office weitergeben und Bauakten zuordnen**
fest.

### Belege der Lieferanten zuordnen

Die Liste zeigt Nummer, Lieferant, Bauakte, Datum, Fälligkeit, Betrag, offenen Betrag und Status. Suchen und filtern Sie
nach Lieferant und Bauakte; mit **ohne Bauakte** finden Sie alle Belege, die noch keiner Baustelle zugeordnet sind. Unter der
Tabelle steht die Summe der Auswahl. Tippen Sie auf einen Beleg, wählen Sie die Bauakte und speichern Sie. Heißt der
Lieferant im Materialstamm genauso wie in Lexware Office, ist er automatisch verknüpft; sonst wählen Sie ihn im selben Dialog.

In der Bauakte finden Sie im Reiter **Lexware Office** unten die Tabelle **Eingangsbelege und Kosten** mit einer Zeile wie
„Erlöse 35.700,00 €, Kosten 11.900,00 €, Differenz 23.800,00 €“. Erlöse sind die zugeordneten Rechnungen abzüglich
Gutschriften, Kosten die zugeordneten Eingangsbelege. Alle Beträge sind brutto, so wie Lexware Office sie liefert.

![Eingangsbelege](bilder/eingangsbelege-liste.png "Eingangsbelege aus Lexware Office mit Filter und Summenzeile")

### Belege hochladen

Neue Belege laden Sie mit **Beleg hochladen** hoch oder ziehen die Dateien auf die Liste bzw. in der Bauakte auf die
Tabelle **Eingangsbelege und Kosten**. Erlaubt sind PDF, Fotos (JPEG oder PNG) und XRechnungen (XML) bis 5 MB je Datei. In
der App öffnen Sie die Bauakte und wählen unten unter **Eingangsbelege** ein Foto oder eine Datei; der Beleg gehört dann zu
dieser Bauakte.

Ist die Datei eine E-Rechnung (XRechnung oder ZUGFeRD), liest EstrichONE sie sofort und zeigt sie übersichtlich an:
Rechnungssteller, Nummer, Datum, Positionen und Summen. Fehlen Pflichtangaben oder stimmen die Summen nicht, steht oben ein
Hinweis mit den fehlenden Angaben. Bitten Sie dann den Lieferanten um eine berichtigte Rechnung. Übergeben können Sie den
Beleg trotzdem.

Mit **An Lexware Office übergeben** geht die Datei an Lexware Office. Dort finden Sie sie unter **Belege**, **zu prüfen**.
Buchen und bezahlen erledigen Sie wie gewohnt in Lexware Office. Danach erscheint der Beleg in der Liste und lässt sich der
Bauakte zuordnen. Jede Datei geht nur einmal an Lexware Office; dieselbe Datei ein zweites Mal hochzuladen ergibt keinen
zweiten Beleg. Solange ein Beleg noch nicht übergeben ist, können Sie ihn verwerfen.

![E-Rechnung](bilder/eingangsbeleg-xrechnung.png "Gelesene XRechnung mit Prüfung, Kopfdaten und Positionen")

## Status der Bauakte aus Lexware Office

Angebote, Auftragsbestätigungen und Rechnungen schalten den Status der Bauakte automatisch weiter. Die Regeln gehören zu
den **automatischen Statuswechseln** und stehen unter **Verwaltung** → **Systemeinstellungen** → **Statuswechsel**
(Vorgabe: an). Sie wirken, sobald das Modul Lexware Office eingeschaltet und eingerichtet ist; ein eigenes Modul ist dafür
nicht mehr nötig.

- **Angebot erstellt:** Ein Angebot wird aus dem Verkauf an Lexware Office gesendet oder aus Lexware Office der Bauakte
  zugeordnet. Eine **Anfrage** wird **Angebot erstellt**.
- **Beauftragt:** Ein zugeordnetes Angebot ist in Lexware Office angenommen, oder eine Auftragsbestätigung ist gesendet
  bzw. zugeordnet. Die Bauakte wird **Beauftragt**.
- **Angebot abgelehnt:** Alle zugeordneten Angebote sind abgelehnt, keines ist offen oder angenommen und es gibt keine
  Auftragsbestätigung.
- **Abgerechnet:** Eine Schluss- oder Einzelrechnung ist im Verkauf gesendet. Eine aus Lexware Office zugeordnete Rechnung
  zählt erst ab **In Ausführung**, weil ihr Zweck (Abschlag oder Schluss) dort nicht erkennbar ist.
- **Zur Abschlussprüfung:** Alle zugeordneten Rechnungen sind bezahlt (mindestens eine, keine offen oder überfällig, keine
  offene Gutschrift), frühestens ab **In Ausführung**. Hinweis: „Rechnungen vollständig bezahlt, bitte prüfen und
  abschließen“.

Die Regeln laufen nach dem Senden, nach dem Zuordnen, beim Öffnen der Bauakte, mit **Aktualisieren** und regelmäßig im
Hintergrund. Sie gehen nur vorwärts: Kein Status wird zurückgesetzt, und eine Bauakte, die jemand schon weitergeschaltet
hat, bleibt unverändert. Bei wichtigen Wechseln erhält die zuständige Person eine Benachrichtigung; der Verlauf vermerkt
„Automatisch: Grund (Lexware Office)“.

**Abschließen bleibt eine bewusste Handlung.** Im Kopf der Bauakte wählen Sie dafür unter **Status** den Status
**Abgeschlossen** oder **Prüfung zurückstellen** (zurück auf **Abgerechnet**). Zurückgestellt kommt die Prüfung erst wieder, wenn sich der
Zahlstand ändert, etwa durch eine weitere bezahlte Rechnung. In der Bauaktenliste zeigt der Reiter **Zur
Abschlussprüfung** alle betroffenen Bauakten; die Apps zeigen den Status in der Bauakte an.

Mit Lexware Office und Artikelabgleich oder Verkauf ist der **Materialstamm** in der Navigation ausgeblendet; **Artikel und
Leistungen** sind dann der Katalog. Unter **Module** lässt er sich wieder einblenden ([Kapitel 9](09-administration.md)).

![Zur Abschlussprüfung](bilder/lexware-abschlusspruefung.png "Kennzeichen und Aktionen im Kopf der Bauakte")

## Fragen

| Frage | Antwort |
|---|---|
| Der Verbindungstest meldet einen abgelehnten Schlüssel. | Erzeugen Sie in Lexware Office einen neuen Schlüssel und hinterlegen Sie ihn. |
| Der Verbindungstest meldet fehlenden Zugriff. | Die Public API ist im gebuchten Tarif nicht enthalten. |
| Der Abschnitt am Kunden oder der Reiter **Lexware Office** in der Bauakte fehlt. | Das Modul ist ausgeschaltet oder Ihrer Rolle fehlt das Recht **Belege und Beträge sehen** im Bereich Lexware Office. |
| Kann ich in EstrichONE eine Rechnung oder ein Angebot schreiben? | Ja, mit dem Modul „Verkauf“. EstrichONE sendet die Belege an Lexware Office; Nummer, Buchhaltung und Archiv bleiben dort. |
| Ein Beleg zeigt „In Lexware Office nicht mehr vorhanden“. | Er wurde dort gelöscht. Lösen Sie die Zuordnung in der Bauakte. |
| Ein Kunde soll nie nach Lexware Office. | Schalten Sie beim Kunden **Mit Lexware Office abgleichen** aus. |
| Was geht an Lexware Office? | Die Daten der Kunden mit eingeschaltetem Abgleich, bei Richtung „Beide Richtungen“ Artikel und Leistungen und im Verkauf die gesendeten Belege. Geändert oder gelöscht wird dort kein Beleg. |
| Ein Artikel aus Lexware Office wurde nicht übernommen. | Es gibt in EstrichONE einen Eintrag mit gleicher Artikelnummer oder Bezeichnung. Entscheiden Sie unter Artikel und Leistungen: verknüpfen oder trotzdem übernehmen. |
| Der Beleg lässt sich nicht senden. | Der Kunde ist nicht mit Lexware Office verknüpft oder Angaben fehlen; die Maske nennt sie. |
| Der gesendete Beleg soll geändert werden. | Ändern Sie ihn in Lexware Office. Der Beleg in EstrichONE ist nach dem Senden schreibgeschützt. |
| Die Bauakte wurde nicht abgeschlossen, obwohl alles bezahlt ist. | Das ist so gewollt: EstrichONE stellt sie nur zur Abschlussprüfung. Schließen Sie sie im Kopf der Bauakte über **Status** ab. |
| Ein neuer Kunde wurde nicht in Lexware Office angelegt. | Es gibt dort einen ähnlichen Kontakt, der Schalter am Kunden ist aus oder die automatische Anlage ist ausgeschaltet. Der Abschnitt Lexware Office am Kunden nennt den Stand. |
| Ein Kunde zeigt „Abweichungen offen“. | Kunde und Kontakt haben unterschiedliche Angaben. Entscheiden Sie am Kunden oder im Kundenabgleich, welcher Wert gilt. |
| Eine Änderung aus Lexware Office ist noch nicht da. | Der Abgleich läuft etwa alle 15 Minuten. **Jetzt abgleichen** am Kunden holt sie sofort. |
| Der Kunde zeigt „In Lexware gelöscht“. | Der Kontakt wurde dort gelöscht oder archiviert, der Kunde hat aber Bauakten und bleibt deshalb erhalten. Lösen Sie die Verknüpfung oder archivieren Sie den Kunden. |
| **PDF anzeigen** ist nicht wählbar. | Der Beleg ist ein Entwurf. Lexware Office stellt das PDF erst nach dem Abschließen bereit. |
