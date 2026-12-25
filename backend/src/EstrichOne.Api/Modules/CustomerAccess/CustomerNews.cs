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

    public static string Subject(IReadOnlyList<CustomerNewsItem> news, string site) => $"{Headline(news)}: {site}";

    private static string Headline(IReadOnlyList<CustomerNewsItem> news)
    {
        var kinds = news.Select(n => n.Kind).Distinct().ToList();
        return news.Any(n => n.Kind == "shared") ? "Ihre Baustelle im Kundenportal" : kinds is not [var kind] ? "Neues zu Ihrer Baustelle" : kind switch
        {
            "message" => "Neue Nachricht zu Ihrer Baustelle",
            "appointment" => news.Count > 1 ? "Termine zu Ihrer Baustelle" : news[0].Title.Split(':')[0] + " zu Ihrer Baustelle",
            "status" => "Neuer Stand Ihrer Baustelle",
            "document" => "Neue Unterlagen zu Ihrer Baustelle",
            "photo" => "Neue Fotos von Ihrer Baustelle",
            "info" => "Hinweise zu Ihrer Baustelle",
            _ => "Ihre Baustelle im Kundenportal",
        };
    }

    /// <summary>E-Mail mit allen Neuigkeiten; Text und HTML haben denselben Inhalt.</summary>
    /// <summary>Inhalt und Rahmen der E-Mail: worum es geht, für welche Baustelle, dann jede Neuigkeit als eigene Zeile.</summary>
    public static (string Text, string Html, CustomerMailLayout Layout) Mail(string name, string site, string? address, string? number, string status, IReadOnlyList<CustomerNewsItem> news,
        string url, string accountUrl, bool answers)
    {
        var intro = $"Guten Tag {name},\n\n{(news.Any(n => n.Kind == "shared") ? "Ihre Baustelle ist jetzt in unserem Kundenportal. Dort finden Sie jederzeit den aktuellen Stand." : "zu Ihrer Baustelle gibt es Neues.")}";
        var facts = new (string Label, string? Value)[] { ("Baustelle", site), ("Anschrift", address), ("Auftrag", number), ("Stand", status) };
        // Der Stand steht schon oben. Nachrichten zuerst, sie erwarten am ehesten eine Reaktion.
        var rows = news.Where(n => n.Kind != "shared").OrderBy(n => n.Kind == "message" ? 0 : 1).Select(Row).ToList();
        const string button = "Im Kundenportal ansehen";
        var target = news.All(n => n.Kind == "message") ? $"{url}#nachrichten" : url;
        var answer = answers ? "Haben Sie Fragen? Schreiben Sie uns direkt im Kundenportal." : null;

        var text = new StringBuilder(intro).Append("\n\n").AppendJoin('\n', facts.Where(f => f.Value is not null).Select(f => $"{f.Label}: {f.Value}"));
        foreach (var (label, value, detail) in rows)
        {
            text.Append("\n\n").Append(value is null ? label : value.Contains('\n', StringComparison.Ordinal) ? $"{label}:\n{value}" : $"{label}: {value}").Append(detail is null ? string.Empty : $"\n{detail}");
        }

        text.Append("\n\n").Append(button).Append(":\n").Append(target).Append(answer is null ? string.Empty : $"\n\n{answer}");
        var html = CustomerMailHtml.FromText(intro) + CustomerMailHtml.Facts(facts) + (rows.Count == 0 ? string.Empty : CustomerMailHtml.Rows(rows))
            + CustomerMailHtml.Button(button, target) + (answer is null ? string.Empty : CustomerMailHtml.FromText(answer));
        var layout = new CustomerMailLayout("Kundenportal", Headline(news), string.Join(", ", news.Take(4).Select(n => n.Title)),
            "Sie erhalten diese E-Mail, weil Sie einen Zugang zu unserem Kundenportal haben.", ("Benachrichtigungen abbestellen", accountUrl));
        return (text.ToString(), html, layout);
    }

    /// <summary>„Neuer Termin: Estrich verlegen“ wird zur Zeile „Neuer Termin“ mit dem Wert „Estrich verlegen“.</summary>
    private static (string Label, string? Value, string? Detail) Row(CustomerNewsItem item)
    {
        if (item.Kind == "document")
        {
            return (item.Title, item.Detail, null);
        }

        var split = item.Kind is "appointment" or "status" ? item.Title.IndexOf(": ", StringComparison.Ordinal) : -1;
        return split > 0 ? (item.Title[..split], item.Title[(split + 2)..], item.Detail)
            : item.Kind == "photo" ? ("Fotos", item.Title.Replace("Neues Foto", "1 neues Foto", StringComparison.Ordinal), item.Detail) : (item.Title, null, item.Detail);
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
