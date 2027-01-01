using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Lexware.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Planning.Exports;
using EstrichOne.Api.Modules.Work.Exports;
using MigraDoc.DocumentObjectModel;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;
using Column = EstrichOne.Api.Infrastructure.Pdf.PdfErp.Column;
using Field = EstrichOne.Api.Infrastructure.Pdf.PdfErp.Meta;
using R = MigraDoc.DocumentObjectModel.ParagraphAlignment;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>
/// Bauakte als PDF (Server, MigraDoc) im ERP-Formularstil (<see cref="PdfErp"/>, <see cref="PdfErpSheet"/>): Belegkopf mit Logo und Angaben,
/// auf Seite 1 die Basisdaten (alle Stammdaten der Bauakte, die der Benutzer sehen darf) mit Steckbrief und direkt darunter den Kennwerten,
/// danach Räume und Flächen, Bautagebuch, Prüfungen (Erstbegehung, CM-Messung/Belegreife), Aufgaben und Mängel sowie Fotodokumentation mit
/// Beschriftung. Jeder Abschnitt ist ein gerahmter Kasten mit grauer Titelleiste; Fußzeile mit den Firmendaten aus den Einstellungen.
/// </summary>
internal static class BauakteReportEndpoints
{
    public static void Map(IEndpointRouteBuilder api) =>
        api.MapGet("/bauakten/{id:guid}/report.pdf", CreateAsync).WithTags("Ausdrucke").WithName("BauakteReportPdf")
            .WithSummary("Bauakte als PDF; parts=uebersicht,raeume,tagebuch,pruefungen,maengel,fotos (Standard: alle); maxPhotos (Standard 60); from/to für das Bautagebuch")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.BauaktenRead);

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> CreateAsync(
        Guid id, BauakteReportBuilder builder, IBauakteAccess access, IGeneratedDocuments generated, ICurrentUser currentUser, EstrichOneDbContext db,
        CancellationToken cancellationToken, [FromQuery] string? parts = null, [FromQuery] int? maxPhotos = null,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return TypedResults.Problem(statusCode: 404, title: "Bauakte nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "BAUAKTE_NOT_FOUND" });
        }

        var selected = string.IsNullOrWhiteSpace(parts)
            ? BauakteReportBuilder.AllParts
            : parts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = await builder.BuildAsync(id, selected, Math.Clamp(maxPhotos ?? 60, 0, 200), cancellationToken, from: from, to: to);
        if (result is null)
        {
            return TypedResults.Problem(statusCode: 404, title: "Bauakte nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "BAUAKTE_NOT_FOUND" });
        }

        // Erzeugte PDFs liegen automatisch in der Bauakte (Protokolle / Berichte, je Druck eine neue Fassung).
        var full = selected.SetEquals(BauakteReportBuilder.AllParts) && from is null && to is null;
        await generated.StoreAsync(id, currentUser.UserId, full ? "Bauaktenbericht.pdf" : "Bauaktenauszug.pdf", result.Value.Pdf, "protocol", "Berichte",
            full ? "Bauakte als PDF (vollständig)" : $"Auszug: {string.Join(", ", selected.Order())}", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.File(result.Value.Pdf, "application/pdf", result.Value.FileName);
    }
}

internal sealed class BauakteReportBuilder(
    EstrichOneDbContext db, IBauakteReportSource bauakten, IWorkReportSource work, IPdfBranding branding, ReportPhotos photoSource,
    ICurrentUser currentUser, IAuditLog audit, TimeProvider clock, IFormSchemas forms, IValueLists valueLists, ISystemSettings settings,
    IUserPermissions permissions, IBauakteAssignments assignments, IBauakteLexwareLinks lexwareLinks)
{
    public static readonly IReadOnlySet<string> AllParts =
        new HashSet<string>(["uebersicht", "raeume", "tagebuch", "pruefungen", "maengel", "fotos"], StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<DiaryWeather, string> Weather = new()
    {
        [DiaryWeather.Sunny] = "sonnig", [DiaryWeather.Cloudy] = "bewölkt", [DiaryWeather.Rain] = "Regen", [DiaryWeather.Snow] = "Schnee",
        [DiaryWeather.Frost] = "Frost", [DiaryWeather.Wind] = "Wind",
    };

    private static readonly Dictionary<string, string> CheckTitles = new()
    {
        ["substrate"] = "Untergrund tragfähig, eben und sauber", ["edgeInsulation"] = "Randdämmstreifen vorhanden",
        ["heatingPressureTest"] = "Fußbodenheizung abgedrückt", ["access"] = "Zufahrt und Pumpenstandort", ["utilities"] = "Wasser und Strom vorhanden",
    };

    /// <param name="inspectionId">Nur dieses Protokoll (Erstbegehung) mit seinen Fotos.</param>
    public async Task<(byte[] Pdf, string FileName)?> BuildAsync(Guid bauakteId, IReadOnlySet<string> parts, int maxPhotos, CancellationToken cancellationToken,
        Guid? inspectionId = null, DateOnly? from = null, DateOnly? to = null)
    {
        var info = await bauakten.GetAsync(bauakteId, cancellationToken);
        if (info is null)
        {
            return null;
        }

        var pdfCompany = await branding.GetAsync(cancellationToken);
        var title = inspectionId is null ? "Bauakte" : "Erstbegehungsprotokoll";
        var label = inspectionId is null
            ? $"Bauakte {info.Number ?? "(ohne Nummer)"}: {info.Title}"
            : $"Erstbegehungsprotokoll {info.Number ?? ""}: {info.Title}";
        var printed = clock.GetUtcNow();
        var (document, section) = PdfErp.Create(label, title, pdfCompany, printedAt: printed);
        PdfErp.Head(section, pdfCompany, title,
        [
            new("Erstellt am", PdfReport.DateTime(printed)),
            new("Umfang", inspectionId is not null ? null : parts.SetEquals(AllParts) && from is null && to is null ? "vollständig" : "Auszug"),
        ],
        [new("Datum", Date(Today(clock)))],
        project: new(info.Number ?? "ohne Nummer", info.Title, inspectionId is null ? CreatedNote(info) : null), barcode: info.Number);
        var sheet = new PdfErpSheet(section);

        var diary = parts.Contains("tagebuch")
            ? await db.Set<DiaryEntry>().AsNoTracking().Where(d => d.BauakteId == bauakteId && (from == null || d.Day >= from) && (to == null || d.Day <= to)).OrderBy(d => d.Day).ThenBy(d => d.CreatedAt).ToListAsync(cancellationToken)
            : [];
        var inspections = parts.Contains("pruefungen")
            ? await db.Set<Inspection>().AsNoTracking().Where(i => i.BauakteId == bauakteId && (inspectionId == null || i.Id == inspectionId))
                .OrderBy(i => i.PerformedAt).ToListAsync(cancellationToken)
            : [];
        var onlyPhotos = inspectionId is null ? null : inspections.SelectMany(i => i.PhotoFileIds).ToList();
        var workItems = parts.Contains("maengel") || parts.Contains("fotos") ? await work.ListAsync(bauakteId, cancellationToken) : [];
        // Fotos und Videos der Akte (Videos als Hinweisfeld, kein Fehler); nur vollständig hochgeladene Dateien.
        var photos = parts.Contains("fotos")
            ? await db.Set<FileRecord>().AsNoTracking()
                .Where(f => f.BauakteId == bauakteId && (f.Kind == FileKind.Photo || f.Kind == FileKind.Video) && f.State == FileState.Stored
                    && (onlyPhotos == null || onlyPhotos.Contains(f.Id)))
                .OrderBy(f => f.CapturedAt ?? f.CreatedAt).ThenBy(f => f.Id).Take(maxPhotos).ToListAsync(cancellationToken)
            : [];
        // Fotos und Videos der Tagesberichte (Miniaturen bzw. Hinweis mit Dateiname und Länge).
        var diaryMediaIds = diary.SelectMany(d => d.PhotoFileIds.Concat(d.VideoFileIds)).Distinct().ToList();
        var diaryMedia = diaryMediaIds.Count == 0
            ? []
            : await db.Set<FileRecord>().AsNoTracking().Where(f => diaryMediaIds.Contains(f.Id) && f.BauakteId == bauakteId)
                .ToDictionaryAsync(f => f.Id, cancellationToken);
        var userIds = diary.Select(d => d.AuthorUserId).Concat(inspections.Select(i => i.PerformedByUserId)).Concat(photos.Select(p => p.UploadedByUserId))
            .Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        // Seite 1: Bauvorhaben als Titel, darunter Steckbrief, Kennwerte und alle übrigen Basisdaten (Bauakte-Bericht mit Übersicht)
        // oder nur die Eckdaten (Erstbegehungsprotokoll, Auszüge ohne Übersicht).
        var baseData = inspectionId is null && parts.Contains("uebersicht");
        var videoCount = photos.Count(p => p.Kind == FileKind.Video);
        var photoCount = photos.Count - videoCount;
        var workCount = parts.Contains("maengel") ? workItems.Count : 0;
        var content = string.Join("\n",
            diary.Count == 1 ? "1 Tagesbericht" : $"{diary.Count} Tagesberichte", inspections.Count == 1 ? "1 Prüfung" : $"{inspections.Count} Prüfungen",
            $"{workCount} Aufgaben und Mängel", photoCount == 1 ? "1 Foto" : $"{photoCount} Fotos") + (videoCount > 0 ? $"\n{videoCount} {(videoCount == 1 ? "Video" : "Videos")}" : string.Empty);
        if (baseData)
        {
            (await BaseDataAsync(info, cancellationToken)).Render(sheet, content);
        }
        else
        {
            sheet.Block("Eckdaten");
            sheet.Fields(
            [
                new("Status", BauaktePhases.Name(info.Phase)), new("Zuständig", info.ResponsibleName),
                new("Baustelle", Address(info.Street, info.PostalCode, info.City, "\n")),
                new("Kunde", info.Customer?.Name), new("Ausführung", Period(info.PlannedStart, info.PlannedEnd)),
                new("Fläche", info.Rooms.Count > 0 ? $"{Number(info.Rooms.Sum(r => r.AreaSquareMeters ?? 0))} m² in {RoomCount(info.Rooms.Count)}" : null),
                // Die Anlage steht bei Auszügen schon im Kopf („Angelegt am … von …“).
                new("Inhalt", content), new("Angelegt", inspectionId is null ? null : $"{PdfReport.DateTime(info.CreatedAt)}\nvon {info.CreatedByName}"),
            ]);
        }

        if (baseData && parts.Overlaps(["raeume", "tagebuch", "pruefungen", "maengel"]))
        {
            // Klare Trennung: die Dokumentation beginnt auf einer neuen Seite.
            sheet.End();
            section.AddPageBreak();
            sheet.Heading("Dokumentation der Bauakte");
        }

        if (parts.Contains("raeume"))
        {
            sheet.Block("Räume und Flächen");
            if (info.Rooms.Count == 0)
            {
                sheet.Note("Keine Räume erfasst.");
            }
            else
            {
                var table = sheet.Table(sheet.Columns(("Raum", 3.9, R.Left), ("Geschoss", 1.5, R.Left), ("Fläche", 2.3, R.Right), ("Estrich", 2.7, R.Left),
                    ("Dicke", 1.4, R.Right), ("Dämmung", 1.7, R.Right), ("Heizung", 1.5, R.Left), ("Status", 1.5, R.Left)));
                foreach (var r in info.Rooms)
                {
                    PdfErp.Line(table, r.Name, r.Floor, r.AreaSquareMeters is { } a ? $"{Number(a)} m²" : null, r.ScreedType,
                        r.ThicknessMillimeters is { } t ? $"{t} mm" : null, r.InsulationMillimeters is { } i ? $"{i} mm" : null,
                        r.UnderfloorHeating ? "ja" : "nein", r.Status);
                }

                PdfErp.Total(table, $"Summe ({info.Rooms.Count} {(info.Rooms.Count == 1 ? "Raum" : "Räume")})", null, $"{Number(info.Rooms.Sum(r => r.AreaSquareMeters ?? 0))} m²");
                sheet.Close(table);
            }
        }

        if (parts.Contains("tagebuch"))
        {
            sheet.Block("Bautagebuch");
            if (diary.Count == 0)
            {
                sheet.Note("Keine Einträge.");
            }
            else
            {
                var table = sheet.Table(sheet.Columns(("Datum", 2.8, R.Left), ("Angaben", 3.6, R.Left), ("Eintrag", 10.1, R.Left)));
                foreach (var entry in diary)
                {
                    var details = string.Join("\n", new[]
                    {
                        entry.StartTime is { } s ? $"{s:HH\\:mm}{(entry.EndTime is { } e ? $" bis {e:HH\\:mm}" : string.Empty)} Uhr" : null,
                        string.Join(", ", new[] { entry.Weather is { } w ? Weather.GetValueOrDefault(w) : null, entry.TemperatureCelsius is { } temp ? $"{temp} °C" : null }
                            .Where(v => !string.IsNullOrWhiteSpace(v))),
                        entry.WorkersPresent is { } n ? $"{n} anwesend" : null,
                        entry.Crew, names.GetValueOrDefault(entry.AuthorUserId),
                    }.Where(v => !string.IsNullOrWhiteSpace(v)));
                    var text = string.Join("\n", new[]
                    {
                        entry.Text.Length > 0 ? entry.Text : null,
                        entry.OpenTasks is { } open ? $"Noch zu tun: {open}" : null,
                        entry.Remarks is { } remarks ? $"Anmerkungen: {remarks}" : null,
                    }.Where(v => v is not null));
                    var row = PdfErp.Line(table, entry.Day.ToString("ddd dd.MM.yyyy", German), details, text);
                    await AddDiaryMediaAsync(row.Cells[2], table.Columns[2].Width.Centimeter - 0.25, entry, diaryMedia, cancellationToken);
                }

                sheet.Close(table);
            }
        }

        if (parts.Contains("pruefungen"))
        {
            sheet.Block("Prüfungen");
            var initial = inspections.Where(i => i.Kind == InspectionKind.InitialInspection).ToList();
            var cm = inspections.Where(i => i.Kind == InspectionKind.CmMeasurement).ToList();
            if (info.InitialInspectionWaiver is { } waiver && initial.Count == 0)
            {
                sheet.Fields(
                [
                    new("Erstbegehung", "nicht erforderlich"), new("Vermerkt", string.Join(", ", new[] { waiver.ByName, waiver.At is { } at ? PdfReport.DateTime(at) : null }
                        .Where(v => !string.IsNullOrWhiteSpace(v)))),
                    new("Begründung", waiver.Reason),
                ]);
            }
            else if (inspections.Count == 0)
            {
                sheet.Note("Keine Prüfungen erfasst.");
            }

            foreach (var i in initial)
            {
                sheet.Sub($"Erstbegehung am {PdfReport.DateTime(i.PerformedAt)}, {names.GetValueOrDefault(i.PerformedByUserId) ?? "?"}"
                    + (i.CorrectsInspectionId is null ? string.Empty : ", Korrektur"));
                if (i.NotRequired)
                {
                    sheet.Fields([new("Nicht notwendig", i.Remarks ?? "ja"), new("Notizen", i.Notes)], columns: 1);
                    continue;
                }

                var table = sheet.Table(sheet.Columns(("Prüfpunkt", 7.6, R.Left), ("Ergebnis", 2.4, R.Left), ("Bemerkung", 6.5, R.Left)));
                // Prüfpunkte in der Reihenfolge des Formulars (Stammdaten), ältere Punkte mit ihren festen Bezeichnungen.
                var schemaFields = await forms.FieldsAsync(FormSchemaKeys.Erstbegehung, cancellationToken);
                var titles = schemaFields.Where(f => f.Type == "check").Select(f => (f.Key, f.Label))
                    .Concat(CheckTitles.Select(c => (c.Key, c.Value))).Concat(i.Checks.Keys.Select(k => (k, k))).DistinctBy(c => c.Item1).ToList();
                foreach (var (key, text) in titles)
                {
                    if (i.Checks.TryGetValue(key, out var result))
                    {
                        var row = PdfErp.Line(table, text, result switch { CheckResult.Ok => "in Ordnung", CheckResult.NotOk => "Mangel", _ => "entfällt" },
                            i.CheckRemarks.GetValueOrDefault(key));
                        if (result == CheckResult.NotOk)
                        {
                            row.Cells[1].Format.Font.Bold = true;
                        }
                    }
                }

                sheet.Close(table);
                if (i.Values.Count > 0)
                {
                    var lists = await valueLists.GetAllAsync(cancellationToken);
                    var values = sheet.Table(sheet.Columns(("Angabe", 7.6, R.Left), ("Wert", 8.9, R.Left)));
                    // „Nur bei Ja“ (z. B. Art der Fußbodenheizung): nur, wenn das Ja/Nein-Feld der Erstbegehung auf „ja“ steht.
                    foreach (var f in schemaFields.Where(f => f.Type != "check" && i.Values.ContainsKey(f.Key)
                            && FormFieldVisibility.Shown(f, schemaFields, o => i.Values.TryGetValue(o.Key, out var ov) ? ov : null))
                        .Concat(i.Values.Keys.Where(k => schemaFields.All(f => f.Key != k)).Select(k => new FormFieldInfo(k, k, "text", null, null))))
                    {
                        var v = i.Values[f.Key];
                        var text = v.ValueKind switch
                        {
                            System.Text.Json.JsonValueKind.True => "ja",
                            System.Text.Json.JsonValueKind.False => "nein",
                            System.Text.Json.JsonValueKind.Number => $"{v.GetDecimal().ToString("0.##", PdfReport.German)}{(f.Unit is null ? "" : $" {f.Unit}")}",
                            _ => f.List is not null && lists.TryGetValue(f.List, out var l) ? l.FirstOrDefault(e => e.Key == v.GetString())?.Label ?? v.GetString() ?? "" : v.GetString() ?? "",
                        };
                        PdfErp.Line(values, f.Label, text);
                    }

                    sheet.Close(values);
                }

                sheet.Fields([new("Bemerkungen", i.Remarks), new("Notizen", i.Notes)], columns: 1);
            }

            if (cm.Count > 0)
            {
                sheet.Sub("CM-Messungen (Belegreife)");
                var table = sheet.Table(sheet.Columns(("Datum", 3.4, R.Left), ("Messort", 2.5, R.Left), ("Estrich", 3.6, R.Left), ("Messwert", 2.0, R.Right),
                    ("Grenzwert", 2.0, R.Right), ("Ergebnis", 3.0, R.Left)));
                foreach (var i in cm)
                {
                    var row = PdfErp.Line(table, PdfReport.DateTime(i.PerformedAt), i.Location,
                        string.Join("\n", new[]
                        {
                            i.Binder == ScreedBinderKind.Cement ? "Zement (CT)" : "Calciumsulfat (CA)",
                            string.Join(", ", new[] { i.Heated == true ? "beheizt" : null, i.ThicknessMm is { } t ? $"{t} mm" : null }.Where(v => v is not null)),
                        }.Where(v => v.Length > 0)),
                        $"{Number(i.MeasuredCmPercent, 1)} CM-%", i.LimitCmPercent is { } l ? $"{Number(l, 1)} CM-%" : null,
                        i.IsReadyForCovering switch { true => "belegreif", false => "nicht belegreif", _ => null });
                    row.Cells[5].Format.Font.Bold = true;
                }

                sheet.Close(table);
            }
        }

        if (parts.Contains("maengel"))
        {
            sheet.Block("Aufgaben und Mängel");
            if (workItems.Count == 0)
            {
                sheet.Note("Keine Aufgaben oder Mängel.");
            }
            else
            {
                var table = sheet.Table(sheet.Columns(("Art", 1.7, R.Left), ("Bezeichnung", 7.2, R.Left), ("Fällig", 2.2, R.Left), ("Zuständig", 3.0, R.Left),
                    ("Status", 2.4, R.Left)));
                foreach (var w in workItems)
                {
                    PdfErp.Line(table, w.IsDefect ? "Mangel" : "Aufgabe", string.IsNullOrWhiteSpace(w.Description) ? w.Title : $"{w.Title}\n{w.Description}",
                        w.DueDate is null ? null : Date(w.DueDate), w.AssigneeName,
                        w.CompletedAt is { } done ? $"{w.Status}\n{PdfReport.Date(DateOnly.FromDateTime(done.Date))}" : w.Status);
                }

                var defects = workItems.Count(w => w.IsDefect);
                PdfErp.Total(table, "Summe", $"{defects} {(defects == 1 ? "Mangel" : "Mängel")}, {workItems.Count - defects} {(workItems.Count - defects == 1 ? "Aufgabe" : "Aufgaben")}, "
                    + $"davon {workItems.Count(w => w.IsOpen)} offen");
                sheet.Close(table);
            }
        }

        if (parts.Contains("fotos") && photos.Count > 0)
        {
            sheet.End();
            section.AddPageBreak();
            sheet.Block("Fotodokumentation");
            var entries = new List<ReportPhoto>(photos.Count);
            for (var index = 0; index < photos.Count; index++)
            {
                var photo = photos[index];
                var room = info.Rooms.FirstOrDefault(r => r.Id != default && r.Id == photo.RoomId);
                var item = photo.WorkItemId is { } workItemId ? workItems.FirstOrDefault(w => w.Id == workItemId) : null;
                entries.Add(new ReportPhoto(await photoSource.LoadAsync(photo, cancellationToken),
                    $"{(photo.Kind == FileKind.Video ? "Video" : "Foto")} {index + 1}, {PdfReport.DateTime(photo.CapturedAt ?? photo.CreatedAt)}",
                    [
                        room is null ? null : $"Raum: {room.Name}{(string.IsNullOrWhiteSpace(room.Floor) ? string.Empty : $" ({room.Floor})")}",
                        item is null ? null : $"{(item.IsDefect ? "Mangel" : "Aufgabe")}: {item.Title}",
                        names.TryGetValue(photo.UploadedByUserId, out var by) ? $"Aufnahme: {by}" : null,
                        photo.Caption,
                    ]));
            }

            ReportPhotos.AddGrid(sheet, (await settings.GetAsync(cancellationToken)).Pdf.PhotosPerRow, entries);
        }

        sheet.End();

        if (inspectionId is null)
        {
            audit.Record("bauakte.report_printed", currentUser.UserId, "bauakte", bauakteId.ToString(),
                new Dictionary<string, string?> { ["parts"] = string.Join(",", parts.Order(StringComparer.Ordinal)), ["photos"] = photos.Count.ToString(German) });
            await db.SaveChangesAsync(cancellationToken);
        }

        PdfErp.UseFormFont(document);
        var pdf = Render(document);
        var name = SafeName($"Bauakte {info.Number ?? string.Empty} {info.Title}".Trim());
        return (pdf, $"{name} ({clock.GetUtcNow():yyyy-MM-dd}).pdf");
    }

    /// <summary>
    /// Anlageprotokoll (<see cref="CreationProtocolJob"/>): die bei der Anlage erfassten Angaben im ERP-Formularstil wie das Bauakte-PDF, mit
    /// Belegkopf und Logo auf Seite 1. Unabhängig vom angemeldeten Benutzer, daher auch im Hintergrund nutzbar; ohne Protokolleintrag „Bericht gedruckt“.
    /// </summary>
    /// <returns><c>null</c>, wenn die Bauakte nicht (mehr) existiert; sonst PDF, Dateiname und die eingeflossenen Fotos zum Mischplatz.</returns>
    public async Task<(byte[] Pdf, string FileName, IReadOnlyList<Guid> PhotoIds)?> BuildCreationProtocolAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        var info = await bauakten.GetAsync(bauakteId, cancellationToken);
        if (info is null)
        {
            return null;
        }

        const string title = "Anlageprotokoll";
        var created = TimeZoneInfo.ConvertTime(info.CreatedAt, Berlin);
        var pdfCompany = await branding.GetAsync(cancellationToken);
        var printed = clock.GetUtcNow();
        var (document, section) = PdfErp.Create($"{title} {info.Number ?? string.Empty}: {info.Title}", title, pdfCompany, printedAt: printed);
        PdfErp.Head(section, pdfCompany, title,
        [new("Erstellt am", PdfReport.DateTime(printed))],
        [],
        project: new(info.Number ?? "ohne Nummer", info.Title, CreatedNote(info)), barcode: info.Number);
        // Erstellungszeitpunkt nur im Kopf („Erstellt am“).
        var note = section.AddParagraph("Angaben, die bei der Anlage der Bauakte erfasst wurden.");
        note.Format.SpaceAfter = Unit.FromPoint(8);
        var sheet = new PdfErpSheet(section);
        var (render, photoIds) = await BaseDataAsync(info, cancellationToken, creation: true);
        render(sheet, null);
        sheet.End();
        PdfErp.UseFormFont(document);
        var day = created.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return (Render(document), SafeName($"{title} {info.Number ?? string.Empty} {day}".Replace("  ", " ", StringComparison.Ordinal)) + ".pdf", photoIds);
    }

    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>„Angelegt am TT.MM.JJJJ von Name“ für den Belegkopf (Tag in deutscher Zeit); ohne bekannten Namen nur das Datum.</summary>
    internal static string CreatedNote(BauakteReportInfo info)
    {
        var day = Date(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(info.CreatedAt, Berlin).DateTime));
        return string.IsNullOrWhiteSpace(info.CreatedByName) || info.CreatedByName.Trim() == "?" ? $"Angelegt am {day}" : $"Angelegt am {day} von {info.CreatedByName.Trim()}";
    }

    /// <summary>Höchstens so viele Fotos je Tagesbericht als Miniatur; die übrigen stehen als Hinweis darunter.</summary>
    internal const int DiaryThumbnails = 8;

    /// <summary>
    /// Fotos eines Tagesberichts als Miniaturen in der Zelle „Eintrag“ (nur vollständig hochgeladene), Videos als Zeile mit
    /// Dateiname und Länge. Noch nicht übertragene Dateien erscheinen als Hinweis, damit der Bericht vollständig bleibt.
    /// </summary>
    private async Task AddDiaryMediaAsync(MigraDoc.DocumentObjectModel.Tables.Cell cell, double width, DiaryEntry entry,
        IReadOnlyDictionary<Guid, FileRecord> media, CancellationToken cancellationToken)
    {
        var photos = entry.PhotoFileIds.Select(id => media.GetValueOrDefault(id)).OfType<FileRecord>().Where(f => f.Kind == FileKind.Photo).ToList();
        var stored = photos.Where(f => f.State == FileState.Stored).ToList();
        var shown = 0;
        if (stored.Count > 0)
        {
            const double size = 2.3;
            var holder = cell.AddParagraph();
            holder.Format.SpaceBefore = Unit.FromPoint(4);
            holder.Format.LineSpacingRule = MigraDoc.DocumentObjectModel.LineSpacingRule.Single;
            var perLine = Math.Max(1, (int)Math.Floor(width / (size + 0.2)));
            foreach (var photo in stored.Take(DiaryThumbnails))
            {
                if ((await photoSource.LoadThumbnailAsync(photo, cancellationToken)).Image is not { } image)
                {
                    continue;
                }

                if (shown > 0)
                {
                    if (shown % perLine == 0)
                    {
                        holder.AddLineBreak();
                    }
                    else
                    {
                        holder.AddSpace(2);
                    }
                }

                PdfImages.Add(holder, image, size, size);
                shown++;
            }
        }

        var lines = new List<string>();
        var rest = photos.Count - shown;
        if (rest > 0)
        {
            lines.Add(shown == 0
                ? $"{(rest == 1 ? "1 Foto" : $"{rest} Fotos")} (noch nicht übertragen oder nicht lesbar)"
                : $"{(rest == 1 ? "1 weiteres Foto" : $"{rest} weitere Fotos")} in der Bauakte");
        }

        foreach (var video in entry.VideoFileIds.Select(id => media.GetValueOrDefault(id)).OfType<FileRecord>().Where(f => f.Kind == FileKind.Video))
        {
            var facts = new[] { ReportPhotos.Duration(video.DurationSeconds) is { } length ? $"Länge {length}" : null,
                video.State == FileState.Stored ? null : "noch nicht übertragen" }.Where(v => v is not null);
            var suffix = string.Join(", ", facts);
            lines.Add($"Video: {video.OriginalName}{(suffix.Length > 0 ? $" ({suffix})" : string.Empty)}");
        }

        if (lines.Count > 0)
        {
            var note = cell.AddParagraph();
            note.Format.SpaceBefore = Unit.FromPoint(shown > 0 ? 2 : 4);
            note.Format.Font.Size = PdfErp.Small;
            for (var i = 0; i < lines.Count; i++)
            {
                if (i > 0)
                {
                    note.AddLineBreak();
                }

                note.AddText(lines[i]);
            }
        }
    }

    /// <summary>
    /// Basisdaten auf Seite 1 des Bauakte-Berichts im Stil eines ERP-Lieferscheins, in der Reihenfolge, in der ein Estrichleger liest:
    /// oben der Steckbrief mit dem Organisatorischen (Wichtigste Angaben außer Estrich, Status, Baustelle, Kunde, Ansprechpartner vor Ort,
    /// Zuständig, Ausführung, Wunschtermin, nächster Einsatz, offene Punkte) und den Angaben zum Bauvorhaben (Team, Bauabschnitte, Gruppe
    /// „Bauvorhaben“ des Formulars), direkt darunter die Kennwerte: zuerst der Abschnitt „Estrich“ mit allen Angaben zum Estrich (Art und
    /// Klasse, Dicke, Konstruktion und Dämmung, Heizung, Flächen, Belegreife; nur dort), danach die übrigen Gruppen des Formulars. Direkt
    /// darunter die Baustellenbedingungen (Zugang, Anlieferung, Mischplatz mit kleinen Fotos, Wasser, Strom, Restsand;
    /// <see cref="SiteConditions"/>), dann Flächen nach Geschoss, Termine und Prüfungen, Baustelle, Kunde und Beteiligte, Bemerkungen (im
    /// Bericht immer, auch leer), Lexware Office und Erfassung. Nummer, Bezeichnung und Anlage („Angelegt am … von …“) stehen nur im Kopf.
    /// Jede Angabe steht nur einmal; leere Angaben entfallen, „nicht erfasst“ nur dort, wo das Fehlen auf der Baustelle zählt.
    /// Einsatzplanung, Aufgaben und Mängel und Lexware Office nur mit eingeschaltetem Modul und Leserecht, Erstbegehung und Belegreife nur
    /// mit Modul. Preise und Beträge enthält die Seite nicht.
    /// </summary>
    /// <param name="creation">
    /// Anlageprotokoll: nur die bei der Anlage erfassten Angaben, unabhängig von den Rechten eines Benutzers (läuft im Hintergrund).
    /// Ohne Einsatzplanung, Aufgaben und Mängel, Prüfungen und Lexware Office; „Status“ heißt „Angelegt als“, die Anlage steht im Kopf,
    /// der Abschnitt „Estrich“ der Kennwerte wie im Bericht, Bemerkungen nur mit Inhalt, die Fotos zum Mischplatz erscheinen zum Schluss
    /// groß mit Beschriftung.
    /// </param>
    /// <returns>Ausgabe und die IDs der vollständig hochgeladenen Fotos zum Mischplatz, die eingeflossen sind.</returns>
    private async Task<(Action<PdfErpSheet, string?> Render, IReadOnlyList<Guid> MixingPhotoIds)> BaseDataAsync(BauakteReportInfo info,
        CancellationToken cancellationToken, bool creation = false)
    {
        const string Missing = "nicht erfasst";
        var data = await bauakten.BaseDataAsync(info.Id, cancellationToken);
        var granted = creation ? new HashSet<string>() : await permissions.GetAsync(cancellationToken);
        var systemSettings = await settings.GetAsync(cancellationToken);
        var modules = systemSettings.Modules;
        var today = Today(clock);
        static string? Join(string separator, params string?[] values)
        {
            var text = string.Join(separator, values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()));
            return text.Length == 0 ? null : text;
        }

        // Einsatzplanung
        IReadOnlyList<BauakteAssignmentInfo>? planned = modules.IsEnabled(AppModules.Planning) && granted.Contains(Permissions.PlanningRead)
            ? await assignments.ListAsync(info.Id, cancellationToken) : null;
        var next = planned?.Where(a => a.Day >= today).OrderBy(a => a.Day).ThenBy(a => a.StartTime ?? TimeOnly.MinValue).FirstOrDefault();

        // Prüfungen
        List<Inspection>? checks = !creation && modules.IsEnabled(AppModules.Inspections)
            ? await db.Set<Inspection>().AsNoTracking().Where(i => i.BauakteId == info.Id).OrderBy(i => i.PerformedAt).ToListAsync(cancellationToken) : null;
        var cm = checks?.Where(i => i.Kind == InspectionKind.CmMeasurement).ToList() ?? [];
        var ready = cm.FirstOrDefault(i => i.IsReadyForCovering == true);

        // Aufgaben und Mängel
        var showWork = granted.Contains(Permissions.WorkRead) && (modules.IsEnabled(AppModules.Tasks) || modules.IsEnabled(AppModules.Defects));
        var open = showWork ? (await work.ListAsync(info.Id, cancellationToken)).Where(w => w.IsOpen).ToList() : [];
        var overdue = open.Count(w => w.DueDate < today);
        var openDefects = open.Count(w => w.IsDefect);

        // Steckbrief
        var rooms = info.Rooms;
        var heated = rooms.Where(r => r.UnderfloorHeating).ToList();
        var screeds = rooms.Where(r => r.ScreedType is not null).Select(r => r.ScreedType!).Distinct().ToList();
        var profile = new List<Field>
        {
            new(creation ? "Angelegt als" : "Status", BauaktePhases.Name(info.Phase)),
            new("Baustelle", Address(info.Street, info.PostalCode, info.City, "\n") ?? Missing),
            new("Kunde", info.Customer?.Name ?? Missing),
            new("Ansprechpartner vor Ort", info.SiteContactName is null && info.SiteContactPhone is null
                ? Missing : Join("\n", info.SiteContactName, info.SiteContactPhone is null ? null : $"Tel. {info.SiteContactPhone}")),
            new("Zuständig", info.ResponsibleName ?? "nicht zugewiesen"),
            // Ausführung: erfasster Zeitraum, sonst aus der Einsatzplanung (erster bis letzter Einsatz).
            new("Ausführung", info.PlannedStart is null && info.PlannedEnd is null
                ? planned is { Count: > 0 } ? $"{Period(planned.Min(a => a.Day), planned.Max(a => a.Day))}\nlaut Einsatzplanung" : null
                : info.PlannedEnd is null ? $"ab {Date(info.PlannedStart)}" : info.PlannedStart is null ? $"bis {Date(info.PlannedEnd)}"
                : $"{Date(info.PlannedStart)} bis {Date(info.PlannedEnd)}"),
            new("Nächster Einsatz", planned is null ? null : next is null
                ? (planned.Count == 0 ? "nicht eingeplant" : "kein weiterer geplant")
                : Join("\n", Join(", ", next.Day.ToString("ddd dd.MM.yyyy", German), next.StartTime is { } t ? $"{t:HH\\:mm} Uhr" : null),
                    next.Activity, next.CrewName)),
            new("Offene Punkte", showWork ? (open.Count == 0 ? "nichts offen"
                : Join(", ", $"{openDefects} {(openDefects == 1 ? "Mangel" : "Mängel")}",
                    $"{open.Count - openDefects} {(open.Count - openDefects == 1 ? "Aufgabe" : "Aufgaben")}",
                    overdue > 0 ? $"{overdue} überfällig" : null)) : null),
        };

        // Wichtigste Angaben (Verwaltung, Stammdaten; bis zu zehn, geordnet) stehen im Steckbrief zuerst und nur dort. Ausführung von
        // und bis erscheinen zusammen als „Ausführung“. Angaben zum Estrich stehen dagegen immer im Block „Kennwerte“ (Abschnitt „Estrich“).
        var keyFields = await forms.KeyFieldsAsync(cancellationToken);
        var keyKeys = keyFields.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var keyLists = await valueLists.GetAllAsync(cancellationToken);
        System.Text.Json.JsonElement? projectJson = data is null ? null : System.Text.Json.JsonSerializer.SerializeToElement(data.Project, ProjectJson);
        var period = profile.Single(f => f.Label == "Ausführung");
        var allFields = await forms.FieldsAsync(FormSchemaKeys.Bauakte, cancellationToken);
        // Bedingung „nur bei Ja“ (z. B. Art der Fußbodenheizung): nur drucken, wenn das Ja/Nein-Feld auf „ja“ steht; der Wert bleibt gespeichert.
        System.Text.Json.JsonElement? ProjectValue(FormFieldInfo field) =>
            field.Path is { } p && p.StartsWith("project.", StringComparison.Ordinal) && projectJson is { } pv ? Read(pv, p["project.".Length..]) : null;
        // Angaben zum Estrich: eingebaute Felder (wo immer sie im Formular stehen) und eigene Felder der Gruppe mit der Estrichart.
        var screedGroup = allFields.FirstOrDefault(f => f.Key == "screedType")?.Group ?? "Estrich";
        var screedKeys = ScreedFields.Concat(allFields
                .Where(f => f.Group == screedGroup && f.Type != "textarea" && f.Path is { } sp && sp.StartsWith("project.", StringComparison.Ordinal))
                .Select(f => f.Key))
            .ToHashSet(StringComparer.Ordinal);
        var key = new List<Field>();
        foreach (var f in keyFields)
        {
            if (screedKeys.Contains(f.Key) || !FormFieldVisibility.Shown(f, allFields, ProjectValue))
            {
                continue;
            }

            if (f.Key is "plannedStart" or "plannedEnd")
            {
                if (!key.Any(k => k.Label == period.Label))
                {
                    key.Add(period with { Value = period.Value ?? Missing });
                    profile.Remove(period);
                }

                continue;
            }

            var value = f.Path is { } path && path.StartsWith("project.", StringComparison.Ordinal) && projectJson is { } projectValues
                ? Read(projectValues, path["project.".Length..]) : null;
            key.Add(new(f.Label, value is { } v ? Format(f, v, keyLists) ?? Missing : Missing));
        }

        profile.InsertRange(0, key);

        // Wunschtermin des Kunden gleich bei der Ausführung (sofern nicht schon unter den Wichtigsten Angaben).
        if (data?.Project.DesiredDate is { } desired && !keyKeys.Contains("desiredDate"))
        {
            var at = profile.FindIndex(f => f.Label == period.Label);
            profile.Insert(at < 0 ? key.Count : at + 1, new("Wunschtermin", Date(desired)));
        }

        // Baustellenbedingungen als eigener Block; was schon unter den Wichtigsten Angaben steht, entfällt hier.
        var conditions = SiteConditions.Of(data?.Project, keyLists)
            .Where(l => !SiteConditions.Fields[l.Key].All(keyKeys.Contains)).Select(l => new Field(l.Label, l.Value)).ToList();
        var conditionFields = SiteConditions.Fields.Values.SelectMany(k => k).Append("desiredDate").ToHashSet(StringComparer.Ordinal);

        // Bemerkungen (immer als eigener Block): Storno- und Prüfgrund, Hinweise und Zugang, Beschreibung, mehrzeilige Felder des Formulars.
        var remarks = new List<Field>();
        if (info.Phase == BauaktePhase.Cancelled)
        {
            remarks.Add(new("Stornogrund", data?.CancellationReason));
        }

        if (info.Phase == BauaktePhase.Review)
        {
            remarks.Add(new("Abschlussprüfung", data?.ReviewReason));
        }

        remarks.Add(new("Hinweise und Zugang", info.SiteNotes));
        remarks.Add(new("Herkunft", info.OriginNote));
        remarks.Add(new("Beschreibung", info.Description));

        // Abschnitte in fester Reihenfolge; Kennwerte und eigene Felder in Gruppen und Reihenfolge des Formulars.
        var project = new List<Field>
        {
            // Team ohne die zuständige Person (steht unter „Zuständig“).
            new("Team", info.Team.Where(t => t != info.ResponsibleName).ToList() is { Count: > 0 } team ? string.Join(", ", team) : null),
            new("Bauabschnitte", data is { Sections.Count: > 0 } ? string.Join(", ", data.Sections) : null),
        };
        var site = new List<Field>
        {
            new("E-Mail vor Ort", data?.SiteContactEmail),
            new("Koordinaten", data is { Latitude: { } lat, Longitude: { } lon }
                ? $"{lat.ToString("0.00000", German)}, {lon.ToString("0.00000", German)}" : null),
        };
        // Abschnitt „Estrich“ der Kennwerte: alle Angaben zum Estrich an einer Stelle, geordnet nach Art und Klasse, Dicke, Konstruktion
        // und Dämmung, Heizung, eigenen Feldern der Gruppe, Flächen und Belegreife. Werte aus den Räumen ergänzen die Angaben des Formulars;
        // Wichtigste Angaben ohne Wert als „nicht erfasst“.
        var screedPerFloor = rooms.Select(r => r.ScreedType ?? string.Empty).Distinct().Count() > 1;
        var screed = new List<Field>();
        void AddScreed(string fieldKey)
        {
            if (allFields.FirstOrDefault(f => f.Key == fieldKey) is not { Path: { } path } f || !path.StartsWith("project.", StringComparison.Ordinal)
                || !FormFieldVisibility.Shown(f, allFields, ProjectValue))
            {
                return;
            }

            var text = ProjectValue(f) is { } v ? Format(f, v, keyLists) : null;
            // Ein Ausgleich auf der Bodenplatte ist die Ausnahme: Ohne Eintrag fehlt nichts, die Zeile entfällt.
            screed.Add(new(f.Label, text ?? (keyKeys.Contains(fieldKey) && fieldKey != ValueLists.BaseLeveling ? Missing : null)));
        }

        AddScreed("screedType");
        AddScreed("baseLeveling");
        AddScreed("strengthClass");
        screed.Add(new("Estrich der Räume", screedPerFloor ? "verschieden, siehe Flächen nach Geschoss" : screeds.Count == 1 ? screeds[0] : null));
        AddScreed("nominalThicknessMm");
        screed.Add(new("Estrichdicke der Räume", Range(rooms.Select(r => r.ThicknessMillimeters))));
        AddScreed("construction");
        AddScreed("insulation");
        AddScreed("insulationThicknessMm");
        screed.Add(new("Dämmdicke der Räume", Range(rooms.Select(r => r.InsulationMillimeters))));
        AddScreed("underfloorHeating");
        AddScreed("heatingType");
        foreach (var f in allFields.Where(f => screedKeys.Contains(f.Key) && !ScreedFields.Contains(f.Key)))
        {
            AddScreed(f.Key);
        }

        AddScreed("totalArea");
        screed.Add(new("Fläche der Räume", rooms.Count == 0 ? null : $"{Number(rooms.Sum(r => r.AreaSquareMeters ?? 0))} m² in {RoomCount(rooms.Count)}"));
        screed.Add(new("Heizestrich", rooms.Count == 0 ? null : heated.Count > 0 ? $"{Number(heated.Sum(r => r.AreaSquareMeters ?? 0))} m²" : "ohne"));
        var latest = ready ?? (cm.Count > 0 ? cm[^1] : null);
        screed.Add(new("Belegreife (CM-Messung)", latest is null ? null
            : Join("\n", Join(", ", ready is not null ? "belegreif" : "noch nicht belegreif",
                latest.MeasuredCmPercent is { } percent ? $"{Number(percent, 1)} CM-%" : null), PdfReport.DateTime(latest.PerformedAt))));

        // Wichtigste Angaben stehen im Steckbrief (Anlageprotokoll: nur die Termine unter „Termine“, die übrigen in ihrer Gruppe).
        var shownKeys = creation ? keyFields.Where(f => f.Type == "date").Select(f => f.Key).ToHashSet(StringComparer.Ordinal) : keyKeys;
        var figures = new List<(string Group, List<Field> Items)>();
        if (data is not null)
        {
            var fields = await forms.FieldsAsync(FormSchemaKeys.Bauakte, cancellationToken);
            var lists = await valueLists.GetAllAsync(cancellationToken);
            var json = System.Text.Json.JsonSerializer.SerializeToElement(data.Project, ProjectJson);
            foreach (var group in fields.Where(f => f.Path is { } path && path.StartsWith("project.", StringComparison.Ordinal)).GroupBy(f => f.Group ?? "Weitere Angaben"))
            {
                var items = new List<Field>();
                // Wunschtermin und Baustellenbedingungen stehen im Steckbrief bzw. im eigenen Block, Angaben zum Estrich im Abschnitt „Estrich“.
                foreach (var f in group.Where(f => !shownKeys.Contains(f.Key) && !screedKeys.Contains(f.Key) && !(conditionFields.Contains(f.Key) && f.Path == $"project.{f.Key}")
                    && FormFieldVisibility.Shown(f, fields, ProjectValue)))
                {
                    if (Read(json, f.Path!["project.".Length..]) is not { } v)
                    {
                        continue;
                    }

                    // Mehrzeilige Felder sind Bemerkungen.
                    (f.Type == "textarea" ? remarks : items).Add(new(f.Label, Format(f, v, lists)));
                }

                if (string.Equals(group.Key, "Bauvorhaben", StringComparison.OrdinalIgnoreCase))
                {
                    project.AddRange(items);
                }
                else if (string.Equals(group.Key, "Baustelle", StringComparison.OrdinalIgnoreCase))
                {
                    site.AddRange(items);
                }
                else
                {
                    figures.Add((group.Key, items));
                }
            }

            // Eigene Felder, die nicht mehr im Formular stehen, gehen nicht verloren.
            var known = fields.Select(f => f.Path).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var orphans = (data.Project.Custom ?? new Dictionary<string, System.Text.Json.JsonElement>())
                .Where(c => !known.Contains($"project.custom.{c.Key}")).ToList();
            if (orphans.Count > 0)
            {
                figures.Add(("Weitere Angaben", [.. orphans.Select(c => new Field(c.Key, Format(new FormFieldInfo(c.Key, c.Key, "text", null, null), c.Value, lists)))]));
            }
        }

        // Fotos zum Mischplatz: kleine Vorschaubilder im Block „Baustellenbedingungen“ (Anlageprotokoll: groß mit Beschriftung).
        var mixingPhotos = new List<PdfImage>();
        var mixingLarge = new List<ReportPhoto>();
        var mixingStored = new List<Guid>();
        if (data?.Project.MixingSitePhotoIds is { Count: > 0 } mixingIds)
        {
            var files = await db.Set<FileRecord>().AsNoTracking()
                .Where(f => mixingIds.Contains(f.Id) && f.BauakteId == info.Id && f.Kind == FileKind.Photo && f.State == FileState.Stored)
                .ToListAsync(cancellationToken);
            foreach (var file in files.OrderBy(f => mixingIds.ToList().IndexOf(f.Id)))
            {
                mixingStored.Add(file.Id);
                if (creation)
                {
                    mixingLarge.Add(new ReportPhoto(await photoSource.LoadAsync(file, cancellationToken),
                        $"Foto {mixingLarge.Count + 1}, {PdfReport.DateTime(file.CapturedAt ?? file.CreatedAt)}", [file.Caption]));
                }
                else if ((await photoSource.LoadThumbnailAsync(file, cancellationToken)).Image is { } image)
                {
                    mixingPhotos.Add(image);
                }
            }
        }


        // Kunde (Name steht im Steckbrief)
        var customer = new List<Field>();
        if (info.Customer is { } c)
        {
            var details = data?.Customer;
            customer.Add(new("Kundennummer", c.CustomerNumber));
            customer.Add(new("Anschrift", Address(c.Street, c.PostalCode, c.City, "\n")));
            customer.Add(new("Telefon", details is { Phones.Count: > 0 } ? string.Join("\n", details.Phones.Select(Split)) : c.Phone));
            customer.Add(new("E-Mail", details is { Emails.Count: > 0 } ? string.Join("\n", details.Emails.Select(Split)) : c.Email));
            customer.Add(new("Rechnungsanschrift", details?.BillingAddress?.Replace(", ", "\n", StringComparison.Ordinal)));
            customer.Add(new("Lieferanschrift", details?.DeliveryAddress?.Replace(", ", "\n", StringComparison.Ordinal)));
        }

        var persons = data?.Customer?.Persons ?? [];

        // Lange Einträge mit Zusatz in Klammern: Zusatz in die nächste Zeile statt Umbruch mitten in der Adresse.
        static string Split(string entry) => entry.Length > 26 && entry.IndexOf(" (", StringComparison.Ordinal) is > 0 and var at
            ? $"{entry[..at]}\n{entry[(at + 1)..]}" : entry;

        // Termine und Prüfungen
        var dates = new List<Field>();
        if (planned is not null)
        {
            // Die Kolonne des nächsten Einsatzes steht im Steckbrief.
            List<string> crews = [.. planned.Select(a => a.CrewName).OfType<string>().Distinct().Where(c => c != next?.CrewName)];
            dates.Add(new(next?.CrewName is null ? "Kolonnen" : "Weitere Kolonnen", crews.Count > 0 ? string.Join(", ", crews) : null));
            dates.Add(new("Einsätze", planned.Count > 0
                ? $"{planned.Count} insgesamt\n{planned.Count(a => a.Day < today)} erledigt, {planned.Count(a => a.Day >= today)} geplant" : null));
        }

        if (checks is not null)
        {
            var initial = checks.FirstOrDefault(i => i.Kind == InspectionKind.InitialInspection);
            dates.Add(new("Erstbegehung", initial is not null
                ? (initial.NotRequired ? Join("\n", $"nicht notwendig, {PdfReport.DateTime(initial.PerformedAt)}", initial.Remarks) : $"durchgeführt\n{PdfReport.DateTime(initial.PerformedAt)}")
                : info.InitialInspectionWaiver is { } waiver
                    ? Join("\n", "nicht erforderlich", Join(", ", waiver.ByName, waiver.At is { } at ? PdfReport.DateTime(at) : null), waiver.Reason is null ? null : $"Begründung: {waiver.Reason}")
                    : "erforderlich, noch offen"));
        }

        // Anlageprotokoll: „Erstbegehung nicht erforderlich“, sofern schon bei der Anlage vermerkt (nur mit Modul „Erstbegehung“).
        if (creation && modules.IsEnabled(AppModules.Inspections) && info.InitialInspectionWaiver is { } creationWaiver)
        {
            dates.Add(new("Erstbegehung", Join("\n", "nicht erforderlich", creationWaiver.Reason is null ? null : $"Begründung: {creationWaiver.Reason}")));
        }

        // Anlageprotokoll: Der Steckbrief nennt nur, was und für wen angelegt wurde (Art, Baustelle, Kunde, Ansprechpartner, Zuständig) und
        // die Angaben zum Bauvorhaben; die Anlage steht im Kopf.
        // Termine (Wunschtermin, Ausführung) stehen im Block „Termine“, Angaben zum Estrich in den Kennwerten, die übrigen Wichtigsten
        // Angaben in ihrer Gruppe des Formulars.
        if (creation)
        {
            var dateLabels = keyFields.Where(f => f.Type == "date").Select(f => f.Label).Append(period.Label).Append("Wunschtermin")
                .ToHashSet(StringComparer.Ordinal);
            dates.InsertRange(0, profile.Where(f => dateLabels.Contains(f.Label)));
            profile = [.. profile.Where(f => f.Label is "Angelegt als" or "Baustelle" or "Kunde" or "Ansprechpartner vor Ort" or "Zuständig")];
        }

        // Angaben zum Bauvorhaben (Team, Bauabschnitte, Gruppe „Bauvorhaben“ des Formulars) stehen im Steckbrief, kein eigener Block.
        // Nummer, Bezeichnung und Anlage stehen nur im Kopf.
        profile.AddRange(project);

        // Flächen nach Geschoss (Tabelle mit Summe), der Estrich je Geschoss nur, wenn er sich unterscheidet; Dicken stehen in den Kennwerten.
        var floors = rooms.GroupBy(r => (Floor: r.Floor ?? string.Empty, Screed: screedPerFloor ? r.ScreedType ?? string.Empty : string.Empty))
            .Select(g => (g.Key.Floor, g.Key.Screed, Count: g.Count(), Area: g.Sum(r => r.AreaSquareMeters ?? 0), Heated: g.Where(r => r.UnderfloorHeating).Sum(r => r.AreaSquareMeters ?? 0)))
            .ToList();
        var roomFacts = rooms.Count == 0 ? [] : new List<Field>
        {
            new("Stand der Räume", string.Join(", ", rooms.GroupBy(r => r.Status).Select(g => $"{g.Count()} {g.Key}"))),
        };

        // Lexware Office: Kontakt und Belege (nur Nummern und Datum, keine Beträge)
        BauakteLexwareLinkInfo? lexware = null;
        if (!creation && modules.IsEnabled(AppModules.Lexware) && granted.Contains(Permissions.InvoicesRead))
        {
            lexware = await lexwareLinks.GetAsync(info.Id, data?.Customer?.Id, cancellationToken);
        }

        // Reihenfolge, wie ein Estrichleger liest: Steckbrief, Kennwerte (Estrich zuerst), Baustellenbedingungen, Flächen nach Geschoss,
        // Termine, Kunde und Beteiligte, übrige Basisdaten, Bemerkungen; im Anlageprotokoll zuletzt die Fotos zum Mischplatz.
        void Render(PdfErpSheet sheet, string? content)
        {
            sheet.Block("Steckbrief");
            sheet.Fields(profile);

            if (Filled(screed).Count > 0 || figures.Any(f => Filled(f.Items).Count > 0))
            {
                sheet.Block("Kennwerte");
                if (Filled(screed).Count > 0)
                {
                    sheet.Sub("Estrich");
                    sheet.Fields(screed);
                }

                foreach (var (group, items) in figures.Where(f => Filled(f.Items).Count > 0))
                {
                    sheet.Sub(group);
                    sheet.Fields(items);
                }
            }

            // Baustellenbedingungen direkt unter den Kennwerten.
            if (conditions.Count > 0 || mixingPhotos.Count > 0)
            {
                sheet.Block("Baustellenbedingungen");
                sheet.Fields(conditions);
                if (mixingPhotos.Count > 0)
                {
                    // Kleine Vorschaubilder in einer Reihe (wie im Bautagebuch); die großen Fotos stehen unter „Fotos“.
                    sheet.Sub("Fotos zum Mischplatz");
                    const double size = 2.6;
                    var (strip, top) = sheet.Begin([new Column(string.Empty, sheet.Width)]);
                    var row = strip.AddRow();
                    PdfErp.FrameRow(row, 1, top);
                    row.TopPadding = Unit.FromPoint(4);
                    row.BottomPadding = Unit.FromPoint(4);
                    row.Borders.Bottom.Width = PdfErp.Frame;
                    row.Borders.Bottom.Color = PdfErp.Ink;
                    var holder = row.Cells[0].AddParagraph();
                    holder.Format.LineSpacingRule = LineSpacingRule.Single;
                    var perLine = Math.Max(1, (int)Math.Floor((sheet.Width - 0.3) / (size + 0.2)));
                    for (var i = 0; i < mixingPhotos.Count; i++)
                    {
                        if (i > 0)
                        {
                            if (i % perLine == 0)
                            {
                                holder.AddLineBreak();
                            }
                            else
                            {
                                holder.AddSpace(2);
                            }
                        }

                        PdfImages.Add(holder, mixingPhotos[i], size, size);
                    }
                }
            }

            if (floors.Count > 0)
            {
                sheet.Block("Flächen nach Geschoss");
                var table = screedPerFloor
                    ? sheet.Table(sheet.Columns(("Geschoss", 2.6, R.Left), ("Estrich", 4.4, R.Left), ("Räume", 2.0, R.Right), ("Fläche", 3.5, R.Right),
                        ("davon Heizestrich", 4.0, R.Right)))
                    : sheet.Table(sheet.Columns(("Geschoss", 7.0, R.Left), ("Räume", 2.0, R.Right), ("Fläche", 3.5, R.Right), ("davon Heizestrich", 4.0, R.Right)));
                foreach (var f in floors)
                {
                    string?[] cells = [f.Floor, f.Count.ToString(German), $"{Number(f.Area)} m²", f.Heated > 0 ? $"{Number(f.Heated)} m²" : null];
                    PdfErp.Line(table, screedPerFloor ? [cells[0], f.Screed, .. cells[1..]] : cells);
                }

                string?[] total = ["Summe", rooms.Count.ToString(German), $"{Number(floors.Sum(f => f.Area))} m²", $"{Number(floors.Sum(f => f.Heated))} m²"];
                PdfErp.Total(table, screedPerFloor ? [total[0], null, .. total[1..]] : total);
                sheet.Close(table);
                sheet.Fields(roomFacts);
            }

            Block(creation ? "Termine" : "Termine und Prüfungen", dates);

            Block("Baustelle", site);
            if (customer.Count > 0 || persons.Count > 0)
            {
                sheet.Block("Kunde");
                sheet.Fields(customer);
                if (persons.Count > 0)
                {
                    sheet.Sub("Ansprechpartner beim Kunden");
                    var table = sheet.Table(sheet.Columns(("Name", 4.6, R.Left), ("Funktion", 3.4, R.Left), ("Telefon", 3.4, R.Left), ("E-Mail", 5.1, R.Left)));
                    foreach (var p in persons)
                    {
                        PdfErp.Line(table, p.Name, p.Function, p.Phone, p.Email);
                    }

                    sheet.Close(table);
                }
            }

            var parties = data?.Parties ?? [];
            if (parties.Count > 0)
            {
                sheet.Block("Beteiligte und Kontakte");
                var table = sheet.Table(sheet.Columns(("Rolle", 3.2, R.Left), ("Name und Anschrift", 5.8, R.Left), ("Telefon", 3.3, R.Left), ("E-Mail", 4.2, R.Left)));
                foreach (var p in parties)
                {
                    PdfErp.Line(table, p.IsPrimary ? $"{p.Role}\n(Hauptkontakt)" : p.Role, Join("\n", p.Name, p.Company, p.Address, p.Note),
                        string.Join("\n", p.Phones), string.Join("\n", p.Emails));
                }

                sheet.Close(table);
            }

            // Bemerkungen: im Bauakte-Bericht immer als eigener Block (auch leer), im Anlageprotokoll nur mit Inhalt.
            if (!creation || Filled(remarks).Count > 0)
            {
                sheet.Block("Bemerkungen");
                if (Filled(remarks).Count == 0)
                {
                    sheet.Note("Keine Bemerkungen");
                }
                else
                {
                    sheet.Fields(remarks, columns: 1);
                }
            }

            if (lexware is not null)
            {
                sheet.Block("Lexware Office");
                sheet.Fields([new("Kontakt in Lexware", info.Customer is null ? null
                    : Join(", ", lexware.ContactName, lexware.ContactNumber is null ? null : $"Kundennummer {lexware.ContactNumber}") ?? "nicht verknüpft")], columns: 1);
                if (lexware.Vouchers.Count > 0)
                {
                    var table = sheet.Table(sheet.Columns(("Beleg", 6.0, R.Left), ("Nummer", 5.5, R.Left), ("Belegdatum", 5.0, R.Left)));
                    foreach (var v in lexware.Vouchers)
                    {
                        PdfErp.Line(table, v.Type, v.Number ?? "Entwurf ohne Nummer", v.Date is null ? null : Date(v.Date));
                    }

                    sheet.Close(table);
                }
                else if (info.Customer is null)
                {
                    sheet.Note("Keine Belege verknüpft.");
                }
            }

            // Anlageprotokoll: Die Anlage steht im Kopf, die Fotos zum Mischplatz groß mit Beschriftung zum Schluss.
            if (creation)
            {
                if (mixingLarge.Count > 0)
                {
                    sheet.Block("Fotos zum Mischplatz");
                    ReportPhotos.AddGrid(sheet, systemSettings.Pdf.PhotosPerRow, mixingLarge);
                }
            }
            else
            {
                Block("Erfassung",
                [
                    new("Zuletzt geändert", data is null ? null : PdfReport.DateTime(data.UpdatedAt)),
                    new("Inhalt", content),
                ]);
            }

            sheet.End();

            void Block(string title, List<Field> fields)
            {
                if (Filled(fields).Count == 0)
                {
                    return;
                }

                sheet.Block(title);
                sheet.Fields(fields);
            }
        }

        return (Render, mixingStored);
    }

    /// <summary>
    /// Eingebaute Felder zum Estrich: stehen im PDF nur im Block „Kennwerte“, Abschnitt „Estrich“ (nie im Steckbrief oder in anderen Gruppen).
    /// </summary>
    private static readonly HashSet<string> ScreedFields = new(StringComparer.Ordinal)
    {
        "screedType", "baseLeveling", "strengthClass", "nominalThicknessMm", "construction", "insulation", "insulationThicknessMm", "underfloorHeating", "heatingType",
        "totalArea",
    };

    /// <summary>Angaben mit Wert.</summary>
    private static List<Field> Filled(IEnumerable<Field> fields) => [.. fields.Where(f => !string.IsNullOrWhiteSpace(f.Value))];

    private static string RoomCount(int count) => count == 1 ? "1 Raum" : $"{count} Räumen";

    private static readonly System.Text.Json.JsonSerializerOptions ProjectJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    private static string? Range(IEnumerable<int?> values)
    {
        var set = values.OfType<int>().ToList();
        return set.Count == 0 ? null : set.Min() == set.Max() ? $"{set.Min()} mm" : $"{set.Min()} bis {set.Max()} mm";
    }

    /// <summary>Wert unter <paramref name="path"/> (z. B. <c>totalArea</c> oder <c>custom.x</c>) der Kennwerte; leere Werte als <c>null</c>.</summary>
    private static System.Text.Json.JsonElement? Read(System.Text.Json.JsonElement project, string path)
    {
        var current = project;
        foreach (var part in path.Split('.'))
        {
            if (current.ValueKind != System.Text.Json.JsonValueKind.Object || !current.TryGetProperty(part, out current))
            {
                return null;
            }
        }

        return current.ValueKind is System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined
            || (current.ValueKind == System.Text.Json.JsonValueKind.String && string.IsNullOrWhiteSpace(current.GetString())) ? null : current;
    }

    /// <summary>Lesbarer Wert wie in der Web-Anzeige: Ja/Nein, Datum, Auswahl mit Bezeichnung, Zahl mit Einheit.</summary>
    private static string? Format(FormFieldInfo field, System.Text.Json.JsonElement value, IReadOnlyDictionary<string, IReadOnlyList<ValueListEntry>> lists)
    {
        var unit = field.Unit is null ? string.Empty : $" {field.Unit}";
        return value.ValueKind switch
        {
            System.Text.Json.JsonValueKind.True => "ja",
            System.Text.Json.JsonValueKind.False => "nein",
            System.Text.Json.JsonValueKind.Number => $"{value.GetDecimal().ToString(field.Type == "integer" ? "0" : "#,##0.##", German)}{unit}",
            System.Text.Json.JsonValueKind.String when field.Type == "date" && DateOnly.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var day) => Date(day),
            System.Text.Json.JsonValueKind.String when field.List is { } list && lists.TryGetValue(list, out var entries) =>
                entries.FirstOrDefault(e => e.Key == value.GetString())?.Label ?? value.GetString(),
            System.Text.Json.JsonValueKind.String => value.GetString(),
            _ => value.ToString(),
        };
    }

    /// <summary>Freie Notizen der Begehung, Absätze und Zeilenumbrüche bleiben erhalten.</summary>
    private static void AddNotes(Section section, string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return;
        }

        var heading = section.AddParagraph();
        heading.Format.SpaceBefore = Unit.FromPoint(4);
        heading.Format.KeepWithNext = true;
        heading.AddFormattedText("Notizen", TextFormat.Bold);
        foreach (var line in notes.Split('\n'))
        {
            section.AddParagraph(line.Length == 0 ? " " : line);
        }
    }

    private static string? Address(string? street, string? postalCode, string? city, string separator = ", ")
    {
        var place = string.Join(' ', new[] { postalCode, city }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var text = string.Join(separator, new[] { street, place }.Where(v => !string.IsNullOrWhiteSpace(v)));
        return text.Length == 0 ? null : text;
    }

    private static string? Period(DateOnly? from, DateOnly? to) =>
        from is null && to is null ? null : from is null ? $"bis {Date(to)}" : to is null ? $"ab {Date(from)}"
        : from == to ? Date(from) : $"{Date(from)} bis {Date(to)}";

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '"']).ToHashSet();
        return new string(value.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray()).Trim();
    }
}
