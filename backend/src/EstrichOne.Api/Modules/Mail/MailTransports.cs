using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using MimeKit;

namespace EstrichOne.Api.Modules.Mail;

/// <summary>Anhang zum Versand; mit <paramref name="ContentId"/> eingebettet (z. B. Logo der Signatur, <c>cid:</c>).</summary>
public sealed record OutgoingAttachment(string FileName, string ContentType, byte[] Content, string? ContentId);

/// <summary>
/// Mail, wie sie an SMTP bzw. Microsoft Graph geht. Adresslisten im Format von <see cref="InternetAddressList"/>.
/// <paramref name="FromName"/>: Anzeigename im Absender (Firma). <paramref name="SendAsAddress"/>: tatsächlich von dieser Adresse senden
/// (Microsoft 365: aus diesem Postfach, SMTP: als From); leer = Postfach bzw. Absenderadresse des Kontos.
/// </summary>
public sealed record OutgoingMail(
    string To, string? Cc, string? Bcc, string Subject, string Text, string? Html, string? ReplyTo, IReadOnlyList<OutgoingAttachment> Attachments,
    string? FromName = null, string? SendAsAddress = null)
{
    public static InternetAddressList Parse(string? list) =>
        string.IsNullOrWhiteSpace(list) ? [] : InternetAddressList.Parse(list);

    public MimeMessage ToMime(string accountAddress)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(MailDispatcher.Clean(FromName), SendAsAddress ?? accountAddress));
        message.To.AddRange(Parse(To));
        message.Cc.AddRange(Parse(Cc));
        message.Bcc.AddRange(Parse(Bcc));
        if (!string.IsNullOrWhiteSpace(ReplyTo))
        {
            message.ReplyTo.Add(MailboxAddress.Parse(ReplyTo));
        }

        // Betreff aus Vorlagen mit Benutzereingaben: keine Zeilenumbrüche (keine Kopfzeilen-Injektion).
        message.Subject = Subject.ReplaceLineEndings(" ");
        var builder = new BodyBuilder { TextBody = Text, HtmlBody = Html };
        foreach (var attachment in Attachments)
        {
            if (attachment.ContentId is { } cid && Html is not null)
            {
                var inline = builder.LinkedResources.Add(attachment.FileName, attachment.Content, ContentType.Parse(attachment.ContentType));
                inline.ContentId = cid;
            }
            else if (attachment.ContentId is null)
            {
                builder.Attachments.Add(attachment.FileName, attachment.Content, ContentType.Parse(attachment.ContentType));
            }
        }

        message.Body = builder.ToMessageBody();
        return message;
    }
}

/// <summary>Fehler beim Versand mit verständlicher Ursache; <see cref="Permanent"/> = Wiederholen ist zwecklos.</summary>
public sealed class MailSendException(string message, bool permanent, bool sendAsProblem = false) : Exception(message)
{
    public bool Permanent { get; } = permanent;

    /// <summary>Postfach verweigert oder nicht gefunden: bei „Senden als“ fehlt die Berechtigung für die gewählte Adresse.</summary>
    public bool SendAsProblem { get; } = sendAsProblem;
}

/// <summary>Adressen von Microsoft 365 (<c>EstrichOne:Mail:Graph</c>; Tests zeigen auf einen nachgebildeten Server).</summary>
public sealed class MailGraphOptions
{
    public const string SectionName = "EstrichOne:Mail:Graph";

    public string GraphBaseUrl { get; set; } = "https://graph.microsoft.com";
    public string LoginBaseUrl { get; set; } = "https://login.microsoftonline.com";

    /// <summary>Bis zu dieser Größe (alle Anhänge, Base64) genügt ein Aufruf von sendMail; darüber Entwurf mit Upload-Sitzungen.</summary>
    public int DirectLimitBytes { get; set; } = 3 * 1024 * 1024;

    /// <summary>Größe der Teile beim Hochladen großer Anhänge (Vielfaches von 320 KiB).</summary>
    public int UploadChunkBytes { get; set; } = 10 * 320 * 1024;
}

/// <summary>Ergebnis von „Verbindung testen“ (Microsoft 365).</summary>
public sealed record GraphConnectionResult(bool Ok, string? Error, bool TokenOk, bool MailSendGranted, IReadOnlyList<string> Roles);

/// <summary>
/// Versand über Microsoft Graph aus einem (Sammel-)Postfach mit Anwendungsberechtigung Mail.Send (Client Credentials).
/// Kleine Mails mit <c>POST /users/{postfach}/sendMail</c>; große Anhänge über einen Entwurf mit Upload-Sitzungen und
/// <c>POST /messages/{id}/send</c>. Beide Wege legen die Mail in „Gesendete Elemente“ ab (abschaltbar beim direkten Weg).
/// Eigene, schlanke Umsetzung (Modulgrenzen): Token je App-Registrierung zwischengespeichert, Wiederholung bei 429/503/504.
/// </summary>
public sealed class GraphMailSender(IHttpClientFactory http, IDataProtectionProvider protection, IOptions<MailGraphOptions> options, TimeProvider clock)
{
    public const string HttpClientName = "mail-graph";
    public const string ProtectorPurpose = "EstrichOne.Mail.Graph.v1";
    private const string Scope = "https://graph.microsoft.com/.default";

    private readonly ConcurrentDictionary<string, (string Token, DateTimeOffset Expires)> _tokens = new();

    private MailGraphOptions Options => options.Value;

    public string Protect(string value) => protection.CreateProtector(ProtectorPurpose).Protect(value);

    private string Unprotect(string value)
    {
        try
        {
            return protection.CreateProtector(ProtectorPurpose).Unprotect(value);
        }
        catch (CryptographicException)
        {
            throw new MailSendException("Gespeicherter Clientschlüssel bzw. gespeichertes Zertifikat nicht lesbar. Bitte neu eingeben.", true);
        }
    }

    public void Forget() => _tokens.Clear();

    public async Task SendAsync(MailAccount account, OutgoingMail mail, CancellationToken cancellationToken)
    {
        var token = await TokenAsync(account, cancellationToken);
        var sendAs = mail.SendAsAddress is { } other && !string.Equals(other, account.GraphMailbox, StringComparison.OrdinalIgnoreCase) ? other : null;
        try
        {
            await SendCoreAsync(account, mail, token, sendAs ?? account.GraphMailbox!, cancellationToken);
        }
        catch (MailSendException exception) when (sendAs is not null && exception.SendAsProblem)
        {
            throw new MailSendException($"Senden als {sendAs} ist bei Microsoft 365 nicht berechtigt. Die App-Registrierung braucht Zugriff auf dieses "
                + "Postfach (Mail.Send und Zugriffsrichtlinie bzw. RBAC für Anwendungen). Alternativ die Adresse unter System, E-Mail nur als Antwortadresse verwenden.",
                true);
        }
    }

    private async Task SendCoreAsync(MailAccount account, OutgoingMail mail, string token, string sender, CancellationToken cancellationToken)
    {
        var mailbox = Uri.EscapeDataString(sender);
        var total = mail.Attachments.Sum(a => (long)a.Content.Length) * 4 / 3;
        if (total <= Options.DirectLimitBytes)
        {
            var message = Message(mail, mail.Attachments, sender);
            var body = new JsonObject { ["message"] = message, ["saveToSentItems"] = account.GraphSaveToSentItems };
            await CallAsync(HttpMethod.Post, token, $"users/{mailbox}/sendMail", body, cancellationToken);
            return;
        }

        // Große Anhänge: Entwurf anlegen, Anhänge einzeln bzw. in Teilen hochladen, dann senden.
        var draft = await CallAsync(HttpMethod.Post, token, $"users/{mailbox}/messages", Message(mail, [], sender), cancellationToken);
        var id = Str(draft?["id"]) ?? throw new MailSendException("Microsoft 365 hat keinen Entwurf angelegt.", false);
        var messagePath = $"users/{mailbox}/messages/{Uri.EscapeDataString(id)}";
        foreach (var attachment in mail.Attachments)
        {
            if (attachment.Content.Length < Options.DirectLimitBytes)
            {
                await CallAsync(HttpMethod.Post, token, $"{messagePath}/attachments", Attachment(attachment), cancellationToken);
                continue;
            }

            var session = await CallAsync(HttpMethod.Post, token, $"{messagePath}/attachments/createUploadSession", new JsonObject
            {
                ["AttachmentItem"] = new JsonObject
                {
                    ["attachmentType"] = "file", ["name"] = attachment.FileName, ["size"] = attachment.Content.Length,
                    ["contentType"] = attachment.ContentType,
                },
            }, cancellationToken);
            var uploadUrl = Str(session?["uploadUrl"]) ?? throw new MailSendException("Microsoft 365 hat keine Upload-Adresse geliefert.", false);
            await UploadAsync(uploadUrl, attachment.Content, cancellationToken);
        }

        await CallAsync(HttpMethod.Post, token, $"{messagePath}/send", null, cancellationToken);
    }

    /// <summary>Anmeldung, Berechtigung Mail.Send im Token. Sendet nichts.</summary>
    public async Task<GraphConnectionResult> TestAsync(MailAccount account, CancellationToken cancellationToken)
    {
        _tokens.Clear();
        string token;
        try
        {
            token = await TokenAsync(account, cancellationToken);
        }
        catch (MailSendException exception)
        {
            return new GraphConnectionResult(false, exception.Message, false, false, []);
        }

        var roles = AppRoles(token);
        var granted = roles.Contains("Mail.Send", StringComparer.OrdinalIgnoreCase);
        return new GraphConnectionResult(granted,
            granted ? null : "Anmeldung erfolgreich, aber der App-Registrierung fehlt die Anwendungsberechtigung „Mail.Send“ (mit Administratorzustimmung).",
            true, granted, roles);
    }

    private static JsonObject Message(OutgoingMail mail, IReadOnlyList<OutgoingAttachment> attachments, string sender)
    {
        var name = MailDispatcher.Clean(mail.FromName);
        var message = new JsonObject
        {
            // Anzeigename der Firma; Exchange Online kann ihn durch den Anzeigenamen des Postfachs ersetzen (siehe Handbuch).
            ["from"] = new JsonObject
            {
                ["emailAddress"] = name.Length == 0 ? new JsonObject { ["address"] = sender } : new JsonObject { ["address"] = sender, ["name"] = name },
            },
            ["subject"] = mail.Subject.ReplaceLineEndings(" "),
            ["body"] = mail.Html is { } html
                ? new JsonObject { ["contentType"] = "HTML", ["content"] = html }
                : new JsonObject { ["contentType"] = "Text", ["content"] = mail.Text },
            ["toRecipients"] = Recipients(mail.To),
        };
        if (!string.IsNullOrWhiteSpace(mail.Cc))
        {
            message["ccRecipients"] = Recipients(mail.Cc);
        }

        if (!string.IsNullOrWhiteSpace(mail.Bcc))
        {
            message["bccRecipients"] = Recipients(mail.Bcc);
        }

        if (!string.IsNullOrWhiteSpace(mail.ReplyTo))
        {
            message["replyTo"] = Recipients(mail.ReplyTo);
        }

        var list = attachments.Where(a => a.ContentId is null || mail.Html is not null).Select(a => (JsonNode)Attachment(a)).ToArray();
        if (list.Length > 0)
        {
            message["attachments"] = new JsonArray(list);
        }

        return message;
    }

    private static JsonObject Attachment(OutgoingAttachment attachment)
    {
        var node = new JsonObject
        {
            ["@odata.type"] = "#microsoft.graph.fileAttachment", ["name"] = attachment.FileName, ["contentType"] = attachment.ContentType,
            ["contentBytes"] = Convert.ToBase64String(attachment.Content),
        };
        if (attachment.ContentId is { } cid)
        {
            node["isInline"] = true;
            node["contentId"] = cid;
        }

        return node;
    }

    private static JsonArray Recipients(string list) => new(OutgoingMail.Parse(list).Mailboxes.Select(m => (JsonNode)new JsonObject
    {
        ["emailAddress"] = string.IsNullOrEmpty(m.Name)
            ? new JsonObject { ["address"] = m.Address }
            : new JsonObject { ["address"] = m.Address, ["name"] = m.Name },
    }).ToArray());

    // ---------- Anmeldung ----------

    private async Task<string> TokenAsync(MailAccount account, CancellationToken cancellationToken)
    {
        if (account.GraphTenantId is not { } tenant || account.GraphClientId is not { } client || account.GraphMailbox is null)
        {
            throw new MailSendException("Microsoft 365 ist nicht vollständig eingerichtet (Mandanten-ID, Anwendungs-ID und Postfach).", true);
        }

        var secret = account.GraphAuth == MailGraphAuth.Secret && account.ProtectedGraphSecret is { } s ? Unprotect(s) : null;
        var certificate = account.GraphAuth == MailGraphAuth.Certificate && account.ProtectedGraphCertificate is { } c ? Unprotect(c) : null;
        if (secret is null && certificate is null)
        {
            throw new MailSendException(account.GraphAuth == MailGraphAuth.Secret
                ? "Für Microsoft 365 ist kein Clientschlüssel gespeichert."
                : "Für Microsoft 365 ist kein Zertifikat gespeichert.", true);
        }

        var key = $"{tenant}|{client}|{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret ?? certificate!)))}";
        if (_tokens.TryGetValue(key, out var cached) && cached.Expires > clock.GetUtcNow())
        {
            return cached.Token;
        }

        var form = new Dictionary<string, string> { ["client_id"] = client, ["scope"] = Scope, ["grant_type"] = "client_credentials" };
        if (certificate is not null)
        {
            form["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";
            form["client_assertion"] = ClientAssertion(tenant, client, certificate);
        }
        else
        {
            form["client_secret"] = secret!;
        }

        var url = $"{Options.LoginBaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(tenant)}/oauth2/v2.0/token";
        using var response = await SendWithRetryAsync(() => new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) },
            cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        JsonNode? json = null;
        try
        {
            json = JsonNode.Parse(text);
        }
        catch (System.Text.Json.JsonException)
        {
            // Fehlerseite statt JSON: unten verständlich melden.
        }

        if (!response.IsSuccessStatusCode || Str(json?["access_token"]) is not { } token)
        {
            throw new MailSendException(DescribeLogin(Str(json?["error"]), Str(json?["error_description"]), (int)response.StatusCode), true);
        }

        var seconds = json?["expires_in"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 3600;
        _tokens[key] = (token, clock.GetUtcNow().AddSeconds(Math.Max(60, seconds - 300)));
        return token;
    }

    internal static string DescribeLogin(string? error, string? description, int status)
    {
        var d = description ?? string.Empty;
        if (d.Contains("AADSTS90002", StringComparison.Ordinal) || d.Contains("AADSTS900023", StringComparison.Ordinal))
        {
            return "Mandant (Tenant-ID) bei Microsoft nicht gefunden. Bitte die Verzeichnis-ID aus Entra ID prüfen.";
        }

        if (d.Contains("AADSTS700016", StringComparison.Ordinal))
        {
            return "Anwendung (Client-ID) im Mandanten nicht gefunden. Bitte die Anwendungs-ID der App-Registrierung prüfen.";
        }

        if (d.Contains("AADSTS7000215", StringComparison.Ordinal) || d.Contains("AADSTS7000222", StringComparison.Ordinal))
        {
            return "Clientschlüssel ungültig oder abgelaufen. Bitte in Entra ID einen neuen geheimen Clientschlüssel erstellen und den Wert (nicht die ID) eintragen.";
        }

        if (d.Contains("AADSTS700027", StringComparison.Ordinal) || d.Contains("AADSTS700024", StringComparison.Ordinal))
        {
            return "Zertifikat wird nicht akzeptiert. Bitte prüfen, ob es in der App-Registrierung hochgeladen und noch gültig ist.";
        }

        return error is null
            ? $"Anmeldung bei Microsoft fehlgeschlagen (HTTP {status})."
            : $"Anmeldung bei Microsoft fehlgeschlagen ({error}).";
    }

    private string ClientAssertion(string tenant, string client, string pem)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = X509Certificate2.CreateFromPem(pem, pem);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            throw new MailSendException("Zertifikat nicht lesbar. Bitte Zertifikat und privaten Schlüssel im PEM-Format einfügen.", true);
        }

        using (certificate)
        {
            using var rsa = certificate.GetRSAPrivateKey() ?? throw new MailSendException("Das Zertifikat enthält keinen RSA-Schlüssel.", true);
            var now = clock.GetUtcNow().ToUnixTimeSeconds();
            var header = new JsonObject
            {
                ["alg"] = "RS256", ["typ"] = "JWT", ["x5t"] = Base64Url(certificate.GetCertHash()),
                ["x5t#S256"] = Base64Url(certificate.GetCertHash(HashAlgorithmName.SHA256)),
            };
            var payload = new JsonObject
            {
                ["aud"] = $"{Options.LoginBaseUrl.TrimEnd('/')}/{tenant}/oauth2/v2.0/token", ["iss"] = client, ["sub"] = client,
                ["jti"] = Guid.NewGuid().ToString(), ["nbf"] = now - 60, ["iat"] = now, ["exp"] = now + 600,
            };
            var unsigned = $"{Base64Url(Encoding.UTF8.GetBytes(header.ToJsonString()))}.{Base64Url(Encoding.UTF8.GetBytes(payload.ToJsonString()))}";
            var signature = rsa.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return $"{unsigned}.{Base64Url(signature)}";
        }
    }

    /// <summary>Anwendungsberechtigungen aus dem Zugriffstoken (Anspruch <c>roles</c>).</summary>
    internal static IReadOnlyList<string> AppRoles(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return [];
        }

        try
        {
            var padded = parts[1].Replace('-', '+').Replace('_', '/');
            padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
            var claims = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(padded)));
            return claims?["roles"] is JsonArray roles ? roles.Select(Str).OfType<string>().ToList() : [];
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or FormatException or InvalidOperationException)
        {
            return [];
        }
    }

    // ---------- Graph ----------

    private async Task<JsonNode?> CallAsync(HttpMethod method, string token, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        var url = $"{Options.GraphBaseUrl.TrimEnd('/')}/v1.0/{path}";
        using var response = await SendWithRetryAsync(() =>
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = body is null ? new StringContent(string.Empty) : new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            return request;
        }, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            try
            {
                return text.Length == 0 ? null : JsonNode.Parse(text);
            }
            catch (System.Text.Json.JsonException)
            {
                return null;
            }
        }

        string? code = null;
        string? message = null;
        try
        {
            var error = JsonNode.Parse(text)?["error"];
            code = Str(error?["code"]);
            message = Str(error?["message"]);
        }
        catch (System.Text.Json.JsonException)
        {
            // Keine Graph-Fehlermeldung (Proxy-Seite).
        }

        throw Describe((int)response.StatusCode, code, message);
    }

    internal static MailSendException Describe(int status, string? code, string? message) => status switch
    {
        403 when code is "ErrorSendAsDenied" => new MailSendException("Microsoft 365 verweigert das Senden als diese Adresse (ErrorSendAsDenied).", true, true),
        401 => new MailSendException("Microsoft 365 hat die Anmeldung abgelehnt. Bitte Anwendungs-ID, Clientschlüssel bzw. Zertifikat prüfen.", true),
        403 when code == "ErrorAccessDenied" || (message?.Contains("policy", StringComparison.OrdinalIgnoreCase) ?? false) =>
            new MailSendException("Zugriff auf das Postfach verweigert. Bitte die Anwendungsberechtigung „Mail.Send“ mit Administratorzustimmung "
                + "und die Zugriffsrichtlinie (Application Access Policy bzw. RBAC für Anwendungen) für dieses Postfach prüfen.", true, true),
        403 => new MailSendException("Microsoft 365 verweigert den Versand (fehlende Berechtigung „Mail.Send“).", true, true),
        404 => new MailSendException("Postfach bei Microsoft 365 nicht gefunden. Bitte die Adresse des Sammelpostfachs prüfen (muss in Exchange Online liegen).", true, true),
        400 when code is "ErrorInvalidRecipients" or "ErrorInvalidSmtpAddress" =>
            new MailSendException("Microsoft 365 lehnt einen Empfänger ab (ungültige Adresse).", true),
        400 when code is "ErrorMessageSizeExceeded" => new MailSendException("Die Mail ist für Exchange Online zu groß.", true),
        400 => new MailSendException($"Microsoft 365 lehnt die Mail ab: {message ?? code ?? "ungültige Anfrage"}", true),
        413 => new MailSendException("Die Mail ist für Exchange Online zu groß.", true),
        429 => new MailSendException("Microsoft 365 drosselt den Versand. Neuer Versuch folgt automatisch.", false),
        _ => new MailSendException($"Microsoft 365 meldet einen Fehler (HTTP {status}). Neuer Versuch folgt automatisch.", status < 500),
    };

    private async Task UploadAsync(string uploadUrl, byte[] content, CancellationToken cancellationToken)
    {
        var client = http.CreateClient(HttpClientName);
        for (var offset = 0; offset < content.Length; offset += Options.UploadChunkBytes)
        {
            var length = Math.Min(Options.UploadChunkBytes, content.Length - offset);
            using var request = new HttpRequestMessage(HttpMethod.Put, uploadUrl) { Content = new ByteArrayContent(content, offset, length) };
            request.Content.Headers.ContentRange = new ContentRangeHeaderValue(offset, offset + length - 1, content.Length);
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw Describe((int)response.StatusCode, null, null);
            }
        }
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(Func<HttpRequestMessage> create, CancellationToken cancellationToken)
    {
        var client = http.CreateClient(HttpClientName);
        for (var attempt = 1; ; attempt++)
        {
            using var request = create();
            HttpResponseMessage response;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(60));
                response = await client.SendAsync(request, timeout.Token);
            }
            catch (HttpRequestException exception)
            {
                if (attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromSeconds(attempt), clock, cancellationToken);
                    continue;
                }

                throw new MailSendException($"Microsoft 365 nicht erreichbar ({exception.HttpRequestError}). Bitte Internetverbindung prüfen.", false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new MailSendException("Zeitüberschreitung bei Microsoft 365.", false);
            }

            if (attempt < 3 && response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2 * attempt);
                response.Dispose();
                await Task.Delay(wait > TimeSpan.FromSeconds(20) ? TimeSpan.FromSeconds(20) : wait, clock, cancellationToken);
                continue;
            }

            return response;
        }
    }

    private static string? Str(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Wählt den Versandweg des Kontos.</summary>
public sealed class MailDispatcher(SmtpSender smtp, GraphMailSender graph)
{
    public Task SendAsync(MailAccount account, OutgoingMail mail, CancellationToken cancellationToken) =>
        account.Transport == MailTransport.Graph ? graph.SendAsync(account, mail, cancellationToken) : smtp.SendAsync(account, mail, cancellationToken);

    /// <summary>Verständliche Ursache und ob ein neuer Versuch sinnvoll ist.</summary>
    public static (string Message, bool Permanent) Describe(Exception exception) => exception switch
    {
        MailSendException send => (send.Message, send.Permanent),
        _ => SmtpSender.Describe(exception),
    };

    internal static string Format(IEnumerable<(string Address, string? Name)> recipients) =>
        new InternetAddressList(recipients.Select(r => (InternetAddress)new MailboxAddress(Clean(r.Name), r.Address.Trim()))).ToString();

    internal static string Clean(string? name) =>
        string.Concat((name ?? string.Empty).Where(c => !char.IsControl(c))).Trim() is var cleaned && cleaned.Length > 100 ? cleaned[..100] : cleaned;
}
