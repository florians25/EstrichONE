# Subunternehmerportal

Mit dem **Subunternehmerportal** geben Sie Subunternehmern (z. B. Fliesenleger, Bodenleger, Heizungsbauer) einen eigenen
Zugang. Sie sehen im Browser unter **/portal** und in der App EstrichONE nur die Baustellen, die Sie für ihre Firma
freigegeben haben: Adresse und Karte, Ansprechpartner, Hinweise und Zugang, ihre Termine, Pläne und ausgewählte Dokumente.
Auf Wunsch laden sie Fotos und Dokumente hoch und schreiben Ihnen eine Rückmeldung. Preise, Belege, Daten aus Lexware
Office, Kundendaten, interne Notizen und andere Bauakten sieht ein Subunternehmer nie.

Das Modul ist ab Werk ausgeschaltet. Schalten Sie es unter **Systemeinstellungen** → **Module** (Bereich „Baustelle und
Dokumentation“) ein (Abschnitt 9.6). Für die Verwaltung braucht man das Recht **Subunternehmer, ihre Zugänge und die Freigaben je Bauakte
verwalten** (Rollen und Rechte, Gruppe „Subunternehmerportal“); Administratoren haben es immer.

## Subunternehmer anlegen

**Verwaltung** → **Subunternehmer** listet alle Firmen mit Gewerk, Kontaktdaten, Zahl der Zugänge, aktiven Freigaben und
ungelesenen Rückmeldungen. **Subunternehmer anlegen** öffnet das Formular. Ist die Firma schon als Kontakt oder
Lieferant erfasst, wählen Sie sie unter **Aus Kontakt übernehmen** bzw. **Aus Lieferant übernehmen**; Name, E-Mail und
Telefon werden übernommen. Die **interne Notiz** sieht nur das Büro.

![Subunternehmer](bilder/subunternehmer-liste.png "Verwaltung › Subunternehmer")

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

Freigaben legen Sie in der Bauakte im Abschnitt **Subunternehmer** an (**Für Subunternehmer freigeben**) oder auf der
Objektseite des Subunternehmers (**Bauakte freigeben**). Je Freigabe bestimmen Sie:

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

Die Tabelle im Abschnitt **Subunternehmer** zeigt je Freigabe Zeitraum, Bereiche, den nächsten Termin und den Status
(**Aktiv**, **Geplant**, **Abgelaufen**). Über die Symbole bearbeiten Sie die Freigabe, pflegen **Termine**, lesen und
beantworten **Nachrichten** oder **beenden** die Freigabe. Jede Freigabe, Änderung und Beendigung steht im Verlauf der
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
kennzeichnet das Symbol **Nachrichten**; dort antworten Sie dem Subunternehmer.

## Das Portal aus Sicht des Subunternehmers

Nach der Anmeldung sieht ein Subunternehmer **Meine Baustellen**: eine Karte und die Liste der heute freigegebenen
Baustellen mit Adresse, Zeitraum der Freigabe und nächstem Termin. Andere Seiten von EstrichONE gibt es für ihn nicht.

![Portal](bilder/portal-baustellen.png "Subunternehmerportal: Meine Baustellen")

Eine Baustelle zeigt oben Zeitraum, nächsten Termin und Ansprechpartner (mit Telefonnummer zum Anrufen), dazu **Route**
und je nach Freigabe **Fotos hochladen** und **Dokument hochladen**. Darunter stehen die Abschnitte **Baustelle** (Karte,
Ansprechpartner), **Infos und Hinweise**, **Termine**, **Pläne** und **Dokumente** (jeweils **Ansehen** oder
**Herunterladen**), **Fotos**, **Meine Uploads** und **Nachrichten**.

![Baustelle im Portal](bilder/portal-baustelle.png "Subunternehmerportal: eine Baustelle")

In der App EstrichONE meldet sich der Subunternehmer mit denselben Zugangsdaten an und sieht denselben Umfang: Baustellen,
Pläne, Infos, Dokumente, Termine, Foto-Upload aus Kamera oder Mediathek und Rückmeldungen.

> **Hinweis:** Jede Anfrage prüft der Server: Firma aktiv, Freigabe vorhanden und heute gültig, Bereich freigegeben.
> Auch über direkte Adressen erreicht ein Subunternehmer keine anderen Bauakten, Dateien, Suche, Karte, Synchronisation
> oder Benachrichtigungen.
