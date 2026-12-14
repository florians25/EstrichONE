using System.Globalization;
using System.Text;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Wiederholungsregel aus bzw. für iCalendar (unterstützte Teilmenge von RRULE).</summary>
public sealed record IcsRecurrence(RecurrenceFrequency Frequency, int Interval, IReadOnlyList<DayOfWeek> Weekdays, DateOnly? Until, int? Count);

/// <summary>Termin aus einer iCalendar-Datei, Zeiten in Ortszeit des Betriebs (Europe/Berlin).</summary>
/// <param name="RecurrenceId">Abweichendes Vorkommen einer Serie (Tag des ursprünglichen Vorkommens).</param>
/// <param name="Warning">Hinweis, wenn Teile nicht übernommen werden konnten (z. B. komplexe Wiederholung).</param>
public sealed record IcsEvent(
    string Uid, string Title, string? Description, string? Location, DateTime Start, DateTime End, bool AllDay, IcsRecurrence? Recurrence,
    IReadOnlyList<DateOnly> ExceptionDates, DateOnly? RecurrenceId, bool Cancelled, IReadOnlyList<string> Attendees, string? Warning,
    DateTimeOffset? LastModified);

public sealed record IcsCalendar(string? Name, IReadOnlyList<IcsEvent> Events, IReadOnlyList<string> Warnings);

/// <summary>Termin für die Ausgabe als iCalendar.</summary>
public sealed record IcsOutputEvent(
    string Uid, string Title, string? Description, string? Location, DateTime Start, DateTime End, bool AllDay, IcsRecurrence? Recurrence,
    IReadOnlyList<DateOnly> ExceptionDates, DateTimeOffset LastModified, string? Url = null, IReadOnlyList<int>? ReminderMinutes = null,
    IReadOnlyList<string>? Attendees = null, string? Organizer = null);

/// <summary>
/// iCalendar (RFC 5545) lesen und schreiben: Export aus Google Kalender, Apple Kalender und Outlook, Abonnements.
/// Zeiten werden in die Ortszeit des Betriebs umgerechnet (Wanduhrzeit Europe/Berlin), ganztägige Termine bleiben Tage.
/// </summary>
public static class ICalendarFormat
{
    public static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static readonly string[] Days = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    // ---- Lesen -------------------------------------------------------------------------------------------------------

    private sealed record Property(string Name, Dictionary<string, string> Parameters, string Value);

    /// <summary>Zeilen entfalten (Fortsetzungszeilen beginnen mit Leerzeichen oder Tab) und in Eigenschaften zerlegen.</summary>
    private static List<Property> Properties(string text)
    {
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t') && lines.Count > 0)
            {
                lines[^1] += raw[1..];
            }
            else if (raw.Length > 0)
            {
                lines.Add(raw);
            }
        }

        var result = new List<Property>(lines.Count);
        foreach (var line in lines)
        {
            // Name und Parameter bis zum ersten Doppelpunkt außerhalb von Anführungszeichen.
            var quoted = false;
            var colon = -1;
            for (var i = 0; i < line.Length; i++)
            {
                if (line[i] == '"')
                {
                    quoted = !quoted;
                }
                else if (line[i] == ':' && !quoted)
                {
                    colon = i;
                    break;
                }
            }

            if (colon < 0)
            {
                continue;
            }

            var head = line[..colon].Split(';');
            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in head.Skip(1))
            {
                var eq = part.IndexOf('=', StringComparison.Ordinal);
                if (eq > 0)
                {
                    parameters[part[..eq]] = part[(eq + 1)..].Trim('"');
                }
            }

            result.Add(new Property(head[0].ToUpperInvariant(), parameters, line[(colon + 1)..]));
        }

        return result;
    }

    private static string Unescape(string value)
    {
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                var next = value[++i];
                sb.Append(next is 'n' or 'N' ? '\n' : next);
            }
            else
            {
                sb.Append(value[i]);
            }
        }

        return sb.ToString().Trim();
    }

    private static TimeZoneInfo? Zone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return Berlin;
        }
    }

    /// <summary>Datum oder Zeitpunkt in Ortszeit Berlin; <c>allDay</c> bei <c>VALUE=DATE</c>.</summary>
    private static (DateTime Value, bool AllDay)? Time(Property? property)
    {
        if (property is null)
        {
            return null;
        }

        var value = property.Value.Trim();
        if (value.Length == 8 && DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return (day, true);
        }

        var utc = value.EndsWith('Z');
        if (!DateTime.TryParseExact(value.TrimEnd('Z'), ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        if (utc)
        {
            return (TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(time, DateTimeKind.Utc), Berlin), false);
        }

        var zone = Zone(property.Parameters.GetValueOrDefault("TZID"));
        if (zone is null || zone.Id == Berlin.Id)
        {
            return (time, false);
        }

        var asUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), zone);
        return (TimeZoneInfo.ConvertTimeFromUtc(asUtc, Berlin), false);
    }

    private static TimeSpan? Duration(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return System.Xml.XmlConvert.ToTimeSpan(value.Trim().TrimStart('+'));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>RRULE lesen; nicht unterstützte Teile ergeben einen Hinweis und eine vereinfachte Regel.</summary>
    public static (IcsRecurrence? Rule, string? Warning) ParseRule(string rule, DateTime start)
    {
        var parts = rule.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0].ToUpperInvariant(), p => p[1].ToUpperInvariant());
        var frequency = parts.GetValueOrDefault("FREQ") switch
        {
            "DAILY" => RecurrenceFrequency.Daily,
            "WEEKLY" => RecurrenceFrequency.Weekly,
            "MONTHLY" => RecurrenceFrequency.Monthly,
            "YEARLY" => RecurrenceFrequency.Yearly,
            _ => RecurrenceFrequency.None,
        };
        if (frequency == RecurrenceFrequency.None)
        {
            return (null, "Wiederholung nicht unterstützt (nur täglich, wöchentlich, monatlich, jährlich); nur der erste Termin wird übernommen.");
        }

        var interval = int.TryParse(parts.GetValueOrDefault("INTERVAL"), CultureInfo.InvariantCulture, out var i) ? Math.Clamp(i, 1, 99) : 1;
        int? count = int.TryParse(parts.GetValueOrDefault("COUNT"), CultureInfo.InvariantCulture, out var c) ? Math.Clamp(c, 1, 999) : null;
        DateOnly? until = null;
        if (parts.GetValueOrDefault("UNTIL") is { } u)
        {
            var parsed = Time(new Property("UNTIL", new Dictionary<string, string>(), u));
            until = parsed is { } p ? DateOnly.FromDateTime(p.Value) : null;
        }

        var warnings = new List<string>();
        var weekdays = new List<DayOfWeek>();
        if (parts.GetValueOrDefault("BYDAY") is { } byDay)
        {
            foreach (var token in byDay.Split(','))
            {
                var code = token.Length >= 2 ? token[^2..] : token;
                var index = Array.IndexOf(Days, code);
                var ordinal = token.Length > 2;
                if (index < 0)
                {
                    continue;
                }

                if (frequency == RecurrenceFrequency.Weekly && !ordinal)
                {
                    weekdays.Add((DayOfWeek)index);
                }
                else if (frequency == RecurrenceFrequency.Daily && !ordinal)
                {
                    // Täglich an bestimmten Wochentagen (z. B. Arbeitstage) = wöchentlich an diesen Tagen.
                    weekdays.Add((DayOfWeek)index);
                }
                else
                {
                    warnings.Add("Wiederholung an einem bestimmten Wochentag im Monat wird als monatlich am selben Tag übernommen.");
                    break;
                }
            }
        }

        if (frequency == RecurrenceFrequency.Daily && weekdays.Count > 0)
        {
            frequency = RecurrenceFrequency.Weekly;
        }

        foreach (var key in new[] { "BYSETPOS", "BYWEEKNO", "BYYEARDAY", "BYHOUR", "BYMINUTE" })
        {
            if (parts.ContainsKey(key))
            {
                warnings.Add($"Regelteil {key} wird nicht unterstützt und vereinfacht übernommen.");
            }
        }

        if (parts.GetValueOrDefault("BYMONTHDAY") is { } monthDay && monthDay != start.Day.ToString(CultureInfo.InvariantCulture))
        {
            warnings.Add("Wiederholung an mehreren Tagen im Monat wird vereinfacht übernommen.");
        }

        return (new IcsRecurrence(frequency, interval, weekdays.Distinct().ToList(), until, count), warnings.Count == 0 ? null : string.Join(" ", warnings.Distinct()));
    }

    /// <summary>Liest alle VEVENT einer Datei. Fehlerhafte Einträge werden übersprungen und als Hinweis gemeldet.</summary>
    public static IcsCalendar Parse(string text)
    {
        var properties = Properties(text);
        var events = new List<IcsEvent>();
        var warnings = new List<string>();
        string? name = null;
        List<Property>? current = null;
        var depth = 0;
        foreach (var property in properties)
        {
            if (property.Name == "BEGIN" && property.Value.Trim().Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                current = [];
                depth = 0;
                continue;
            }

            if (current is not null && property.Name == "BEGIN")
            {
                depth++; // VALARM o. ä. innerhalb des Termins überspringen
                continue;
            }

            if (current is not null && property.Name == "END" && depth > 0)
            {
                depth--;
                continue;
            }

            if (current is not null && property.Name == "END" && property.Value.Trim().Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    if (ToEvent(current, out var warning) is { } item)
                    {
                        events.Add(item);
                    }
                    else if (warning is not null)
                    {
                        warnings.Add(warning);
                    }
                }
                catch (Exception exception) when (exception is FormatException or ArgumentException or OverflowException)
                {
                    warnings.Add("Ein Termin konnte nicht gelesen werden und wird übersprungen.");
                }

                current = null;
                continue;
            }

            if (current is not null && depth == 0)
            {
                current.Add(property);
            }
            else if (current is null && property.Name == "X-WR-CALNAME")
            {
                name = Unescape(property.Value);
            }
        }

        if (events.Count == 0 && !text.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add("Die Datei ist keine iCalendar-Datei (.ics).");
        }

        return new IcsCalendar(name, events, warnings);
    }

    private static IcsEvent? ToEvent(List<Property> props, out string? warning)
    {
        warning = null;
        Property? First(string name) => props.FirstOrDefault(p => p.Name == name);
        var uid = First("UID")?.Value.Trim();
        var summary = First("SUMMARY") is { } s ? Unescape(s.Value) : null;
        var start = Time(First("DTSTART"));
        if (start is null)
        {
            warning = $"Termin „{summary ?? uid ?? "ohne Titel"}“ ohne gültigen Beginn wird übersprungen.";
            return null;
        }

        var (begin, allDay) = start.Value;
        DateTime end;
        if (Time(First("DTEND")) is { } e)
        {
            end = e.Value;
        }
        else if (Duration(First("DURATION")?.Value) is { } duration)
        {
            end = begin + duration;
        }
        else
        {
            end = allDay ? begin.AddDays(1) : begin;
        }

        if (allDay)
        {
            end = end.Date <= begin.Date ? begin.Date.AddDays(1) : end.Date;
        }
        else if (end <= begin)
        {
            end = begin.AddMinutes(end == begin ? 30 : 60);
        }

        string? ruleWarning = null;
        IcsRecurrence? rule = null;
        if (First("RRULE") is { } rrule)
        {
            (rule, ruleWarning) = ParseRule(rrule.Value, begin);
        }

        var exceptions = props.Where(p => p.Name == "EXDATE")
            .SelectMany(p => p.Value.Split(',').Select(v => Time(new Property("EXDATE", p.Parameters, v))))
            .OfType<(DateTime Value, bool AllDay)>().Select(t => DateOnly.FromDateTime(t.Value)).Distinct().ToList();
        if (props.Any(p => p.Name == "RDATE"))
        {
            ruleWarning = string.Join(" ", new[] { ruleWarning, "Zusätzliche Einzeltermine (RDATE) werden nicht übernommen." }.Where(x => x is not null));
        }

        DateOnly? recurrenceId = Time(First("RECURRENCE-ID")) is { } r ? DateOnly.FromDateTime(r.Value) : null;
        var attendees = props.Where(p => p.Name == "ATTENDEE")
            .Select(p => p.Value.Trim())
            .Select(v => v.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? v[7..] : v)
            .Where(v => v.Contains('@', StringComparison.Ordinal)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        DateTimeOffset? modified = Time(First("LAST-MODIFIED")) is { } m
            ? new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(m.Value, DateTimeKind.Unspecified), Berlin))
            : null;
        var title = string.IsNullOrWhiteSpace(summary) ? "(Ohne Titel)" : summary!;
        return new IcsEvent(
            string.IsNullOrWhiteSpace(uid) ? $"{begin:yyyyMMddHHmm}-{title.GetHashCode(StringComparison.Ordinal):x}" : uid!,
            title.Length > 200 ? title[..200] : title,
            First("DESCRIPTION") is { } d ? Truncate(Unescape(d.Value), 4000) : null,
            First("LOCATION") is { } l ? Truncate(Unescape(l.Value), 300) : null,
            begin, end, allDay, rule, exceptions, recurrenceId,
            string.Equals(First("STATUS")?.Value.Trim(), "CANCELLED", StringComparison.OrdinalIgnoreCase),
            attendees, ruleWarning, modified);
    }

    private static string? Truncate(string value, int max) => value.Length == 0 ? null : value.Length > max ? value[..max] : value;

    // ---- Schreiben ---------------------------------------------------------------------------------------------------

    public static string Escape(string? value) => (value ?? string.Empty).Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal)
        .Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>Zeilen nach 75 Oktetten falten (RFC 5545, Abschnitt 3.1), ohne UTF-8-Zeichen zu teilen.</summary>
    private static void Line(StringBuilder ics, string line)
    {
        var bytes = 0;
        var first = true;
        var start = 0;
        for (var i = 0; i < line.Length; i++)
        {
            var size = Encoding.UTF8.GetByteCount(line.AsSpan(i, char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1));
            if (bytes + size > (first ? 75 : 74))
            {
                ics.Append(line, start, i - start).Append("\r\n ");
                start = i;
                bytes = 0;
                first = false;
            }

            bytes += size;
            if (char.IsHighSurrogate(line[i]))
            {
                i++;
            }
        }

        ics.Append(line, start, line.Length - start).Append("\r\n");
    }

    public static string RuleText(IcsRecurrence rule, bool allDay, DateTime start)
    {
        var parts = new List<string>
        {
            $"FREQ={rule.Frequency.ToString().ToUpperInvariant()}",
        };
        if (rule.Interval > 1)
        {
            parts.Add($"INTERVAL={rule.Interval.ToString(CultureInfo.InvariantCulture)}");
        }

        if (rule.Frequency == RecurrenceFrequency.Weekly && rule.Weekdays.Count > 0)
        {
            parts.Add($"BYDAY={string.Join(',', rule.Weekdays.OrderBy(d => ((int)d + 6) % 7).Select(d => Days[(int)d]))}");
        }

        if (rule.Count is { } count)
        {
            parts.Add($"COUNT={count.ToString(CultureInfo.InvariantCulture)}");
        }
        else if (rule.Until is { } until)
        {
            // Bei Zeitzone im Beginn muss UNTIL in UTC stehen; letzter Tag einschließlich (Ende des Tages).
            parts.Add(allDay
                ? $"UNTIL={until:yyyyMMdd}"
                : $"UNTIL={TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(until.ToDateTime(new TimeOnly(23, 59, 59)), DateTimeKind.Unspecified), Berlin):yyyyMMdd'T'HHmmss'Z'}");
        }

        return string.Join(';', parts);
    }

    private const string Timezone = "BEGIN:VTIMEZONE\r\nTZID:Europe/Berlin\r\nBEGIN:DAYLIGHT\r\nTZOFFSETFROM:+0100\r\nTZOFFSETTO:+0200\r\nTZNAME:CEST\r\n"
        + "DTSTART:19700329T020000\r\nRRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU\r\nEND:DAYLIGHT\r\nBEGIN:STANDARD\r\nTZOFFSETFROM:+0200\r\n"
        + "TZOFFSETTO:+0100\r\nTZNAME:CET\r\nDTSTART:19701025T030000\r\nRRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n";

    /// <param name="method"><c>PUBLISH</c> (Abonnement, Export) oder <c>REQUEST</c> (Einladung per E-Mail).</param>
    public static string Write(string calendarName, IEnumerable<IcsOutputEvent> events, DateTimeOffset now, string method = "PUBLISH",
        string? description = null)
    {
        var ics = new StringBuilder();
        ics.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//EstrichONE//Kalender//DE\r\nCALSCALE:GREGORIAN\r\n");
        ics.Append("METHOD:").Append(method).Append("\r\n");
        Line(ics, $"X-WR-CALNAME:{Escape(calendarName)}");
        ics.Append("X-WR-TIMEZONE:Europe/Berlin\r\n");
        if (description is not null)
        {
            Line(ics, $"X-WR-CALDESC:{Escape(description)}");
        }

        // Abonnements: Google und Apple fragen in diesem Abstand neu ab (Google entscheidet selbst, meist mehrere Stunden).
        ics.Append("REFRESH-INTERVAL;VALUE=DURATION:PT1H\r\nX-PUBLISHED-TTL:PT1H\r\n");
        ics.Append(Timezone);
        var stamp = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        foreach (var e in events)
        {
            ics.Append("BEGIN:VEVENT\r\n");
            Line(ics, $"UID:{e.Uid}");
            ics.Append("DTSTAMP:").Append(stamp).Append("\r\n");
            ics.Append("LAST-MODIFIED:").Append(e.LastModified.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)).Append("\r\n");
            if (e.AllDay)
            {
                ics.Append("DTSTART;VALUE=DATE:").Append(e.Start.ToString("yyyyMMdd", CultureInfo.InvariantCulture)).Append("\r\n");
                ics.Append("DTEND;VALUE=DATE:").Append(e.End.ToString("yyyyMMdd", CultureInfo.InvariantCulture)).Append("\r\n");
            }
            else
            {
                ics.Append("DTSTART;TZID=Europe/Berlin:").Append(e.Start.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture)).Append("\r\n");
                ics.Append("DTEND;TZID=Europe/Berlin:").Append(e.End.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture)).Append("\r\n");
            }

            if (e.Recurrence is { } rule && rule.Frequency != RecurrenceFrequency.None)
            {
                ics.Append("RRULE:").Append(RuleText(rule, e.AllDay, e.Start)).Append("\r\n");
                foreach (var day in e.ExceptionDates.Order())
                {
                    ics.Append(e.AllDay ? "EXDATE;VALUE=DATE:" : "EXDATE;TZID=Europe/Berlin:")
                        .Append(e.AllDay ? day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                            : day.ToDateTime(TimeOnly.FromDateTime(e.Start)).ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture))
                        .Append("\r\n");
                }
            }

            Line(ics, $"SUMMARY:{Escape(e.Title)}");
            if (!string.IsNullOrWhiteSpace(e.Location))
            {
                Line(ics, $"LOCATION:{Escape(e.Location)}");
            }

            if (!string.IsNullOrWhiteSpace(e.Description))
            {
                Line(ics, $"DESCRIPTION:{Escape(e.Description)}");
            }

            if (e.Url is not null)
            {
                Line(ics, $"URL:{e.Url}");
            }

            if (e.Organizer is not null)
            {
                Line(ics, $"ORGANIZER:mailto:{e.Organizer}");
            }

            foreach (var attendee in e.Attendees ?? [])
            {
                Line(ics, $"ATTENDEE;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=FALSE:mailto:{attendee}");
            }

            foreach (var minutes in e.ReminderMinutes ?? [])
            {
                ics.Append("BEGIN:VALARM\r\nACTION:DISPLAY\r\n");
                Line(ics, $"DESCRIPTION:{Escape(e.Title)}");
                ics.Append("TRIGGER:-PT").Append(minutes.ToString(CultureInfo.InvariantCulture)).Append("M\r\nEND:VALARM\r\n");
            }

            ics.Append("END:VEVENT\r\n");
        }

        ics.Append("END:VCALENDAR\r\n");
        return ics.ToString();
    }
}
