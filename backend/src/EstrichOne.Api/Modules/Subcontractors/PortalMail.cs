using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Subcontractors;

/// <summary>
/// Benachrichtigungen an Subunternehmer (je Firma abschaltbar): neue Freigabe, neue Dokumente, Antwort des Büros. E-Mail an aktive
/// Zugänge mit E-Mail-Adresse (ohne eingerichtetes E-Mail-Konto entfällt der Versand still), dazu Pushnachricht an die App, wenn
/// der Zugang sie auf einem Gerät eingeschaltet hat. Keine Inhalte von Nachrichten in E-Mail oder Push.
/// </summary>
internal sealed class PortalMail(EstrichOneDbContext db, IMailService mail, INotifier notifier, ILogger<PortalMail> logger)
{
    private async Task<List<User>> RecipientsAsync(Subcontractor firm, CancellationToken cancellationToken)
    {
        if (!firm.IsActive || !firm.NotifyByEmail)
        {
            return [];
        }

        return await db.Set<SubcontractorAccount>().AsNoTracking().Where(a => a.SubcontractorId == firm.Id)
            .Join(db.Set<User>().AsNoTracking().Where(u => u.IsActive), a => a.UserId, u => u.Id, (_, u) => u)
            .ToListAsync(cancellationToken);
    }

    private static string PushTitle(string template) => template switch
    {
        MailTemplateKeys.SubcontractorShared => "Neue Baustelle freigegeben",
        MailTemplateKeys.SubcontractorDocuments => "Neue Dokumente",
        _ => "Antwort vom Büro",
    };

    private async Task<int> SendAsync(Subcontractor firm, Guid bauakteId, string template, Dictionary<string, string?> values, CancellationToken cancellationToken)
    {
        var bauakte = await db.Set<Bauakte>().AsNoTracking().Where(b => b.Id == bauakteId).Select(b => new { b.Number, b.Title, b.Street, b.PostalCode, b.City })
            .SingleOrDefaultAsync(cancellationToken);
        if (bauakte is null)
        {
            return 0;
        }

        var sent = 0;
        var recipients = await RecipientsAsync(firm, cancellationToken);
        var site = string.Join(' ', new[] { bauakte.Number, bauakte.Title }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (recipients.Count > 0)
        {
            await notifier.NotifyAsync(recipients.Select(u => u.Id), new NotificationRequest(NotificationCategory.Message, PushTitle(template), site,
                $"/portal/baustellen/{bauakteId}", "portalSite", bauakteId), cancellationToken);
        }

        foreach (var user in recipients.Where(u => u.Email != null))
        {
            var all = new Dictionary<string, string?>(values)
            {
                ["name"] = user.DisplayName, ["subunternehmer"] = firm.Name,
                ["baustelle"] = string.Join(' ', new[] { bauakte.Number, bauakte.Title }.Where(x => !string.IsNullOrWhiteSpace(x))),
                ["anschrift"] = string.Join(", ", new[] { bauakte.Street, $"{bauakte.PostalCode} {bauakte.City}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x))),
                ["pfad"] = $"/portal/baustellen/{bauakteId}",
            };
            try
            {
                if (await mail.QueueTemplateAsync(template, user.Email!, all, $"user:{user.Id}", cancellationToken: cancellationToken) is not null)
                {
                    sent++;
                }
            }
            catch (ArgumentException exception)
            {
                logger.LogWarning(exception, "E-Mail an Subunternehmer nicht möglich");
            }
        }

        return sent;
    }

    public Task<int> SharedAsync(Subcontractor firm, SubcontractorShare share, CancellationToken cancellationToken) =>
        SendAsync(firm, share.BauakteId, MailTemplateKeys.SubcontractorShared, new Dictionary<string, string?>
        {
            ["zeitraum"] = PortalText.Period(share.ValidFrom, share.ValidUntil),
        }, cancellationToken);

    public Task<int> ReplyAsync(Subcontractor firm, SubcontractorShare share, CancellationToken cancellationToken) =>
        SendAsync(firm, share.BauakteId, MailTemplateKeys.SubcontractorReply, [], cancellationToken);

    public Task<int> DocumentsAsync(Subcontractor firm, SubcontractorShare share, IReadOnlyCollection<string> names, CancellationToken cancellationToken) =>
        SendAsync(firm, share.BauakteId, MailTemplateKeys.SubcontractorDocuments, new Dictionary<string, string?>
        {
            ["anzahl"] = names.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["dokumente"] = string.Join("\n", names.Take(20).Select(n => $"- {n}")) + (names.Count > 20 ? $"\n- und {names.Count - 20} weitere" : string.Empty),
        }, cancellationToken);
}

/// <summary>Texte für E-Mails und Verlauf.</summary>
internal static class PortalText
{
    public static string Day(DateOnly day) => day.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);

    public static string Period(DateOnly? from, DateOnly? until) => (from, until) switch
    {
        ({ } f, { } u) => $"{Day(f)} bis {Day(u)}",
        ({ } f, null) => $"ab {Day(f)}",
        (null, { } u) => $"bis {Day(u)}",
        _ => "unbefristet",
    };
}

/// <summary>
/// E-Mail „Neue Dokumente“: regelmäßig (Vorgabe alle 15 Minuten) je aktiver Freigabe die seit der letzten Meldung hinzugekommenen
/// Pläne, Dokumente und Fotos melden, höchstens eine E-Mail je Lauf und Freigabe.
/// </summary>
internal sealed class PortalDigestJob(IServiceScopeFactory scopes, TimeProvider clock, IConfiguration configuration, ILogger<PortalDigestJob> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = Math.Clamp(configuration.GetValue("EstrichOne:Subcontractors:DigestMinutes", 15), 1, 1440);
        await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "E-Mail „Neue Dokumente“ an Subunternehmer fehlgeschlagen");
            }

            await Task.Delay(TimeSpan.FromMinutes(minutes), clock, stoppingToken).ConfigureAwait(false);
        }
    }

    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var modules = (await scope.ServiceProvider.GetRequiredService<Organization.Exports.ISystemSettings>().GetAsync(cancellationToken)).Modules;
        if (!modules.IsEnabled(Organization.Exports.AppModules.Subcontractors))
        {
            return 0;
        }

        var view = scope.ServiceProvider.GetRequiredService<PortalView>();
        var mail = scope.ServiceProvider.GetRequiredService<PortalMail>();
        var today = PortalScope.Day(clock);
        var now = clock.GetUtcNow();
        var firms = await db.Set<Subcontractor>().AsNoTracking().Where(f => f.IsActive && f.NotifyByEmail).ToDictionaryAsync(f => f.Id, cancellationToken);
        var shares = await db.Set<SubcontractorShare>()
            .Where(s => (s.ValidFrom == null || s.ValidFrom <= today) && (s.ValidUntil == null || s.ValidUntil >= today) && db.Set<Bauakte>().Any(b => b.Id == s.BauakteId))
            .ToListAsync(cancellationToken);
        var sent = 0;
        foreach (var share in shares.Where(s => firms.ContainsKey(s.SubcontractorId)))
        {
            var since = share.LastNotifiedAt ?? share.CreatedAt;
            var visible = await view.FilesAsync(share, since, cancellationToken);
            var fresh = visible.Plans.Concat(visible.Documents).Concat(visible.Photos).Where(f => f.IsNew).ToList();
            if (fresh.Count == 0)
            {
                continue;
            }

            var photos = fresh.Count(f => f.Kind == "photo");
            var names = fresh.Where(f => f.Kind != "photo").Select(f => f.Name).ToList();
            if (photos > 0)
            {
                names.Add(photos == 1 ? "1 Foto" : $"{photos} Fotos");
            }

            sent += await mail.DocumentsAsync(firms[share.SubcontractorId], share, names, cancellationToken);
            share.Notified(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return sent;
    }
}

/// <summary>„Passwort vergessen“ im Portal: Link per E-Mail (60 Minuten gültig, einmalig), dann eigenes Passwort.</summary>
internal static class PortalPasswordResets
{
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static async Task<Accepted> RequestAsync(PortalPasswordResetRequest request, EstrichOneDbContext db, IMailService mail, IAuditLog audit,
        TimeProvider clock, Organization.Exports.ISystemSettings settings, CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Modules.IsEnabled(Organization.Exports.AppModules.Subcontractors))
        {
            return TypedResults.Accepted((string?)null);
        }

        var normalized = User.Normalize(request.Login ?? string.Empty);
        var user = await db.Set<User>().AsNoTracking()
            .SingleOrDefaultAsync(u => u.IsPortalUser && u.IsActive && (u.NormalizedEmail == normalized || u.NormalizedUserName == normalized), cancellationToken);
        var active = user is not null && await db.Set<SubcontractorAccount>().Where(a => a.UserId == user.Id)
            .Join(db.Set<Subcontractor>().Where(s => s.IsActive), a => a.SubcontractorId, s => s.Id, (a, _) => a).AnyAsync(cancellationToken);
        if (user?.Email is null || !active)
        {
            // Gleiche Antwort für unbekannte Adressen: keine Rückschlüsse, welche Konten es gibt.
            return TypedResults.Accepted((string?)null);
        }

        var now = clock.GetUtcNow();
        // Ältere offene Links verfallen mit dem neuen.
        await db.Set<PortalPasswordReset>().Where(r => r.UserId == user.Id && r.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.UsedAt, now), cancellationToken);
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        db.Add(PortalPasswordReset.Create(user.Id, Hash(token), now));
        audit.Record("subcontractors.password_reset_requested", user.Id, "user", user.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            await mail.QueueTemplateAsync(MailTemplateKeys.SubcontractorPasswordReset, user.Email, new Dictionary<string, string?>
            {
                ["name"] = user.DisplayName, ["benutzername"] = user.UserName, ["pfad"] = $"/portal/anmelden?reset={token}",
                ["gueltig"] = $"{(int)PortalPasswordReset.Lifetime.TotalMinutes} Minuten",
            }, $"user:{user.Id}", cancellationToken: cancellationToken);
        }
        catch (ArgumentException)
        {
            // E-Mail-Adresse ungültig: wie unbekannt behandeln.
        }

        return TypedResults.Accepted((string?)null);
    }

    public static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> ConfirmAsync(PortalPasswordResetConfirm request,
        EstrichOneDbContext db, IUserAccounts accounts, IAuditLog audit, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var hash = Hash(request.Token.Trim());
        var reset = await db.Set<PortalPasswordReset>().SingleOrDefaultAsync(r => r.TokenHash == hash, cancellationToken);
        if (reset is null || !reset.IsValid(now) || !await db.Set<User>().AnyAsync(u => u.Id == reset.UserId && u.IsActive && u.IsPortalUser, cancellationToken))
        {
            return PortalEndpoints.Problem(StatusCodes.Status400BadRequest, "RESET_LINK_INVALID",
                "Der Link ist abgelaufen oder wurde bereits verwendet. Bitte fordern Sie einen neuen Link an.");
        }

        try
        {
            await accounts.SetPasswordAsync(reset.UserId, request.NewPassword, cancellationToken);
        }
        catch (PasswordRejectedException exception)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = [exception.Message] },
                title: "Passwort entspricht nicht den Regeln", extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });
        }

        reset.Use(now);
        audit.Record("subcontractors.password_reset", reset.UserId, "user", reset.UserId.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}
