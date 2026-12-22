using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Sockets;
using System.Text;
using EstrichOne.Api.Modules.Access.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Planning;

/// <param name="Url">Adresse einer .ics-Datei (https, http oder webcal), z. B. die geheime iCal-Adresse eines anderen Kalenders.</param>
public sealed record CalendarImportFetchRequest([property: Required, MaxLength(2000)] string Url);

/// <param name="Content">Inhalt der Datei; geht danach unverändert an Vorschau und Import.</param>
public sealed record CalendarImportFetchResponse(string Content, string? Name, int Events);

/// <summary>
/// Einmaliger Abruf einer .ics-Adresse für den Import. Es entsteht kein Abonnement: Die Adresse wird nicht gespeichert und
/// später nicht erneut abgerufen. Schutz vor dem Abtasten interner Dienste: nur öffentliche IP-Adressen (geprüft beim
/// Verbindungsaufbau, also auch nach Weiterleitungen und DNS-Änderungen), höchstens 10 MB, 20 Sekunden.
/// </summary>
internal static class CalendarUrlImport
{
    public const string HttpClientName = "calendar-import";

    public static void Map(RouteGroupBuilder calendar) =>
        calendar.MapPost("/import/fetch", FetchAsync).WithName("FetchCalendarImport")
            .WithSummary("iCalendar-Adresse einmalig abrufen (kein Abonnement); der Inhalt geht danach an Vorschau und Import")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.CalendarRead)
            .RequireRateLimiting(PlanningModule.ImportFetchRateLimitPolicy);

    /// <summary>Normalisiert die Adresse (webcal wird https) oder liefert <c>null</c>.</summary>
    public static Uri? Normalize(string value)
    {
        var text = value.Trim();
        if (text.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase))
        {
            text = "https://" + text[10..];
        }
        else if (text.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
        {
            text = "https://" + text[9..];
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && string.IsNullOrEmpty(uri.UserInfo) ? uri : null;
    }

    /// <summary>Öffentlich erreichbare Adresse (kein Loopback, kein privates, Link-Local-, CGNAT- oder Multicast-Netz).</summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.Broadcast))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19)) || b[0] >= 224);
        }

        var v6 = address.GetAddressBytes();

        // Übergangsadressen mit eingebetteter IPv4-Adresse (NAT64 64:ff9b::/96, 6to4 2002::/16): die IPv4-Adresse entscheidet.
        if (v6.AsSpan(0, 12).SequenceEqual((ReadOnlySpan<byte>)[0, 0x64, 0xFF, 0x9B, 0, 0, 0, 0, 0, 0, 0, 0]))
        {
            return IsPublic(new IPAddress(v6.AsSpan(12, 4)));
        }

        if (v6[0] == 0x20 && v6[1] == 0x02)
        {
            return IsPublic(new IPAddress(v6.AsSpan(2, 4)));
        }

        return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || (v6[0] & 0xFE) == 0xFC);
    }

    /// <summary>HTTP-Handler, der nur Verbindungen zu öffentlichen Adressen aufbaut (ohne Proxy, damit die Prüfung greift).</summary>
    public static SocketsHttpHandler Handler(CalendarOptions options) => new()
    {
        UseProxy = false,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = IPAddress.TryParse(context.DnsEndPoint.Host.Trim('[', ']'), out var literal)
                ? [literal]
                : await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            var allowed = addresses.Where(a => options.ImportAllowPrivateNetworks || IsPublic(a)).ToList();
            if (allowed.Count == 0)
            {
                throw new BlockedAddressException();
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(allowed.ToArray(), context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    /// <summary>Verbindung zu einer nicht öffentlichen Adresse verweigert.</summary>
    private sealed class BlockedAddressException() : IOException("Adresse im internen Netz");

    private static bool Blocked(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is BlockedAddressException)
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<Results<Ok<CalendarImportFetchResponse>, ProblemHttpResult>> FetchAsync(
        CalendarImportFetchRequest request, IHttpClientFactory factory, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        if (Normalize(request.Url) is not { } uri)
        {
            return CalendarEndpoints.Validation("Bitte eine Adresse mit https://, http:// oder webcal:// eingeben.");
        }

        string content;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var client = factory.CreateClient(HttpClientName);
            using var message = new HttpRequestMessage(HttpMethod.Get, uri);
            message.Headers.Accept.ParseAdd("text/calendar");
            message.Headers.Accept.ParseAdd("*/*;q=0.5");
            message.Headers.UserAgent.ParseAdd("EstrichONE-Kalenderimport/1.0");
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return CalendarEndpoints.Validation(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
                    ? "Unter der Adresse ist kein Kalender (mehr) zu finden."
                    : $"Der Kalender konnte nicht abgerufen werden (Antwort {(int)response.StatusCode}).");
            }

            if (response.Content.Headers.ContentLength > CalendarImportEndpoints.MaxContentLength)
            {
                return CalendarEndpoints.Validation("Der Kalender ist größer als 10 MB.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > CalendarImportEndpoints.MaxContentLength)
                {
                    return CalendarEndpoints.Validation("Der Kalender ist größer als 10 MB.");
                }
            }

            content = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length).TrimStart('﻿');
        }
        catch (Exception exception) when (Blocked(exception))
        {
            return CalendarEndpoints.Validation("Adressen im internen Netz können nicht abgerufen werden. Bitte die .ics-Datei herunterladen und hochladen.");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException
            && !cancellationToken.IsCancellationRequested)
        {
            var logger = loggers.CreateLogger(typeof(CalendarUrlImport));
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Kalenderimport von {Host} fehlgeschlagen: {Message}", uri.Host, exception.Message);
            }
            return CalendarEndpoints.Validation("Der Kalender konnte nicht abgerufen werden. Bitte die Adresse prüfen oder die .ics-Datei hochladen.");
        }

        var file = ICalendarFormat.Parse(content);
        if (file.Events.Count == 0)
        {
            return CalendarEndpoints.Validation(file.Warnings.Count > 0 ? file.Warnings[0] : "Der Kalender enthält keine Termine.");
        }

        return TypedResults.Ok(new CalendarImportFetchResponse(content, file.Name, file.Events.Count));
    }
}
