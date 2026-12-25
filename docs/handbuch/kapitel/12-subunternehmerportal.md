# Subunternehmerportal

Mit dem **Subunternehmerportal** geben Sie Subunternehmern (z. B. Fliesenleger, Bodenleger, Heizungsbauer) einen eigenen
Zugang. Sie sehen im Browser unter **/portal** und in der App EstrichONE nur die Baustellen, die Sie für ihre Firma
freigegeben haben: Adresse und Karte, Ansprechpartner, Hinweise und Zugang, ihre Termine, Pläne und ausgewählte Dokumente.
Auf Wunsch laden sie Fotos und Dokumente hoch und schreiben Ihnen eine Rückmeldung. Das Portal erscheint mit Ihrem
Firmenlogo und Firmennamen (Systemeinstellungen → Firmendaten). Preise, Belege, Daten aus Lexware
Office, Kundendaten, interne Notizen und andere Bauakten sieht ein Subunternehmer nie.

Das Modul ist ab Werk ausgeschaltet. Schalten Sie es unter **Systemeinstellungen** → **Module** (Bereich „Baustelle und
Dokumentation“) ein (Abschnitt 9.6). Für die Verwaltung braucht man das Recht **Subunternehmer, ihre Zugänge und die Freigaben je Bauakte
verwalten** (Rollen und Rechte, Gruppe „Subunternehmerportal“); Administratoren haben es immer.

## Subunternehmer anlegen

**Verwaltung** → **Subunternehmer** listet im Reiter **Subunternehmer** alle Firmen mit Gewerk, Kontaktdaten, Zahl der
Zugänge, aktiven Freigaben und ungelesenen Rückmeldungen. **Subunternehmer anlegen** öffnet das Formular. Ist die Firma schon als Kontakt oder
Lieferant erfasst, wählen Sie sie unter **Aus Kontakt übernehmen** bzw. **Aus Lieferant übernehmen**; Name, E-Mail und
Telefon werden übernommen. Die **interne Notiz** sieht nur das Büro. Der Schalter **Benachrichtigungen** (ab Werk an)
bestimmt, ob die Zugänge der Firma bei neuer Freigabe, neuen Dokumenten und Ihren Antworten eine E-Mail und in der App eine
Pushnachricht erhalten.

![Subunternehmer](bilder/subunternehmer-liste.png "Verwaltung › Subunternehmer")

Der Reiter **Freigaben** zeigt alle laufenden und geplanten Freigaben aller Firmen mit Zeitraum, **Ablauf** und
**letztem Besuch** im Portal. Freigaben, die in den nächsten 7 Tagen enden, stehen oben und sind gekennzeichnet; ein
Hinweis darüber erinnert daran, sie bei Bedarf zu verlängern. Über die Symbole öffnen Sie die Vorschau oder bearbeiten die
Freigabe, ein Klick auf die Zeile öffnet die Bauakte.

![Freigaben](bilder/subunternehmer-freigaben.png "Verwaltung › Subunternehmer, Reiter Freigaben")

Ein Klick auf die Firma öffnet die Objektseite mit den Abschnitten **Freigaben**, **Zugänge** und **Angaben**. Setzen Sie
eine Firma auf **inaktiv**, sehen ihre Zugänge im Portal nichts mehr; Freigaben und Uploads bleiben erhalten.

## Zugang anlegen und einladen

Unter **Zugänge** legt **Zugang anlegen und einladen** ein Benutzerkonto für eine Person der Firma an (Name und
E-Mail-Adresse, die auch der Anmeldename ist). EstrichONE vergibt ein Einmalpasswort und schickt die Einladung mit
Anmeldeadresse, Benutzername und Einmalpasswort per E-Mail (Vorlage „Einladung ins Subunternehmerportal“ unter
**Systemeinstellungen** → **E-Mail**). Ist kein E-Mail-Konto eingerichtet, zeigt EstrichONE die Zugangsdaten einmalig an;
geben Sie sie sicher weiter. Bei der ersten Anmeldung vergibt der Subunternehmer ein eigenes Passwort.

| Aktion | Wirkung |
|---|---|
| **Neues Einmalpasswort** | beendet alle Anmeldungen des Zugangs und verschickt die Einladung erneut |
| **Zugang sperren** | wirkt sofort im Browser und in der App; **entsperren** gibt den Zugang wieder frei |

> **Hinweis:** Zugänge von Subunternehmern haben die Rolle **Subunternehmer**. Sie haben keine Rechte, zählen nicht als
> Mitarbeiter und erscheinen nicht in Planung, Personal, Urlaubsplan, Auswahl von Zuständigen und Beteiligten oder bei
> Nachrichten an alle. Die Rolle lässt sich in der Benutzerverwaltung weder vergeben noch ändern.

## Bauakte freigeben

Freigaben legen Sie in der Bauakte im Abschnitt **Subunternehmer** (letzter Reiter, rechts) an (**Für Subunternehmer freigeben**) oder auf der
Objektseite des Subunternehmers (**Bauakte freigeben**). Der Dialog zeigt links den Zeitraum und die Bereiche als
Schalter, jeweils mit einer kurzen Erklärung, und rechts laufend **So sieht der Subunternehmer die Baustelle**: welche
Bereiche sichtbar sind, wie viele Pläne und Fotos die Bauakte hat und wie viele Dokumente ausgewählt sind. Je Freigabe
bestimmen Sie:

| Angabe | Bedeutung |
|---|---|
| **Freigabe ab**, **Freigabe bis** | Zeitraum in ganzen Tagen; leer heißt ab sofort bzw. unbefristet. Außerhalb sieht der Subunternehmer die Baustelle nicht. |
| **Pläne** | alle Dokumente der Dokumentart **Plan** in der aktuellen Fassung |
| **Dokumente** | einzeln ausgewählte Dokumente. Angebote, Aufträge und Rechnungen lassen sich wegen der Preise nicht auswählen. |
| **Infos und Hinweise** | „Hinweise und Zugang“ der Bauakte und Ihr **Hinweis an den Subunternehmer** |
| **Termine** | die Termine dieser Freigabe (siehe unten) |
| **Fotos** | Fotos der Bauakte (ohne Uploads anderer Subunternehmer) |
| **Upload** | der Subunternehmer darf Fotos und Dokumente hochladen |
| **Nachrichten** | der Subunternehmer darf Rückmeldungen schreiben |

Adresse, Karte, die zuständige Bauleitung und der Ansprechpartner vor Ort sind immer sichtbar.

![Freigabe](bilder/subunternehmer-freigabe.png "Bauakte für einen Subunternehmer freigeben")

Die Tabelle im Abschnitt **Subunternehmer** zeigt je Freigabe Zeitraum, Bereiche, den nächsten Termin, den Status
(**Aktiv**, **Endet in … Tagen**, **Geplant**, **Abgelaufen**) und wann der Subunternehmer die Baustelle zuletzt geöffnet
hat. Über die Symbole öffnen Sie die **Vorschau**, bearbeiten die Freigabe, pflegen **Termine**, lesen und beantworten
**Nachrichten** oder **beenden** die Freigabe.

Die **Vorschau** („So sieht der Subunternehmer die Baustelle“, auch im Freigabedialog unter **Vollständige Vorschau**)
zeigt genau die Inhalte, die der Subunternehmer heute im Portal und in der App sieht: Ansprechpartner, Hinweise, Termine,
Pläne, Dokumente, Fotos und seine Uploads.

![Vorschau](bilder/subunternehmer-vorschau.png "So sieht der Subunternehmer die Baustelle") Jede Freigabe, Änderung und Beendigung steht im Verlauf der
Bauakte.

![Subunternehmer in der Bauakte](bilder/subunternehmer-bauakte.png "Abschnitt Subunternehmer der Bauakte")

### Termine

**Termine** öffnet die Termine der Freigabe. Ein Termin hat Datum (bei mehrtägigen Arbeiten ein Ende), Beginn und Ende,
eine Bezeichnung (z. B. „Fliesen Bad EG“) und einen Hinweis. Der Subunternehmer sieht seine Termine im Portal und in der
App; der nächste Termin erscheint auch in seiner Baustellenliste.

### Rückmeldungen, Uploads und Verlauf

Lädt ein Subunternehmer Fotos oder Dokumente hoch oder schreibt eine Nachricht, erhalten die zuständige Bauleitung und
die Person, die freigegeben hat, eine Benachrichtigung (abbestellbar unter **Konto** → **Benachrichtigungen**,
„Rückmeldung eines Subunternehmers“). Fotos erscheinen unter **Fotos & Videos**, Dokumente unter **Dokumente** im Ordner
**Subunternehmer/Firma**. Der Verlauf nennt jeden Upload und jede Nachricht (ohne deren Inhalt). Ungelesene Nachrichten
kennzeichnet das Symbol **Nachrichten**; dort antworten Sie dem Subunternehmer. Ihre Antwort steht im Portal im
Chatverlauf. Der Subunternehmer sieht bei seinen Nachrichten „gelesen“, sobald Sie sie unter **Nachrichten** geöffnet
haben.

### Benachrichtigungen an den Subunternehmer

Ist der Schalter **Benachrichtigungen** beim Subunternehmer an, erhalten seine Zugänge eine E-Mail (Vorlagen unter
**Systemeinstellungen** → **E-Mail**, Gruppe „Subunternehmerportal“) und in der iPhone-App eine Pushnachricht:

| Anlass | Inhalt |
|---|---|
| neue Freigabe | Baustelle, Anschrift, Zeitraum und Link zur Baustelle |
| neue Pläne, Dokumente oder Fotos | Sammelmeldung höchstens alle 15 Minuten mit den Dateinamen |
| Ihre Antwort auf eine Nachricht | Hinweis mit Link, ohne den Text der Nachricht |

Ohne eingerichtetes E-Mail-Konto entfallen die E-Mails. Pushnachrichten kommen nur, wenn der Subunternehmer sie in der App
eingeschaltet hat.

## Das Portal aus Sicht des Subunternehmers

### Anmelden

Die Anmeldeseite des Portals (**/portal/anmelden**, der Link steht in der Einladung) zeigt Ihr Firmenlogo und Ihren
Firmennamen. Fehlermeldungen sagen, was zu tun ist: falsches Passwort, nach mehreren Fehlversuchen kurz gesperrt, Zugang
gesperrt. Bei der ersten Anmeldung mit dem Einmalpasswort legt der Subunternehmer ein eigenes Passwort fest.

**Passwort vergessen?** fragt die E-Mail-Adresse ab und schickt einen Link, mit dem der Subunternehmer innerhalb von
60 Minuten ein neues Passwort festlegt (Vorlage „Subunternehmerportal: Passwort vergessen“). Der Link gilt einmal; danach
sind alle bisherigen Anmeldungen beendet. Aus Sicherheitsgründen sagt die Seite nicht, ob es die Adresse gibt.

![Anmeldung](bilder/portal-anmeldung.png "Anmeldeseite des Subunternehmerportals")

### Meine Baustellen

Nach der Anmeldung begrüßt das Portal den Subunternehmer mit Namen und zeigt seine heute freigegebenen Baustellen als
Karten: Bezeichnung, Adresse, Zeitraum der Freigabe und nächster Termin. Dezente Kennzeichen weisen auf Neues hin:
**neue Datei** seit dem letzten Besuch, **neue Antwort** vom Büro und **Freigabe endet in … Tagen**. Oben
zeigt das Portal, wie viele Baustellen, Termine, neue Dateien und neue Antworten es gibt, rechts den Kontakt zu Ihrem
Betrieb. Dazu kommen Suche, die Filter **Mit Neuigkeiten** und **Termine in 7 Tagen**, die **Karte** aller Baustellen und
**Alle Termine in den Kalender** (Kalenderdatei für Outlook, Google Kalender oder das Handy). Andere Seiten von EstrichONE gibt es für ihn nicht.

![Portal](bilder/portal-baustellen.png "Subunternehmerportal: Meine Baustellen")

### Eine Baustelle

Der Kopf einer Baustelle zeigt Adresse, Zeitraum und nächsten Termin, dazu **Hochladen**, **Route** (öffnet die Karten-App des Geräts) und **Kalender**. Darunter liegen die Reiter:

| Reiter | Inhalt |
|---|---|
| **Übersicht** | Ihr Hinweis, Hinweise und Zugang, die nächsten Termine, rechts Ansprechpartner mit Telefon und E-Mail, Lage und Kontakt zum Betrieb |
| **Pläne und Dokumente** | gruppiert nach Ordner bzw. Art (Pläne zuerst), Suche, Filter **Pläne**, **Dokumente**, **Meine Uploads**, **Neu**; Neues ist markiert |
| **Fotos** | Fotos der Bauakte und eigene Fotos; ein Klick öffnet die Galerie im Vollbild (Pfeile, am Handy wischen) |
| **Termine** | Agenda nach Tagen mit Uhrzeit und Hinweis, **In den Kalender übernehmen** |
| **Nachrichten** | Chatverlauf mit Zeitstempel; bei eigenen Nachrichten „gesendet“ bzw. „gelesen“ |

![Baustelle im Portal](bilder/portal-baustelle.png "Subunternehmerportal: eine Baustelle")

PDF-Pläne und Bilder öffnen sich in einer Vorschau im Portal (vor und zurück durch die Liste, **Herunterladen**).
**Hochladen** nimmt mehrere Fotos und Dokumente auf einmal an, per Ziehen und Ablegen oder Auswahl, und zeigt den
Fortschritt je Datei.

![Pläne und Dokumente](bilder/portal-dokumente.png "Pläne und Dokumente, Neues markiert")

![Nachrichten](bilder/portal-nachrichten.png "Nachrichten als Chatverlauf")

Das Portal passt sich der Bildschirmbreite an und lässt sich am Handy bequem bedienen; über das Kontomenü (Initialen oben
rechts) wählen Subunternehmer hell, dunkel oder wie das System, ändern ihr Passwort oder melden sich ab.

In der App EstrichONE meldet sich der Subunternehmer mit denselben Zugangsdaten an und sieht denselben Umfang im Stil der
App (siehe Benutzerhandbuch App, Kapitel Subunternehmerportal).

> **Hinweis:** Jede Anfrage prüft der Server: Firma aktiv, Freigabe vorhanden und heute gültig, Bereich freigegeben.
> Auch über direkte Adressen erreicht ein Subunternehmer keine anderen Bauakten, Dateien, Suche, Karte, Synchronisation
> oder Benachrichtigungen anderer.
