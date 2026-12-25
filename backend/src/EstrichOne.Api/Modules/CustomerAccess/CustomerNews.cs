using System.Globalization;
using System.Text;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Mail.Exports;

namespace EstrichOne.Api.Modules.CustomerAccess;

/// <summary>Neuigkeit in Worten des Kunden; dieselbe Zeile steht im Portal und in der E-Mail.</summary>
/// <param name="Kind">shared, status, appointment, document, photo, info oder message.</param>
internal sealed record CustomerNewsItem(string Kind, string Title, string? Detail = null);

/// <summary>Stand einer Freigabe vor oder nach dem Speichern.</summary>
internal sealed record CustomerShareState(string? Info, IReadOnlyList<CustomerAppointment> Appointments, IReadOnlyCollection<Guid> FileIds);

/// <summary>Ermittelt, was für den Kunden neu ist, und schreibt daraus die E-Mail.</summary>
internal static class CustomerNews
{
    private const int MaxNames = 5;
    private const int MaxText = 1200;

    public static IReadOnlyList<CustomerNewsItem> Compare(CustomerShareState? before, CustomerShareState after, string status, IReadOnlyDictionary<Guid, PortalFileInfo> files, DateOnly today)
    {
        var news = new List<CustomerNewsItem>();
        if (before is null)
        {
            news.Add(new CustomerNewsItem("shared", "Ihre Baustelle ist jetzt im Kundenportal", $"Aktueller Stand: {status}"));
        }

        news.AddRange(Appointments(before?.Appointments ?? [], after.Appointments, today));
        if (after.Info is { } info && info != before?.Info)
        {
            news.Add(new CustomerNewsItem("info", before?.Info is null ? "Hinweise für Sie" : "Geänderte Hinweise für Sie", Shorten(info)));
        }

        var added = after.FileIds.Where(id => before?.FileIds.Contains(id) != true && files.ContainsKey(id)).Select(id => files[id]).ToList();
        var documents = added.Where(f => f.Kind == "document").ToList();
        if (documents.Count > 0)
        {
            var names = documents.Take(MaxNames).Select(f => f.PreviousVersionId is { } old && before?.FileIds.Contains(old) == true ? $"{f.Name} (neue Fassung)" : f.Name).ToList();
            if (documents.Count > MaxNames)
            {
                names.Add($"und {documents.Count - MaxNames} weitere");
            }

            news.Add(new CustomerNewsItem("document", documents.Count == 1 ? "Neues Dokument" : $"{documents.Count} neue Dokumente", string.Join('\n', names)));
        }

        var photos = added.Count(f => f.Kind == "photo");
        if (photos > 0)
        {
            news.Add(new CustomerNewsItem("photo", photos == 1 ? "Neues Foto" : $"{photos} neue Fotos"));
        }

        return news;
    }

    private static IEnumerable<CustomerNewsItem> Appointments(IReadOnlyList<CustomerAppointment> before, IReadOnlyList<CustomerAppointment> after, DateOnly today)
    {
        bool Past(CustomerAppointment a) => (a.EndDate ?? a.Date) < today;
        var gone = before.Except(after).ToList();
        foreach (var a in after.Except(before).ToList())
        {
            // Gleiche Bezeichnung: derselbe Termin mit neuen Angaben.
            var old = gone.FirstOrDefault(o => string.Equals(o.Title, a.Title, StringComparison.OrdinalIgnoreCase));
            if (old is not null)
            {
                gone.Remove(old);
            }

            if (Past(a))
            {
                continue;
            }

            var (now, earlier) = (CustomerAccessService.When(a), old is null || Past(old) ? null : CustomerAccessService.When(old));
            yield return new CustomerNewsItem("appointment", earlier is null ? $"Neuer Termin: {a.Title}" : $"Termin geändert: {a.Title}",
                string.Join('\n', new[] { now, earlier is null || earlier == now ? null : $"Bisher: {earlier}", a.Note }.Where(x => x is not null)));
        }

        foreach (var a in gone.Where(a => !Past(a)))
        {
            yield return new CustomerNewsItem("appointment", $"Termin entfällt: {a.Title}", CustomerAccessService.When(a));
        }
    }

    public static string Shorten(string text) => text.Length <= MaxText ? text : $"{text[..MaxText].TrimEnd()} ...";

    public static string Subject(IReadOnlyList<CustomerNewsItem> news, string site)
    {
        var kinds = news.Select(n => n.Kind).Distinct().ToList();
        var subject = kinds is not [var kind] ? "Neues zu Ihrer Baustelle" : kind switch
        {
            "message" => "Neue Nachricht zu Ihrer Baustelle",
            "appointment" => news.Count > 1 ? "Termine zu Ihrer Baustelle" : news[0].Title.Split(':')[0] + " zu Ihrer Baustelle",
            "status" => "Neuer Stand Ihrer Baustelle",
            "document" => "Neue Unterlagen zu Ihrer Baustelle",
            "photo" => "Neue Fotos von Ihrer Baustelle",
            "info" => "Hinweise zu Ihrer Baustelle",
            _ => "Ihre Baustelle im Kundenportal",
        };
        return $"{subject}: {site}";
    }

    /// <summary>E-Mail mit allen Neuigkeiten; Text und HTML haben denselben Inhalt.</summary>
    public static (string Text, string Html) Mail(string name, string site, string? address, IReadOnlyList<CustomerNewsItem> news, string url, string accountUrl, bool answers)
    {
        var place = address is null ? $"„{site}“" : $"„{site}“, {address},";
        var intro = $"Guten Tag {name},\n\nzu Ihrer Baustelle {place} gibt es Neues:";
        const string button = "Im Kundenportal ansehen";
        var answer = answers ? "Fragen beantworten wir gern. Schreiben Sie uns dazu direkt im Kundenportal." : null;
        var why = "Sie erhalten diese E-Mail, weil Sie einen Zugang zu unserem Kundenportal haben. Abbestellen können Sie die Benachrichtigungen dort unter Konto";

        var text = new StringBuilder(intro);
        var html = new StringBuilder(CustomerMailHtml.FromText(intro)).Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"border-collapse:collapse;margin:0 0 8px 0\">");
        foreach (var item in news)
        {
            text.Append("\n\n").Append(item.Title);
            html.Append("<tr><td style=\"padding:12px 16px;border-left:3px solid #0f62fe;background:#f0f5fb;border-bottom:8px solid #ffffff;font-size:14px;line-height:1.45\"><strong>").Append(CustomerMailHtml.Encode(item.Title)).Append("</strong>");
            if (item.Detail is { } detail)
            {
                text.Append('\n').Append(detail);
                html.Append("<br>").AppendJoin("<br>", detail.ReplaceLineEndings("\n").Split('\n').Select(CustomerMailHtml.Encode));
            }

            html.Append("</td></tr>");
        }

        text.Append("\n\n").Append(button).Append(":\n").Append(url);
        html.Append("</table>").Append(CustomerMailHtml.Button(button, url));
        if (answer is not null)
        {
            text.Append("\n\n").Append(answer);
            html.Append(CustomerMailHtml.FromText(answer));
        }

        text.Append("\n\n").Append(why).Append(":\n").Append(accountUrl);
        html.Append("<p style=\"margin:0 0 12px 0;font-size:12px;color:#4a5b73\">").Append(CustomerMailHtml.Encode(why)).Append(": <a href=\"").Append(CustomerMailHtml.Encode(accountUrl))
            .Append("\" style=\"color:#4a5b73\">").Append(CustomerMailHtml.Encode(accountUrl)).Append("</a></p>");
        return (text.ToString(), html.ToString());
    }
}

/// <summary>Meldet Kunden den neuen Stand ihrer Baustelle, sobald er zehn Minuten Bestand hat.</summary>
internal sealed class CustomerStatusJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CustomerStatusJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken).ConfigureAwait(false);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<CustomerAccessService>().AnnounceStatusAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Neuer Stand konnte Kunden nicht gemeldet werden");
            }
        }
    }
}
