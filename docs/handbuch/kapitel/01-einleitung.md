# Willkommen bei EstrichONE

EstrichONE ist die Betriebssoftware für Estrichbetriebe: Bauakten mit Fotos, Dokumenten und Protokollen, die Planung der
Kolonnen und Geräte, Kunden, Material, Personal und Urlaub, alles an einem Ort und auf dem eigenen Server. Die
Weboberfläche ist der Arbeitsplatz für **Büro**, **Bauleitung** und **Administration**. Auf der Baustelle arbeiten die
Kolonnen mit den Apps für iPhone, iPad, Android und Windows; alles, was dort erfasst wird, erscheint sofort im Web.

## Für wen dieses Handbuch gedacht ist

Das Handbuch richtet sich an alle, die im Browser mit EstrichONE arbeiten. Kenntnisse in IT werden nicht vorausgesetzt.

| Sie arbeiten im … | Wichtig für Sie |
|---|---|
| **Büro** (Auftragsannahme, Disposition, Buchhaltung) | Kapitel 2 bis 8: Bauakten, Kunden, Planung, Personal, Material, Kommunikation |
| **Bauleitung** | Kapitel 3 (Bauakten, Erstbegehung, Abnahme) und Kapitel 5 (Planung) |
| **Administration** (Inhaber, IT-Verantwortliche) | zusätzlich Kapitel 9: Benutzer, Rechte, Geräte, Einstellungen, Sicherung und Updates |

## Was Sie für die Arbeit brauchen

- Einen aktuellen Browser: Microsoft Edge, Google Chrome, Mozilla Firefox oder Safari.
- Die **Adresse** Ihres EstrichONE-Servers, z. B. `https://estrichone.estrichbau-muster.de`. Sie erhalten sie von Ihrer
  Administration, zusammen mit Anmeldename und einem ersten Passwort (Zugangsbrief).
- Für Administratoren: eine Authenticator-App auf dem Smartphone für die Zwei-Faktor-Anmeldung.

> **Hinweis:** EstrichONE läuft auf Ihrem eigenen Server oder bei einem Hoster Ihrer Wahl. Ihre Daten bleiben dort,
> es gibt keine Cloud des Herstellers, an die Daten übertragen werden.

## Rollen und Rechte in Kürze

Was Sie sehen und tun dürfen, hängt von Ihrer **Rolle** ab. Seiten und Schaltflächen ohne passendes Recht blendet die
Oberfläche aus; geprüft wird immer zusätzlich auf dem Server. Nach der Einrichtung gibt es vier Standardrollen:

| Rolle | Typische Aufgaben |
|---|---|
| **Administrator** | Alle Rechte, auch Benutzer, Rollen, Einstellungen, Sicherung und Protokoll. Mindestens ein aktiver Benutzer muss diese Rolle haben. |
| **Büro und Bauleitung** | Bauakten anlegen und bearbeiten, Kunden, Planung, Material, Freigaben, Personal |
| **Baustelle** | Bauarbeiter: nur Bauakten, auf denen sie eingeplant sind, mit den Baustelleninformationen lesen; Tagesberichte mit Fotos schreiben, Material anfordern und den Chat nutzen, vor allem in der App |
| **IT-Administration** | Geräte, Helpdesk und technische Einstellungen ohne Zugriff auf alle Geschäftsdaten |

Die Rollen lassen sich in der Rechtematrix anpassen und um eigene Rollen ergänzen (Abschnitt 9.2).

## Schreibweisen in diesem Handbuch

- **Fett** gesetzt sind Schaltflächen, Menüpunkte und Feldnamen, so wie sie in EstrichONE heißen, z. B. **Neue Bauakte**.
- Ein Pfeil führt durch die Navigation: **Planung** → **Kolonnen** bedeutet „in der Seitennavigation in der Gruppe Planung
  den Eintrag Kolonnen wählen“. **Verwaltung** → **Sicherung** bedeutet „unten in der Seitennavigation **Verwaltung** wählen
  und dort die Karte Sicherung öffnen“.
- Tasten werden so dargestellt: <kbd>Strg</kbd> + <kbd>Enter</kbd>. Auf dem Mac entspricht <kbd>Strg</kbd> meist <kbd>⌘</kbd>.
- Orange Ziffern in den Abbildungen gehören zu den nummerierten Erläuterungen im Text.

> **Beispiel:** Alle Abbildungen zeigen die Beispielfirma **Estrichbau Muster GmbH** aus Ergolding mit erfundenen
> Kunden, Baustellen und Mitarbeitern. Ähnlichkeiten mit echten Firmen und Personen sind zufällig.

Die Bilder entstehen automatisch aus der aktuellen Version (Theme „Morgenhorizont“, Fenstergröße 1440 × 900 Pixel).
Je nach Rechten, Bildschirmgröße und eingeschalteten Modulen sieht Ihre Oberfläche etwas anders aus.
