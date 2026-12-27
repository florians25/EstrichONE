# Kunden, Anrufe und Anfragen

## Kundenstamm

**Büro** → **Kunden** ist der Kundenstamm für Bauakten und Anfragen, Privatkunden ebenso wie Firmen,
Bauträger, Architekten und Gemeinden.

![Kundenliste](bilder/kunden.png "Der Kundenstamm mit Filter Firmen/Privat, Sortierung und Suche")

- Die Suche findet Name, Kundennummer, Ort, Telefon, E-Mail und Ansprechpartner.
- **Alle**, **Firmen** und **Privat** filtern nach Art; sortiert wird nach Name, Kundennummer, Ort oder letzter Änderung.
- **Neuer Kunde** legt einen Kunden an. Auch hier prüft EstrichONE beim Speichern auf Dubletten. Die **Kundennummer**
  vergibt EstrichONE automatisch aus dem Nummernkreis; sie lässt sich nicht von Hand eingeben oder ändern. Telefonnummern
  und E-Mail-Adressen stehen je in einer Zeile mit Art, Nummer, optionaler **Bezeichnung** (z. B. „Büro“) und Entfernen.
- **CSV importieren** übernimmt einen vorhandenen Kundenbestand, z. B. aus der bisherigen Software.
- **Rundschreiben** öffnet ein Rundschreiben an alle Kunden, die Sie mit dem Häkchen markiert haben (Abschnitt „Kundenmailings“).
- **Bauakten** in einer Zeile springt zu den Bauakten dieses Kunden.
- Die Auswahl **Aktive / Archivierte / Alle (auch inaktive)** blendet archivierte Kunden ein. Standardmäßig sind nur
  aktive Kunden zu sehen.
- Das Papierkorb-Symbol in einer Zeile bzw. **Löschen/Archivieren** in der Werkzeugleiste (für alle mit Häkchen
  markierten Kunden) löscht oder archiviert Kunden, siehe unten.

### Kundenakte

Ein Klick auf den Namen öffnet die **Kundenakte**. Im Kopf stehen Kundennummer, Anschrift und Telefon sowie
Schaltflächen für **Anrufen**, **E-Mail**, **Bearbeiten** und **Neue Bauakte** (mit diesem Kunden vorbelegt).

![Kundenakte](bilder/kunde-detail.png "Die Kundenakte mit Stammdaten, Bauakten, Dokumenten und Kontakten")

| Abschnitt | Inhalt |
|---|---|
| **Übersicht / Stammdaten** | Art, Anrede und Titel, Geburtstag, bevorzugter Kontaktweg, Website, Rechnungs- und Lieferanschrift, USt-IdNr., Steuernummer, Notiz |
| **Bauakten** | Alle Bauakten des Kunden mit Status, auch Altakten |
| **Dokumente** | Alle Dokumente aus allen Bauakten des Kunden, gegliedert nach Bauakte und Dokumentart; ein Klick öffnet die Vorschau |
| **Kontakte** | Weitere Telefonnummern, E-Mail-Adressen und Ansprechpartner |
| **Verlauf** | Änderungen am Kunden |

### Kunden löschen, archivieren oder anonymisieren {#kunden-loeschen}

**Löschen/Archivieren** in der Kundenakte (oder das Papierkorb-Symbol in der Kundenliste) prüft zuerst, ob am Kunden
noch Daten hängen: Bauakten (auch im Papierkorb), Projektbeteiligungen in fremden Bauakten sowie Anrufe und Anfragen.

| Situation | Was EstrichONE anbietet |
|---|---|
| **Keine verknüpften Daten** (z. B. versehentlich oder doppelt angelegt) | **Endgültig löschen**: Zur Bestätigung tippen Sie die **Kundennummer** ein (ohne Nummer den Namen). Gelöscht werden Stammdaten, Telefonnummern, E-Mail-Adressen, Notiz und Ansprechpartner. Die Kundennummer wird **nie wieder vergeben**. Alternativ: **Stattdessen archivieren**. |
| **Verknüpfte Daten vorhanden** | Löschen ist gesperrt. Der Dialog nennt die Verknüpfungen mit Anzahl je Art (z. B. „2 Bauakten und 1 Anruf oder Anfrage“) und verlinkt die Bauakten. Stattdessen **Archivieren**. |

**Archivieren** setzt den Kunden inaktiv (neue Bauakten, Anfragen oder Projektbeteiligungen mit ihm lehnt EstrichONE ab: „Der Kunde ist archiviert. Bitte zuerst reaktivieren.“; die Dublettenprüfung bietet dafür **Reaktivieren und verwenden**): Er bleibt mit allen Bauakten, Dokumenten und Anrufen erhalten, erscheint aber
nicht mehr in Auswahllisten (Bauaktenanlage, Anrufe, Kundensuche) und in der Kundenliste nur unter **Archivierte**. Die
Kundenakte zeigt dann den Hinweis „Archiviert“; **Reaktivieren** macht den Kunden wieder aktiv. In den Apps verschwindet
ein gelöschter Kunde beim nächsten Abgleich; archivierte Kunden zeigt die App nur mit **Archivierte anzeigen**.

Mit der Mehrfachauswahl (Häkchen) und **Löschen/Archivieren** erledigen Sie mehrere Kunden auf einmal: Kunden ohne
verknüpfte Daten werden gelöscht, alle übrigen archiviert. Zur Bestätigung tippen Sie die Anzahl ein.

**Anonymisieren (DSGVO):** Verlangt ein Kunde mit Altdaten die Löschung seiner personenbezogenen Daten, ersetzt
**Anonymisieren …** Name, Anschriften, Telefon, E-Mail, Notiz und Ansprechpartner durch „Anonymisierter Kunde
600123“, auch in den Projektbeteiligten der Bauakten, in Anrufnotizen (Name, Telefon, E-Mail des Anrufers) und im
E-Mail-Versandprotokoll. Bauakten, Dokumente und Kundennummer bleiben erhalten. Dafür tippen Sie die Kundennummer ein
und bestätigen ausdrücklich, dass sich der Schritt nicht rückgängig machen lässt.

| Recht | Wer es standardmäßig hat | Erlaubt |
|---|---|---|
| `contacts.edit` | Administrator, Büro und Bauleitung | Archivieren und Reaktivieren |
| `contacts.delete` | Administrator, Büro und Bauleitung | Kunden ohne verknüpfte Daten löschen |
| `contacts.anonymize` | nur Administrator | Kunden anonymisieren |

Jeder Schritt steht mit Kundennummer (ohne Namen) im **Protokoll** (`contact.deleted`, `contact.archived`,
`contact.reactivated`, `contact.anonymized`).

> **Hinweis:** Pflegen Sie Telefonnummern im Kundenstamm vollständig. Dann erkennt die Dublettenprüfung bekannte Anrufer
> auch dann, wenn der Name anders geschrieben wird.

## Kundenmailings {#kundenmailings}

**Büro** → **Kundenmailings** zeigt alle E-Mails an Kunden und Beteiligte an einer Stelle. Nötig sind das Recht
**Kundenmailings verwalten** und ein eingerichtetes E-Mail-Konto.

**Postausgang** listet jede E-Mail mit Empfänger, Betreff, Bauakte, Absender und Stand. Suche und Filter grenzen ein.
Fehlgeschlagene E-Mails nennt ein Hinweis oben; **Erneut senden** wiederholt den Versand.

**Rundschreiben** gehen an viele Kunden, jeder erhält eine eigene E-Mail und sieht die anderen Empfänger nicht:

1. **Neues Rundschreiben** wählen, Vorlage oder eigenen Text eingeben. Platzhalter: `{Anrede}`, `{Name}`,
   `{Kundennummer}`, `{Ort}`.
2. **Zweck** festlegen: **Information** (z. B. Betriebsurlaub) oder **Werbung**.
3. Empfänger nach Kundenart, Status der Bauakte, Anlagedatum oder Postleitzahl eingrenzen und einzeln an- oder abwählen.
4. **Vorschau** prüfen und senden, höchstens 500 Kunden je Rundschreiben. Anhänge sind nicht möglich.

**Einwilligung und Sperre.** In der Kundenakte steht bei **Rundschreiben**, ob eine Einwilligung in Werbung vorliegt oder
der Kunde keine Rundschreiben möchte. Gesperrte Kunden erhalten nie ein Rundschreiben. Werbung geht nur an Kunden mit
vermerkter Einwilligung und enthält immer den Hinweis auf das Widerspruchsrecht. E-Mails zu laufenden Aufträgen sind davon
nicht betroffen.

**Vorlagen** speichern Betreff, Text und Zweck für wiederkehrende Rundschreiben.

## Anrufe und Telefon-Schnellerfassung {#anrufe}

Während eines Gesprächs zählt jede Sekunde. Klicken Sie oben in der Kopfzeile auf das **Telefon**-Symbol: Die
**Telefon-Schnellerfassung** öffnet sich mit laufender Gesprächsdauer.

1. **Wer ruft an?**: Name, Firma oder Telefonnummer; bekannte Kunden werden vorgeschlagen.
2. **Rückrufnummer**, **Richtung** (**Eingehend** oder **Ausgehend**) und eine **Notiz**: Worum geht es? Was wurde
   besprochen?
3. Optional **Kunde zuordnen**, **Bauakte zuordnen** und eine **Wiedervorlage am** festlegen.
4. **Speichern (Strg+Enter)**: oder **Als Anfrage speichern**, wenn ein Interessent ein neues Bauvorhaben anfragt.

Der Zeitpunkt des Gesprächsbeginns wird übernommen; Details ergänzen Sie später.

**Büro** → **Anrufe** listet alle Gesprächsnotizen. Fällige Wiedervorlagen sind orange markiert; **Nur
fällige Wiedervorlagen** blendet den Rest aus. Je Eintrag stehen **Erledigt**, **Als Aufgabe in die Bauakte**,
**Bearbeiten** und **Löschen** bereit. **Anruf mit allen Feldern** erfasst einen Anruf ausführlich, **Liste drucken**
erstellt eine PDF-Liste.

![Anrufe](bilder/anrufe.png "Gesprächsnotizen mit Wiedervorlage")

Die Zahl am Telefon-Symbol in der Kopfzeile zeigt, wie viele Wiedervorlagen heute fällig sind.

## Anfragen

**Auftragsbearbeitung** → **Anfragen** führt Anfragen als Vorgänge: **Offen**, **In Bearbeitung**, danach **Bauakte
erstellt** oder **Abgebrochen**. Anfragen kommen aus einem Webformular, aus der Telefon-Schnellerfassung oder werden mit
**Anfrage erfassen** angelegt.

![Anfragen](bilder/anfragen.png "Offene Anfragen mit Kanal und Zuständigkeit")

- **Offen und in Bearbeitung** bzw. **Alle** schaltet die Liste um, **Nur meine** zeigt die eigenen Anfragen.
- **Wartet auf Antwort** steht an Anfragen, zu denen der Kunde geschrieben hat und noch keine Antwort bekommen hat.
- Ein Klick öffnet die Anfrage.

### Anfrage bearbeiten {#anfrage-bearbeiten}

Oben stehen Baustelle, Estrich, Fläche und Wunschtermin, darunter die Register **Anfrage** (Anliegen, Fotos und Pläne),
**Nachrichten** und **Verlauf**. Wartet der Kunde auf Antwort, öffnen sich gleich die Nachrichten. Rechts bleiben interne Notizen, Kontakt und Zuständigkeit immer sichtbar. Fehlen Angaben, nennt ein Hinweis sie; **Ergänzen** öffnet die Eingabe.

![Anfrage](bilder/anfrage.png "Anfrage mit internen Notizen, Kontakt und Zuständigkeit")

- **Bearbeiten** ändert alle Angaben, den Estrich wählen Sie aus einer Liste. Erkennt EstrichONE den Kunden an Telefonnummer oder E-Mail-Adresse, schlägt es ihn
  vor; **Zuordnen** übernimmt ihn.
- **Zuständig** teilt die Anfrage einer Person zu oder gibt sie an die Zentrale zurück.
- Unter **Nachrichten** schreiben Sie dem Kunden. Der Text erscheint im Kundenportal und geht auf Wunsch zusätzlich als E-Mail hinaus. Eine offene
  Anfrage steht danach automatisch auf **In Bearbeitung**.
- **Interne Notizen** stehen oben rechts, die neueste zuerst. **Notiz** fügt eine hinzu. Der Kunde sieht sie nicht.
- Antwortet der Kunde, erhält Ihr Betrieb eine kurze E-Mail mit der Nachricht.
- **In Bauakte umwandeln** fragt zuerst ab, was in der Anfrage fehlt, zum Beispiel Telefon, Fläche oder Wunschtermin. Unbekanntes lassen
  Sie leer. Darunter prüfen Sie Bauvorhaben, Kunde, Adresse und ob bereits ein Auftrag vorliegt.
  Dateien werden auf Wunsch übernommen.
  Darüber steht dauerhaft der Hinweis, aus welcher Anfrage die Bauakte übernommen wurde. Er lässt sich nicht ändern oder entfernen.
  Die Angaben stehen danach direkt in den Feldern der Bauakte: Ansprechpartner, Projektart, Fläche, Estrich, Geschosse,
  Fußbodenheizung, Wunschtermin und jedes eigene Feld des Webformulars, das genauso heißt wie ein Feld der Basisdaten. Nur was
  sich nicht zuordnen lässt, etwa die Nachricht, steht in den Bemerkungen.
- **Weitere** → **Ohne Auftrag abschließen** beendet die Anfrage, sie bleibt unter **Alle** erhalten.
- **Weitere** → **Als Spam melden** sperrt den Absender und löscht diese und seine weiteren Anfragen endgültig, mit Nachrichten, Dateien und E-Mails im
  Versandprotokoll. Weitere Anfragen mit zugeordnetem Kunden bleiben erhalten, umgewandelte lassen sich nicht melden. Bereits
  zugestellte E-Mails in Ihrem Postfach und ältere Datensicherungen erreicht EstrichONE nicht.

Im Seitenmenü steht bei **Anfragen**, wie viele neu sind oder auf Ihre Antwort warten.

### Webformulare {#webformulare}

**Anfragen** → **Webformulare** erstellt Formulare für die eigene Website oder als Link. Jede Eingabe legt sofort eine
Anfrage in EstrichONE an. Zum Ändern ist das Recht **Einstellungen ändern** nötig.

![Webformular bearbeiten](bilder/webformular.png "Formular mit Feldern und Vorschau")

1. Wählen Sie eine Vorlage: **Bauvorhaben anfragen**, **Kontaktformular** oder **Rückrufbitte**.
2. Passen Sie die Felder an: Bezeichnung, Pflicht, Reihenfolge, Beispieltext und Hinweis. **Eigene Frage** ergänzt beliebige Angaben, auch
   als Auswahl, Zahl oder Datum.
3. Unter **Eingang im Betrieb** wählen Sie **Zentrale (keine feste Person)** oder eine zuständige Person und tragen die
   Adressen ein, die jede Anfrage mit allen Angaben und Dateien per E-Mail erhalten, etwa Ihre Info-Adresse. Eine Antwort auf diese E-Mail geht direkt an den Kunden.
4. Unter **Website und Datenschutz** tragen Sie die Adresse Ihrer Website ein. Nur dort lässt sich das Formular einbetten,
   „www“ gilt automatisch mit. Auf anderen Seiten steht ein Hinweis mit der Adresse, die noch fehlt.
5. Nach dem Speichern erhalten Sie den Code für die Website und den direkten Link. Der Code passt die Höhe an und blendet feste
   Leisten Ihrer Website am unteren Rand aus, solange der Kunde am Handy tippt. Stammt Ihr Code aus einer Version vor 1.1.0,
   kopieren Sie ihn einmal neu.

![Formular auf der Website](bilder/webformular-website.png "Eingebettetes Formular auf einer Beispiel-Website")

Formulare ab sieben Feldern teilt EstrichONE in Schritte, etwa Projekt, Kontaktdaten und Nachricht. Maßgeblich ist die
Reihenfolge der Felder. Unter **Aussehen** lässt sich das ausschalten. Eine Auswahl mit bis zu fünf Möglichkeiten
erscheint als Schaltflächen zum Antippen, längere als Liste.

Fehlende oder falsche Angaben zeigt das Formular direkt am Feld. Kunden können bis zu fünf Fotos oder PDF-Dateien
mitschicken (je 5 MB); große Fotos verkleinert das Formular vor dem Senden.

### Schutz vor Werbung und unerwünschten Dateien {#formular-schutz}

Der Schutz ist immer aktiv, einzurichten ist nichts:

- **Dateien**: Angenommen werden nur PDF-Dateien und Bilder (JPEG, PNG, WebP, HEIC). EstrichONE prüft den Inhalt, nicht nur
  den Dateinamen. PDF-Dateien mit Programmcode oder eingebetteten Dateien lehnt das Formular ab, soweit das erkennbar ist. Ein
  Virenscanner auf den Arbeitsplätzen bleibt sinnvoll.
- **Werbung**: Internetadressen sind nur in Nachrichten und eigenen Textfeldern erlaubt, in einer Nachricht höchstens drei.
- **Menge**: Von derselben E-Mail-Adresse nimmt EstrichONE höchstens fünf Anfragen am Tag an. Dieselbe Nachricht legt keine zweite
  Anfrage an. Dazu kommen Grenzen je Formular und je Internetanschluss.
- **Automatische Einträge** von Programmen erkennt das Formular und verwirft sie.
- **Gesperrte Absender**: Neue Eingaben verwirft EstrichONE ohne Hinweis an den Absender. Die Liste steht unter **Webformulare**,
  dort lässt sich eine Sperre wieder aufheben.

Wird etwas abgelehnt, steht der Grund im Formular, die übrigen Eingaben bleiben erhalten.

### Wartung und Update {#formular-wartung}

![Formular bei Wartung](bilder/formular-wartung.png "Oben die Ankündigung im Formular, unten die Seite während der Wartung")

Steht innerhalb einer Stunde eine Wartung oder ein Update bevor, zeigen Formular und Kundenportal einen Hinweis mit
Uhrzeit. Währenddessen sehen Kunden statt des Formulars die Seite „Wartungsarbeiten“ mit der Bitte, die Anfrage direkt
per E-Mail zu senden, dazu **E-Mail** und **Telefon** des Betriebs. Das gilt auch für das Formular auf Ihrer Website. Die
Seite lädt von selbst neu, sobald alles wieder verfügbar ist.

E-Mail und Telefon stammen aus **Verwaltung** → **Systemeinstellungen** → **Firma**. Prüfen Sie dort die Adresse, bevor Sie ein Formular
veröffentlichen.

### Bestätigung und Kundenportal {#statusseite}

![E-Mails zur Anfrage](bilder/anfrage-mails.png "Links die Bestätigung an den Kunden, rechts die E-Mail an den Betrieb")

![Kundenportal](bilder/kundenportal.png "Kundenportal mit Stand, Nachrichten und Eckdaten")

- **Kundenportal**: Der Kunde sieht über einen persönlichen Link Anfragenummer, Stand, Eckdaten, die Namen seiner Dateien
  und Ihre Nachrichten und kann selbst schreiben, auf Wunsch mit einem Wunschtermin aus dem Kalender. Dazu stehen dort
alle Angaben aus dem Formular mit Kontaktdaten und Nachricht. Interne Notizen, Zuständigkeit und Bauakte erscheinen dort
nicht. **Ausschalten** in der Anfrage macht den Link
  ungültig.
- **Bestätigung per E-Mail**: Der Kunde erhält die Anfragenummer und den Link zum Kundenportal. Ab Werk sendet EstrichONE keine
  automatischen E-Mails an Kunden. Solange die Bestätigung nicht freigegeben ist, zeigt das Formular einen Hinweis mit
  **Freigeben**; dieselbe Einstellung steht unter **System** → **E-Mail** → **Automatische E-Mails**.
- **Nachricht bei neuem Stand**: Der Kunde erhält eine E-Mail mit Link zum Kundenportal, sobald seine Anfrage in
  Bearbeitung, in eine Bauakte übernommen oder abgeschlossen ist. Das gilt für Anfragen aus Webformularen und für Anfragen
  mit eingeschaltetem Kundenportal, jeweils mit E-Mail-Adresse. Freigeben lässt es sich in der Anfrage unter
  **Bearbeitung** oder unter **System** → **E-Mail** → **Automatische E-Mails** („Stand der Anfrage“). Beim Umwandeln und
  Abschließen können Sie die E-Mail im Einzelfall ausschalten. Notizen und Zuständigkeit lösen keine E-Mail aus.

### Kundenportal mit Anmeldung {#kundenportal-anmeldung}

Auf Wunsch erhalten Kunden einen eigenen Zugang. Unter `/kunde` sehen sie ihre freigegebenen Baustellen mit Stand, Terminen, Unterlagen
und Fotos, schreiben Ihnen Nachrichten und finden offene Freigaben und ihre Anfragen. Das Modul **Kundenportal mit Anmeldung** ist ab
Werk aus und lässt sich unter **System** → **Module** einschalten. Nötig ist das Recht **Kundenportal verwalten**.

![Kundenportal, Übersicht](bilder/kundenportal-uebersicht.png "So sieht der Kunde seine Baustellen")

1. **Zugang anlegen:** Öffnen Sie den Kunden, Abschnitt **Kundenportal**, und wählen Sie **Zugang anlegen**. Mit Haken bei **Einladung per
   E-Mail senden** erhält der Kunde einen Link, ohne Haken geben Sie den angezeigten Link selbst weiter. Er gilt sieben Tage. Das Passwort
   wählt der Kunde.
2. **Bauakte freigeben:** Öffnen Sie die Bauakte, Reiter **Kundenportal**, und wählen Sie **Für den Kunden freigeben**. Tragen Sie
   Hinweise und Termine ein und wählen Sie Dokumente und Fotos aus. Die Einsatzplanung erscheint nicht von selbst.
3. **Nachrichten beantworten:** Der Verlauf steht als Chat im Reiter, Kunde links, Büro rechts, das Eingabefeld direkt darunter. Schreibt der Kunde, erhält die zuständige Person der Bauakte eine Benachrichtigung. Dateien des Kunden liegen in
   der Bauakte, Dokumente im Ordner **Kundenportal**.

4. **Kunden informieren:** Speichern Sie eine Freigabe oder antworten Sie, erhält der Kunde automatisch eine E-Mail. Darin steht, was neu
   ist, zum Beispiel der geänderte Termin mit altem und neuem Datum oder der Name des neuen Dokuments. Auch ein neuer Stand der
   Baustelle wird gemeldet, zehn Minuten nach der Änderung. Hat sich für den Kunden nichts geändert, geht keine E-Mail hinaus.

Möchten Sie über eine einzelne Änderung nicht informieren, nehmen Sie beim Speichern den Haken bei **Auch über diese Änderung
informieren** heraus. Ganz ausschalten lässt es sich je Bauakte mit **Kunden bei Neuem automatisch per E-Mail informieren**. Kunden können
die E-Mails im Portal unter **Konto** abbestellen. In der Bauakte sehen Sie unter **Neuigkeiten für den Kunden**, was gemeldet wurde und ob
eine E-Mail hinausging.

![E-Mail an den Kunden](bilder/kundenportal-email.png "E-Mail an den Kunden mit allen Neuigkeiten")

![Freigabe in der Bauakte](bilder/kundenportal-bauakte.png "Reiter Kundenportal mit Freigabe und Nachrichten")

Preise, Angebote, Rechnungen, interne Notizen und die Planung sieht der Kunde nie. **Freigabe beenden** nimmt dem Kunden die Baustelle sofort, **Zugang
sperren** beim Kunden meldet ihn ab. Hat ein Kunde sein Passwort vergessen, hilft er sich auf der Anmeldeseite selbst.

> **Hinweis:** Bauakten im Status **Anfrage** sind etwas anderes als Vorgänge unter **Anfragen**: Eine Anfrage ist der
> erste Kontakt; sobald Sie eine Bauakte daraus erstellen, ist die Anfrage erledigt und die weitere Arbeit läuft in der
> Bauakte.
