using System.Globalization;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Subcontractors;

/// <summary>
/// Was eine Freigabe zeigt (Portal, Vorschau im Büro, E-Mail „Neue Dokumente“): Pläne, einzeln freigegebene Dokumente, Fotos ohne Uploads
/// anderer Subunternehmer, eigene Uploads; dazu Ansprechpartner, Termine, Nachrichten und was seit dem letzten Besuch neu ist.
/// </summary>
internal sealed class PortalView(EstrichOneDbContext db, IPortalFiles files, TimeProvider clock)
{
    internal sealed record VisibleFiles(
        List<PortalFile> Plans, List<PortalFile> Documents, List<PortalFile> Photos, List<PortalFile> Uploads, HashSet<Guid> All)
    {
        /// <summary>Neue Dateien anderer (nicht der eigenen Firma).</summary>
        public int NewCount => Plans.Concat(Documents).Concat(Photos).Count(f => f.IsNew);
    }

    /// <summary>Dokumentart als Gruppe, wenn kein Ordner gesetzt ist.</summary>
    internal static string CategoryName(string? category) => category switch
    {
        "plan" => "Pläne",
        "delivery" => "Lieferscheine",
        "protocol" => "Protokolle",
        "acceptance" => "Abnahmen",
        "customer" => "Kundenunterlagen",
        "office" => "Büro",
        "other" or null or "" => "Sonstige Dokumente",
        _ => category,
    };

    public async Task<HashSet<Guid>> CompanyUsersAsync(Guid subcontractorId, CancellationToken cancellationToken) =>
        (await db.Set<SubcontractorAccount>().AsNoTracking().Where(a => a.SubcontractorId == subcontractorId).Select(a => a.UserId)
            .ToListAsync(cancellationToken)).ToHashSet();

    /// <param name="since">Letzter Besuch: Dateien danach gelten als neu (ohne Besuch alles).</param>
    public async Task<VisibleFiles> FilesAsync(SubcontractorShare share, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var all = await files.ListAsync(share.BauakteId, cancellationToken);
        var own = await CompanyUsersAsync(share.SubcontractorId, cancellationToken);
        var uploaders = all.Select(f => f.UploadedByUserId).Distinct().ToList();
        var otherPortal = (await db.Set<User>().AsNoTracking().Where(u => uploaders.Contains(u.Id) && u.IsPortalUser).Select(u => u.Id)
            .ToListAsync(cancellationToken)).Where(id => !own.Contains(id)).ToHashSet();
        var shared = share.DocumentFileIds.ToHashSet();

        PortalFile Map(PortalFileInfo f, bool mine) => new(f.Id, f.Kind, f.Name, f.ContentType, f.SizeBytes, f.Caption,
            f.Kind == "document" ? f.Folder : null, f.CreatedAt, f.HasPreview, mine, f.Category,
            f.Kind == "document" ? (string.IsNullOrWhiteSpace(f.Folder) ? CategoryName(f.Category) : f.Folder) : null,
            !mine && (since is null || f.CreatedAt > since));

        var uploads = all.Where(f => own.Contains(f.UploadedByUserId)).Select(f => Map(f, true)).ToList();
        var foreign = all.Where(f => !own.Contains(f.UploadedByUserId) && !otherPortal.Contains(f.UploadedByUserId)).ToList();
        var plans = share.ShowPlans
            ? foreign.Where(f => f.Kind == "document" && f.Category == "plan").Select(f => Map(f, false)).ToList()
            : [];
        var documents = share.ShowDocuments
            ? foreign.Where(f => f.Kind == "document" && f.Category is not ("offer" or "order" or "invoice")
                    && (shared.Contains(f.Id) || (f.PreviousVersionId is { } previous && shared.Contains(previous))))
                .Where(f => plans.All(p => p.Id != f.Id)).Select(f => Map(f, false)).ToList()
            : [];
        var photos = share.ShowPhotos ? foreign.Where(f => f.Kind == "photo").Select(f => Map(f, false)).ToList() : [];
        var ids = plans.Concat(documents).Concat(photos).Concat(uploads).Select(f => f.Id).ToHashSet();
        return new VisibleFiles(plans, documents, photos, uploads, ids);
    }

    public DateOnly Today => PortalScope.Day(clock);

    public static PortalSite Site(Bauakte b, SubcontractorShare s, PortalAppointment? next, int newFiles, int unread, DateOnly today) => new(
        b.Id, b.Number, b.Title, b.Street, b.PostalCode, b.City, b.Latitude, b.Longitude, s.ValidFrom, s.ValidUntil,
        new PortalAreas(s.ShowPlans, s.ShowDocuments, s.ShowInfo, s.ShowAppointments, s.ShowPhotos, s.AllowUpload, s.AllowMessages),
        s.ShowAppointments ? next : null, newFiles, s.AllowMessages ? unread : 0,
        s.ValidUntil is { } until && until.DayNumber - today.DayNumber is >= 0 and <= 7 ? until.DayNumber - today.DayNumber : null);

    public static PortalAppointment ToPortal(SubcontractorAppointment a) => new(a.Id, a.Date, a.EndDate, a.StartTime, a.EndTime, a.Title, a.Note);

    /// <summary>Baustellen der Freigaben mit Kennzeichen „neu“ und „ungelesen“ für einen Zugang.</summary>
    public async Task<List<PortalSite>> SitesAsync(IReadOnlyList<SubcontractorShare> shares, Guid viewer, CancellationToken cancellationToken)
    {
        var ids = shares.Select(s => s.BauakteId).ToList();
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);
        var shareIds = shares.Select(s => s.Id).ToList();
        var today = Today;
        var next = (await db.Set<SubcontractorAppointment>().AsNoTracking()
                .Where(a => shareIds.Contains(a.ShareId) && (a.EndDate ?? a.Date) >= today).ToListAsync(cancellationToken))
            .GroupBy(a => a.ShareId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Date).ThenBy(a => a.StartTime).First());
        var visits = await db.Set<SubcontractorVisit>().AsNoTracking().Where(v => v.UserId == viewer && ids.Contains(v.BauakteId))
            .ToDictionaryAsync(v => v.BauakteId, v => v.LastSeenAt, cancellationToken);
        var unread = await db.Set<SubcontractorMessage>().AsNoTracking().Where(m => shareIds.Contains(m.ShareId) && m.FromOffice && m.ReadAt == null)
            .GroupBy(m => m.ShareId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var result = new List<PortalSite>();
        foreach (var share in shares.Where(s => bauakten.ContainsKey(s.BauakteId)))
        {
            var visible = await FilesAsync(share, visits.TryGetValue(share.BauakteId, out var seen) ? seen : null, cancellationToken);
            var appointment = next.TryGetValue(share.Id, out var a) ? ToPortal(a) : null;
            result.Add(Site(bauakten[share.BauakteId], share, appointment, visible.NewCount, unread.GetValueOrDefault(share.Id), today));
        }

        return result.OrderBy(s => s.NextAppointment?.Date ?? DateOnly.MaxValue).ThenBy(s => s.Number).ToList();
    }

    /// <summary>Baustelle, wie sie der Subunternehmer sieht (ohne den Besuch zu vermerken).</summary>
    public async Task<PortalSiteDetail> DetailAsync(SubcontractorShare share, DateTimeOffset? lastVisit, CancellationToken cancellationToken)
    {
        var bauakte = await db.Set<Bauakte>().AsNoTracking().SingleAsync(b => b.Id == share.BauakteId, cancellationToken);
        var appointments = share.ShowAppointments
            ? (await db.Set<SubcontractorAppointment>().AsNoTracking().Where(a => a.ShareId == share.Id).OrderBy(a => a.Date).ThenBy(a => a.StartTime)
                .ToListAsync(cancellationToken)).Select(ToPortal).ToList()
            : [];
        var today = Today;
        var next = appointments.FirstOrDefault(a => (a.EndDate ?? a.Date) >= today);

        var contacts = new List<PortalContact>();
        if (bauakte.ResponsibleUserId is { } responsible
            && await db.Set<User>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == responsible && u.IsActive, cancellationToken) is { } lead)
        {
            contacts.Add(new PortalContact("Bauleitung", lead.DisplayName, lead.Phone, lead.Email));
        }

        if (!string.IsNullOrWhiteSpace(bauakte.SiteContactName) || !string.IsNullOrWhiteSpace(bauakte.SiteContactPhone))
        {
            contacts.Add(new PortalContact("Ansprechpartner vor Ort", bauakte.SiteContactName ?? "Ansprechpartner", bauakte.SiteContactPhone,
                bauakte.SiteContactEmail));
        }

        var visible = await FilesAsync(share, lastVisit, cancellationToken);
        var messages = new List<PortalMessage>();
        var unread = 0;
        if (share.AllowMessages)
        {
            var list = await db.Set<SubcontractorMessage>().AsNoTracking().Where(m => m.ShareId == share.Id).OrderBy(m => m.CreatedAt)
                .ToListAsync(cancellationToken);
            var authors = list.Select(m => m.AuthorUserId).Distinct().ToList();
            var names = await db.Set<User>().AsNoTracking().Where(u => authors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
            messages = list.Select(m => new PortalMessage(m.Id, m.FromOffice, names.GetValueOrDefault(m.AuthorUserId, "?"), m.Text, m.CreatedAt, m.ReadAt)).ToList();
            unread = list.Count(m => m.FromOffice && m.ReadAt is null);
        }

        return new PortalSiteDetail(Site(bauakte, share, next, visible.NewCount, unread, today), contacts,
            share.ShowInfo ? bauakte.SiteNotes : null, share.ShowInfo ? share.Info : null, appointments,
            visible.Plans, visible.Documents, visible.Photos, visible.Uploads, messages, lastVisit);
    }

    /// <summary>Termine als iCalendar (RFC 5545), Ortszeit Deutschland; für Outlook, Google Kalender und die Kalender-Apps.</summary>
    public static string Calendar(IEnumerable<(PortalAppointment Appointment, Bauakte Bauakte)> items, string company, DateTimeOffset now)
    {
        static string Escape(string? value) => (value ?? string.Empty).Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        static string Day(DateOnly d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        static string Local(DateOnly d, TimeOnly t) => $"{Day(d)}T{t.ToString("HHmmss", CultureInfo.InvariantCulture)}";

        var ics = new StringBuilder();
        ics.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//EstrichONE//Subunternehmerportal//DE\r\nCALSCALE:GREGORIAN\r\nMETHOD:PUBLISH\r\n");
        ics.Append("X-WR-CALNAME:").Append(Escape($"Termine {company}")).Append("\r\n");
        ics.Append("BEGIN:VTIMEZONE\r\nTZID:Europe/Berlin\r\nBEGIN:DAYLIGHT\r\nTZOFFSETFROM:+0100\r\nTZOFFSETTO:+0200\r\nTZNAME:CEST\r\n")
            .Append("DTSTART:19700329T020000\r\nRRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU\r\nEND:DAYLIGHT\r\nBEGIN:STANDARD\r\nTZOFFSETFROM:+0200\r\n")
            .Append("TZOFFSETTO:+0100\r\nTZNAME:CET\r\nDTSTART:19701025T030000\r\nRRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n");
        foreach (var (a, b) in items)
        {
            var end = a.EndDate ?? a.Date;
            ics.Append("BEGIN:VEVENT\r\n");
            ics.Append("UID:").Append(a.Id.ToString("N")).Append("@estrichone\r\n");
            ics.Append("DTSTAMP:").Append(now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)).Append("\r\n");
            if (a.StartTime is { } start)
            {
                ics.Append("DTSTART;TZID=Europe/Berlin:").Append(Local(a.Date, start)).Append("\r\n");
                ics.Append("DTEND;TZID=Europe/Berlin:").Append(Local(end, a.EndTime ?? start.AddHours(1))).Append("\r\n");
            }
            else
            {
                ics.Append("DTSTART;VALUE=DATE:").Append(Day(a.Date)).Append("\r\n");
                ics.Append("DTEND;VALUE=DATE:").Append(Day(end.AddDays(1))).Append("\r\n");
            }

            ics.Append("SUMMARY:").Append(Escape(a.Title)).Append("\r\n");
            var address = string.Join(", ", new[] { b.Street, string.Join(' ', new[] { b.PostalCode, b.City }.Where(x => !string.IsNullOrWhiteSpace(x))) }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            if (address.Length > 0)
            {
                ics.Append("LOCATION:").Append(Escape(address)).Append("\r\n");
            }

            ics.Append("DESCRIPTION:").Append(Escape($"{string.Join(' ', new[] { b.Number, b.Title }.Where(x => !string.IsNullOrWhiteSpace(x)))}"
                + (a.Note is { Length: > 0 } note ? $"\n{note}" : string.Empty))).Append("\r\n");
            ics.Append("END:VEVENT\r\n");
        }

        ics.Append("END:VCALENDAR\r\n");
        return ics.ToString();
    }
}
