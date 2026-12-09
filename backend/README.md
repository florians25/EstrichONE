# EstrichONE Backend

ASP.NET Core (.NET 10), modularer Monolith (ADR 0001, 0002), PostgreSQL 17 mit EF Core (ADR 0003).

## Entwickeln

```bash
cd backend
dotnet tool restore                          # dotnet-ef
dotnet build EstrichOne.slnx
dotnet test --solution EstrichOne.slnx       # braucht Docker (Testcontainers) – oder ESTRICHONE_TEST_DATABASE

# Lokale Datenbank für dotnet run (Werte aus appsettings.Development.json)
docker run -d --name estrichone-dev-db -p 5432:5432 \
  -e POSTGRES_USER=estrichone -e POSTGRES_PASSWORD=estrichone -e POSTGRES_DB=estrichone postgres:17-alpine
dotnet run --project src/EstrichOne.Api -- migrate
dotnet run --project src/EstrichOne.Api        # http://localhost:5080/api/v1/server-info
```

## Aufbau

```
src/EstrichOne.Api/
  Program.cs                     Start, Middleware, Befehle (migrate, healthcheck)
  Infrastructure/
    Hosting/                     Optionen, Version, Befehlszeile
    Http/                        Fehlerformat (RFC 9457, Feld code), Sicherheitsheader
    Modules/                     IModule, ModuleCatalog (alle Module ausdrücklich aufgeführt)
    Persistence/                 DbContext, Migrationen
  Modules/<Name>/                ein Ordner je Fachmodul; andere Module nutzen nur <Name>/Exports
tests/EstrichOne.Api.Tests/      Integrationstests gegen echte PostgreSQL, Architektur- und Vertragstests
../contracts/openapi/v1.json     API-Vertrag (wird durch Test geprüft)
```

## PDF-Ausdrucke und Lizenzen

Alle Ausdrucke (Bauakte, Abnahme, Bestellung, Materialliste, Schreiben, Planungslisten, Stundenzettel, Lohnunterlagen,
Tankliste, Zugangsbrief, Notfallblatt) werden serverseitig mit **PDFsharp/MigraDoc 6.2.4** erzeugt (`Infrastructure/Pdf`).
Die Druckseiten der Weboberfläche zeigen dieselben PDFs.

- Layout im Stil eines ERP-Belegs, gemeinsame Bausteine in `PdfReport` und `PdfFormLetter`: Logo links oben mit Linie
  über die Satzbreite, Belegtitel groß und fett, Informationsblock (Bezeichnung klein serifenlos, Wert in
  Schreibmaschinenschrift), Positionstabellen mit Linien (Positionen 10, 20, 30), Unterschriftsfelder mit gestricheltem
  Feld für den Firmenstempel, Falz- und Lochmarken bei Briefen im Hochformat, Fußzeile mit „Seite x von y“.
  Querformatige Listen haben denselben Kopf ohne Anschrift, Titel links und Informationsblock daneben.
- Stundenzettel wie die Excel-Vorlage auf zwei Seiten: Seite 1 alle Tage mit Summenzeile (je Tag eine Zeile), Seite 2
  Lohnarten, Jahresübersicht (Urlaub, Krankentage, Verpflegungsaufwand) und Unterschriftsfelder.

- QuestPDF wurde geprüft und nicht gewählt: Die Community-Lizenz ist nur bis zu einer Umsatzgrenze kostenlos; für
  Kunden-Installationen wäre eine kostenpflichtige Lizenz nötig.
- PDFsharp/MigraDoc steht bis einschließlich **6.2.x unter MIT**. Ab 6.5 ist das Paket **AGPL-3.0** lizenziert – die
  Version ist in `Directory.Packages.props` deshalb fest auf 6.2.4 gesetzt und darf nur nach Lizenzprüfung angehoben
  werden. Das transitiv eingebundene `System.Security.Cryptography.Pkcs` ist auf die gepflegte .NET-10-Fassung gehoben.
- Schriften (eingebettet, der Server braucht keine Systemschriften):
  - **IBM Plex Sans** als Hausschrift aller Ausdrucke für Titel, Text, Werte und Tabellen (Regular, Italic, SemiBold
    als „fett“, SemiBold Italic; Ziffern gleich breit, Zahlenspalten stehen sauber untereinander). Zentral festgelegt in
    `PdfReport.Font`, eingebunden über `EmbeddedFontResolver`.
  - **IBM Plex Mono** aus derselben Familie (`PdfReport.Mono`) nur dort, wo gleich breite Zeichen gebraucht werden:
    Materialformulare in Schreibmaschinenoptik und Zugangsdaten im Zugangsschreiben.
  - Beide unter der SIL Open Font License 1.1, Lizenztext in `Infrastructure/Pdf/Assets/IBMPlex-OFL.txt`.
- Logo: ausschließlich das Firmenlogo aus den Firmendaten (`company_logo`, bei jedem Ausdruck frisch gelesen). Ohne
  Firmenlogo steht der Firmenname als Text im Kopf; ein Produktlogo ist bewusst nicht eingebettet.
- Fotos (`Infrastructure/Pdf/PdfImages.cs`): Vorschau-Variante, sonst das Original (auch vom Storage), nach EXIF
  aufgerichtet, nach sRGB gewandelt und als JPEG in eine Box mit erhaltenem Seitenverhältnis gesetzt. HEIC ohne
  Decoder, ausgelagerte Akten und Videos erscheinen als Hinweisfeld statt als Fehler.

## Regeln

- **Schemaänderung:** `dotnet ef migrations add <Name> --project src/EstrichOne.Api --output-dir Infrastructure/Persistence/Migrations`.
  Ein Test schlägt fehl, wenn das Modell ohne Migration geändert wurde.
- **API-Änderung:** `ESTRICHONE_UPDATE_CONTRACTS=1 dotnet test --solution EstrichOne.slnx` und `contracts/openapi/v1.json`
  mit einchecken. Nicht abwärtskompatible Änderungen nur in einer neuen API-Version.
- **Fehler:** immer `application/problem+json` mit stabilem `code` (`Infrastructure/Http/ErrorCodes.cs`).
  Keine Ausnahmetexte an Clients.
- **Warnungen sind Fehler** (`Directory.Build.props`).
