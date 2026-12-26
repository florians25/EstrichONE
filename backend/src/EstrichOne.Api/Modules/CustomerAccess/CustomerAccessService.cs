using System.Globalization;
using System.Text;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.CustomerAccess.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Portal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.CustomerAccess;

/// <summary>Anmeldung, Freigaben, Dateien und Nachrichten des Kundenportals. Jede Abfrage geht vom Kunden des Zugangs aus.</summary>
internal sealed class CustomerAccessService(
    EstrichOneDbContext db, IPasswordHashing passwords, IPortalFiles files, IGeneratedDocuments documents, ICustomerMailSender mail, INotifier notifier,
    IBauakteHistory history, IAuditLog audit, ISystemSettings settings, ICompanyProfiles companies, IEnumerable<ICustomerPortalSource> sources,
    IOptions<EstrichOneOptions> options, TimeProvider clock)
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);
    public static readonly TimeSpan RememberedLifetime = TimeSpan.FromDays(30);
    private const int MaxMessagesPerDay = 30;
    private static readonly TimeSpan StatusDelay = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ResetPause = TimeSpan.FromMinutes(5);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);

    public string PortalUrl(HttpRequest request) => PublicAddress.ResolvePortal(options.Value, request) + "/kunde";

    // Anmeldung

    public async Task<CustomerAccount?> CurrentAsync(string? token, CancellationToken cancellationToken)
    {
        if (!CustomerTokens.LooksValid(token))
        {
            return null;
        }

        var hash = CustomerTokens.Hash(token!);
        var now = clock.GetUtcNow();
        return await db.Set<CustomerSession>().Where(s => s.TokenHash == hash && s.ExpiresAt > now)
            .Join(db.Set<CustomerAccount>(), s => s.AccountId, a => a.Id, (_, a) => a).SingleOrDefaultAsync(a => a.IsActive, cancellationToken);
    }

    /// <summary>Prüft Adresse und Passwort; null bei jedem Fehler, ohne den Grund zu verraten.</summary>
    public async Task<CustomerAccount?> VerifyAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var address = CustomerAccount.Normalize(email);
        var account = await db.Set<CustomerAccount>().SingleOrDefaultAsync(a => a.Email == address, cancellationToken);
        var correct = passwords.Verify(password is { Length: <= 128 } ? password : string.Empty, account?.PasswordHash);
        if (account is null || !account.IsActive || account.LockedUntil > now)
        {
            return null;
        }

        if (correct)
        {
            return account;
        }

        account.Failed(now);
        if (account.LockedUntil is not null)
        {
            audit.Record("customer_portal.locked_out", null, "customer_account", account.Id.ToString());
        }

        await SaveQuietlyAsync(cancellationToken);
        return null;
    }

    /// <summary>Gleichzeitige Fehlversuche dürfen keine Fehlerseite auslösen; die Grenze je Adresse wirkt zusätzlich.</summary>
    private async Task SaveQuietlyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<string> SignInAsync(CustomerAccount account, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var token = CustomerTokens.New();
        await db.Set<CustomerSession>().Where(s => s.AccountId == account.Id && s.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        account.SignedIn(now);
        db.Add(CustomerSession.Create(account.Id, token, now, lifetime));
        await db.SaveChangesAsync(cancellationToken);
        return token;
    }

    public async Task SignOutAsync(string? token, CancellationToken cancellationToken)
    {
        if (CustomerTokens.LooksValid(token))
        {
            var hash = CustomerTokens.Hash(token!);
            await db.Set<CustomerSession>().Where(s => s.TokenHash == hash).ExecuteDeleteAsync(cancellationToken);
        }
    }

    public Task EndSessionsAsync(Guid accountId, CancellationToken cancellationToken) =>
        db.Set<CustomerSession>().Where(s => s.AccountId == accountId).ExecuteDeleteAsync(cancellationToken);

    public async Task<CustomerAccount?> ByLinkAsync(string? link, CancellationToken cancellationToken)
    {
        if (!CustomerTokens.LooksValid(link))
        {
            return null;
        }

        var hash = CustomerTokens.Hash(link!);
        var now = clock.GetUtcNow();
        return await db.Set<CustomerAccount>().SingleOrDefaultAsync(a => a.LinkHash == hash && a.LinkExpiresAt > now && a.IsActive, cancellationToken);
    }

    /// <summary>Setzt das Passwort und beendet alle Sitzungen; liefert einen Satz, wenn es nicht angenommen wird.</summary>
    public async Task<string?> SetPasswordAsync(CustomerAccount account, string? password, string? repeated, CancellationToken cancellationToken)
    {
        if (passwords.Problem(password, account.Name, account.Email) is { } problem)
        {
            return problem;
        }

        if (password != repeated)
        {
            return "Die beiden Eingaben stimmen nicht überein.";
        }

        account.SetPassword(passwords.Hash(password!));
        audit.Record("customer_portal.password_set", null, "customer_account", account.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        await EndSessionsAsync(account.Id, cancellationToken);
        return null;
    }

    /// <summary>Neues Passwort auf Wunsch des Kunden. Höchstens alle fünf Minuten eine E-Mail; der Aufrufer zeigt immer dieselbe Antwort.</summary>
    public async Task RequestResetAsync(string? email, string portalUrl, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var address = CustomerAccount.Normalize(email);
        var account = await db.Set<CustomerAccount>().SingleOrDefaultAsync(a => a.Email == address && a.IsActive, cancellationToken);
        if (account is null || account.LinkIssuedAt > now - ResetPause || !(await mail.GetAvailabilityAsync(cancellationToken)).Configured)
        {
            return;
        }

        // Eine offene Einladung behält ihre längere Frist.
        var link = account.IssueLink(now, account.PasswordHash is null ? CustomerAccount.InvitationLifetime : CustomerAccount.ResetLifetime);
        await db.SaveChangesAsync(cancellationToken);
        var company = await companies.GetDisplayNameAsync(cancellationToken);
        await SendAsync(account, $"Kundenportal von {company}: neues Passwort",
            $"Guten Tag,\n\nfür Ihren Zugang zum Kundenportal wurde ein neues Passwort angefordert. Der Link gilt {(account.PasswordHash is null ? "sieben Tage" : "eine Stunde")}.\n\n"
            + "Haben Sie das nicht angefordert, müssen Sie nichts tun. Ihr bisheriges Passwort bleibt gültig.", "Neues Passwort wählen", LinkUrl(portalUrl, link), null, cancellationToken);
    }

    public async Task SetMailUpdatesAsync(CustomerAccount account, bool on, CancellationToken cancellationToken)
    {
        account.SetMailUpdates(on);
        await db.SaveChangesAsync(cancellationToken);
    }

    public static string LinkUrl(string portalUrl, string link) => $"{portalUrl}/passwort?link={link}";

    /// <summary>Einladung, vom Büro ausdrücklich ausgelöst.</summary>
    public async Task<CustomerMailResult> InviteAsync(CustomerAccount account, string link, string portalUrl, Guid userId, CancellationToken cancellationToken)
    {
        var company = await companies.GetDisplayNameAsync(cancellationToken);
        return await SendAsync(account, $"Ihr Zugang zum Kundenportal von {company}",
            $"Guten Tag,\n\nwir haben für Sie einen Zugang zu unserem Kundenportal eingerichtet. Dort sehen Sie den Stand Ihrer Baustelle, Termine und Unterlagen und können uns schreiben.\n\n"
            + $"Bitte wählen Sie zuerst ein Passwort. Der Link gilt sieben Tage.\n\nIhr Anmeldename: {account.Email}", "Zugang einrichten", LinkUrl(portalUrl, link), userId, cancellationToken);
    }

    private Task<CustomerMailResult> SendAsync(CustomerAccount account, string subject, string text, string button, string url, Guid? userId,
        CancellationToken cancellationToken) => SendAsync(account, subject, $"{text}\n\n{button}:\n{url}", CustomerMailHtml.FromText(text) + CustomerMailHtml.Button(button, url),
            new CustomerMailLayout("Der Link gilt nur für Sie. Bitte leiten Sie diese E-Mail nicht weiter."), null, userId, cancellationToken);

    private Task<CustomerMailResult> SendAsync(CustomerAccount account, string subject, string text, string html, CustomerMailLayout layout, Guid? bauakteId, Guid? userId,
        CancellationToken cancellationToken) => mail.SendAsync(new CustomerMailMessage([new CustomerMailRecipient(account.Email, account.Name)],
            new string(subject.Where(c => !char.IsControl(c)).ToArray()), text, html,
            BauakteId: bauakteId, ContactId: account.ContactId, Category: CustomerMailCategories.CustomerPortal, SenderUserId: userId, Layout: layout), cancellationToken);

    // Sicht des Kunden

    public Task<List<CustomerShare>> SharesAsync(Guid contactId, CancellationToken cancellationToken) =>
        db.Set<CustomerShare>().AsNoTracking().Where(s => s.ContactId == contactId && db.Set<Bauakte>().Any(b => b.Id == s.BauakteId && b.CustomerId == contactId)).ToListAsync(cancellationToken);

    public async Task<(CustomerShare Share, Bauakte Bauakte)?> ShareAsync(CustomerAccount account, Guid bauakteId, CancellationToken cancellationToken)
    {
        var share = await db.Set<CustomerShare>().AsNoTracking().SingleOrDefaultAsync(s => s.BauakteId == bauakteId && s.ContactId == account.ContactId, cancellationToken);
        var bauakte = share is null ? null
            : await db.Set<Bauakte>().AsNoTracking().SingleOrDefaultAsync(b => b.Id == bauakteId && b.CustomerId == account.ContactId, cancellationToken);
        return bauakte is null ? null : (share!, bauakte);
    }

    public async Task<CustomerOverviewView> OverviewAsync(CustomerAccount account, CancellationToken cancellationToken)
    {
        var shares = await SharesAsync(account.ContactId, cancellationToken);
        var ids = shares.Select(s => s.BauakteId).ToList();
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);
        var unread = await db.Set<CustomerMessage>().AsNoTracking().Where(m => ids.Contains(m.BauakteId) && m.ContactId == account.ContactId && m.FromOffice && m.ReadAt == null)
            .GroupBy(m => m.BauakteId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var items = await ItemsAsync(account, ids, cancellationToken);

        // Titelbild: das neueste freigegebene Foto. Nur für die ersten Karten, damit die Übersicht auch bei vielen Baustellen schnell bleibt.
        var covers = new Dictionary<Guid, Guid>();
        foreach (var share in shares.Where(s => s.FileIds.Count > 0).OrderByDescending(s => bauakten[s.BauakteId].CreatedAt).Take(8))
        {
            if ((await files.ListAsync(share.BauakteId, cancellationToken)).Where(f => f.Kind == "photo" && f.HasPreview && IsShared(share, f)).MaxBy(f => f.CapturedAt ?? f.CreatedAt) is { } photo)
            {
                covers[share.BauakteId] = photo.Id;
            }
        }

        return new CustomerOverviewView(account.Name, items.Where(i => i.NeedsAnswer).Select(View).ToList(),
            shares.Select(s => (Share: s, Bauakte: bauakten[s.BauakteId])).OrderBy(x => BauaktePhases.IsClosed(x.Bauakte.Phase)).ThenByDescending(x => x.Bauakte.CreatedAt)
                .Select(x => Card(x.Bauakte, x.Share, unread.GetValueOrDefault(x.Bauakte.Id)) with { Cover = covers.TryGetValue(x.Bauakte.Id, out var cover) ? cover : null }).ToList(),
            items.Where(i => !i.NeedsAnswer).OrderByDescending(i => i.At).Select(View).ToList(),
            await NewsAsync(account.ContactId, ids, bauakten.ToDictionary(b => b.Key, b => b.Value.Title), 6, cancellationToken));
    }

    private async Task<List<CustomerPortalItem>> ItemsAsync(CustomerAccount account, IReadOnlyCollection<Guid> bauakteIds, CancellationToken cancellationToken)
    {
        var modules = (await settings.GetAsync(cancellationToken)).Modules;
        var viewer = new CustomerPortalViewer(account.ContactId, account.Email, bauakteIds);
        var items = new List<CustomerPortalItem>();
        foreach (var source in sources.Where(s => modules.IsEnabled(s.ModuleKey)))
        {
            items.AddRange(await source.ListAsync(viewer, cancellationToken));
        }

        return items;
    }

    private static CustomerItemView View(CustomerPortalItem i) => new(i.Title, i.Detail, i.At, i.State, i.Url, i.Hint);

    /// <summary>Stand für den Kunden: bewusst gröber als im Büro, ohne Angebot, Rechnung und interne Prüfung.</summary>
    internal static (string Text, int? Step) Status(BauaktePhase phase) => phase switch
    {
        BauaktePhase.Inquiry or BauaktePhase.Quoted => ("In Vorbereitung", null),
        BauaktePhase.Ordered => ("Beauftragt", 0),
        BauaktePhase.Planned => ("Termin geplant", 1),
        BauaktePhase.InProgress => ("In Ausführung", 2),
        BauaktePhase.Drying => ("Trocknung", 3),
        BauaktePhase.ReadyForCovering => ("Belegreif", 4),
        BauaktePhase.Accepted or BauaktePhase.Invoiced or BauaktePhase.Review or BauaktePhase.Completed => ("Fertiggestellt", 4),
        BauaktePhase.Paused => ("Vorübergehend angehalten", null),
        _ => ("Beendet", null),
    };

    internal static string When(CustomerAppointment a)
    {
        var day = a.Date.ToString("ddd, dd.MM.yyyy", German).Replace(".,", ",", StringComparison.Ordinal);
        var text = a.EndDate is { } end && end > a.Date ? $"{day} bis {end.ToString("dd.MM.yyyy", German)}" : day;
        return a.StartTime is not { } start ? text
            : a.EndTime is { } until ? $"{text}, {start.ToString("HH:mm", German)} bis {until.ToString("HH:mm", German)} Uhr" : $"{text}, {start.ToString("HH:mm", German)} Uhr";
    }

    private bool IsPast(CustomerAppointment a) => (a.EndDate ?? a.Date) < Today;

    private static string? Address(Bauakte b) =>
        string.Join(", ", new[] { b.Street, $"{b.PostalCode} {b.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } text ? text : null;

    private CustomerSiteCard Card(Bauakte b, CustomerShare share, int unread)
    {
        var next = share.Appointments.FirstOrDefault(a => !IsPast(a));
        var (status, step) = Status(b.Phase);
        return new CustomerSiteCard(b.Id, b.Number, b.Title, Address(b), status, step == 4, next is null ? null : When(next), unread, step);
    }

    public async Task<CustomerSiteView> SiteAsync(CustomerAccount account, CustomerShare share, Bauakte bauakte, string? error, string? draft, bool sent, CancellationToken cancellationToken)
    {
        var all = await files.ListAsync(bauakte.Id, cancellationToken);
        var visible = all.Where(f => IsShared(share, f)).ToList();
        var messages = await db.Set<CustomerMessage>().Where(m => m.BauakteId == bauakte.Id && m.ContactId == account.ContactId).OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken);
        var byId = all.ToDictionary(f => f.Id);
        var view = new CustomerSiteView(Card(bauakte, share, 0), Status(bauakte.Phase).Step, share.Info,
            share.Appointments.Select(a => new CustomerAppointmentView(When(a), a.Title, a.Note, IsPast(a), a.Date)).ToList(),
            visible.Where(f => f.Kind == "document").Select(File).ToList(), visible.Where(f => f.Kind == "photo").Select(File).ToList(),
            (await ItemsAsync(account, [bauakte.Id], cancellationToken)).Where(i => i.NeedsAnswer && i.BauakteId == bauakte.Id).Select(View).ToList(), share.AllowMessages,
            messages.Select(m => new CustomerMessageView(!m.FromOffice, m.AuthorName, m.Text, m.CreatedAt,
                m.FileIds.Where(byId.ContainsKey).Select(id => File(byId[id])).ToList())).ToList(), error, draft, sent,
            await NewsAsync(account.ContactId, [bauakte.Id], null, 12, cancellationToken));
        await db.Set<CustomerMessage>().Where(m => m.BauakteId == bauakte.Id && m.ContactId == account.ContactId && m.FromOffice && m.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.ReadAt, clock.GetUtcNow()), cancellationToken);
        return view;
    }

    private static CustomerFileView File(PortalFileInfo f) => new(f.Id, f.Name, f.Kind == "photo", f.HasPreview, f.CapturedAt ?? f.CreatedAt);

    /// <summary>Angebote, Aufträge und Rechnungen laufen nie über das Portal; Videos auch nicht.</summary>
    public static bool Shareable(PortalFileInfo f) => f.Kind is "document" or "photo" && f.Category is not ("offer" or "order" or "invoice");

    /// <summary>Eine neue Fassung eines freigegebenen Dokuments bleibt freigegeben.</summary>
    public static bool IsShared(CustomerShare share, PortalFileInfo f) =>
        Shareable(f) && (share.FileIds.Contains(f.Id) || (f.PreviousVersionId is { } previous && share.FileIds.Contains(previous)));

    public async Task<PortalFileContent?> FileAsync(CustomerAccount account, Guid bauakteId, Guid fileId, string variant, CancellationToken cancellationToken)
    {
        if (await ShareAsync(account, bauakteId, cancellationToken) is not var (share, _))
        {
            return null;
        }

        var file = (await files.ListAsync(bauakteId, cancellationToken)).FirstOrDefault(f => f.Id == fileId);
        var allowed = file is not null && (IsShared(share, file)
            || await db.Set<CustomerMessage>().AnyAsync(m => m.BauakteId == bauakteId && m.ContactId == account.ContactId && m.FileIds.Contains(fileId), cancellationToken));
        return allowed ? await files.ContentAsync(bauakteId, fileId, variant, cancellationToken) : null;
    }

    /// <summary>Nachricht des Kunden; liefert einen Satz, wenn sie nicht angenommen wird.</summary>
    public async Task<string?> ReceiveAsync(CustomerAccount account, CustomerShare share, Bauakte bauakte, string text, IReadOnlyList<PortalUpload> uploads, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var own = db.Set<CustomerMessage>().Where(m => m.BauakteId == bauakte.Id && m.ContactId == account.ContactId && !m.FromOffice);
        if (await own.CountAsync(m => m.CreatedAt > now.AddDays(-1), cancellationToken) >= MaxMessagesPerDay)
        {
            return "Heute sind bereits viele Nachrichten eingegangen. Bitte rufen Sie uns an.";
        }

        // Dieselbe Nachricht noch einmal (Seite neu geladen): nicht doppelt speichern.
        var last = await own.OrderByDescending(m => m.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (uploads.Count == 0 && last is not null && last.Text == text && last.CreatedAt > now.AddMinutes(-10))
        {
            return null;
        }

        var ids = new List<Guid>();
        foreach (var upload in uploads)
        {
            var type = ContentSniffer.Detect(upload.Content) ?? "application/octet-stream";
            ids.Add(await documents.StoreAttachmentAsync(bauakte.Id, bauakte.ResponsibleUserId ?? share.CreatedByUserId, upload.FileName, type, upload.Content,
                type.StartsWith("image/", StringComparison.Ordinal), $"Von {account.Name}", cancellationToken, "Kundenportal"));
        }

        db.Add(CustomerMessage.Create(share, false, account.Name, text, ids, now));
        history.RecordExternal(bauakte.Id, BauakteHistoryActions.CustomerPortalMessage, new Dictionary<string, string?>
        {
            ["customer"] = account.Name, ["files"] = ids.Count.ToString(CultureInfo.InvariantCulture),
        });
        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifyAsync([bauakte.ResponsibleUserId ?? share.CreatedByUserId], new NotificationRequest(NotificationCategory.Bauakte,
            $"{account.Name} hat im Kundenportal geschrieben", $"Bauakte {$"{bauakte.Number} {bauakte.Title}".Trim()}", $"/bauakten/{bauakte.Id}?abschnitt=kundenportal",
            "bauakte", bauakte.Id, Event: NotificationEvents.CustomerPortalMessage), cancellationToken);
        return null;
    }

    /// <summary>Was sich gegenüber der bisherigen Freigabe für den Kunden geändert hat.</summary>
    public IReadOnlyList<CustomerNewsItem> Changes(CustomerShareState? before, CustomerShare share, Bauakte bauakte, IReadOnlyDictionary<Guid, PortalFileInfo> available) =>
        CustomerNews.Compare(before, new CustomerShareState(share.Info, share.Appointments, share.FileIds), Status(bauakte.Phase).Text, available, Today);

    /// <summary>Vermerkt Neuigkeiten im Portal und informiert auf Wunsch alle eingerichteten Zugänge des Kunden per E-Mail. Liefert das Ergebnis in einem Satz.</summary>
    public async Task<string?> AnnounceAsync(CustomerShare share, IReadOnlyList<CustomerNewsItem> news, bool byMail, string portalUrl, Guid? userId, CancellationToken cancellationToken)
    {
        if (news.Count == 0)
        {
            return byMail ? "Gespeichert. Keine E-Mail gesendet, weil sich für den Kunden nichts geändert hat." : null;
        }

        var (sent, info) = byMail ? await MailNewsAsync(share, news, portalUrl, userId, cancellationToken) : (false, null);
        var now = clock.GetUtcNow();
        // Hinweise und Nachrichten stehen auf der Seite schon im Wortlaut. Die Millisekunden erhalten die Reihenfolge.
        db.AddRange(news.Select((n, i) => CustomerUpdate.Create(share, n.Kind is "info" or "message" ? n with { Detail = null } : n, sent, now.AddMilliseconds(-i))));
        await db.SaveChangesAsync(cancellationToken);
        return info;
    }

    private async Task<(bool Sent, string Info)> MailNewsAsync(CustomerShare share, IReadOnlyList<CustomerNewsItem> news, string portalUrl, Guid? userId, CancellationToken cancellationToken)
    {
        var ready = await db.Set<CustomerAccount>().AsNoTracking().Where(a => a.ContactId == share.ContactId && a.IsActive && a.PasswordHash != null).ToListAsync(cancellationToken);
        if (ready.Count == 0)
        {
            return (false, "Keine E-Mail gesendet: Der Kunde hat noch keinen eingerichteten Zugang.");
        }

        var accounts = ready.Where(a => a.MailUpdates).ToList();
        if (accounts.Count == 0)
        {
            return (false, "Keine E-Mail gesendet: Der Kunde hat die Benachrichtigungen abbestellt.");
        }

        var bauakte = await db.Set<Bauakte>().AsNoTracking().SingleAsync(b => b.Id == share.BauakteId, cancellationToken);
        var sent = 0;
        string? problem = null;
        foreach (var account in accounts)
        {
            var (text, html, layout) = CustomerNews.Mail(account.Name, bauakte.Title, Address(bauakte), bauakte.Number, Status(bauakte.Phase).Text, news, $"{portalUrl}/baustelle/{share.BauakteId}", $"{portalUrl}/konto", share.AllowMessages);
            var result = await SendAsync(account, CustomerNews.Subject(news, bauakte.Title), text, html, layout, share.BauakteId, userId, cancellationToken);
            sent += result.IsQueued ? 1 : 0;
            problem ??= result.IsQueued ? null : result.Message;
        }

        return (sent > 0, sent == 0 ? $"Keine E-Mail gesendet: {problem}" : sent == 1 ? "Der Kunde ist per E-Mail informiert." : $"{sent} Zugänge sind per E-Mail informiert.");
    }

    /// <summary>
    /// Meldet den neuen Stand freigegebener Baustellen. Zehn Minuten Wartezeit, damit ein versehentlicher Wechsel niemanden erreicht.
    /// Schreibt am Versionszähler vorbei, sonst würde eine gerade geöffnete Freigabe im Büro ungültig.
    /// </summary>
    public async Task<int> AnnounceStatusAsync(CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.CustomerPortal))
        {
            return 0;
        }

        var now = clock.GetUtcNow();
        var announced = 0;
        var all = await db.Set<CustomerShare>().AsNoTracking().Join(db.Set<Bauakte>(), s => s.BauakteId, b => b.Id, (s, b) => new { Share = s, b.Phase, b.CustomerId })
            .Where(x => x.CustomerId == x.Share.ContactId).ToListAsync(cancellationToken);
        foreach (var (share, phase) in all.Select(x => (x.Share, x.Phase)))
        {
            var (status, _) = Status(phase);
            var row = db.Set<CustomerShare>().Where(s => s.BauakteId == share.BauakteId && s.ContactId == share.ContactId && s.KnownStatus == share.KnownStatus);
            if (share.KnownStatus == status)
            {
                if (share.PendingStatus is not null)
                {
                    await row.ExecuteUpdateAsync(set => set.SetProperty(s => s.PendingStatus, (string?)null).SetProperty(s => s.PendingSince, (DateTimeOffset?)null), cancellationToken);
                }

                continue;
            }

            if (share.PendingStatus != status)
            {
                await row.ExecuteUpdateAsync(set => set.SetProperty(s => s.PendingStatus, status).SetProperty(s => s.PendingSince, now), cancellationToken);
                continue;
            }

            if (share.PendingSince > now - StatusDelay || await row.ExecuteUpdateAsync(set => set.SetProperty(s => s.KnownStatus, status)
                .SetProperty(s => s.PendingStatus, (string?)null).SetProperty(s => s.PendingSince, (DateTimeOffset?)null), cancellationToken) == 0)
            {
                continue;
            }

            // Zurück in die Vorbereitung und ein Abbruch sind Sache eines Gesprächs, keine Meldung.
            if (phase is BauaktePhase.Inquiry or BauaktePhase.Quoted or BauaktePhase.Cancelled or BauaktePhase.Declined || share.KnownStatus is null)
            {
                continue;
            }

            await AnnounceAsync(share, [new CustomerNewsItem("status", $"Neuer Stand: {status}", $"Bisher: {share.KnownStatus}")], share.MailUpdates && share.PortalUrl is not null,
                share.PortalUrl ?? string.Empty, null, cancellationToken);
            announced++;
        }

        return announced;
    }

    private async Task<List<CustomerNewsView>> NewsAsync(Guid contactId, List<Guid> bauakteIds, Dictionary<Guid, string>? titles, int count, CancellationToken cancellationToken) =>
        (await db.Set<CustomerUpdate>().AsNoTracking().Where(u => u.ContactId == contactId && bauakteIds.Contains(u.BauakteId)).OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id)
            .Take(count).ToListAsync(cancellationToken)).Select(u => new CustomerNewsView(u.BauakteId, titles?.GetValueOrDefault(u.BauakteId), u.Title, u.Detail, u.CreatedAt)).ToList();

    /// <summary>Kommende Termine der Baustelle als Kalenderdatei (RFC 5545), Ortszeit Deutschland.</summary>
    public string Calendar(CustomerShare share, Bauakte bauakte, string company)
    {
        static string Text(string? value) => (value ?? string.Empty).Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal).ReplaceLineEndings("\\n");
        static string Day(DateOnly d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string Utc(DateOnly d, TimeOnly t) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(t), Berlin).ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

        var ics = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//EstrichONE//Kundenportal//DE\r\nCALSCALE:GREGORIAN\r\nMETHOD:PUBLISH\r\n");
        var stamp = clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        for (var i = 0; i < share.Appointments.Count; i++)
        {
            var a = share.Appointments[i];
            if (IsPast(a))
            {
                continue;
            }

            var end = a.EndDate ?? a.Date;
            ics.Append("BEGIN:VEVENT\r\nUID:").Append(bauakte.Id.ToString("N")).Append('-').Append(Day(a.Date)).Append('-').Append(i).Append("@kundenportal\r\nDTSTAMP:").Append(stamp).Append("\r\n");
            if (a.StartTime is { } start)
            {
                var last = a.EndTime ?? (start.Hour < 23 ? start.AddHours(1) : new TimeOnly(23, 59));
                ics.Append("DTSTART:").Append(Utc(a.Date, start)).Append("\r\nDTEND:").Append(Utc(end, last)).Append("\r\n");
            }
            else
            {
                ics.Append("DTSTART;VALUE=DATE:").Append(Day(a.Date)).Append("\r\nDTEND;VALUE=DATE:").Append(Day(end.AddDays(1))).Append("\r\n");
            }

            ics.Append("SUMMARY:").Append(Text($"{a.Title} ({company})")).Append("\r\n");
            if (Address(bauakte) is { } address)
            {
                ics.Append("LOCATION:").Append(Text(address)).Append("\r\n");
            }

            if (a.Note is { } note)
            {
                ics.Append("DESCRIPTION:").Append(Text(note)).Append("\r\n");
            }

            ics.Append("END:VEVENT\r\n");
        }

        return ics.Append("END:VCALENDAR\r\n").ToString();
    }
}
