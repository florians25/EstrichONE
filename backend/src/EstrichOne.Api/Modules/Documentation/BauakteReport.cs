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
using static EstrichOne.Api.Infrastructure.Pdf.PdfForm;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Documentation;

/// <summary>
/// Bauakte als PDF (Server, MigraDoc) im Belegstil: erste Seite mit Titel, Informationsblock und dem Block „Basisdaten“ (alle Stammdaten der
/// Bauakte, die der Benutzer sehen darf), danach Räume und Flächen, Bautagebuch,
/// Prüfungen (Erstbegehung, CM-Messung/Belegreife), Aufgaben und Mängel sowie Fotodokumentation mit Beschriftung.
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
        var label = inspectionId is null
            ? $"Bauakte {info.Number ?? "(ohne Nummer)"}: {info.Title}"
            : $"Erstbegehungsprotokoll {info.Number ?? ""}: {info.Title}";
        var (document, section) = Create(label, "Bauakte", pdfCompany);
        var width = Usable(section);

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
        var userIds = diary.Select(d => d.AuthorUserId).Concat(inspections.Select(i => i.PerformedByUserId)).Concat(photos.Select(p => p.UploadedByUserId))
            .Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        // Bauakte-Bericht mit Übersicht: Block „Basisdaten“ direkt nach dem Kopf; er enthält alle Angaben der früheren Übersicht.
        var baseData = inspectionId is null && parts.Contains("uebersicht");
        Cover(section, info, inspectionId is null ? "Bauakte" : "Erstbegehungsprotokoll", width, diary.Count, inspections.Count,
            parts.Contains("maengel") ? workItems.Count : 0, photos.Count(p => p.Kind == FileKind.Photo), photos.Count(p => p.Kind == FileKind.Video),
            baseData ? await BaseDataAsync(info, cancellationToken) : null);
        if (baseData && parts.Overlaps(["raeume", "tagebuch", "pruefungen", "maengel"]))
        {
            // Klare Trennung: die Dokumentation beginnt auf einer neuen Seite.
            section.AddPageBreak();
            SectionHead(section, "Dokumentation der Bauakte", major: true);
        }

        if (parts.Contains("uebersicht") && !baseData)
        {
            if (inspectionId is null)
            {
                section.AddPageBreak();
            }

            section.AddParagraph("Übersicht", StyleNames.Heading1);
            AddFacts(section, width,
                ("Bauvorhaben", info.Title), ("Aktennummer", info.Number), ("Status", BauaktePhases.Name(info.Phase)),
                ("Baustelle", Address(info.Street, info.PostalCode, info.City)), ("Ausführung", Period(info.PlannedStart, info.PlannedEnd)),
                ("Zuständig", info.ResponsibleName), ("Team", info.Team.Count > 0 ? string.Join(", ", info.Team) : null),
                ("Ansprechpartner vor Ort", string.Join(", ", new[] { info.SiteContactName, info.SiteContactPhone }.Where(v => !string.IsNullOrWhiteSpace(v)))),
                ("Angelegt", $"{PdfReport.DateTime(info.CreatedAt)} von {info.CreatedByName}"));
            if (info.Customer is { } c)
            {
                section.AddParagraph("Kunde", StyleNames.Heading2);
                AddFacts(section, width, ("Name", c.Name), ("Kundennummer", c.CustomerNumber), ("Anschrift", Address(c.Street, c.PostalCode, c.City)),
                    ("Telefon", c.Phone), ("E-Mail", c.Email));
            }

            if (!string.IsNullOrWhiteSpace(info.Description) || !string.IsNullOrWhiteSpace(info.SiteNotes))
            {
                section.AddParagraph("Beschreibung und Hinweise", StyleNames.Heading2);
                foreach (var text in new[] { info.Description, info.SiteNotes }.Where(t => !string.IsNullOrWhiteSpace(t)))
                {
                    section.AddParagraph(text!);
                }
            }
        }

        if (parts.Contains("raeume"))
        {
            SectionHead(section, "Räume und Flächen");
            if (info.Rooms.Count == 0)
            {
                section.AddParagraph("Keine Räume erfasst.").Style = "Muted";
            }
            else
            {
                var table = AddTable(section, ("Raum", 3.9, ParagraphAlignment.Left), ("Geschoss", 1.8, ParagraphAlignment.Left),
                    ("Fläche", 2.0, ParagraphAlignment.Right), ("Estrich", 3.4, ParagraphAlignment.Left), ("Dicke / Dämmung", 2.6, ParagraphAlignment.Left),
                    ("Status", 2.8, ParagraphAlignment.Left));
                foreach (var r in info.Rooms)
                {
                    AddRow(table, r.Name, r.Floor, r.AreaSquareMeters is { } a ? $"{Number(a)} m²" : null,
                        string.Join(", ", new[] { r.ScreedType, r.UnderfloorHeating ? "Heizestrich" : null }.Where(v => v is not null)),
                        string.Join(" / ", new[] { r.ThicknessMillimeters is { } t ? $"{t} mm" : null, r.InsulationMillimeters is { } i ? $"{i} mm" : null }.Where(v => v is not null)),
                        r.Status);
                }

                var total = table.AddRow();
                total.Format.Font.Bold = true;
                total.Cells[0].AddParagraph("Summe");
                total.Cells[2].AddParagraph($"{Number(info.Rooms.Sum(r => r.AreaSquareMeters ?? 0))} m²");
            }
        }

        if (parts.Contains("tagebuch"))
        {
            SectionHead(section, "Bautagebuch");
            if (diary.Count == 0)
            {
                section.AddParagraph("Keine Einträge.").Style = "Muted";
            }

            foreach (var entry in diary)
            {
                var head = section.AddParagraph();
                head.Format.KeepWithNext = true;
                head.Format.SpaceBefore = Unit.FromPoint(6);
                head.AddFormattedText(entry.Day.ToString("dddd, dd.MM.yyyy", German), TextFormat.Bold);
                var meta = new[]
                {
                    entry.StartTime is { } s ? $"{s:HH\\:mm}{(entry.EndTime is { } e ? $" bis {e:HH\\:mm}" : string.Empty)} Uhr" : null,
                    entry.Weather is { } w ? Weather.GetValueOrDefault(w) : null,
                    entry.TemperatureCelsius is { } temp ? $"{temp} °C" : null,
                    entry.WorkersPresent is { } n ? $"{n} anwesend" : null,
                    entry.Crew, names.GetValueOrDefault(entry.AuthorUserId),
                }.Where(v => !string.IsNullOrWhiteSpace(v));
                section.AddParagraph(string.Join(", ", meta)).Style = "Muted";
                section.AddParagraph(entry.Text);
            }
        }

        if (parts.Contains("pruefungen"))
        {
            SectionHead(section, "Prüfungen");
            var initial = inspections.Where(i => i.Kind == InspectionKind.InitialInspection).ToList();
            var cm = inspections.Where(i => i.Kind == InspectionKind.CmMeasurement).ToList();
            if (info.InitialInspectionWaiver is { } waiver && initial.Count == 0)
            {
                var by = string.Join(", ", new[] { waiver.ByName, waiver.At is { } at ? PdfReport.DateTime(at) : null }.Where(v => !string.IsNullOrWhiteSpace(v)));
                var line = section.AddParagraph();
                line.AddFormattedText("Keine Erstbegehung erforderlich", TextFormat.Bold);
                line.AddText((by.Length > 0 ? $", {by}" : string.Empty) + (string.IsNullOrWhiteSpace(waiver.Reason) ? string.Empty : $", Begründung: {waiver.Reason}"));
            }
            else if (inspections.Count == 0)
            {
                section.AddParagraph("Keine Prüfungen erfasst.").Style = "Muted";
            }

            foreach (var i in initial)
            {
                var title = section.AddParagraph();
                title.Format.KeepWithNext = true;
                title.AddFormattedText($"Erstbegehung am {PdfReport.DateTime(i.PerformedAt)}", TextFormat.Bold);
                title.AddText($", {names.GetValueOrDefault(i.PerformedByUserId) ?? "?"}{(i.CorrectsInspectionId is null ? string.Empty : ", Korrektur")}");
                if (i.NotRequired)
                {
                    section.AddParagraph($"Nicht notwendig: {i.Remarks}");
                    AddNotes(section, i.Notes);
                    continue;
                }

                var table = AddTable(section, ("Prüfpunkt", 11.0, ParagraphAlignment.Left), ("Ergebnis", 5.5, ParagraphAlignment.Left));
                // Prüfpunkte in der Reihenfolge des Formulars (Stammdaten), ältere Punkte mit ihren festen Bezeichnungen.
                var schemaFields = await forms.FieldsAsync(FormSchemaKeys.Erstbegehung, cancellationToken);
                var titles = schemaFields.Where(f => f.Type == "check").Select(f => (f.Key, f.Label))
                    .Concat(CheckTitles.Select(c => (c.Key, c.Value))).Concat(i.Checks.Keys.Select(k => (k, k))).DistinctBy(c => c.Item1).ToList();
                foreach (var (key, text) in titles)
                {
                    if (i.Checks.TryGetValue(key, out var result))
                    {
                        var checkLabel = i.CheckRemarks.TryGetValue(key, out var remark) ? $"{text}: {remark}" : text;
                        var row = AddRow(table, checkLabel, result switch { CheckResult.Ok => "in Ordnung", CheckResult.NotOk => "Mangel", _ => "entfällt" });
                        if (result == CheckResult.NotOk)
                        {
                            row.Cells[1].Format.Font.Color = Color.FromRgb(0xAA, 0x08, 0x08);
                            row.Cells[1].Format.Font.Bold = true;
                        }
                    }
                }

                if (i.Values.Count > 0)
                {
                    var lists = await valueLists.GetAllAsync(cancellationToken);
                    var values = AddTable(section, ("Angabe", 11.0, ParagraphAlignment.Left), ("Wert", 5.5, ParagraphAlignment.Left));
                    foreach (var f in schemaFields.Where(f => f.Type != "check" && i.Values.ContainsKey(f.Key))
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
                        AddRow(values, f.Label, text);
                    }
                }

                if (!string.IsNullOrWhiteSpace(i.Remarks))
                {
                    section.AddParagraph($"Bemerkungen: {i.Remarks}");
                }

                AddNotes(section, i.Notes);
            }

            if (cm.Count > 0)
            {
                var p = section.AddParagraph();
                p.Format.SpaceBefore = Unit.FromPoint(8);
                p.AddFormattedText("CM-Messungen (Belegreife)", TextFormat.Bold);
                var table = AddTable(section, ("Datum", 3.0, ParagraphAlignment.Left), ("Messort", 3.5, ParagraphAlignment.Left),
                    ("Estrich", 3.4, ParagraphAlignment.Left), ("Messwert", 2.3, ParagraphAlignment.Right), ("Grenzwert", 2.3, ParagraphAlignment.Right),
                    ("Ergebnis", 2.0, ParagraphAlignment.Left));
                foreach (var i in cm)
                {
                    var row = AddRow(table, PdfReport.DateTime(i.PerformedAt), i.Location,
                        $"{(i.Binder == ScreedBinderKind.Cement ? "Zement (CT)" : "Calciumsulfat (CA)")}{(i.Heated == true ? ", beheizt" : string.Empty)}{(i.ThicknessMm is { } t ? $", {t} mm" : string.Empty)}",
                        $"{Number(i.MeasuredCmPercent, 1)} CM-%", i.LimitCmPercent is { } l ? $"{Number(l, 1)} CM-%" : null,
                        i.IsReadyForCovering switch { true => "belegreif", false => "nicht belegreif", _ => "–" });
                    row.Cells[5].Format.Font.Bold = true;
                }
            }
        }

        if (parts.Contains("maengel"))
        {
            SectionHead(section, "Aufgaben und Mängel");
            if (workItems.Count == 0)
            {
                section.AddParagraph("Keine Aufgaben oder Mängel.").Style = "Muted";
            }
            else
            {
                var table = AddTable(section, ("Art", 1.8, ParagraphAlignment.Left), ("Beschreibung", 7.1, ParagraphAlignment.Left),
                    ("Fällig", 2.2, ParagraphAlignment.Left), ("Zuständig", 3.0, ParagraphAlignment.Left), ("Status", 2.4, ParagraphAlignment.Left));
                foreach (var w in workItems)
                {
                    AddRow(table, w.IsDefect ? "Mangel" : "Aufgabe", string.IsNullOrWhiteSpace(w.Description) ? w.Title : $"{w.Title}\n{w.Description}",
                        Date(w.DueDate), w.AssigneeName, w.CompletedAt is { } done ? $"{w.Status} {PdfReport.Date(DateOnly.FromDateTime(done.Date))}" : w.Status);
                }
            }
        }

        if (parts.Contains("fotos") && photos.Count > 0)
        {
            section.AddPageBreak();
            SectionHead(section, "Fotodokumentation", major: true);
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

            ReportPhotos.AddGrid(section, width, (await settings.GetAsync(cancellationToken)).Pdf.PhotosPerRow, entries);
        }

        if (inspectionId is null)
        {
            audit.Record("bauakte.report_printed", currentUser.UserId, "bauakte", bauakteId.ToString(),
                new Dictionary<string, string?> { ["parts"] = string.Join(",", parts.Order(StringComparer.Ordinal)), ["photos"] = photos.Count.ToString(German) });
            await db.SaveChangesAsync(cancellationToken);
        }
        var pdf = Render(document);
        var name = SafeName($"Bauakte {info.Number ?? string.Empty} {info.Title}".Trim());
        return (pdf, $"{name} ({clock.GetUtcNow():yyyy-MM-dd}).pdf");
    }

    /// <summary>
    /// Seite 1 des Bauakte-Berichts: oben der Steckbrief (in drei Sekunden lesbar: Aktennummer, Bauvorhaben, Status, Baustelle, Kunde,
    /// Ansprechpartner vor Ort, Ausführung, nächster Einsatz, Fläche mit Estrichart und Heizestrich, offene Mängel und Aufgaben, Belegreife),
    /// darunter alle übrigen Stammdaten in gerahmten Kästen (Bauvorhaben, Baustelle, Kunde, Beteiligte, Termine, Räume und Flächen,
    /// Kennwerte, Lexware Office, Erfassung). Jede Angabe steht nur einmal; leere Angaben entfallen, „nicht erfasst“ nur dort, wo das Fehlen
    /// auf der Baustelle zählt. Einsatzplanung, Aufgaben und Mängel und Lexware Office nur mit eingeschaltetem Modul und Leserecht,
    /// Erstbegehung und Belegreife nur mit Modul. Preise und Beträge enthält die Seite nicht.
    /// </summary>
    private async Task<Action<Section, double, string>> BaseDataAsync(BauakteReportInfo info, CancellationToken cancellationToken)
    {
        const string Missing = "nicht erfasst";
        var data = await bauakten.BaseDataAsync(info.Id, cancellationToken);
        var granted = await permissions.GetAsync(cancellationToken);
        var modules = (await settings.GetAsync(cancellationToken)).Modules;
        var today = Today(clock);
        static string? Join(string separator, params string?[] values)
        {
            var text = string.Join(separator, values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()));
            return text.Length == 0 ? null : text;
        }

        static string Rooms(int count) => count == 1 ? "1 Raum" : $"{count} Räumen";

        // Einsatzplanung
        IReadOnlyList<BauakteAssignmentInfo>? planned = modules.IsEnabled(AppModules.Planning) && granted.Contains(Permissions.PlanningRead)
            ? await assignments.ListAsync(info.Id, cancellationToken) : null;
        var next = planned?.Where(a => a.Day >= today).OrderBy(a => a.Day).ThenBy(a => a.StartTime ?? TimeOnly.MinValue).FirstOrDefault();

        // Prüfungen
        List<Inspection>? checks = modules.IsEnabled(AppModules.Inspections)
            ? await db.Set<Inspection>().AsNoTracking().Where(i => i.BauakteId == info.Id).OrderBy(i => i.PerformedAt).ToListAsync(cancellationToken) : null;
        var cm = checks?.Where(i => i.Kind == InspectionKind.CmMeasurement).ToList() ?? [];
        var ready = cm.FirstOrDefault(i => i.IsReadyForCovering == true);

        // Aufgaben und Mängel
        var showWork = granted.Contains(Permissions.WorkRead) && (modules.IsEnabled(AppModules.Tasks) || modules.IsEnabled(AppModules.Defects));
        var open = showWork ? (await work.ListAsync(info.Id, cancellationToken)).Where(w => w.IsOpen).ToList() : [];
        var overdue = open.Count(w => w.DueDate < today);

        // Steckbrief
        var rooms = info.Rooms;
        var heated = rooms.Where(r => r.UnderfloorHeating).ToList();
        var screeds = rooms.Where(r => r.ScreedType is not null).Select(r => r.ScreedType!).Distinct().ToList();
        var profile = new List<InfoItem>
        {
            new("Baustelle", Address(info.Street, info.PostalCode, info.City) ?? Missing),
            new("Kunde", info.Customer?.Name ?? Missing),
            new("Ansprechpartner vor Ort", info.SiteContactName is null && info.SiteContactPhone is null
                ? Missing : Join("\n", info.SiteContactName, info.SiteContactPhone is null ? null : $"Tel. {info.SiteContactPhone}")),
            new("Ausführung", info.PlannedStart is null && info.PlannedEnd is null ? null
                : info.PlannedEnd is null ? $"ab {Date(info.PlannedStart)}" : info.PlannedStart is null ? $"bis {Date(info.PlannedEnd)}"
                : $"{Date(info.PlannedStart)} bis {Date(info.PlannedEnd)}"),
            new("Nächster Einsatz", planned is null ? null : next is null
                ? (planned.Count == 0 ? "nicht eingeplant" : "kein weiterer geplant")
                : Join("\n", Join(", ", next.Day.ToString("ddd, dd.MM.yyyy", German), next.StartTime is { } t ? $"{t:HH\\:mm} Uhr" : null),
                    Join(", ", next.Activity, next.CrewName))),
            new("Fläche und Estrich", rooms.Count == 0 ? null : Join("\n", $"{Number(rooms.Sum(r => r.AreaSquareMeters ?? 0))} m² in {Rooms(rooms.Count)}",
                screeds.Count > 0 ? string.Join(", ", screeds) : null,
                heated.Count > 0 ? $"Heizestrich {Number(heated.Sum(r => r.AreaSquareMeters ?? 0))} m²" : "ohne Heizestrich")),
            new("Offene Mängel und Aufgaben", showWork ? (open.Count == 0 ? "nichts offen"
                : Join(", ", $"{open.Count(w => w.IsDefect)} {(open.Count(w => w.IsDefect) == 1 ? "Mangel" : "Mängel")}",
                    $"{open.Count(w => !w.IsDefect)} {(open.Count(w => !w.IsDefect) == 1 ? "Aufgabe" : "Aufgaben")}",
                    overdue > 0 ? $"{overdue} überfällig" : null)) : null),
            new("Belegreif", checks is null ? null : ready is not null ? $"ja, seit {Date(DateOnly.FromDateTime(ready.PerformedAt.UtcDateTime))}"
                : cm.Count > 0 ? "noch nicht" : null),
        };

        // Bauvorhaben
        var boxes = new List<(string Title, List<InfoItem> Items)>();
        List<InfoItem> Group(string title)
        {
            var found = boxes.FirstOrDefault(b => string.Equals(b.Title, title, StringComparison.OrdinalIgnoreCase));
            if (found.Items is not null)
            {
                return found.Items;
            }

            var items = new List<InfoItem>();
            boxes.Add((title, items));
            return items;
        }

        var project = Group("Bauvorhaben");
        if (info.Phase == BauaktePhase.Cancelled)
        {
            project.Add(new("Stornogrund", data?.CancellationReason, Wide: true));
        }

        if (info.Phase == BauaktePhase.Review)
        {
            project.Add(new("Grund der Abschlussprüfung", data?.ReviewReason, Wide: true));
        }

        project.Add(new("Zuständig", info.ResponsibleName ?? "nicht zugewiesen"));
        project.Add(new("Team", info.Team.Count > 0 ? string.Join(", ", info.Team) : null));
        project.Add(new("Bauabschnitte", data is { Sections.Count: > 0 } ? string.Join(", ", data.Sections) : null));
        var site = Group("Baustelle");
        site.Add(new("E-Mail vor Ort", data?.SiteContactEmail));
        site.Add(new("Koordinaten", data is { Latitude: { } lat, Longitude: { } lon }
            ? $"{lat.ToString("0.00000", German)}, {lon.ToString("0.00000", German)}" : null));

        // Kennwerte und eigene Felder in Gruppen und Reihenfolge des Formulars; Gruppen „Bauvorhaben“ und „Baustelle“ in die Kästen oben.
        var figures = new List<InfoItem>();
        if (data is not null)
        {
            var fields = await forms.FieldsAsync(FormSchemaKeys.Bauakte, cancellationToken);
            var lists = await valueLists.GetAllAsync(cancellationToken);
            var json = System.Text.Json.JsonSerializer.SerializeToElement(data.Project, ProjectJson);
            foreach (var group in fields.Where(f => f.Path is { } path && path.StartsWith("project.", StringComparison.Ordinal)).GroupBy(f => f.Group ?? "Weitere Angaben"))
            {
                var items = group.Select(f => Read(json, f.Path!["project.".Length..]) is { } v
                    ? new InfoItem(f.Label, Format(f, v, lists), Wide: f.Type == "textarea") : default).Where(i => i.Label is not null).ToList();
                if (string.Equals(group.Key, "Bauvorhaben", StringComparison.OrdinalIgnoreCase) || string.Equals(group.Key, "Baustelle", StringComparison.OrdinalIgnoreCase))
                {
                    Group(group.Key).AddRange(items);
                    continue;
                }

                figures.Add(new(group.Key, null, Heading: true));
                figures.AddRange(items);
            }

            // Eigene Felder, die nicht mehr im Formular stehen, gehen nicht verloren.
            var known = fields.Select(f => f.Path).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var orphans = (data.Project.Custom ?? new Dictionary<string, System.Text.Json.JsonElement>())
                .Where(c => !known.Contains($"project.custom.{c.Key}")).ToList();
            if (orphans.Count > 0)
            {
                figures.Add(new("Weitere Angaben", null, Heading: true));
                figures.AddRange(orphans.Select(c => new InfoItem(c.Key, Format(new FormFieldInfo(c.Key, c.Key, "text", null, null), c.Value, lists))));
            }
        }

        // Freitexte zuletzt, über die ganze Breite.
        project.Add(new("Beschreibung", info.Description, Wide: true));
        site.Add(new("Hinweise und Zugang", info.SiteNotes, Wide: true));

        // Kunde (Name steht im Steckbrief)
        var customer = new List<InfoItem>();
        if (info.Customer is { } c)
        {
            var details = data?.Customer;
            customer.Add(new("Kundennummer", c.CustomerNumber));
            customer.Add(new("Anschrift", Address(c.Street, c.PostalCode, c.City)));
            customer.Add(new("Telefon", details is { Phones.Count: > 0 } ? string.Join("\n", details.Phones) : c.Phone));
            customer.Add(new("E-Mail", details is { Emails.Count: > 0 } ? string.Join("\n", details.Emails) : c.Email));
            customer.Add(new("Rechnungsanschrift", details?.BillingAddress));
            customer.Add(new("Lieferanschrift", details?.DeliveryAddress));
            customer.Add(new("Ansprechpartner beim Kunden", details is { Persons.Count: > 0 }
                ? string.Join("\n", details.Persons.Select(p => Join(", ", p.Name, p.Function, p.Phone, p.Email))) : null, Wide: true));
        }

        // Beteiligte als Tabelle
        var parties = (data?.Parties ?? []).Select(p => new string?[]
        {
            p.IsPrimary ? $"{p.Role}\n(Hauptkontakt)" : p.Role,
            Join("\n", Join(", ", p.Name, p.Company), p.Address, p.Note),
            string.Join("\n", p.Phones), string.Join("\n", p.Emails),
        }).ToList();

        // Termine und Räume
        var dates = new List<InfoItem>();
        if (planned is not null)
        {
            // Die Kolonne des nächsten Einsatzes steht im Steckbrief.
            List<string> crews = [.. planned.Select(a => a.CrewName).OfType<string>().Distinct().Where(c => c != next?.CrewName)];
            dates.Add(new(next?.CrewName is null ? "Kolonnen" : "Weitere Kolonnen", crews.Count > 0 ? string.Join(", ", crews) : null));
            dates.Add(new("Einsätze", planned.Count > 0
                ? $"{planned.Count} insgesamt, {planned.Count(a => a.Day < today)} erledigt, {planned.Count(a => a.Day >= today)} geplant" : null));
        }

        if (checks is not null)
        {
            var initial = checks.FirstOrDefault(i => i.Kind == InspectionKind.InitialInspection);
            dates.Add(new("Erstbegehung", initial is not null
                ? (initial.NotRequired ? Join(", ", $"nicht notwendig ({PdfReport.DateTime(initial.PerformedAt)})", initial.Remarks) : $"durchgeführt am {PdfReport.DateTime(initial.PerformedAt)}")
                : info.InitialInspectionWaiver is { } waiver
                    ? Join(", ", "nicht erforderlich", waiver.ByName, waiver.At is { } at ? PdfReport.DateTime(at) : null, waiver.Reason is null ? null : $"Begründung: {waiver.Reason}")
                    : "erforderlich, noch nicht durchgeführt"));
            dates.Add(new("CM-Messung", ready is not null ? $"{Number(ready.MeasuredCmPercent, 1)} CM-% am {PdfReport.DateTime(ready.PerformedAt)}"
                : cm.Count > 0 ? $"zuletzt {Number(cm[^1].MeasuredCmPercent, 1)} CM-% am {PdfReport.DateTime(cm[^1].PerformedAt)}" : null));
        }

        var area = new List<InfoItem>();
        if (rooms.Count > 0)
        {
            area.Add(new("Geschosse", Join(", ", [.. rooms.Select(r => r.Floor).Distinct()])));
            area.Add(new("Estrichart je Fläche", Join("\n", [.. rooms.Where(r => r.ScreedType is not null).GroupBy(r => r.ScreedType!)
                .Select(g => $"{g.Key}: {Number(g.Sum(r => r.AreaSquareMeters ?? 0))} m²")])));
            area.Add(new("Estrichdicke", Range(rooms.Select(r => r.ThicknessMillimeters))));
            area.Add(new("Dämmdicke", Range(rooms.Select(r => r.InsulationMillimeters))));
            area.Add(new("Heizestrich", heated.Count > 0 ? $"in {Rooms(heated.Count)}" : null));
            area.Add(new("Stand der Räume", string.Join(", ", rooms.GroupBy(r => r.Status).Select(g => $"{g.Count()} {g.Key}"))));
        }

        // Lexware Office: Kontakt und Belege (nur Nummern und Datum, keine Beträge)
        TableBox? lexware = null;
        if (modules.IsEnabled(AppModules.Lexware) && granted.Contains(Permissions.InvoicesRead))
        {
            var links = await lexwareLinks.GetAsync(info.Id, data?.Customer?.Id, cancellationToken);
            lexware = new TableBox("Lexware Office", [("Beleg", 2), ("Nummer", 2), ("Belegdatum", 1.5)],
                [.. links.Vouchers.Select(v => new string?[] { v.Type, v.Number ?? "Entwurf ohne Nummer", v.Date is null ? null : Date(v.Date) })],
                [new("Kontakt in Lexware", info.Customer is null ? null
                    : Join(", ", links.ContactName, links.ContactNumber is null ? null : $"Kundennummer {links.ContactNumber}") ?? "nicht verknüpft")]);
        }

        var number = info.Number ?? "noch ohne Nummer";
        var status = BauaktePhases.Name(info.Phase);
        return (section, width, content) =>
        {
            AddProfile(section, width, number, info.Title, status, profile);
            foreach (var (title, items) in boxes)
            {
                AddBoxes(section, width, new Box(title, items, 3));
            }

            AddBoxes(section, width, new Box("Kunde", customer));
            AddTableBox(section, width, new TableBox("Beteiligte und Kontakte", [("Rolle", 3.3), ("Name, Firma, Anschrift", 5.3), ("Telefon", 3.4), ("E-Mail", 4.5)], parties));
            AddBoxes(section, width, new Box("Termine und Prüfungen", dates, 2), new Box("Räume und Flächen", area, 2));
            AddBoxes(section, width, new Box("Kennwerte", figures, 3));
            if (lexware is not null)
            {
                AddTableBox(section, width, lexware);
            }

            AddBoxes(section, width,
                new Box("Erfassung", [new("Angelegt", $"{PdfReport.DateTime(info.CreatedAt)} von {info.CreatedByName}"),
                    new("Zuletzt geändert", data is null ? null : PdfReport.DateTime(data.UpdatedAt))], 1),
                new Box("Inhalt des Berichts", [new("Inhalt", content)], 1));
        };
    }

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

    /// <summary>
    /// Erste Seite im Belegstil: Titel und Informationsblock rechts, Bauvorhaben als Betreff, darunter die Basisdaten (Bauakte-Bericht) oder die
    /// Eckdaten (Erstbegehungsprotokoll, Auszüge ohne Übersicht).
    /// </summary>
    private void Cover(Section section, BauakteReportInfo info, string title, double width, int diary, int inspections, int work, int photos, int videos,
        Action<Section, double, string>? baseData)
    {
        var content = $"{diary} Tagesberichte, {inspections} Prüfungen, {work} Aufgaben/Mängel, {photos} {(photos == 1 ? "Foto" : "Fotos")}"
            + (videos > 0 ? $", {videos} {(videos == 1 ? "Video" : "Videos")}" : string.Empty);
        if (baseData is not null)
        {
            // Aktennummer, Status und Bauvorhaben stehen groß im Steckbrief; der Kopf nennt nur, wann gedruckt wurde.
            Head(section, title, [("Erstellt", PdfReport.DateTime(clock.GetUtcNow()))]);
            baseData(section, width, content);
            return;
        }

        Head(section, title,
        [
            ("Aktennummer", info.Number), ("Status", BauaktePhases.Name(info.Phase)), ("Zuständig", info.ResponsibleName),
            ("Erstellt", PdfReport.DateTime(clock.GetUtcNow())),
        ], $"Bauvorhaben {info.Title}");
        AddFacts(section, width,
            ("Baustelle", Address(info.Street, info.PostalCode, info.City)),
            ("Kunde", info.Customer is { } c ? string.Join(", ", new[] { c.Name, Address(c.Street, c.PostalCode, c.City) }.Where(v => !string.IsNullOrWhiteSpace(v))) : null),
            ("Ausführung", Period(info.PlannedStart, info.PlannedEnd)),
            ("Fläche", info.Rooms.Count > 0 ? $"{Number(info.Rooms.Sum(r => r.AreaSquareMeters ?? 0))} m² in {info.Rooms.Count} Räumen" : null),
            ("Inhalt", content),
            ("Angelegt von", $"{info.CreatedByName} am {PdfReport.DateTime(info.CreatedAt)}"));
    }

    private static string? Address(string? street, string? postalCode, string? city)
    {
        var place = string.Join(' ', new[] { postalCode, city }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var text = string.Join(", ", new[] { street, place }.Where(v => !string.IsNullOrWhiteSpace(v)));
        return text.Length == 0 ? null : text;
    }

    private static string? Period(DateOnly? from, DateOnly? to) =>
        from is null && to is null ? null : $"{Date(from)} bis {Date(to)}";

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '"']).ToHashSet();
        return new string(value.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray()).Trim();
    }
}
