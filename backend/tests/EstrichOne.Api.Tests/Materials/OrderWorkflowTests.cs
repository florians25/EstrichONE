using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access;
using EstrichOne.Api.Modules.Bauakten;
using EstrichOne.Api.Modules.Lexware;
using EstrichOne.Api.Modules.Mail;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Modules.Sync;
using EstrichOne.Api.Modules.Sync.Exports;
using EstrichOne.Api.Tests.Support;
using EstrichOne.Api.Tests.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EstrichOne.Api.Tests.Materials;

/// <summary>
/// Bestellmodul: Material ausschließlich aus Lexware Office, Schnellbestellung aus der Bauakte (auch offline aus der App),
/// PDF-Vorschau, Bestellmail mit PDF im Anhang, Wareneingang und Verlauf in Bestellung und Bauakte.
/// </summary>
public sealed class OrderWorkflowTests(PostgresFixture postgres) : IAsyncLifetime
{
    /// <summary>Jahr im Nummernkreis der Bestellungen.</summary>
    private static readonly int Year = DateTime.Now.Year;

    private ApiFactory _factory = null!;
    private HttpClient _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory = await ApiFactory.CreateMigratedAsync(postgres);
        _admin = await _factory.CreateClientAsAsync("admin", StandardRoles.AdministratorId);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    private static async Task<T> SendAsync<T>(HttpClient client, HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestJson.Options) };
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(TestJson.Options, Ct))!;
    }

    private static async Task<string> ProblemAsync(HttpClient client, HttpMethod method, string path, HttpStatusCode expected, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestJson.Options) };
        using var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(expected, text);
        var problem = JsonNode.Parse(text)!;
        return $"{problem["code"]} {problem["detail"]}";
    }

    private async Task MaterialSettingsAsync(Action<JsonObject> change)
    {
        var current = (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        var settings = current["settings"]!.AsObject();
        var materials = settings["materials"] as JsonObject ?? new JsonObject();
        settings["materials"] = materials;
        change(materials);
        using var saved = await _admin.PutAsJsonAsync("/api/v1/settings", new { settings, version = current["version"]!.GetValue<long>() }, Ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    private Task<JsonObject> ModulesAsync(params string[] keys) =>
        SendAsync<JsonObject>(_admin, HttpMethod.Put, "/api/v1/settings/modules", new { modules = keys.ToDictionary(k => k, _ => true) });

    private async Task<Guid> SupplierAsync(string? email = "bestellung@baustoffe.example", string name = "Baustoffe Nord GmbH")
    {
        var id = Guid.CreateVersion7();
        await SendAsync<SupplierResponse>(_admin, HttpMethod.Put, $"/api/v1/suppliers/{id}", new
        {
            id, name, customerNumber = "K-1001", contactName = "Frau Beispiel", email, phone = "0800 123456",
        });
        return id;
    }

    private async Task<Guid> MaterialAsync(Guid supplierId)
    {
        var id = Guid.CreateVersion7();
        await SendAsync<MaterialResponse>(_admin, HttpMethod.Put, $"/api/v1/materials/{id}", new
        {
            id, name = "Randdämmstreifen 8 mm", articleNumber = "RD-8", category = "edgeStrip", unit = "Rolle", supplierId, price = 3.20m,
        });
        return id;
    }

    private async Task<Guid> BauakteAsync()
    {
        var id = Guid.CreateVersion7();
        await SendAsync<JsonObject>(_admin, HttpMethod.Post, "/api/v1/bauakten",
            new { id, title = "MFH Lindenstraße", street = "Lindenstraße 5", postalCode = "84028", city = "Landshut" }, HttpStatusCode.Created);
        return id;
    }

    private async Task<Guid> CatalogItemAsync(string title, string articleNumber, bool linked = true, CatalogItemKind kind = CatalogItemKind.Product)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        var item = new CatalogItem
        {
            Id = Guid.CreateVersion7(), Title = title, ArticleNumber = articleNumber, Unit = "Sack", NetPrice = 9.90m, Kind = kind,
            Origin = CatalogItem.OriginLexware, LexwareId = linked ? Guid.NewGuid().ToString() : null,
        };
        db.Add(item);
        await db.SaveChangesAsync(Ct);
        return item.Id;
    }

    private static object Line(Guid? materialId = null, Guid? catalogItemId = null, string description = "Zementestrich CT-C25-F4", decimal quantity = 40,
        string unit = "Sack", Guid? id = null) =>
        new { id = id ?? Guid.CreateVersion7(), materialId, catalogItemId, description, quantity, unit };

    [Fact]
    public async Task LexwareOnly_OrdersUseLinkedLexwareArticles_MaterialMasterHidden_OldOrdersStayReadable()
    {
        var supplier = await SupplierAsync();
        var material = await MaterialAsync(supplier);
        var bauakte = await BauakteAsync();

        // Vor der Umstellung: Bestellung mit Materialstamm-Position.
        var oldId = Guid.CreateVersion7();
        var oldLine = Guid.CreateVersion7();
        await SendAsync<OrderResponse>(_admin, HttpMethod.Put, $"/api/v1/material-orders/{oldId}", new
        {
            id = oldId, supplierId = supplier, bauakteId = bauakte, lines = new[] { Line(material, description: "Randdämmstreifen 8 mm", unit: "Rolle", id: oldLine) },
        });

        var cement = await CatalogItemAsync("Zementestrich CT-C25-F4 Sackware", "ZE-25");
        await CatalogItemAsync("Fließestrich CA-C30 lose", "FE-30", linked: false);
        await CatalogItemAsync("Estrich einbringen je m²", "L-100", kind: CatalogItemKind.Service);

        // Ohne Lexware Office: Materialstamm wie bisher.
        var before = await SendAsync<OrderCatalogResponse>(_admin, HttpMethod.Get, "/api/v1/material-orders/catalog");
        before.Source.ShouldBe(OrderSources.Materials);
        before.Articles.ShouldHaveSingleItem().Source.ShouldBe("material");

        await ModulesAsync("lexware", "lexwareArticles");
        await MaterialSettingsAsync(m => m["ordersFromLexwareOnly"] = true);
        var catalog = await SendAsync<OrderCatalogResponse>(_admin, HttpMethod.Get, "/api/v1/material-orders/catalog");
        catalog.Source.ShouldBe(OrderSources.Lexware);
        catalog.AllowFreeLines.ShouldBeFalse();
        catalog.Articles.ShouldHaveSingleItem().Id.ShouldBe(cement); // nur abgeglichene Ware, keine Leistungen
        (await SendAsync<OrderCatalogResponse>(_admin, HttpMethod.Get, "/api/v1/material-orders/catalog?search=ZE-25")).Articles.Count.ShouldBe(1);
        (await SendAsync<OrderCatalogResponse>(_admin, HttpMethod.Get, "/api/v1/material-orders/catalog?search=Anhydrit")).Articles.ShouldBeEmpty();

        var id = Guid.CreateVersion7();
        (await ProblemAsync(_admin, HttpMethod.Put, $"/api/v1/material-orders/{id}", HttpStatusCode.UnprocessableEntity,
            new { id, supplierId = supplier, bauakteId = bauakte, lines = new[] { Line(material) } })).ShouldContain("ausschließlich aus Lexware Office");
        (await ProblemAsync(_admin, HttpMethod.Put, $"/api/v1/material-orders/{id}", HttpStatusCode.UnprocessableEntity,
            new { id, supplierId = supplier, bauakteId = bauakte, lines = new[] { Line() } })).ShouldContain("Freie Positionen sind ausgeschaltet");

        var order = await SendAsync<OrderResponse>(_admin, HttpMethod.Put, $"/api/v1/material-orders/{id}",
            new { id, supplierId = supplier, bauakteId = bauakte, lines = new[] { Line(catalogItemId: cement) } });
        order.Lines.ShouldHaveSingleItem().Source.ShouldBe("lexware");
        order.Lines[0].ArticleNumber.ShouldBe("ZE-25");

        // Freie Positionen zuschaltbar.
        await MaterialSettingsAsync(m => m["allowFreeOrderLines"] = true);
        var free = await SendAsync<OrderResponse>(_admin, HttpMethod.Put, $"/api/v1/material-orders/{id}",
            new { id, supplierId = supplier, bauakteId = bauakte, lines = new[] { Line(catalogItemId: cement), Line(description: "Kantenschutz") } });
        free.Lines.Select(l => l.Source).ShouldBe(["lexware", "free"]);

        // Alte Bestellung: lesbar und ohne Änderung der Materialstamm-Position weiter speicherbar.
        var old = await SendAsync<OrderResponse>(_admin, HttpMethod.Get, $"/api/v1/material-orders/{oldId}");
        old.Lines.ShouldHaveSingleItem().Source.ShouldBe("material");
        old.Lines[0].ArticleNumber.ShouldBe("RD-8");
        await SendAsync<OrderResponse>(_admin, HttpMethod.Put, $"/api/v1/material-orders/{oldId}", new
        {
            id = oldId, supplierId = supplier, bauakteId = bauakte, notes = "Bitte vormittags", lines = new[] { Line(material, description: "Randdämmstreifen 8 mm", unit: "Rolle", id: oldLine) },
        });

        var settings = (await _admin.GetFromJsonAsync<JsonObject>("/api/v1/settings", Ct))!;
        settings["settings"]!["materials"]!["ordersFromLexwareOnly"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task OfficeOrder_PreviewPdf_SendsMailWithPdfAttachment_LogsHistory()
    {
        await using var smtp = new SmtpSink("buero@firma.example", "smtp-geheim-1");
        using var mailSaved = await _admin.PutAsJsonAsync("/api/v1/mail/settings", new
        {
            enabled = true, host = "127.0.0.1", port = smtp.Port, security = "none", userName = "buero@firma.example", password = "smtp-geheim-1",
            clearPassword = false, fromAddress = "buero@firma.example", fromName = "Estrichbau Test", replyTo = (string?)null,
        }, Ct);
        mailSaved.EnsureSuccessStatusCode();
        var supplier = await SupplierAsync();
        var material = await MaterialAsync(supplier);
        var bauakte = await BauakteAsync();
        using var worker = await _factory.CreateClientAsAsync("lukas", TestRoles.FieldLeadId);

        // Bestellen ist Sache des Büros; auf der Baustelle wird angefordert.
        (await ProblemAsync(worker, HttpMethod.Get, "/api/v1/material-orders", HttpStatusCode.Forbidden)).ShouldContain("PERMISSION_DENIED");
        var catalog = await SendAsync<OrderCatalogResponse>(worker, HttpMethod.Get, "/api/v1/material-orders/catalog");
        catalog.Suppliers.ShouldHaveSingleItem().Email.ShouldBe("bestellung@baustoffe.example");
        catalog.MailConfigured.ShouldBeTrue();
        catalog.CanManage.ShouldBeFalse();
        var loose = Guid.CreateVersion7();
        (await ProblemAsync(worker, HttpMethod.Put, $"/api/v1/material-orders/{loose}", HttpStatusCode.Forbidden,
            new { id = loose, supplierId = supplier, bauakteId = bauakte, lines = new[] { Line(material) } })).ShouldContain("PERMISSION_DENIED");

        var id = Guid.CreateVersion7();
        var order = await SendAsync<OrderResponse>(_admin, HttpMethod.Put, $"/api/v1/material-orders/{id}", new
        {
            id, supplierId = supplier, bauakteId = bauakte, deliveryTarget = "site", deliveryDate = "2026-12-07", notes = "Anfahrt über die Hofeinfahrt",
            supplierReference = "AN-2026-77", shippingMethod = "Lieferung frei Baustelle", lines = new[] { Line(material, description: "Randdämmstreifen 8 mm", quantity: 12, unit: "Rolle") },
        });
        order.DeliveryTarget.ShouldBe(DeliveryTarget.Site);
        order.DeliveryStreet.ShouldBe("Lindenstraße 5");
        order.CanEdit.ShouldBeTrue();
        order.History!.ShouldHaveSingleItem().Kind.ShouldBe("created");

        // Vorschau: echtes PDF, wird nicht in der Bauakte abgelegt.
        using var preview = await _admin.GetAsync($"/api/v1/material-orders/{id}/pdf?preview=true", Ct);
        preview.StatusCode.ShouldBe(HttpStatusCode.OK);
        preview.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        var previewBytes = await preview.Content.ReadAsByteArrayAsync(Ct);
        Encoding.ASCII.GetString(previewBytes, 0, 5).ShouldBe("%PDF-");
        PdfText.Of(previewBytes, "bestellung").ShouldContain($"B-{Year}-0001");
        preview.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("inline");
        preview.Headers.GetValues("X-Frame-Options").ShouldBe(["SAMEORIGIN"]); // Vorschau im Rahmen des Web-Dialogs
        preview.Content.Headers.ContentDisposition.FileNameStar.ShouldBe($"Bestellung B-{Year}-0001 Baustoffe Nord GmbH.pdf");
        (await FilesAsync(bauakte)).ShouldBe(0);

        var draft = await SendAsync<OrderMailDraft>(_admin, HttpMethod.Get, $"/api/v1/material-orders/{id}/mail");
        draft.To.ShouldBe("bestellung@baustoffe.example");
        draft.Subject.ShouldStartWith($"Bestellung B-{Year}-0001 von ");
        draft.Body.ShouldStartWith("Guten Tag Frau Beispiel,");
        draft.Body.ShouldContain("Lindenstraße 5, 84028 Landshut");
        draft.FileName.ShouldBe($"Bestellung B-{Year}-0001 Baustoffe Nord GmbH.pdf");

        var sent = await SendAsync<SendOrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{id}/send", new
        {
            to = "disposition@baustoffe.example", subject = draft.Subject, body = draft.Body + "\nBitte mit Kran.",
        });
        sent.Emailed.ShouldBeTrue();
        sent.Order.Status.ShouldBe(OrderStatus.Ordered);
        sent.Order.SentTo.ShouldBe("disposition@baustoffe.example");
        sent.Order.History!.ShouldContain(e => e.Kind == "sent" && e.Text.Contains("disposition@baustoffe.example") && e.Text.Contains(draft.FileName));

        // Mail mit dem Bestell-PDF als Anhang.
        (await smtp.WaitForAsync(1, TimeSpan.FromSeconds(20))).ShouldBe(1);
        var message = smtp.Messages.Single();
        message.To.ShouldBe(["disposition@baustoffe.example"]);
        message.Data.ShouldContain("application/pdf");
        message.Data.ShouldContain($"Bestellung B-{Year}-0001 Baustoffe Nord GmbH.pdf");
        message.Data.ShouldContain("JVBERi0"); // Base64 von „%PDF-“
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var log = await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<MailLogEntry>().AsNoTracking().SingleAsync(Ct);
            log.AttachmentNames.ShouldBe($"Bestellung B-{Year}-0001 Baustoffe Nord GmbH.pdf");
            log.RelatedEntity.ShouldBe($"material-order:{id}");
        }

        // Bestellung im Verlauf der Bauakte, gesendete Fassung unter Büro, Bestellungen.
        var history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options, Ct))!;
        history.ShouldContain(h => h.Action == "bauakte.order_created" && h.Text.Contains($"B-{Year}-0001"));
        history.ShouldContain(h => h.Action == "bauakte.order_sent" && h.Text.Contains("per E-Mail an Baustoffe Nord GmbH gesendet"));
        (await FilesAsync(bauakte)).ShouldBe(1);

        // „Senden als“: nur erlaubte Absender; eine fremde Adresse wird abgelehnt, nichts geht hinaus.
        draft.Senders.ShouldNotBeNull().ShouldNotBeEmpty();
        (await ProblemAsync(_admin, HttpMethod.Post, $"/api/v1/material-orders/{id}/send", HttpStatusCode.UnprocessableEntity,
            new { to = "disposition@baustoffe.example", senderAddress = "chef@fremd.example" })).ShouldContain("nicht freigegeben");
        smtp.Messages.Count.ShouldBe(1);

    }

    [Fact]
    public async Task Send_WithoutMailAccount_OffersMarkingOnly_AndGoodsReceiptGoesPartialThenDelivered()
    {
        var supplier = await SupplierAsync(email: null);
        var material = await MaterialAsync(supplier);
        var bauakte = await BauakteAsync();
        var id = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        await SendAsync<OrderResponse>(_admin, HttpMethod.Put, $"/api/v1/material-orders/{id}", new
        {
            id, supplierId = supplier, bauakteId = bauakte, deliveryTarget = "warehouse",
            lines = new[] { Line(material, quantity: 10, unit: "Rolle", id: first), Line(description: "Folie PE 0,2 mm", quantity: 2, unit: "Rolle", id: second) },
        });

        (await ProblemAsync(_admin, HttpMethod.Post, $"/api/v1/material-orders/{id}/send", HttpStatusCode.Conflict, new { sendEmail = true }))
            .ShouldContain("MAIL_NOT_CONFIGURED");
        var marked = await SendAsync<SendOrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{id}/send", new { sendEmail = false });
        marked.Emailed.ShouldBeFalse();
        marked.Order.Status.ShouldBe(OrderStatus.Ordered);

        var partial = await SendAsync<OrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{id}/receipts", new
        {
            lines = new[] { new { lineId = first, quantity = 6m }, new { lineId = second, quantity = 2m } }, note = "Rest folgt Freitag",
        });
        partial.Status.ShouldBe(OrderStatus.PartiallyDelivered);
        partial.StatusText.ShouldBe("Teilweise geliefert");
        partial.Lines.Single(l => l.Id == first).ReceivedQuantity.ShouldBe(6m);
        partial.History!.ShouldContain(e => e.Kind == "received" && e.Text.Contains("Rest folgt Freitag"));
        (await SendAsync<List<OrderResponse>>(_admin, HttpMethod.Get, "/api/v1/material-orders?open=true")).ShouldContain(o => o.Id == id);

        var done = await SendAsync<OrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{id}/receipts", new
        {
            lines = new[] { new { lineId = first, quantity = 4m } },
        });
        done.Status.ShouldBe(OrderStatus.Delivered);
        done.DeliveredAt.ShouldNotBeNull();
        var history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options, Ct))!;
        history.Count(h => h.Action == "bauakte.order_received").ShouldBe(2);
        history.ShouldContain(h => h.Text.Contains("(Geliefert)"));
    }

    private async Task<Guid> BauakteAsync(string title, string street)
    {
        var id = Guid.CreateVersion7();
        await SendAsync<JsonObject>(_admin, HttpMethod.Post, "/api/v1/bauakten",
            new { id, title, street, postalCode = "84034", city = "Landshut" }, HttpStatusCode.Created);
        return id;
    }

    [Fact]
    public async Task MaterialRequests_FromSiteAndApp_DisposedFromStockOrOrderedAcrossBauakten_ReceiptUpdatesRequest()
    {
        var supplier = await SupplierAsync();
        var material = await MaterialAsync(supplier);
        var first = await BauakteAsync("MFH Lindenstraße", "Lindenstraße 5");
        var second = await BauakteAsync("Halle Ost", "Gewerbering 2");
        using var worker = await _factory.CreateClientAsAsync("lukas", TestRoles.FieldLeadId);

        // Baustelle: anfordern ohne Lieferant und Lager.
        var requestId = Guid.CreateVersion7();
        var edge = Guid.CreateVersion7();
        var foil = Guid.CreateVersion7();
        var request = await SendAsync<MaterialRequestResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/{requestId}", new
        {
            id = requestId, bauakteId = first, neededBy = "2026-12-10", notes = "Für den 1. Bauabschnitt",
            lines = new object[]
            {
                new { id = edge, materialId = material, description = "Randdämmstreifen 8 mm", quantity = 12, unit = "Rolle" },
                new { id = foil, description = "PE-Folie 0,2 mm", quantity = 2, unit = "Rolle", notes = "Breite 4 m" },
            },
        });
        request.Lines.Select(l => l.Status).ShouldBe([MaterialRequestStatus.Requested, MaterialRequestStatus.Requested]);
        request.Lines[0].ArticleNumber.ShouldBe("RD-8");
        request.CanEdit.ShouldBeTrue();
        request.RequestedByName.ShouldNotBeNull();

        // App offline: Anforderung über die Outbox.
        var appRequest = Guid.CreateVersion7();
        var appLine = Guid.CreateVersion7();
        var pushed = await worker.PushAsync(SyncClient.Op("materialRequest.create", appRequest, new
        {
            bauakteId = second, neededBy = "2026-12-08", source = "android",
            lines = new[] { new { id = appLine, materialId = material, description = "Randdämmstreifen 8 mm", quantity = 6, unit = "Rolle" } },
        }));
        pushed.Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied, pushed.Results[0].Message);

        // Disponieren nur im Büro.
        (await ProblemAsync(worker, HttpMethod.Get, "/api/v1/material-requests/lines", HttpStatusCode.Forbidden)).ShouldContain("PERMISSION_DENIED");
        (await ProblemAsync(worker, HttpMethod.Post, "/api/v1/material-requests/lines/decide", HttpStatusCode.Forbidden,
            new { lineIds = new[] { foil }, decision = "fromStock" })).ShouldContain("PERMISSION_DENIED");
        var open = await SendAsync<List<MaterialRequestLineView>>(_admin, HttpMethod.Get, "/api/v1/material-requests/lines");
        open.Count.ShouldBe(3);
        open[0].Line.Id.ShouldBe(appLine); // früherer Bedarfstermin zuerst
        (await SendAsync<List<MaterialRequestLineView>>(_admin, HttpMethod.Get, "/api/v1/material-requests/lines?search=Halle")).ShouldHaveSingleItem();

        await SendAsync<int>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/decide",
            new { lineIds = new[] { foil }, decision = "fromStock", note = "Lager Regal 4" });
        (await ProblemAsync(worker, HttpMethod.Put, $"/api/v1/material-requests/{requestId}", HttpStatusCode.Conflict, new
        {
            id = requestId, bauakteId = first, lines = new[] { new { id = edge, description = "Randdämmstreifen 8 mm", quantity = 20, unit = "Rolle" } },
        })).ShouldContain("REQUEST_NOT_EDITABLE");

        // Zwei Bauakten zusammen bestellen: nicht auf eine Baustelle, ins Lager schon.
        (await ProblemAsync(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/order", HttpStatusCode.UnprocessableEntity,
            new { lineIds = new[] { edge, appLine }, supplierId = supplier, deliveryTarget = "site" })).ShouldContain("mehreren Bauakten");
        var order = await SendAsync<OrderResponse>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/order",
            new { lineIds = new[] { edge, appLine }, supplierId = supplier, deliveryTarget = "warehouse" });
        order.Status.ShouldBe(OrderStatus.Draft);
        order.BauakteId.ShouldBeNull();
        order.DeliveryTarget.ShouldBe(DeliveryTarget.Warehouse);
        order.DeliveryDate.ShouldBe(new DateOnly(2026, 12, 8));
        order.Lines.Count.ShouldBe(2);
        order.Lines.Select(l => l.RequestBauakteId).ShouldBe([first, second], ignoreOrder: true);
        (await ProblemAsync(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/order", HttpStatusCode.Conflict,
            new { lineIds = new[] { edge }, supplierId = supplier, deliveryTarget = "site" })).ShouldContain("bereits disponiert");

        var mine = await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={first}");
        var lines = mine.ShouldHaveSingleItem().Lines;
        lines.Single(l => l.Id == edge).Status.ShouldBe(MaterialRequestStatus.Ordered);
        lines.Single(l => l.Id == edge).OrderNumber.ShouldBe(order.Number);
        lines.Single(l => l.Id == foil).Status.ShouldBe(MaterialRequestStatus.FromStock);
        lines.Single(l => l.Id == foil).DecisionNote.ShouldBe("Lager Regal 4");
        mine[0].CanEdit.ShouldBeFalse();

        // Bestellen und Wareneingang: die Anforderung folgt der Bestellung.
        await SendAsync<SendOrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{order.Id}/send", new { sendEmail = false });
        var firstLine = order.Lines.Single(l => l.RequestBauakteId == first);
        await SendAsync<OrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{order.Id}/receipts", new
        {
            lines = new[] { new { lineId = firstLine.Id, quantity = 12m } },
        });
        var after = (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={first}"))[0].Lines;
        after.Single(l => l.Id == edge).Status.ShouldBe(MaterialRequestStatus.Delivered);
        var other = (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={second}"))[0].Lines;
        other.ShouldHaveSingleItem().Status.ShouldBe(MaterialRequestStatus.Ordered);

        // Stornieren gibt offene Positionen wieder frei.
        await SendAsync<OrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{order.Id}/status", new { status = "cancelled" });
        other = (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={second}"))[0].Lines;
        other.ShouldHaveSingleItem().Status.ShouldBe(MaterialRequestStatus.Requested);
        other[0].OrderId.ShouldBeNull();

        var history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{first}/history", TestJson.Options, Ct))!;
        history.ShouldContain(h => h.Action == "bauakte.material_requested" && h.Text.Contains("12 Rolle Randdämmstreifen 8 mm"));
        history.ShouldContain(h => h.Action == "bauakte.material_decided" && h.Text.Contains("aus dem Lager") && h.Text.Contains("Lager Regal 4"));
        history.ShouldContain(h => h.Action == "bauakte.material_ordered" && h.Text.Contains(order.Number));
        history.ShouldContain(h => h.Action == "bauakte.material_delivered");
    }

    [Fact]
    public async Task MarkOrdered_WithOneCall_LeavesOpenList_AndCanBeTakenBack()
    {
        var bauakte = await BauakteAsync();
        var line = Guid.CreateVersion7();
        await SendAsync<MaterialRequestLineResponse>(_admin, HttpMethod.Put, $"/api/v1/material-requests/lines/{line}",
            new { bauakteId = bauakte, description = "Randdämmstreifen", quantity = 10, unit = "Rolle" });

        async Task<List<MaterialRequestLineView>> ListAsync(string status) =>
            (await SendAsync<List<MaterialRequestLineView>>(_admin, HttpMethod.Get, $"/api/v1/material-requests/lines?status={status}&bauakteId={bauakte}"))!;
        await SendAsync<int>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/decide", new { lineIds = new[] { line }, decision = "ordered" });
        (await ListAsync("open")).ShouldBeEmpty();
        var ordered = (await ListAsync("ordered")).ShouldHaveSingleItem().Line;
        ordered.Status.ShouldBe(MaterialRequestStatus.Ordered);
        ordered.OrderId.ShouldBeNull();

        await SendAsync<int>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/decide", new { lineIds = new[] { line }, decision = "requested" });
        (await ListAsync("open")).ShouldHaveSingleItem().Line.Status.ShouldBe(MaterialRequestStatus.Requested);
        var history = (await _admin.GetFromJsonAsync<List<BauakteHistoryEntry>>($"/api/v1/bauakten/{bauakte}/history", TestJson.Options, Ct))!;
        history.ShouldContain(h => h.Action == "bauakte.material_decided" && h.Text.Contains("als bestellt vermerkt: 10 Rolle Randdämmstreifen"));
    }

    [Fact]
    public async Task OrderedFrom_FreeText_OnlyByOffice_ClearedWhenReopened_InListAndPdf()
    {
        var bauakte = await BauakteAsync();
        using var worker = await _factory.CreateClientAsAsync("lukas", TestRoles.FieldLeadId);
        var line = Guid.CreateVersion7();
        object Body(string? status = null, string? orderedFrom = null, int quantity = 5) =>
            new { bauakteId = bauakte, description = "Sand 0-8", quantity, unit = "t", status, orderedFrom };
        Task<MaterialRequestLineResponse> PutAsync(HttpClient client, object body) =>
            SendAsync<MaterialRequestLineResponse>(client, HttpMethod.Put, $"/api/v1/material-requests/lines/{line}", body)!;

        // Noch nicht bestellt bzw. ohne das Recht: ohne Wirkung.
        (await PutAsync(worker, Body(orderedFrom: "Baustoffhandel Muster"))).OrderedFrom.ShouldBeNull();
        (await PutAsync(_admin, Body(orderedFrom: "Baustoffhandel Muster"))).OrderedFrom.ShouldBeNull();

        var ordered = await PutAsync(_admin, Body("ordered", "  Baustoffhandel Muster "));
        ordered.Status.ShouldBe(MaterialRequestStatus.Ordered);
        ordered.OrderedFrom.ShouldBe("Baustoffhandel Muster");
        // Fehlendes Feld (ältere Apps) lässt den Händler stehen.
        (await PutAsync(_admin, Body(quantity: 6))).OrderedFrom.ShouldBe("Baustoffhandel Muster");

        var found = await SendAsync<List<MaterialRequestLineView>>(_admin, HttpMethod.Get, "/api/v1/material-requests/lines?status=ordered&search=muster");
        found.ShouldHaveSingleItem().Line.OrderedFrom.ShouldBe("Baustoffhandel Muster");
        using var pdf = await _admin.GetAsync($"/api/v1/material-requests/list.pdf?bauakteId={bauakte}", Ct);
        PdfText.Flow(await pdf.Content.ReadAsByteArrayAsync(Ct)).ShouldContain("Baustoffhandel Muster");

        // Händler nachtragen ändert weder Stand noch Verlauf.
        await SendAsync<int>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/decide",
            new { lineIds = new[] { line }, decision = "ordered", orderedFrom = "Kieswerk Muster" });
        var changed = (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={bauakte}"))[0].Lines.Single();
        changed.OrderedFrom.ShouldBe("Kieswerk Muster");
        changed.History!.Count.ShouldBe(2);

        await SupplierAsync();
        var merchants = await SendAsync<List<string>>(_admin, HttpMethod.Get, "/api/v1/material-requests/merchants");
        merchants[0].ShouldBe("Kieswerk Muster");
        merchants.Count.ShouldBeGreaterThan(1);
        (await ProblemAsync(worker, HttpMethod.Get, "/api/v1/material-requests/merchants", HttpStatusCode.Forbidden)).ShouldContain("PERMISSION_DENIED");

        // Offline aus der App; wieder geöffnet ist der Händler weg.
        (await _admin.PushAsync(SyncClient.Op("materialRequestLine.save", line, Body("ordered", "")))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        (await PutAsync(_admin, Body())).OrderedFrom.ShouldBeNull();
        (await PutAsync(_admin, Body(orderedFrom: "Kieswerk Muster"))).OrderedFrom.ShouldBe("Kieswerk Muster");
        (await PutAsync(_admin, Body("requested"))).OrderedFrom.ShouldBeNull();
    }

    [Fact]
    public async Task ShoppingList_AddEditTickDelete_LockedAfterOrder_AlsoOfflineFromApp()
    {
        var supplier = await SupplierAsync();
        var material = await MaterialAsync(supplier);
        var bauakte = await BauakteAsync("MFH Lindenstraße", "Lindenstraße 5");
        using var worker = await _factory.CreateClientAsAsync("lukas", TestRoles.FieldLeadId);

        // Zeilen schnell hinzufügen: Artikel oder Freitext.
        var edge = Guid.CreateVersion7();
        var foil = Guid.CreateVersion7();
        var tape = Guid.CreateVersion7();
        var first = await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{edge}",
            new { bauakteId = bauakte, materialId = material, description = "Randdämmstreifen 8 mm", quantity = 10, unit = "Rolle", neededBy = "2026-12-09" });
        first.ArticleNumber.ShouldBe("RD-8");
        first.Status.ShouldBe(MaterialRequestStatus.Requested);
        await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{foil}",
            new { bauakteId = bauakte, description = "PE-Folie 0,2 mm", quantity = 2, unit = "Rolle" });
        await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{tape}",
            new { bauakteId = bauakte, description = "Klebeband", quantity = 1, unit = "Stk" });
        var list = await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={bauakte}");
        list.ShouldHaveSingleItem().Lines.Count.ShouldBe(3); // eine fortlaufende Liste je Bauakte

        // Menge in der Liste ändern, abhaken „auf Lager“, Zeile löschen.
        var edited = await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{edge}",
            new { bauakteId = bauakte, materialId = material, description = "Randdämmstreifen 8 mm", quantity = 12, unit = "Rolle", notes = "für EG", neededBy = "2026-12-09" });
        edited.Quantity.ShouldBe(12m);
        edited.Notes.ShouldBe("für EG");
        var ticked = await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{foil}",
            new { bauakteId = bauakte, description = "PE-Folie 0,2 mm", quantity = 2, unit = "Rolle", status = "fromStock" });
        ticked.Status.ShouldBe(MaterialRequestStatus.FromStock);
        using (var removed = await worker.DeleteAsync(new Uri($"/api/v1/material-requests/lines/{tape}", UriKind.Relative), Ct))
        {
            removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        // Büro bestellt die erste Zeile: danach nur noch das Büro.
        var order = await SendAsync<OrderResponse>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/order",
            new { lineIds = new[] { edge }, supplierId = supplier, deliveryTarget = "site" });
        order.DeliveryDate.ShouldBe(new DateOnly(2026, 12, 9));
        (await ProblemAsync(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{edge}", HttpStatusCode.Forbidden,
            new { bauakteId = bauakte, materialId = material, description = "Randdämmstreifen 8 mm", quantity = 20, unit = "Rolle" }))
            .ShouldContain($"in Bestellung {order.Number}");
        (await ProblemAsync(worker, HttpMethod.Delete, $"/api/v1/material-requests/lines/{edge}", HttpStatusCode.Conflict)).ShouldContain("Bestellung");
        await SendAsync<MaterialRequestLineResponse>(_admin, HttpMethod.Put, $"/api/v1/material-requests/lines/{edge}",
            new { bauakteId = bauakte, materialId = material, description = "Randdämmstreifen 8 mm", quantity = 14, unit = "Rolle", neededBy = "2026-12-09" });

        // App offline: Zeile anlegen, Menge ändern (eine Speicherung ersetzt die vorige), löschen.
        var appLine = Guid.CreateVersion7();
        var pushed = await worker.PushAsync(
            SyncClient.Op("materialRequestLine.save", appLine, new { bauakteId = bauakte, description = "Estrichzusatz", quantity = 2, unit = "Eimer", source = "ios" }),
            SyncClient.Op("materialRequestLine.save", appLine, new { bauakteId = bauakte, description = "Estrichzusatz", quantity = 3, unit = "Eimer", status = "delivered" }));
        pushed.Results.ShouldAllBe(r => r.Status == SyncOperationStatus.Applied);
        var lines = (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={bauakte}"))[0].Lines;
        lines.Single(l => l.Id == appLine).Quantity.ShouldBe(3m);
        lines.Single(l => l.Id == appLine).Status.ShouldBe(MaterialRequestStatus.Delivered);
        lines.Single(l => l.Id == appLine).CreatedByName.ShouldNotBeNull();
        (await worker.PushAsync(SyncClient.Op("materialRequestLine.delete", appLine, new { }))).Results.ShouldHaveSingleItem().Status.ShouldBe(SyncOperationStatus.Applied);
        (await worker.PushAsync(SyncClient.Op("materialRequestLine.save", edge, new { bauakteId = bauakte, description = "x", quantity = 1, unit = "Stk" })))
            .Results.ShouldHaveSingleItem().Code.ShouldBe("PERMISSION_DENIED");
        (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={bauakte}"))[0].Lines.Count.ShouldBe(2);

        var open = await SendAsync<List<MaterialRequestLineView>>(_admin, HttpMethod.Get, "/api/v1/material-requests/lines?status=all");
        open.Single(v => v.Line.Id == edge).NeededBy.ShouldBe(new DateOnly(2026, 12, 9));
    }

    [Fact]
    public async Task ShoppingLine_DeliveryModePhotoAndHistory_KeptByOlderClients_TrackedThroughOrder()
    {
        var supplier = await SupplierAsync();
        var bauakte = await BauakteAsync("EFH Ahornweg", "Ahornweg 3");
        using var worker = await _factory.CreateClientAsAsync("lukas", TestRoles.FieldLeadId);
        var photo = Guid.CreateVersion7();

        // Freier Artikel mit Abholung im Lager, Wunschtermin und Foto.
        var line = Guid.CreateVersion7();
        var created = await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{line}",
            new { bauakteId = bauakte, description = "Dehnfugenprofil", quantity = 6, unit = "m", neededBy = "2026-12-22", deliveryMode = "pickup", photoFileId = photo });
        created.DeliveryMode.ShouldBe(MaterialDeliveryMode.Pickup);
        created.PhotoFileId.ShouldBe(photo);
        created.Source.ShouldBe("free");
        var first = created.History.ShouldNotBeNull().ShouldHaveSingleItem();
        first.Status.ShouldBe(MaterialRequestStatus.Requested);
        first.ByName.ShouldNotBeNull();

        // Ältere Apps kennen die Felder nicht: Lieferart und Foto bleiben; die leere ID entfernt das Foto.
        var older = await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{line}",
            new { bauakteId = bauakte, description = "Dehnfugenprofil", quantity = 8, unit = "m", neededBy = "2026-12-22" });
        older.Quantity.ShouldBe(8m);
        older.DeliveryMode.ShouldBe(MaterialDeliveryMode.Pickup);
        older.PhotoFileId.ShouldBe(photo);
        var removed = await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{line}",
            new { bauakteId = bauakte, description = "Dehnfugenprofil", quantity = 8, unit = "m", photoFileId = Guid.Empty, deliveryMode = "site" });
        removed.PhotoFileId.ShouldBeNull();
        removed.DeliveryMode.ShouldBe(MaterialDeliveryMode.Site);

        // Auch offline aus der App.
        var appLine = Guid.CreateVersion7();
        (await worker.PushAsync(SyncClient.Op("materialRequestLine.save", appLine,
                new { bauakteId = bauakte, description = "Randdämmstreifen", quantity = 2, unit = "Rolle", deliveryMode = "pickup", source = "ios" })))
            .Results.ShouldAllBe(r => r.Status == SyncOperationStatus.Applied);

        // Büro: aus dem Lager, danach doch bestellen und liefern; jeder Schritt steht im Verlauf.
        await SendAsync<int>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/decide", new { lineIds = new[] { appLine }, decision = "fromStock", note = "Regal 4" });
        var order = await SendAsync<OrderResponse>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/order",
            new { lineIds = new[] { line }, supplierId = supplier, deliveryTarget = "site" });
        await SendAsync<SendOrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{order.Id}/send", new { sendEmail = false });
        await SendAsync<OrderResponse>(_admin, HttpMethod.Post, $"/api/v1/material-orders/{order.Id}/receipts", new
        {
            lines = order.Lines.Select(l => new { lineId = l.Id, quantity = l.Quantity }).ToArray(),
        });
        var lines = (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={bauakte}"))[0].Lines;
        var stock = lines.Single(l => l.Id == appLine);
        stock.DeliveryMode.ShouldBe(MaterialDeliveryMode.Pickup);
        stock.History!.Select(h => h.Status).ShouldBe([MaterialRequestStatus.Requested, MaterialRequestStatus.FromStock]);
        stock.History![1].Note.ShouldBe("Regal 4");
        var ordered = lines.Single(l => l.Id == line);
        ordered.Status.ShouldBe(MaterialRequestStatus.Delivered);
        ordered.History!.Select(h => h.Status).ShouldBe([MaterialRequestStatus.Requested, MaterialRequestStatus.Ordered, MaterialRequestStatus.Delivered]);
        ordered.History![1].Note.ShouldBe($"Bestellung {order.Number}");
    }

    [Fact]
    public async Task MaterialList_PerBauakte_AndPickingList_AsPdf()
    {
        var bauakte = await BauakteAsync("MFH Lindenstraße", "Lindenstraße 5");
        using var worker = await _factory.CreateClientAsAsync("lukas", TestRoles.FieldLeadId);
        var id = Guid.CreateVersion7();
        await SendAsync<MaterialRequestResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/{id}", new
        {
            id, bauakteId = bauakte, lines = new[] { new { id = Guid.CreateVersion7(), description = "Kantenschutz", quantity = 4, unit = "Stk" } },
        });

        using var list = await worker.GetAsync($"/api/v1/material-requests/list.pdf?bauakteId={bauakte}", Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        Encoding.ASCII.GetString(await list.Content.ReadAsByteArrayAsync(Ct), 0, 5).ShouldBe("%PDF-");
        list.Content.Headers.ContentDisposition!.FileNameStar!.ShouldStartWith("Materialliste");

        (await ProblemAsync(worker, HttpMethod.Get, "/api/v1/material-requests/list.pdf", HttpStatusCode.Forbidden)).ShouldContain("PERMISSION_DENIED");
        using var picking = await _admin.GetAsync("/api/v1/material-requests/list.pdf?status=requested", Ct);
        picking.StatusCode.ShouldBe(HttpStatusCode.OK);
        picking.Content.Headers.ContentDisposition!.FileNameStar!.ShouldStartWith("Kommissionierliste");
        var pickingText = PdfText.Of(await picking.Content.ReadAsByteArrayAsync(Ct), "kommissionierliste");
        foreach (var expected in new[] { "KOMMISSIONIERLISTE", "Kantenschutz", "MFH Lindenstraße", "Landshut", "LAGER", "Kommissioniert von", "Geladen von", "1 von 1" })
        {
            pickingText.ShouldContain(expected);
        }

        // Schlank: keine Baustellenanschrift, keine Ansprechpartner und keine Zusammenstellung mehr auf dem Blatt.
        pickingText.ShouldNotContain("Lindenstraße 5");
        pickingText.ShouldNotContain("ZUSAMMENSTELLUNG");

        // Zurückziehen, solange nicht disponiert.
        using var deleted = await worker.DeleteAsync(new Uri($"/api/v1/material-requests/{id}", UriKind.Relative), Ct);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task MaterialList_Pdf_ShowsEveryLineOfTheMaterialNeed_WithAllColumns()
    {
        var supplier = await SupplierAsync();
        var material = await MaterialAsync(supplier);
        var bauakte = await BauakteAsync("MFH Lindenstraße", "Lindenstraße 5");
        using var worker = await _factory.CreateClientAsAsync("lukas", TestRoles.FieldLeadId);

        // Materialbedarf wie in der Liste der Bauakte (Web) und offline aus der App erfasst.
        var edge = Guid.CreateVersion7();
        await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{edge}",
            new { bauakteId = bauakte, materialId = material, description = "Randdämmstreifen 8 mm", quantity = 12, unit = "Rolle", notes = "für das Erdgeschoss",
                neededBy = "2026-12-09" });
        await SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{Guid.CreateVersion7()}",
            new { bauakteId = bauakte, description = "PE-Folie 0,2 mm", quantity = 2.5m, unit = "Rolle", status = "fromStock" });
        (await worker.PushAsync(SyncClient.Op("materialRequestLine.save", Guid.CreateVersion7(),
            new { bauakteId = bauakte, description = "Estrichzusatz Fließmittel", quantity = 3, unit = "Eimer", articleNumber = "EZ-30", source = "ios" })))
            .Results.ShouldAllBe(r => r.Status == SyncOperationStatus.Applied);
        await SendAsync<OrderResponse>(_admin, HttpMethod.Post, "/api/v1/material-requests/lines/order",
            new { lineIds = new[] { edge }, supplierId = supplier, deliveryTarget = "site" });

        // Schnell nacheinander eingetragen (Enter, nächste Zeile) und gleichzeitig gespeichert: Keine Zeile geht verloren.
        var quick = Enumerable.Range(1, 8).Select(i => (Id: Guid.CreateVersion7(), Name: $"Dübel Größe {i}")).ToList();
        await Task.WhenAll(quick.Select(q => SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{q.Id}",
            new { bauakteId = bauakte, description = q.Name, quantity = 1, unit = "Pck" })));
        await Task.WhenAll(quick.Select(q => SendAsync<MaterialRequestLineResponse>(worker, HttpMethod.Put, $"/api/v1/material-requests/lines/{q.Id}",
            new { bauakteId = bauakte, description = q.Name, quantity = 2, unit = "Pck", notes = "nachbestellt" })));
        var all = (await SendAsync<List<MaterialRequestResponse>>(worker, HttpMethod.Get, $"/api/v1/material-requests?bauakteId={bauakte}"))
            .SelectMany(r => r.Lines).ToList();
        all.Count.ShouldBe(11);
        all.Where(l => l.Description.StartsWith("Dübel", StringComparison.Ordinal)).ShouldAllBe(l => l.Quantity == 2m && l.Notes == "nachbestellt");

        foreach (var client in new[] { worker, _admin })
        {
            using var response = await client.GetAsync($"/api/v1/material-requests/list.pdf?bauakteId={bauakte}", Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var text = PdfText.Of(await response.Content.ReadAsByteArrayAsync(Ct), client == worker ? "materialliste" : null);
            foreach (var expected in new[]
            {
                "Randdämmstreifen 8 mm", "12", "Rolle", "09.12.2026", "für das Erdgeschoss", "RD-8", "Baustoffe Nord GmbH", "Bestellung",
                "PE-Folie 0,2 mm", "2,5", "Aus Lager bereitgestellt", "Lager",
                "Estrichzusatz Fließmittel", "Eimer", "EZ-30",
                "MATERIALLISTE", "BETRIEB", "BAUVORHABEN", "MFH Lindenstraße", "Lindenstraße 5", "LISTEN-NR.", "GEWERK / ABSCHNITT", "DATUM",
                "ERSTELLT VON", "NR.", "BEZEICHNUNG", "ART.-NR.", "MENGE", "EINHEIT", "LIEFERANT", "BESTELLT", "GELIEFERT", "LIEFERTERMIN",
                "LIEFERADRESSE / ABLADESTELLE", "ANSPRECHPARTNER VOR ORT", "HINWEISE", "Erstellt durch", "Geprüft / bestellt durch", "Blatt 1 von 1",
                "Dübel Größe 1", "Dübel Größe 8", "Pck", "nachbestellt",
            })
            {
                // Mehrzeilige Zellen: Wörter stehen je Textzeile, deshalb Wort für Wort.
                foreach (var word in expected.Split(' '))
                {
                    text.ShouldContain(word, customMessage: $"{expected}: {text}");
                }
            }

            text.ShouldNotContain("Keine Positionen");
            // Bestellt: nur die Zeile in der Bestellung ist angekreuzt.
            text.Split(' ', '\n').Count(w => w == MaterialListForm.Mark).ShouldBe(1);
        }
    }

    [Fact]
    public async Task MaterialList_Pdf_FillsTheFormFromMaterialMasterAndBauakte_AndPrintsAnEmptyForm()
    {
        var supplier = await SupplierAsync();
        var material = await MaterialAsync(supplier);
        var bauakte = await BauakteAsync("MFH Lindenstraße", "Lindenstraße 5");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
            var akte = await db.Set<EstrichOne.Api.Modules.Bauakten.Exports.Bauakte>().SingleAsync(b => b.Id == bauakte, Ct);
            akte.ChangeSiteContact("Herr Muster", "0123 456789", null);
            akte.ChangeSiteNotes("Zufahrt über den Hof, Kran nicht möglich.");
            await db.SaveChangesAsync(Ct);
        }

        // Ohne Zeilen: leeres Formular mit den Angaben der Bauakte zum Ausfüllen.
        using (var empty = await _admin.GetAsync($"/api/v1/material-requests/list.pdf?bauakteId={bauakte}", Ct))
        {
            empty.StatusCode.ShouldBe(HttpStatusCode.OK);
            var text = PdfText.Of(await empty.Content.ReadAsByteArrayAsync(Ct), "materialliste-leer");
            foreach (var expected in new[] { "MATERIALLISTE", "BEZEICHNUNG", "GELIEFERT", "MFH Lindenstraße", "Herr Muster", "0123 456789", "Zufahrt über den Hof",
                "Erstellt durch", "Blatt 1 von 1" })
            {
                text.ShouldContain(expected);
            }

            text.ShouldNotContain("Keine Positionen");
        }

        // Materialstamm: Artikelnummer und Lieferant, auch bevor bestellt ist; Notiz der Anforderung unter Hinweise.
        var id = Guid.CreateVersion7();
        await SendAsync<MaterialRequestResponse>(_admin, HttpMethod.Put, $"/api/v1/material-requests/{id}", new
        {
            id, bauakteId = bauakte, notes = "Lagerplatz vor der Garage", neededBy = "2026-12-14",
            lines = new[] { new { id = Guid.CreateVersion7(), materialId = material, description = "Randdämmstreifen 8 mm", quantity = 12, unit = "Rolle" } },
        });
        var delivered = Guid.CreateVersion7();
        await SendAsync<MaterialRequestLineResponse>(_admin, HttpMethod.Put, $"/api/v1/material-requests/lines/{delivered}",
            new { bauakteId = bauakte, description = "Estrichzusatz Fließmittel", quantity = 3, unit = "Eimer", status = "delivered" });
        using var response = await _admin.GetAsync($"/api/v1/material-requests/list.pdf?bauakteId={bauakte}", Ct);
        var pdf = await response.Content.ReadAsByteArrayAsync(Ct);
        var filled = PdfText.Of(pdf, "materialliste-stamm");
        foreach (var expected in new[] { "RD-8", "Baustoffe Nord GmbH", "Lagerplatz vor der Garage", "Zufahrt über den Hof", "14.12.2026", "Eimer" })
        {
            foreach (var word in expected.Split(' '))
            {
                filled.ShouldContain(word, customMessage: expected);
            }
        }

        // Geliefert: in beiden Spalten angekreuzt; durchgehend die Formularschrift Liberation Sans.
        filled.Split(' ', '\n').Count(w => w == MaterialListForm.Mark).ShouldBe(2);
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        document.GetPages().SelectMany(p => p.Letters).ShouldAllBe(l => (l.FontName ?? "").Contains("Liberation", StringComparison.Ordinal));
    }

    private async Task<int> FilesAsync(Guid bauakteId)
    {
        var files = (await _admin.GetFromJsonAsync<JsonArray>($"/api/v1/bauakten/{bauakteId}/files", Ct))!;
        return files.Count(f => f!["originalName"]?.GetValue<string>().StartsWith("Bestellung", StringComparison.Ordinal) == true);
    }
}
