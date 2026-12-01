# Phasen der Bauakte und automatische Statuswechsel

Seit Version 1.0.45 führt jede Bauakte eine **Phase** (Feld `phase`). Sie beschreibt den Stand eines Estrichauftrags feiner
als der bisherige Status und wird an vielen Stellen automatisch weitergeschaltet. Das Feld `status` bleibt mit den alten
Werten erhalten und folgt der Phase als grobe Abbildung, damit ältere Apps und Desktop-Clients unverändert weiterarbeiten.

## Statusmodell

Die Auswahl folgt dem tatsächlichen Ablauf in einem Estrichbetrieb: Vertrieb (Anfrage, Angebot, Auftrag), Ausführung auf
der Baustelle (Einsätze, Einbringen, Trocknung bis zur Belegreife) und kaufmännischer Abschluss (Abnahme, Schlussrechnung,
Zahlung). Jede Phase steht für einen Zustand, an dem sich die nächste Aufgabe eindeutig ablesen lässt. Zwischenstände ohne
eigene Aufgabe (z. B. „Angebot in Arbeit“) sind bewusst nicht enthalten. „Belegreif“ ist eigenständig, weil sie für den
Oberbelag und die Abnahme entscheidend ist; „Zur Abschlussprüfung“ ersetzt das frühere Merkmal, damit alle Stände an einer
Stelle stehen.

| Phase (`phase`) | Bezeichnung | Bedeutung | Farbe | Symbol (Web) | Status für ältere Clients |
|---|---|---|---|---|---|
| `inquiry` | Anfrage | Anfrage eingegangen, noch kein Angebot | Grau | inbox | `inquiry` |
| `quoted` | Angebot erstellt | Angebot beim Kunden, Antwort offen | Violett | sales-quote | `inquiry` |
| `ordered` | Beauftragt | Angebot angenommen oder Auftragsbestätigung, noch kein Einsatz | Blau | sales-order | `planned` |
| `planned` | Geplant | Mindestens ein Einsatz eingeplant | Hellblau | appointment-2 | `planned` |
| `inProgress` | In Ausführung | Arbeiten auf der Baustelle laufen | Dunkelblau | process | `inProgress` |
| `drying` | Trocknung | Estrich eingebracht, Trocknung bis zur Belegreife | Orange | temperature | `drying` |
| `readyForCovering` | Belegreif | Belegreif laut CM-Messung | Türkis | measure | `drying` |
| `accepted` | Abgenommen | Abnahmeprotokoll unterschrieben | Grün | signature | `inProgress` |
| `invoiced` | Abgerechnet | Schlussrechnung gestellt | Hellgrün | receipt | `inProgress` |
| `review` | Zur Abschlussprüfung | Alle Rechnungen bezahlt, im Büro prüfen und abschließen | Bernstein | inspection | `inProgress` |
| `completed` | Abgeschlossen | Erledigt (immer von Hand) | Grün | complete | `completed` |
| `declined` | Angebot abgelehnt | Sonderstatus: Kunde hat abgelehnt, Altakte | Rot | decline | `cancelled` |
| `paused` | Pausiert | Sonderstatus: vorübergehend angehalten | Ocker | pause | `planned` |
| `cancelled` | Storniert | Sonderstatus: storniert mit Grund | Hellgrau | cancel | `cancelled` |

Altakten sind `completed`, `cancelled` und `declined`. Abgenommen, Abgerechnet und Zur Abschlussprüfung erscheinen in älteren
Apps als „In Ausführung“: Die Bauakte ist dort weiter offen und nicht fälschlich abgeschlossen. Belegreif erscheint als
„Trocknung“ bzw. „Belegreif / Trocknung“, Pausiert als „Geplant“.

## Kompatibilität

- **Lesen:** REST (`BauakteDetail`, `BauakteListItem`, Karte, Planung, Rückstand, Disposition) und Sync liefern `phase`
  zusätzlich zu `status`. Ältere Apps ignorieren das unbekannte Feld. Neue Apps fallen auf `status` zurück, wenn der Server
  kein `phase` liefert, und ebenso bei unbekannten Werten (kein stiller Rückfall auf „Geplant“).
- **Schreiben durch ältere Clients:** `PUT bauakten/{id}` und `bauakte.update` bzw. `bauakte.setStatus` mit `status`: Bleibt
  der grobe Status gleich, bleibt die Phase (z. B. Belegreif beim Speichern mit `drying`). Ein anderer Status setzt die
  passende Phase (`inquiry`, `planned`, `inProgress`, `drying`, `completed`, `cancelled`).
- **Schreiben durch neue Clients:** `PUT bauakten/{id}` mit `phase`; Sync `bauakte.setStatus` mit `phase` und `basePhase`
  (Konfliktprüfung wie bisher mit `baseStatus`), dazu `status` für ältere Server. `bauakte.update` kennt das Feld `phase`.
- **Filter:** `GET bauakten?phase=review,invoiced`; `status=active` bzw. `old` richten sich nach der Phase.
- **Merkmal „Zur Abschlussprüfung“:** `reviewRequestedAt` und `reviewReason` bleiben gefüllt, solange die Phase
  `review` ist. `POST bauakten/{id}/review/dismiss` („Prüfung zurückstellen“) setzt die Phase auf `invoiced`.
- **Modul `lexwareStatus`:** nicht mehr schaltbar; der Schlüssel wird beim Speichern der Module ignoriert. Die Felder
  `statusOnQuotationAccepted` und `statusOnInvoicesPaid` der Lexware-Einstellungen sind ohne Wirkung.
- **Migration `BauaktePhasen`:** Phase aus dem Status; Bauakten mit gesetztem Merkmal werden `review` (Status
  `inProgress`). Abgeschlossene und stornierte bleiben so. Wer die Lexware-Regeln bisher ausgeschaltet hatte (Modul an, Regel
  aus), behält das in den neuen Einstellungen; „Geplant → In Ausführung“ übernimmt die frühere Auswahl.

## Statusfluss in der Bauakte (Web)

Seit 1.0.46 ein Stepper im Stil von SAP Fiori (`control/PhaseStepper.ts`): Kreise mit Symbol, verbunden durch Linien,
Beschriftung unter dem Kreis. Erledigte Phasen mit Häkchen in Erfolgsfarbe, die aktuelle gefüllt, größer und fett, künftige
gedämpft. Ein Sonderstatus (Pausiert, Angebot abgelehnt, Storniert) steht abgesetzt als eigener Schritt am Ende (Pausiert
kritisch, die anderen negativ); bei „Angebot abgelehnt“ gelten Anfrage und Angebot als erledigt. Farben nur aus Theme-Parametern
(alle acht angebotenen Themes). Unter 54rem Breite (Container-Abfrage) nur Kreise mit Tooltip und eine Zeile „Schritt n von 11“
mit dem aktuellen Status, sehr schmal waagerecht scrollbar. Für Screenreader eine Liste mit Zustand je Schritt und
`aria-current="step"`. „Nächster Schritt“ als Schaltflächen; in „Zur Abschlussprüfung“ übernehmen „Abschließen“ und
„Prüfung zurückstellen“.

## Statuskonfiguration (seit 1.0.47)

Einstellungen › Status und Statuswechsel. `settings.bauakte.disabledPhases` (Liste der Schlüssel wie `phase`, Vorgabe leer:
alle aktiviert) und berechnet `settings.bauakte.enabledPhases` (aktivierte Status in Ablaufreihenfolge, nur lesend) in
`GET settings`. Ältere Clients ignorieren beide Felder und zeigen weiter alle Status.

- **Pflicht** (`BauaktePhaseKeys.Required`, beim Speichern aus der Liste entfernt): `ordered` (Ziel von „Übernehmen“,
  „Reaktivieren“ und Standard für neue Aufträge), `inProgress` (grober Status von Abgenommen, Abgerechnet und Zur
  Abschlussprüfung für ältere Apps, Ziel der Ausführungsregeln), `completed` (Abschließen und Archiv) und `cancelled`
  (Stornieren mit Grund, Altakte). Alle übrigen sind abschaltbar. Unbekannte Schlüssel werden verworfen.
- **Anzeige:** Statusfluss, Statusauswahl, Bearbeiten, Reiter der Bauaktenliste, Filter in Planung, Cockpit und Karte zeigen
  nur aktivierte Status. Der aktuelle Status einer Bauakte erscheint immer, auch wenn er deaktiviert ist; die Bauakte behält
  ihn. „Nächster Schritt“ überspringt deaktivierte Status (In Ausführung führt bei deaktivierter Trocknung und Belegreife
  direkt zu Abgenommen). Ist „Anfrage“ deaktiviert, legt der Assistent nur Aufträge an.
- **Automatik:** Eine Regel, deren Ziel deaktiviert ist, schaltet nicht (`BauakteAutoStatus.TryAdvanceAsync`, für
  „Zur Abschlussprüfung“ `RequestReviewAsync`) und springt auch nicht auf einen späteren Status, weil der etwas behaupten würde,
  das nicht eingetreten ist (etwa „Beauftragt“ ohne Auftrag). Die Einstellungen kennzeichnen sie als „Nicht wirksam“; der
  Schalter der Regel bleibt gespeichert.
- **Schreiben:** Der Server lehnt deaktivierte Status beim Schreiben nicht ab, damit ältere Apps mit dem groben Status
  weiterarbeiten.

## Automatische Statuswechsel

Einstellungen › Status und Statuswechsel (`settings.bauakte.autoPhase`). Jede Regel ist einzeln schaltbar, schaltet nur vorwärts und
greift je Bauakte höchstens einmal (`auto_phase_rules`). Eine von Hand weitergeschaltete Bauakte wird nie zurückgesetzt,
Sonderphasen (Pausiert, Storniert) und Abgeschlossen bleiben unberührt. Abschließen ist immer eine Handlung im Büro. Der
Verlauf zeigt „Automatisch: Grund. Status von … auf … gesetzt.“; bei wichtigen Wechseln (Beauftragt, Angebot abgelehnt,
Belegreif, Abgenommen, Zur Abschlussprüfung) erhält die zuständige Person eine Benachrichtigung (Ereignis
„Automatischer Statuswechsel“).

| Regel (`autoPhase`) | Vorgabe | Auslöser | Von | Nach |
|---|---|---|---|---|
| `quoteSent` | an | Angebot aus dem Verkauf an Lexware Office gesendet oder aus Lexware Office zugeordnet | Anfrage | Angebot erstellt |
| `ordered` | an | Angebot in Lexware Office angenommen oder Auftragsbestätigung gesendet bzw. zugeordnet | Anfrage, Angebot erstellt, Angebot abgelehnt | Beauftragt |
| `quoteDeclined` | an | alle Angebote abgelehnt, keines offen oder angenommen, keine Auftragsbestätigung | Anfrage, Angebot erstellt | Angebot abgelehnt |
| `scheduled` | an | erster Einsatz eingeplant (Planung, Cockpit, Prüfung alle 30 Minuten) | Beauftragt | Geplant |
| `scheduledFromInquiry` | aus | Zusatz zu `scheduled` | Anfrage, Angebot erstellt | Geplant |
| `started` | an | erster Einsatztag erreicht oder Bautagebuch geschrieben | Beauftragt, Geplant | In Ausführung |
| `siteActivity` | aus | erstes Foto oder Erstbegehung (nicht eindeutig) | Beauftragt, Geplant | In Ausführung |
| `screedPlaced` | an | alle Räume in „Räume und Flächen“ eingebracht | Beauftragt bis In Ausführung | Trocknung |
| `readyForCovering` | an | CM-Messung belegreif oder alle Räume belegreif | Beauftragt bis Trocknung | Belegreif |
| `accepted` | an | Abnahmeprotokoll unterschrieben (auch mit Vorbehalt) | Beauftragt bis Belegreif | Abgenommen |
| `invoiced` | an | Schluss- oder Einzelrechnung im Verkauf gesendet; Rechnung aus Lexware Office zugeordnet (dann erst ab In Ausführung) | Beauftragt bis Abgenommen | Abgerechnet |
| `paid` | an | alle Rechnungen bezahlt (wie bisher), erst ab In Ausführung; nach „Prüfung zurückstellen“ erst bei geändertem Zahlstand | In Ausführung bis Abgerechnet | Zur Abschlussprüfung |

Regeln zu Angeboten, Auftragsbestätigungen und Rechnungen wirken nur mit dem Modul Lexware Office (eingerichtet); die
übrigen arbeiten ohne Lexware Office. Sie hängen nicht am Modul „Verkauf“: Seit 1.0.46 entstehen Belege in Lexware Office
(Serverschalter `VoucherCreation`, docs/lexware-office.md), und alle Lexware-Regeln laufen über von Hand oder automatisch
zugeordnete Belege. Ausgewertet werden die Lexware-Regeln nach dem Senden im Verkauf, nach dem Zuordnen
eines Belegs, beim Aktualisieren der Belege in der Bauakte und im Hintergrund (alle 15 Minuten, auch für „Angebot
abgelehnt“). Die frühere Einstellung „Nach Abnahme abschließen“ entfällt.

Nicht umgesetzt: Ein eigener Einsatzbericht mit „Estrich eingebracht“ existiert nicht; die Regel „Trocknung“ nutzt daher
die Räume. Ein „Angekommen“ der Kolonne gibt es nicht; „In Ausführung“ nutzt Einsatztag und Bautagebuch.

## Materialstamm neben Lexware Office

Ist Lexware Office an und dazu Artikelabgleich (`lexwareArticles`) oder Verkauf (`sales`), sind „Artikel und Leistungen“
der Katalog. Solange Belege in Lexware Office entstehen, meldet der Server „Verkauf“ als aus; dann entscheidet allein der
Artikelabgleich. Der Navigationseintrag **Materialstamm** ist dann in Web (Navigation, Startseite, Suche) und Desktop (Menüband
zeigt „Artikel und Leistungen“) ausgeblendet; die Apps haben keinen eigenen Eintrag. Die Seite bleibt über Links erreichbar,
die Daten bleiben erhalten; Bestellungen und das Material der Bauakte lesen und wählen weiter die vorhandenen Materialien.
Einstellungen › Module › „Materialstamm trotz Lexware Office zeigen“ (`settings.materials.showMaterialMasterWithLexware`)
blendet ihn wieder ein.
