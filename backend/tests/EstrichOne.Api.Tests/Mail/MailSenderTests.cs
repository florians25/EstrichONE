// Integrationstests laufen unter Linux (CI); kurze Aufrufe ohne Abbruch-Token.
#pragma warning disable xUnit1051, CA1416
using System.Net;
using System.Net.Http.Json;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;

namespace EstrichOne.Api.Tests.Mail;

/// <summary>
/// Absender jeder Mail: Anzeigename immer der Betrieb (nie der Produktname), „Senden als“ nur mit erlaubten Adressen, Antwortadresse
/// (Reply-To) statt technischem Postfach, Ablehnung nicht erlaubter Absender und unveränderter, fester Absender bei Sign and Confirm.
/// </summary>
public sealed class MailSenderTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Password = "geheim-smtp-123";
    private const string Company = "Estrichbau Test GmbH";
    private ApiFactory _factory = null!;
    private SmtpSink _smtp = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _smtp = new SmtpSink("technik@firma.example", Password);
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    /// <summary>Technisches Postfach mit (veraltetem) Absendernamen leer, Standard-Antwortadresse info@.</summary>
    private async Task AccountAsync(string? fromName = null, string? replyTo = "info@firma.example")
    {
        using var saved = await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = _smtp.Port, security = "none", userName = "technik@firma.example", password = Password,
            clearPassword = false, fromAddress = "technik@firma.example", fromName, replyTo,
        });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
    }

    private async Task<MailSendersDto> SendersAsync(object body)
    {
        using var saved = await _admin.PutAsJsonAsync("/api/v1/mail/senders", body, TestJson.Options);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        return (await saved.Content.ReadFromJsonAsync<MailSendersDto>(TestJson.Options))!;
    }

    private async Task<Guid> ContactAsync()
    {
        var id = Guid.CreateVersion7();
        using var created = await _admin.PostAsJsonAsync("/api/v1/contacts", new
        {
            id, kind = "person", name = "Erika Muster", salutation = "Frau", email = "erika.muster@example.org",
        }, TestJson.Options);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return id;
    }

    private Task<HttpResponseMessage> SendAsync(Guid contact, string? senderAddress = null, bool replyToMe = false) =>
        _admin.PostAsJsonAsync($"/api/v1/contacts/{contact}/mail", new
        {
            to = new[] { new { address = "erika.muster@example.org", name = "Erika Muster" } }, subject = "Termin Estrich", body = "Guten Tag,\n\nText.",
            senderAddress, replyToMe,
        });

    /// <summary>Gesendete Mail als MIME (Kopfzeilen From, Reply-To, Sender) und SMTP-Absender (MAIL FROM).</summary>
    private async Task<(MimeMessage Mime, string Envelope)> ReceivedAsync(int number)
    {
        (await _smtp.WaitForAsync(number, TimeSpan.FromSeconds(20))).ShouldBeGreaterThanOrEqualTo(number);
        (string From, List<string> To, string Data) raw;
        lock (_smtp.Messages)
        {
            raw = _smtp.Messages[number - 1];
        }

        return (MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(raw.Data))), raw.From);
    }

    [Fact]
    public async Task DisplayName_IsAlwaysTheCompany_NeverTheProductName()
    {
        await AccountAsync();
        var contact = await ContactAsync();

        // Manuelle Mail an Kunden.
        using (var sent = await SendAsync(contact))
        {
            sent.StatusCode.ShouldBe(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync());
        }

        var (manual, envelope) = await ReceivedAsync(1);
        manual.From.Mailboxes.Single().Name.ShouldBe(Company);
        manual.From.Mailboxes.Single().Address.ShouldBe("technik@firma.example");
        envelope.ShouldBe("technik@firma.example");
        // Antworten gehen an die Standard-Antwortadresse, nicht an das technische Postfach.
        manual.ReplyTo.Mailboxes.Single().Address.ShouldBe("info@firma.example");

        // Systemmail aus einer Vorlage (andere Module) und Testmail: ebenfalls Firma, Betreff ohne Produktname.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<IMailService>().QueueTemplateAsync(MailTemplateKeys.ArchiveFailed, "chef@firma.example",
                new Dictionary<string, string?> { ["dokument"] = "Plan EG", ["bauakte"] = "B-1", ["fehler"] = "x", ["link"] = "-" }, cancellationToken: Ct))
                .ShouldNotBeNull();
        }

        var (system, _) = await ReceivedAsync(2);
        system.From.Mailboxes.Single().Name.ShouldBe(Company);
        system.Subject!.ShouldNotContain("EstrichONE");
        system.TextBody!.ShouldContain(Company);
        system.TextBody!.ShouldNotContain("Grüßen\nEstrichONE");

        using (var test = await _admin.PostAsJsonAsync("/api/v1/mail/test", new { to = "chef@firma.example" }))
        {
            (await test.Content.ReadFromJsonAsync<TestMailResult>(TestJson.Options))!.Ok.ShouldBeTrue();
        }

        var (testMail, _) = await ReceivedAsync(3);
        testMail.From.Mailboxes.Single().Name.ShouldBe(Company);
        testMail.Subject.ShouldBe($"Testmail von {Company}");

        // Der Produktname wird als Absendername abgelehnt (Konto und erlaubte Adressen).
        using var product = await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = _smtp.Port, security = "none", userName = "technik@firma.example", password = (string?)null,
            clearPassword = false, fromAddress = "technik@firma.example", fromName = "EstrichONE", replyTo = (string?)null,
        });
        product.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var productSender = await _admin.PutAsJsonAsync("/api/v1/mail/senders", new
        {
            addresses = new[] { new { address = "info@firma.example", displayName = "Estrich ONE", sendAs = false } },
        });
        productSender.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task LegacyProductNameInAccount_IsReplacedByCompany()
    {
        await AccountAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // Bestand aus früheren Versionen: „EstrichONE“ als Absendername im Konto.
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE mail_account SET from_name = 'EstrichONE'", Ct);
        }

        var contact = await ContactAsync();
        (await SendAsync(contact)).EnsureSuccessStatusCode();
        var (mime, _) = await ReceivedAsync(1);
        mime.From.Mailboxes.Single().Name.ShouldBe(Company);
    }

    [Fact]
    public async Task SendAs_ReplyToMode_And_RealSendAs_OnlyAllowedAddresses()
    {
        await AccountAsync();
        var settings = await SendersAsync(new
        {
            addresses = new object[]
            {
                new { address = "Buero@Firma.example", displayName = (string?)null, sendAs = false },
                new { address = "info@firma.example", displayName = "Estrichbau Test, Büro", sendAs = true },
            },
            defaultSenderAddress = "buero@firma.example", senderNameMode = "company", allowOwnAddress = false,
        });
        settings.Addresses.Select(a => a.Address).ShouldBe(["buero@firma.example", "info@firma.example"]);
        settings.DefaultSenderAddress.ShouldBe("buero@firma.example");
        settings.Addresses[0].EffectiveName.ShouldBe(Company);

        var contact = await ContactAsync();
        var compose = (await _admin.GetFromJsonAsync<CustomerMailCompose>($"/api/v1/contacts/{contact}/mail/compose", TestJson.Options))!;
        compose.Senders!.Select(s => s.Address).ShouldBe(["technik@firma.example", "buero@firma.example", "info@firma.example"]);
        compose.DefaultSender.ShouldBe("buero@firma.example");
        compose.Senders!.ShouldAllBe(s => !s.Name.Contains("EstrichONE"));
        compose.Senders!.Single(s => s.Address == "buero@firma.example").ReplyTo.ShouldBe("buero@firma.example");

        // Standard-Absender buero@ (nur Antwortadresse): technisches Postfach, Anzeigename Firma, Antworten an buero@.
        (await SendAsync(contact)).EnsureSuccessStatusCode();
        var (byDefault, envelope) = await ReceivedAsync(1);
        envelope.ShouldBe("technik@firma.example");
        byDefault.From.Mailboxes.Single().Name.ShouldBe(Company);
        byDefault.ReplyTo.Mailboxes.Single().Address.ShouldBe("buero@firma.example");

        // „Senden als“ info@: tatsächlich von info@, eigener Anzeigename, keine abweichende Antwortadresse.
        (await SendAsync(contact, "info@firma.example")).EnsureSuccessStatusCode();
        var (sendAs, sendAsEnvelope) = await ReceivedAsync(2);
        sendAsEnvelope.ShouldBe("info@firma.example");
        sendAs.From.Mailboxes.Single().Address.ShouldBe("info@firma.example");
        sendAs.From.Mailboxes.Single().Name.ShouldBe("Estrichbau Test, Büro");
        sendAs.ReplyTo.Count.ShouldBe(0);

        // Nicht freigegebene Absender werden abgelehnt (keine freie Fälschung von From); auch die eigene Adresse ohne Freigabe.
        foreach (var forged in new[] { "chef@bank.example", "admin@example.com" })
        {
            using var refused = await SendAsync(contact, forged);
            refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await refused.Content.ReadAsStringAsync()).ShouldContain("nicht freigegeben");
        }

        await Task.Delay(300, Ct);
        _smtp.Messages.Count.ShouldBe(2);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var log = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<MailLogEntry>().AsNoTracking()
                .OrderBy(m => m.CreatedAt).ToListAsync(Ct);
            log.Count.ShouldBe(2);
            log[0].FromAddress.ShouldBe("buero@firma.example");
            log[0].SendAs.ShouldBeFalse();
            log[1].SendAs.ShouldBeTrue();
        }

        // Standard-Absender muss in der Liste stehen.
        using var unknownDefault = await _admin.PutAsJsonAsync("/api/v1/mail/senders", new
        {
            addresses = Array.Empty<object>(), defaultSenderAddress = "buero@firma.example",
        });
        unknownDefault.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task UserAndCompanyName_And_OwnAddressAsReplyTo()
    {
        await AccountAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE users SET email = 'max.muster@firma.example', display_name = 'Max Muster' WHERE user_name = 'admin'", Ct);
        }

        await SendersAsync(new { addresses = Array.Empty<object>(), senderNameMode = "userAndCompany", allowOwnAddress = true });
        var contact = await ContactAsync();
        var compose = (await _admin.GetFromJsonAsync<CustomerMailCompose>($"/api/v1/contacts/{contact}/mail/compose", TestJson.Options))!;
        var own = compose.Senders!.Single(s => s.Kind == "own");
        own.Address.ShouldBe("max.muster@firma.example");
        own.SendAs.ShouldBeFalse();
        own.Name.ShouldBe($"Max Muster, {Company}");

        (await SendAsync(contact, "max.muster@firma.example")).EnsureSuccessStatusCode();
        var (mime, envelope) = await ReceivedAsync(1);
        envelope.ShouldBe("technik@firma.example");
        mime.From.Mailboxes.Single().Name.ShouldBe($"Max Muster, {Company}");
        mime.ReplyTo.Mailboxes.Single().Address.ShouldBe("max.muster@firma.example");
    }

    [Fact]
    public async Task SignAndConfirm_SenderIsLocked_RepliesStayWithProcessingMailbox()
    {
        await AccountAsync();
        await SendersAsync(new
        {
            addresses = new[] { new { address = "buero@firma.example", displayName = (string?)null, sendAs = false } },
            defaultSenderAddress = "buero@firma.example", senderNameMode = "userAndCompany",
        });

        async Task<CustomerMailResult> ConfirmationAsync(string? sender = null, string? replyTo = null)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ICustomerMailSender>().SendAsync(new CustomerMailMessage(
                [new("erika.muster@example.org")], "Bitte bestätigen: Abnahmeprotokoll", "Text mit persönlichem Link",
                Category: CustomerMailCategories.Confirmation, ReplyTo: replyTo, SenderAddress: sender), Ct);
        }

        // Absender oder Antwortadresse dürfen nicht verändert werden.
        (await ConfirmationAsync(sender: "buero@firma.example")).Outcome.ShouldBe(CustomerMailOutcome.Invalid);
        (await ConfirmationAsync(replyTo: "buero@firma.example")).Outcome.ShouldBe(CustomerMailOutcome.Invalid);

        var queued = await ConfirmationAsync();
        queued.Outcome.ShouldBe(CustomerMailOutcome.Queued);
        var (mime, envelope) = await ReceivedAsync(1);
        envelope.ShouldBe("technik@firma.example");
        mime.From.Mailboxes.Single().Address.ShouldBe("technik@firma.example");
        mime.From.Mailboxes.Single().Name.ShouldBe(Company, "Nur die Firma, auch bei „Benutzer und Firma“.");
        // Weder Standard-Absender noch Standard-Antwortadresse: Antworten gehen an das verarbeitende Postfach.
        mime.ReplyTo.Count.ShouldBe(0);
    }

    [Fact]
    public async Task SendAsNotPermittedByServer_ClearError_InTestButton()
    {
        await AccountAsync();
        _smtp.AllowedSenders = ["technik@firma.example"];
        await SendersAsync(new
        {
            addresses = new object[]
            {
                new { address = "info@firma.example", displayName = (string?)null, sendAs = true },
                new { address = "buero@firma.example", displayName = (string?)null, sendAs = false },
            },
        });

        using var denied = await _admin.PostAsJsonAsync("/api/v1/mail/senders/test", new { address = "info@firma.example", to = "chef@firma.example" });
        denied.StatusCode.ShouldBe(HttpStatusCode.OK, await denied.Content.ReadAsStringAsync());
        var result = (await denied.Content.ReadFromJsonAsync<TestMailResult>(TestJson.Options))!;
        result.Ok.ShouldBeFalse();
        result.Error!.ShouldContain("Senden als info@firma.example");
        result.Error!.ShouldContain("nur als Antwortadresse");

        // Als Antwortadresse funktioniert dieselbe Art Adresse ohne Freigabe beim Anbieter.
        using var replyOnly = await _admin.PostAsJsonAsync("/api/v1/mail/senders/test", new { address = "buero@firma.example", to = "chef@firma.example" });
        (await replyOnly.Content.ReadFromJsonAsync<TestMailResult>(TestJson.Options))!.Ok.ShouldBeTrue();
        var (mime, _) = await ReceivedAsync(1);
        mime.ReplyTo.Mailboxes.Single().Address.ShouldBe("buero@firma.example");

        var senders = (await _admin.GetFromJsonAsync<MailSendersDto>("/api/v1/mail/senders", TestJson.Options))!;
        senders.Addresses.Single(a => a.Address == "info@firma.example").LastTestOk.ShouldBe(false);
        senders.Addresses.Single(a => a.Address == "buero@firma.example").LastTestOk.ShouldBe(true);

        // Nicht in der Liste: kein Test.
        using var unknown = await _admin.PostAsJsonAsync("/api/v1/mail/senders/test", new { address = "fremd@example.org", to = "chef@firma.example" });
        unknown.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task RemovedSendAsAddress_QueuedMailFallsBackToReplyTo()
    {
        await AccountAsync();
        await SendersAsync(new { addresses = new[] { new { address = "info@firma.example", displayName = (string?)null, sendAs = true } } });
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // Eintrag direkt in die Warteschlange, Freigabe danach entzogen: der Versand nutzt das Postfach des Kontos.
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var entry = MailLogEntry.Queue("erika.muster@example.org", "Hallo", "Text", null, "test", null, null, null, DateTimeOffset.UtcNow.AddHours(1));
            entry.UseSender(new MailSenderChoice("info@firma.example", Company, true, null));
            db.Add(entry);
            await db.SaveChangesAsync(Ct);
        }

        await SendersAsync(new { addresses = new[] { new { address = "info@firma.example", displayName = (string?)null, sendAs = false } } });
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE mail_log SET next_attempt_at = now() - interval '1 minute'", Ct);
            scope.ServiceProvider.GetRequiredService<MailSignal>().Wake();
        }

        var (mime, envelope) = await ReceivedAsync(1);
        envelope.ShouldBe("technik@firma.example");
        mime.ReplyTo.Mailboxes.Single().Address.ShouldBe("info@firma.example");
    }
}
