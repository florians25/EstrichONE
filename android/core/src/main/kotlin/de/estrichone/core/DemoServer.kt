package de.estrichone.core

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import okhttp3.Interceptor
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Protocol
import okhttp3.Response
import okhttp3.ResponseBody.Companion.toResponseBody
import okio.Buffer
import java.time.Instant
import java.time.LocalDate

/**
 * Demomodus (wie LocalServer.swift auf iOS): Ein Server im App-Prozess beantwortet die API mit Beispieldaten. Nichts wird
 * gesendet. Die App nutzt denselben Client, dieselbe Synchronisation und dieselben Ansichten wie im Betrieb.
 * [content] liefert die Bilddaten der Beispielfotos (zeichnet die App).
 */
class DemoServer(private val content: (String) -> ByteArray? = { null }) : Interceptor {
    private val lock = Any()
    private val entities = LinkedHashMap<String, SyncChange>()
    private var version = 0
    private val uploaded = HashMap<String, ByteArray>()
    private val chat = DemoChat()
    private val notifications = DemoInbox()
    private val tickets = DemoTickets()
    private val inquiries = DemoInquiries()
    private val absences = DemoAbsences()
    private val fuel = DemoFuel()
    private val timesheets = DemoTimesheets()
    private val requests = DemoRequests()
    private val planning = DemoPlanning()
    private val calendar = DemoCalendar(DemoData.USER_ID)

    /** Störungen vorführen (Menü „Demo“). */
    @Volatile var backupDown = false
    @Volatile var archiveDown = false

    /** Wartezeit, bis das Original einer archivierten Datei „vom Archivserver“ kommt (Ladeanzeige sichtbar). */
    @Volatile var archiveDelayMillis = 1500L
    @Volatile var maintenance = false

    /** Schalter „Apps sperren“ der vorgeführten Wartung. */
    @Volatile var maintenanceLocksApps = true

    /** Demonutzer zusätzlich als IT-Bearbeiter (Recht helpdesk.agent) – Menü „Demo“ und Bildschirmfotos der Bearbeitung. */
    @Volatile var itAgent = false

    /** Demonutzer als Bauarbeiter (Standardrolle „Baustelle“): nur deren Rechte (mit Chat). Bildschirmfotos „…-bauarbeiter“. */
    @Volatile var siteWorker = false

    init {
        DemoData.changes().forEach { entities["${it.entityType}/${it.id}"] = it }
    }

    /** OkHttp-Client, dessen Anfragen dieser Server beantwortet. */
    fun client(): OkHttpClient = OkHttpClient.Builder().addInterceptor(this).build()

    override fun intercept(chain: Interceptor.Chain): Response {
        val request = chain.request()
        val path = request.url.encodedPath.removePrefix("/api/v1/")
        val query = (0 until request.url.querySize).associate { request.url.queryParameterName(it) to request.url.queryParameterValue(it) }
        val raw = request.body?.let { body -> Buffer().also { body.writeTo(it) }.readByteArray() }
        val body = raw?.takeIf { request.body?.contentType()?.subtype == "json" && it.isNotEmpty() }
            ?.let { runCatching { EstrichOneApi.json.parseToJsonElement(String(it, Charsets.UTF_8)) as? JsonObject }.getOrNull() }
            ?: JsonObject(emptyMap())
        val (status, payload) = archived(request.method, path, query) ?: synchronized(lock) { route(request.method, path, query, body, raw) }
        val bytes: ByteArray
        val type: String
        when (payload) {
            is ByteArray -> { bytes = payload; type = if (path.endsWith(".pdf") || path.contains(DemoData.PDF) || path.contains(DemoData.ACCEPTANCE_PDF)) "application/pdf" else "image/jpeg" }
            null -> { bytes = ByteArray(0); type = "application/json" }
            else -> { bytes = EstrichOneApi.json.encodeToString(JsonElement.serializer(), toJson(payload)).toByteArray(); type = "application/json" }
        }
        return Response.Builder().request(request).protocol(Protocol.HTTP_1_1).code(status).message("OK")
            .body(bytes.toResponseBody(type.toMediaType())).build()
    }

    /**
     * Original einer archivierten Datei: nach kurzer Wartezeit wie gewohnt, bei ausgefallenem Archivserver (Menü „Demo“)
     * 503 `ARCHIVE_UNAVAILABLE` wie in Betrieb. Vorschaustufen kommen sofort. Außerhalb der Sperre, damit nichts anderes wartet.
     */
    private fun archived(method: String, path: String, query: Map<String, String?>): Pair<Int, Any?>? {
        val parts = path.split('/')
        if (method != "GET" || parts.size != 3 || parts[0] != "files" || parts[2] != "content" || query["variant"] != null) return null
        if (parts[1].lowercase() !in DemoData.archivedFileIds) return null
        Thread.sleep(archiveDelayMillis)
        return if (archiveDown) problem(503, ArchivedFiles.UNAVAILABLE_CODE, ArchivedFiles.UNREACHABLE) else null
    }

    private fun problem(status: Int, code: String, detail: String) = status to json("status" to status, "title" to "Fehler", "detail" to detail, "code" to code)

    private fun route(method: String, path: String, query: Map<String, String?>, body: JsonObject, raw: ByteArray?): Pair<Int, Any?> {
        val now = Instant.now()
        if (maintenance && !path.startsWith("system/notices") && !path.startsWith("server-info") && !path.startsWith("auth")) {
            return problem(503, "MAINTENANCE", "Update auf Version 1.1. EstrichONE ist in Kürze wieder verfügbar.")
        }
        val parts = path.split('/')
        return when {
            path == "portal/me" -> 200 to DemoPortal.profile
            path == "portal/sites" -> 200 to DemoPortal.sites
            path.startsWith("portal/sites/") && path.endsWith("/content") -> content(DemoData.PDF)?.let { 200 to it } ?: problem(404, "NOT_FOUND", "Nicht gefunden")
            path.startsWith("portal/sites/") && path.endsWith("/messages") -> 201 to DemoPortal.message(body.str("text") ?: "")
            path.startsWith("portal/sites/") && path.endsWith("/files") -> 201 to DemoPortal.uploaded(query["name"] ?: "Foto.jpg")
            path.startsWith("portal/sites/") -> 200 to DemoPortal.detail(parts.getOrElse(2) { "" })
            path == "server-info" -> 200 to json("product" to "EstrichONE", "serverName" to "Demo-Betrieb", "serverVersion" to "1.0.0",
                "apiVersions" to listOf("v1"), "minClientVersion" to "1.0.0", "authMethods" to listOf("password"), "setupRequired" to false)
            path == "app-updates/check" -> 200 to json("platform" to (query["platform"] ?: "android"), "installedVersion" to (query["version"] ?: "1.0.0"),
                "serverVersion" to "1.0.0", "latestVersion" to (query["version"] ?: "1.0.0"), "minimumVersion" to "1.0.0", "status" to "current",
                "download" to json("kind" to "none"), "releaseNotes" to emptyList<Any>())
            path == "app-updates/release-notes" -> 200 to emptyList<Any>()
            path == "release-notes/whats-new" -> 200 to json("serverVersion" to "1.0.0", "lastSeenVersion" to "1.0.0", "notes" to emptyList<Any>())
            path == "release-notes" -> 200 to listOf(json("version" to "1.0.0", "title" to "EstrichONE 1.0.0", "sections" to listOf(
                json("title" to "Apps", "items" to listOf("**Demo:** Beispieldaten zum Ausprobieren, nichts wird gesendet.")))))
            path == "release-notes/seen" -> 204 to null
            path == "auth/login" || path == "auth/refresh" -> 200 to json(
                "accessToken" to "demo-access", "accessTokenExpiresAt" to ApiDate.format(now.plusSeconds(900)), "refreshToken" to "demo-refresh",
                "refreshTokenExpiresAt" to ApiDate.format(now.plusSeconds(86_400 * 30)),
                "user" to mapOf("id" to DemoData.USER_ID, "displayName" to DemoData.USER_NAME, "userName" to "m.huber", "email" to "m.huber@example.com"),
                "mustChangePassword" to false)
            path == "auth/logout" || path == "auth/change-password" -> 204 to null
            path.startsWith("devices/") -> 200 to json("id" to "0193a1b2-de00-7000-8000-0000000dddd1", "name" to "Telefon von Max", "kind" to "personal",
                "status" to "active", "model" to "Pixel", "osVersion" to "16", "appVersion" to "1.0.0")
            path == "auth/sessions" -> 200 to listOf(
                mapOf("id" to "s1", "client" to "android", "clientName" to "Telefon von Max", "deviceBound" to true, "createdAt" to ApiDate.format(now.minusSeconds(86_400 * 3)),
                    "lastSeenAt" to ApiDate.format(now), "current" to true),
                mapOf("id" to "s2", "client" to "web", "clientName" to "Chrome unter Windows", "deviceBound" to false,
                    "createdAt" to ApiDate.format(now.minusSeconds(86_400)), "lastSeenAt" to ApiDate.format(now.minusSeconds(7200)), "current" to false))
            path == "auth/two-factor" -> 200 to json("enabled" to false, "recoveryCodesRemaining" to 0, "requiredByPolicy" to false)
            path == "access/me/permissions" && siteWorker -> 200 to SITE_WORKER_PERMISSIONS
            path == "access/me/permissions" -> 200 to listOf("bauakten.read", "bauakten.create", "bauakten.edit", "diary.write", "notes.write", "files.upload", "work.edit",
                "contacts.read", "contacts.edit", "chat.use", "absence.request", "absence.approve", "fuel.record", "planning.read", "planning.manage", "calendar.read", "calendar.edit",
                "invoices.read", "invoices.assign", "lexware.open", "materials.request", "materials.read", "materials.manage", "timesheets.edit", "timesheets.release", "timesheets.piecework", CustomerMailDraft.PERMISSION) + (if (itAgent) listOf("helpdesk.agent") else emptyList())
            // Module: alles an wie ohne Antwort; Lexware Office ist im Demomodus eingeschaltet (Block in der Bauakte, Prüfung beim Anlegen).
            path == "settings/modules" -> 200 to json("version" to 1, "lexwareSyncDefault" to true,
                "modules" to listOf(mapOf("key" to "lexware", "enabled" to true, "core" to false)))
            path == "settings" -> 200 to json("settings" to json("bauakte" to json("warnMissingInspection" to true),
                // Einladungen und Zusagen wie ab Werk aus: Teilnehmer sind zugeordnete Personen.
                "calendar" to json("invitationsEnabled" to false)), "version" to 1)
            path == "bauakten/mine" -> 200 to json("ids" to emptyList<String>())
            path == "weather/today" -> 200 to json("condition" to "partlyCloudy", "text" to "Teils bewölkt", "temperature" to 7, "low" to 3, "high" to 9,
                "rainChance" to 30, "place" to "Landshut", "source" to "Deutscher Wetterdienst")
            path == "sync/push" -> 200 to push(body)
            path == "sync/pull" -> 200 to json("changes" to entities.values.map { EstrichOneApi.json.encodeToJsonElement(SyncChange.serializer(), it) },
                "cursor" to "demo-$version", "hasMore" to false,
                "visibleBauakteIds" to entities.values.filter { it.entityType == EntityTypes.BAUAKTE && !it.deleted }.map { it.id })
            path == "sync/snapshot" -> {
                val ids = body.strings("bauakteIds").map { it.lowercase() }.toSet()
                200 to json("changes" to entities.values.filter { c -> c.id in ids || (c.data as? JsonObject)?.str("bauakteId") in ids }
                    .map { EstrichOneApi.json.encodeToJsonElement(SyncChange.serializer(), it) }, "missing" to emptyList<String>())
            }
            parts.size == 3 && parts[0] == "files" && parts[2] == "upload-status" -> 200 to json("id" to parts[1], "receivedBytes" to (uploaded[parts[1]]?.size ?: 0),
                "sizeBytes" to 0, "state" to if (uploaded.containsKey(parts[1])) "stored" else "pending")
            parts.size == 3 && parts[0] == "files" && parts[2] == "content" && method == "PUT" -> {
                uploaded[parts[1]] = raw ?: ByteArray(0)
                entities["file/${parts[1]}"]?.let { c ->
                    entities["file/${parts[1]}"] = c.copy(data = (c.data as JsonObject).merged(mapOf("state" to JsonPrimitive("stored"))))
                }
                200 to json("id" to parts[1], "state" to "stored")
            }
            parts.size == 3 && parts[0] == "files" && parts[2] == "content" -> (uploaded[parts[1]] ?: content(parts[1]))?.let { 200 to it }
                ?: problem(404, "NOT_FOUND", "Datei nicht gefunden")
            path.startsWith("bauakten/") && path.endsWith("/members/me") -> 200 to emptyList<String>()
            // Per E-Mail senden: Empfänger, Vorlagen und Anhänge wie vom Server; die Demo sendet nichts.
            parts.size == 4 && parts[0] == "bauakten" && parts[2] == "mail" && parts[3] == "compose" -> 200 to DemoData.mailCompose()
            parts.size == 3 && parts[0] == "bauakten" && parts[2] == "mail" && method == "POST" ->
                200 to json("outcome" to "queued", "mailId" to EstrichOneApi.newId())
            // Lexware Office (nur lesend): Daten des verknüpften Kontakts und Belege der Bauakte, Beleg-PDF, Prüfung beim Anlegen.
            parts.size == 3 && parts[0] == "bauakten" && parts[2] == "lexware" -> 200 to DemoData.lexware(parts[1])
            parts.size == 4 && parts[0] == "bauakten" && parts[2] == "lexware" && parts[3] == "candidates" -> 200 to DemoData.lexwareCandidates(parts[1])
            parts.size == 6 && parts[0] == "bauakten" && parts[2] == "lexware" && parts[5] == "document" ->
                if (parts[4].endsWith("-entwurf")) problem(409, "LEXWARE_NO_DOCUMENT", Lexware.DRAFT_HINT)
                else content(DemoData.PDF)?.let { 200 to it } ?: problem(404, "NOT_FOUND", "Nicht gefunden")
            path == "lexware/contacts/check" -> 200 to DemoData.lexwareCheck(body["name"]?.toString().orEmpty())
            // Lexware Office am Kunden: Verknüpfung, Abgleich und Belege; Aktionen ändern in der Demo nichts.
            path == "lexware/status" -> 200 to json("enabled" to true, "configured" to true, "canRead" to true, "canAssign" to true, "canManage" to false,
                "syncDefault" to true, "canOpen" to true, "canImport" to false)
            parts.size == 3 && parts[0] == "lexware" && parts[1] == "customers" -> 200 to DemoData.customerLexware(parts[2])
            parts.size == 4 && parts[0] == "lexware" && parts[1] == "customers" && parts[3] == "vouchers" -> 200 to DemoData.customerLexwareVouchers(parts[2])
            parts.size == 6 && parts[0] == "lexware" && parts[1] == "customers" && parts[5] == "document" ->
                if (parts[4].endsWith("-entwurf")) problem(409, "LEXWARE_NO_DOCUMENT", Lexware.DRAFT_HINT)
                else content(DemoData.PDF)?.let { 200 to it } ?: problem(404, "NOT_FOUND", "Nicht gefunden")
            parts.size == 4 && parts[0] == "lexware" && parts[1] == "customers" && parts[3] == "link" && method == "DELETE" -> 204 to null
            parts.size == 5 && parts[0] == "lexware" && parts[1] == "customers" && method == "POST" -> 200 to DemoData.customerLexware(parts[2])
            path.startsWith("bauakten/") && path.endsWith(".pdf") -> content(DemoData.PDF)?.let { 200 to it } ?: problem(404, "NOT_FOUND", "Nicht gefunden")
            path == "planning/mine" -> 200 to DemoData.myPlanning(LocalDate.parse(query["from"] ?: LocalDate.now(Dates.zone).toString()))
            path.startsWith("planning/dispatch/") -> 200 to DemoData.dispatch(parts.last())
            path == "planning/today" -> 200 to planning.today(query["day"] ?: LocalDate.now(Dates.zone).toString())
            path == "calendar/search" -> 200 to calendar.search(query["q"].orEmpty())
            path.startsWith("calendar/") -> calendar.handle(method, path, body) ?: problem(404, "NOT_FOUND", "Im Demomodus nicht verfügbar.")
            path.startsWith("planning/") -> planning.handle(method, parts, body) ?: problem(404, "NOT_FOUND", "Im Demomodus nicht verfügbar.")
            path == "system/notices" -> 200 to if (maintenance) json("announcements" to emptyList<String>(), "maintenance" to mapOf("active" to true,
                "message" to "Update auf Version 1.1. EstrichONE ist in Kürze wieder verfügbar.", "startsAt" to ApiDate.format(now.minusSeconds(120)),
                "endsAt" to ApiDate.format(now.plusSeconds(20 * 60)), "adminsMayWork" to true, "lockApps" to maintenanceLocksApps), "serverTime" to ApiDate.format(now)) else DemoData.notices(now)
            path == "system/health-banner" -> 200 to health(now)
            path == "notifications" -> 200 to notifications.inbox(now)
            path == "notifications/read-all" -> 200 to json("count" to notifications.readAll())
            path == "notifications/preferences" -> 200 to if (method == "PUT") notifications.save(body) else notifications.preferences()
            parts.size == 3 && parts[0] == "notifications" && parts[2] == "read" -> { notifications.markRead(parts[1]); 204 to null }
            parts.size == 3 && parts[0] == "notifications" && parts[2] == "unread" -> { notifications.markRead(parts[1], read = false); 204 to null }
            parts.size == 2 && parts[0] == "notifications" && method == "DELETE" -> { notifications.delete(parts[1]); 204 to null }
            path.startsWith("notifications/devices") -> 204 to null
            path.startsWith("chat/") -> chat.handle(method, path.removePrefix("chat/"), query, body, raw, content)
            parts.firstOrNull() == "calls" || parts.firstOrNull() == "inquiries" -> inquiries.handle(method, parts, query, body)
            parts.size == 3 && parts[0] == "timesheets" && parts[2] == "pdf" -> content(DemoData.PDF)?.let { 200 to it } ?: problem(404, "NOT_FOUND", "Nicht gefunden")
            parts.firstOrNull() == "timesheets" -> timesheets.handle(method, parts, query, body)
            path.startsWith("hr/") -> absences.handle(method, path, query, body)
            path == "material-orders/catalog" -> 200 to requests.catalog()
            path == "material-requests" -> 200 to requests.list(query["bauakteId"])
            path == "material-requests/lines" -> 200 to requests.overview(query["status"])
            path == "material-requests/lines/decide" -> 200 to requests.decide(body)
            path == "material-requests/merchants" -> 200 to listOf("Baustoffhandel Muster", "Kieswerk Muster", "Dämmstoffe Muster")
            path == "material-requests/list.pdf" -> content(DemoData.PDF)?.let { 200 to it } ?: problem(404, "NOT_FOUND", "Nicht gefunden")
            path == "fuel-receipts/options" -> 200 to fuel.options()
            path == "fuel-receipts/mine" -> 200 to fuel.mine()
            path == "tickets/mine" -> 200 to tickets.list()
            path == "tickets" && method == "GET" -> 200 to tickets.list(query["filter"])
            path == "tickets/on-behalf" -> 201 to tickets.createOnBehalf(body)
            path == "helpdesk/agents" -> 200 to tickets.agents()
            path == "helpdesk/groups" -> 200 to tickets.groups()
            path == "helpdesk/responses" -> 200 to tickets.responses()
            path == "helpdesk/reporters" -> 200 to tickets.reporters(query["q"])
            parts.size == 2 && parts[0] == "files" && method == "GET" -> 200 to json("id" to parts[1], "originalName" to
                (DemoData.photos.firstOrNull { it.id == parts[1] }?.let { "${it.caption}.jpg" } ?: "Anhang.pdf"),
                "contentType" to if (DemoData.photos.any { it.id == parts[1] }) "image/jpeg" else "application/pdf", "sizeBytes" to 412_000)
            path == "tickets" && method == "POST" -> 200 to tickets.create(body)
            path == "tickets/device" -> 200 to json("number" to "T-2026-0031")
            path == "helpdesk/options" -> 200 to tickets.options()
            path == "helpdesk/articles/suggest" -> 200 to tickets.suggest(query["q"])
            parts.size == 3 && parts[0] == "helpdesk" && parts[1] == "articles" -> tickets.article(parts[2])?.let { 200 to it }
                ?: problem(404, "NOT_FOUND", "Artikel nicht gefunden")
            parts.size >= 2 && parts[0] == "tickets" -> tickets.handle(method, parts, body)
            path == "company" -> 200 to json("name" to "Estrichbau Muster GmbH", "phone" to "0871 555 0100")
            path == "directory/users" -> 200 to absences.directory()
            else -> problem(404, "NOT_FOUND", "Im Demomodus nicht verfügbar.")
        }
    }

    private fun health(now: Instant): JsonObject {
        val banners = mutableListOf<Map<String, Any?>>()
        if (backupDown) banners += mapOf("key" to "backup", "severity" to "critical",
            "text" to "Backup-Ziel nicht erreichbar. Letzte erfolgreiche Sicherung: ${Dates.dateTime(now.minusSeconds(31 * 3600))} Uhr. Bitte informieren Sie umgehend die Administration.")
        if (archiveDown) banners += mapOf("key" to "archive", "severity" to "warning",
            "text" to "Archivserver nicht erreichbar. Letzte Archivierung: ${Dates.dateTime(now.minusSeconds(9 * 86_400))} Uhr. Bitte informieren Sie die Administration.")
        return json("backup" to mapOf("configured" to true, "reachable" to !backupDown), "archive" to mapOf("configured" to true, "reachable" to !archiveDown),
            "banners" to banners, "checkedAt" to ApiDate.format(now))
    }

    /** Operationen übernehmen wie der Server: Datensatz anlegen bzw. Felder ändern, Bauakten bekommen eine Nummer. */
    private fun push(body: JsonObject): JsonObject {
        val results = (body.arr("operations") ?: JsonArray(emptyList())).mapNotNull { it as? JsonObject }.map { op ->
            val type = op.str("type") ?: ""
            if (type.startsWith("materialRequestLine.")) {
                requests.apply(type, (op.str("entityId") ?: "").lowercase(), op.obj("payload") ?: JsonObject(emptyMap()))
                return@map json("opId" to op.str("opId"), "status" to "applied", "version" to 1)
            }
            if (type.startsWith("calendarEvent.")) {
                calendar.apply(type, (op.str("entityId") ?: "").lowercase(), op.obj("payload") ?: JsonObject(emptyMap()))
                return@map json("opId" to op.str("opId"), "status" to "applied", "version" to 1)
            }
            if (type == "fuelReceipt.create") {
                val created = fuel.add((op.str("entityId") ?: "").lowercase(), op.obj("payload") ?: JsonObject(emptyMap()))
                return@map json("opId" to op.str("opId"), "status" to "applied", "version" to 1, "entity" to created)
            }
            val entityType = EntityTypes.fromOperation(type) ?: return@map json("opId" to op.str("opId"), "status" to "rejected", "code" to "UNKNOWN_OPERATION")
            val id = (op.str("entityId") ?: "").lowercase()
            val key = "$entityType/$id"
            val payload = op.obj("payload") ?: JsonObject(emptyMap())
            version++
            val existing = entities[key]?.data as? JsonObject
            val action = type.substringAfter('.')
            val entity: JsonObject? = when {
                action == "delete" -> { entities[key] = SyncChange(entityType, id, true, null); null }
                action == "create" || action == "announce" -> {
                    var data = payload.merged(mapOf("id" to JsonPrimitive(id), "version" to JsonPrimitive(1)))
                    if (entityType == EntityTypes.BAUAKTE) {
                        val count = entities.values.count { it.entityType == EntityTypes.BAUAKTE }
                        data = data.merged(mapOf("number" to JsonPrimitive("2026-%03d".format(48 + count - 6)), "status" to JsonPrimitive("planned")))
                    }
                    if (entityType == EntityTypes.NOTE) data = data.merged(mapOf("isPinned" to (payload["pinned"] ?: JsonPrimitive(false))))
                    if (entityType == EntityTypes.FILE) data = data.merged(mapOf("state" to JsonPrimitive("pending")))
                    // Unterschrift wie der Server: nur Merkmal und Name in den Daten, das Bild bleibt im Eintrag auf dem Server.
                    if (entityType == EntityTypes.DIARY && payload["signature"] is JsonObject) data = data.merged(mapOf("signature" to JsonNull,
                        "hasSignature" to JsonPrimitive(true), "signedByName" to (payload.obj("signature")?.get("name") ?: JsonNull)))
                    data
                }
                action == "setStatus" -> (existing ?: JsonObject(emptyMap())).merged(
                    mapOf("status" to (payload["status"] ?: JsonNull), "phase" to (payload["phase"] ?: JsonNull)))
                action == "update" && entityType == EntityTypes.NOTE -> (existing ?: JsonObject(emptyMap())).merged(
                    payload.mapKeys { if (it.key == "pinned") "isPinned" else it.key })
                else -> {
                    val changes = payload.obj("changes") ?: JsonObject(emptyMap())
                    var data = (existing ?: JsonObject(emptyMap())).merged(changes)
                    // Wie der Server: „Erstbegehung nicht erforderlich“ mit Name und Zeitpunkt.
                    val waived = changes.bool("initialInspectionWaived")
                    if (entityType == EntityTypes.BAUAKTE && waived != null) {
                        data = data.merged(if (waived) {
                            mapOf("initialInspectionWaivedByName" to JsonPrimitive("Max Huber"),
                                "initialInspectionWaivedAt" to JsonPrimitive(ApiDate.format(java.time.Instant.now())))
                        } else {
                            mapOf("initialInspectionWaivedByName" to JsonNull, "initialInspectionWaivedAt" to JsonNull, "initialInspectionWaivedReason" to JsonNull)
                        })
                    }
                    data
                }
            }
            if (entity != null) {
                val withVersion = entity.merged(mapOf("version" to JsonPrimitive((existing?.long("version") ?: 0) + 1)))
                entities[key] = SyncChange(entityType, id, false, withVersion)
                json("opId" to op.str("opId"), "status" to "applied", "version" to withVersion.long("version"), "entity" to withVersion)
            } else {
                json("opId" to op.str("opId"), "status" to "applied")
            }
        }
        return json("results" to results)
    }
}

/** Postfach im Demomodus (wie DemoNotifications.swift). */
private class DemoInbox {
    private data class Item(val id: String, val category: String, val urgency: String, val title: String, val body: String, val link: String?,
        val minutesAgo: Long, var read: Boolean, val objectType: String? = null, val sender: String? = null)

    /** Wie der Server sie schickt (Kategorien und Links aus backend/src, gleich wie DemoNotifications.swift). */
    private val items = mutableListOf(
        Item("0193a1b2-de00-7000-8000-00000000a001", "planning", "high", "Plan für morgen freigegeben",
            "Kolonne Huber: 07:30 Praxis Dr. Maier, 10:30 EFH Schneider.", "/planung/wer-faehrt-wohin", 12, false),
        Item("0193a1b2-de00-7000-8000-00000000a010", "chat", "normal", "Neue Nachricht von Sabine Wagner", "Büro, 2 neue Nachrichten",
            "/chat/${DemoChat.OFFICE}", 14, false),
        Item("0193a1b2-de00-7000-8000-00000000a011", "work", "high", "Mangel zugewiesen", "Riss im Flur prüfen, 2026-038 EFH Schneider",
            "/bauakten/${DemoData.EFH}", 25, false, objectType = "workItem"),
        Item("0193a1b2-de00-7000-8000-00000000a002", "ticket", "normal", "Antwort zum Ticket", "T-2026-0007, Bitte die App im WLAN öffnen und den Abgleich abwarten.",
            "/it-center/helpdesk/${DemoData.TICKET}", 47, false),
        Item("0193a1b2-de00-7000-8000-00000000a012", "bauakte", "normal", "Neue Notiz von Sabine Wagner", "2026-038 EFH Schneider, Fotos der Dämmung vor dem Einbau",
            "/bauakten/${DemoData.EFH}", 70, false),
        Item("0193a1b2-de00-7000-8000-00000000a013", "approval", "normal", "Dokument zur Genehmigung", "Aufmaß Haus B, 2026-044 MFH Isarpark",
            "/bauakten/${DemoData.ISARPARK}", 110, true),
        Item("0193a1b2-de00-7000-8000-00000000a003", "message", "normal", "Pumpe 2 ab Montag später",
            "Ab Montag Abholung der Pumpe 2 erst ab 6:45 Uhr am Lager. Bitte die Touren entsprechend planen und Material am Vortag laden.",
            null, 180, false, sender = "Sabine Wagner"),
        Item("0193a1b2-de00-7000-8000-00000000a014", "bauakte", "normal", "Abnahme unterschrieben", "Kindergarten Sonnenschein, ohne Mängel",
            "/bauakten/${DemoData.KITA}", 300, true),
        Item("0193a1b2-de00-7000-8000-00000000a015", "absence", "low", "Urlaubsantrag genehmigt", "Mo 16.11. bis Fr 20.11., 5 Tage", "/personal/urlaub", 60 * 26, true),
        Item("0193a1b2-de00-7000-8000-00000000a004", "bauakte", "normal", "Bauakte zugewiesen", "2026-044, MFH Isarpark, Haus B",
            "/bauakten/${DemoData.ISARPARK}", 60 * 28, true),
        Item("0193a1b2-de00-7000-8000-00000000a016", "system", "normal", "Wartung angekündigt", "Samstag 6:00 bis 7:30 Uhr, EstrichONE nicht erreichbar",
            null, 60 * 50, true),
        Item("0193a1b2-de00-7000-8000-00000000a005", "deadline", "low", "Frist endet morgen", "CM-Messung Behandlungsraum 2, Praxis Dr. Maier",
            "/bauakten/${DemoData.PRAXIS}", 60 * 75, true),
        Item("0193a1b2-de00-7000-8000-00000000a017", "planning", "normal", "Planänderung für Donnerstag", "Halle Weber: Beginn 8:00 statt 7:00 Uhr.",
            "/planung/wer-faehrt-wohin", 60 * 24 * 8, true),
        Item("0193a1b2-de00-7000-8000-00000000a018", "ticket", "low", "Ticket erledigt", "T-2026-0004, Tablet-Halterung in Fahrzeug 3 getauscht",
            "/it-center/helpdesk/${DemoData.TICKET}", 60 * 24 * 12, true),
    )

    private val preferences = mutableListOf(
        Triple("bauakte.assigned", "Bauakten", "Bauakte zugewiesen"), Triple("bauakte.comment", "Bauakten", "Neue Notiz in meiner Bauakte"),
        Triple("acceptance.signed", "Bauakten", "Abnahme unterschrieben"), Triple("work.assigned", "Aufgaben", "Aufgabe oder Mangel zugewiesen"),
        Triple("deadline.due", "Aufgaben", "Fristen"), Triple("planning.released", "Planung", "Plan freigegeben"),
        Triple("planning.changed", "Planung", "Planänderung für mich"), Triple("chat.message", "Chat", "Neue Chatnachricht"),
        Triple("office.message", "System", "Nachricht aus dem Büro"),
    ).map { (event, group, label) -> mutableMapOf<String, Any?>("event" to event, "group" to group, "label" to label, "description" to "",
        "adminOnly" to false, "mandatory" to (event == "office.message"), "delivery" to "push") }

    fun inbox(now: Instant) = json(
        "items" to items.map {
            mapOf("id" to it.id, "category" to it.category, "urgency" to it.urgency, "title" to it.title, "body" to it.body, "link" to it.link,
                "objectType" to it.objectType, "objectId" to null, "senderName" to it.sender, "createdAt" to ApiDate.format(now.minusSeconds(it.minutesAgo * 60)),
                "readAt" to if (it.read) ApiDate.format(now.minusSeconds(it.minutesAgo * 60 - 300)) else null)
        },
        "unreadCount" to items.count { !it.read },
    )

    fun markRead(id: String, read: Boolean = true) { items.firstOrNull { it.id == id }?.read = read }
    fun delete(id: String) { items.removeAll { it.id == id } }
    fun readAll(): Int { items.forEach { it.read = true }; return 0 }
    fun preferences() = json("items" to preferences)
    fun save(body: JsonObject): JsonObject {
        body.arr("items")?.mapNotNull { it as? JsonObject }?.forEach { change ->
            preferences.firstOrNull { it["event"] == change.str("event") }?.let { if (it["mandatory"] != true || change.str("delivery") != "off") it["delivery"] = change.str("delivery") }
        }
        return preferences()
    }
}

/** Meldungen an die IT im Demomodus (wie DemoHelpdesk.swift): Verlauf, Lösung, Bewertung, Unterkategorien, Anleitungen. */
private class DemoTickets {
    private data class Ticket(val id: String, val number: String, val title: String, val description: String?, var category: String, var status: String,
        val minutesAgo: Long, val comments: MutableList<Triple<String, String, Long>>, var resolution: String? = null, var rating: Int? = null,
        var priority: String = "normal", var subcategory: String? = null, var assignee: String? = IT_SUPPORT, var group: String? = GROUP_IT,
        val attachments: Map<Int, List<String>> = emptyMap(), val reporter: String = DemoData.USER_NAME, val channel: String = "selfService",
        val internal: MutableSet<Int> = mutableSetOf())

    companion object {
        const val IT_SUPPORT = "0193a1b2-de00-7000-8000-00000000f001"
        const val IT_ANNA = "0193a1b2-de00-7000-8000-00000000f002"
        const val GROUP_IT = "0193a1b2-de00-7000-8000-00000000f101"
        const val GROUP_OFFICE = "0193a1b2-de00-7000-8000-00000000f102"
        private val agentNames = mapOf(IT_SUPPORT to "IT-Support", IT_ANNA to "Anna Lechner", DemoData.USER_ID to DemoData.USER_NAME)
        private val groupNames = mapOf(GROUP_IT to "IT", GROUP_OFFICE to "Büro")
        private val subNames = mapOf("0193a1b2-de00-7000-8000-00000000e101" to "Fotos und Dokumente", "0193a1b2-de00-7000-8000-00000000e102" to "Drucker",
            "0193a1b2-de00-7000-8000-00000000e103" to "Telefon")
    }

    private var counter = 0
    private val tickets = mutableListOf(
        Ticket(DemoData.TICKET, "T-2026-0007", "Fotos werden nicht übertragen", "Seit gestern bleiben Fotos auf „Wird übertragen“ stehen.", "sync",
            "waitingForReporter", 60 * 26, mutableListOf(
                Triple("IT-Support", "Danke für die Meldung. Welche App-Version ist installiert? Sie steht unter Einstellungen > Info.", 60L * 24),
                Triple(DemoData.USER_NAME, "Version 1.0.0, Pixel 8. Betroffen sind nur Fotos von heute früh.", 60L * 23),
                Triple("IT-Support", "Bitte einmal die App öffnen und im WLAN warten, bis die Synchronisation fertig ist. Klappt es dann?", 35L),
            ), priority = "high", subcategory = "0193a1b2-de00-7000-8000-00000000e101",
            attachments = mapOf(1 to listOf("0193a1b2-de00-7000-8000-00000000a003"), 2 to listOf(DemoData.PDF))),
        Ticket("0193a1b2-de00-7000-8000-00000000c004", "T-2026-0004", "Zugang für neuen Mitarbeiter", "Jonas Wirth braucht einen Zugang für die App.", "access",
            "resolved", 60 * 24 * 6, mutableListOf(Triple("IT-Support", "Zugang ist eingerichtet, Einladung ging per E-Mail raus.", 60L * 24 * 5)),
            resolution = "Konto angelegt, Zugangsbrief per E-Mail verschickt."),
        Ticket("0193a1b2-de00-7000-8000-00000000c005", "T-2026-0011", "Drucker im Büro druckt nur leere Seiten", "Etagendrucker 1. OG zieht Papier ein, druckt aber nichts.",
            "officeIt", "waitingForSupport", 60 * 5, mutableListOf(
                Triple("IT-Support", "Welche Meldung zeigt das Display des Druckers?", 60L * 3),
                Triple("Sabine Wagner", "„Toner fast leer“, neuer Toner ist aber drin.", 25L),
            ), priority = "high", subcategory = "0193a1b2-de00-7000-8000-00000000e102", assignee = DemoData.USER_ID, reporter = "Sabine Wagner"),
        Ticket("0193a1b2-de00-7000-8000-00000000c006", "T-2026-0012", "Tablet Kolonne Kaya: Display gesprungen", "Beim Abladen heruntergefallen.",
            "deviceDefect", "new", 18, mutableListOf(), priority = "urgent", assignee = null, group = null, reporter = "Emre Kaya"),
    )

    private fun summary(t: Ticket, now: Instant = Instant.now()) = mapOf(
        "id" to t.id, "number" to t.number, "title" to t.title, "category" to t.category, "status" to t.status, "reporterBlocked" to false,
        "priority" to t.priority, "subcategoryId" to t.subcategory, "subcategoryName" to t.subcategory?.let { subNames[it] }, "rating" to t.rating,
        "assigneeUserId" to t.assignee, "assigneeName" to t.assignee?.let { agentNames[it] }, "groupId" to t.group, "groupName" to t.group?.let { groupNames[it] },
        "reporterDisplayName" to t.reporter, "channel" to t.channel, "createdByName" to if (t.channel != "selfService") DemoData.USER_NAME else null,
        "createdAt" to ApiDate.format(now.minusSeconds(t.minutesAgo * 60)),
        "lastActivityAt" to ApiDate.format(now.minusSeconds((t.comments.lastOrNull()?.third ?: t.minutesAgo) * 60)),
        "hasUnread" to (t.status == "waitingForReporter"),
    )

    private fun detail(t: Ticket): JsonObject {
        val now = Instant.now()
        val at = { minutes: Long -> ApiDate.format(now.minusSeconds(minutes * 60)) }
        val comments = t.comments.mapIndexed { i, (author, text, minutes) ->
            mapOf("id" to "${t.id}-$i", "authorName" to author, "authorUserId" to if (author == DemoData.USER_NAME) DemoData.USER_ID else null,
                "text" to text, "isInternal" to false, "createdAt" to at(minutes))
        }
        val timeline = buildList {
            add(mapOf("id" to "${t.id}-c", "at" to at(t.minutesAgo), "kind" to "created",
                "actorUserId" to if (t.reporter == DemoData.USER_NAME || t.channel != "selfService") DemoData.USER_ID else null,
                "actorName" to if (t.channel == "selfService") t.reporter else DemoData.USER_NAME,
                "summary" to if (t.channel == "selfService") "${t.reporter} hat das Problem gemeldet"
                    else "${DemoData.USER_NAME} hat die Meldung von ${t.reporter} aufgenommen (${ticketChannelLabel(t.channel)})",
                "text" to t.description, "isReporter" to true))
            add(mapOf("id" to "${t.id}-a", "at" to at(t.minutesAgo - 20), "kind" to "assignee", "actorName" to "IT-Support", "summary" to "Zugewiesen an IT-Support"))
            t.comments.forEachIndexed { i, (author, text, minutes) ->
                val note = i in t.internal
                add(mapOf("id" to "${t.id}-$i", "at" to at(minutes), "kind" to if (note) "note" else "comment", "actorName" to author,
                    "actorUserId" to if (author == DemoData.USER_NAME) DemoData.USER_ID else null,
                    "summary" to if (note) "$author hat eine interne Notiz geschrieben" else "$author hat geantwortet", "text" to text,
                    "isInternal" to note, "isReporter" to (author == t.reporter), "attachmentFileIds" to t.attachments[i].orEmpty()))
            }
            if (t.resolution != null) add(mapOf("id" to "${t.id}-r", "at" to at(60L * 24 * 5 - 5), "kind" to "status", "actorName" to "IT-Support",
                "summary" to "Status: In Bearbeitung → Gelöst", "text" to t.resolution))
            t.rating?.let { add(mapOf("id" to "${t.id}-s", "at" to at(0), "kind" to "rating", "actorName" to DemoData.USER_NAME,
                "summary" to "Bewertung: $it von 5 Sternen")) }
        }
        return json("summary" to summary(t, now), "description" to t.description, "resolution" to t.resolution, "attachmentFileIds" to emptyList<String>(),
            "comments" to comments, "timeline" to timeline, "rating" to t.rating, "canRate" to (t.status == "resolved" || t.status == "closed"),
            "articles" to if (t.category == "sync") listOf(mapOf("id" to "0193a1b2-de00-7000-8000-00000000e001", "title" to "Fotos werden nicht übertragen",
                "isPublished" to true)) else emptyList())
    }

    fun list(filter: String? = null) = tickets.filter { t ->
        val open = t.status != "resolved" && t.status != "closed"
        when (filter) {
            null -> t.reporter == DemoData.USER_NAME
            "mine" -> open && t.assignee == DemoData.USER_ID
            "unassigned" -> open && t.assignee == null
            "overdue" -> open && t.priority == "urgent"
            "support" -> t.status == "waitingForSupport"
            "waiting" -> t.status == "waitingForReporter"
            "open" -> open
            else -> true
        }
    }.map { summary(it) }

    fun options() = json("ratingEnabled" to true, "suggestArticles" to true, "categories" to listOf(
        mapOf("key" to "sync", "name" to "Synchronisation", "subcategories" to listOf(mapOf("id" to "0193a1b2-de00-7000-8000-00000000e101", "category" to "sync",
            "name" to "Fotos und Dokumente"))),
        mapOf("key" to "officeIt", "name" to "Drucker/Büro-IT", "subcategories" to listOf(
            mapOf("id" to "0193a1b2-de00-7000-8000-00000000e102", "category" to "officeIt", "name" to "Drucker"),
            mapOf("id" to "0193a1b2-de00-7000-8000-00000000e103", "category" to "officeIt", "name" to "Telefon"))),
    ))

    fun suggest(q: String?) = if (q?.contains("foto", ignoreCase = true) == true) listOf(mapOf("id" to "0193a1b2-de00-7000-8000-00000000e001",
        "title" to "Fotos werden nicht übertragen", "excerpt" to "WLAN prüfen, unter Mehr › Synchronisation „Jetzt abgleichen“ tippen …", "category" to "sync"))
    else emptyList()

    fun agents() = listOf(IT_SUPPORT, IT_ANNA, DemoData.USER_ID).map { mapOf("id" to it, "displayName" to agentNames[it], "openTickets" to 3) }

    fun groups() = groupNames.map { (id, name) -> mapOf("id" to id, "name" to name, "isActive" to true, "memberUserIds" to emptyList<String>()) }

    fun responses() = listOf(
        mapOf("id" to "0193a1b2-de00-7000-8000-00000000f201", "name" to "Begrüßung", "text" to "Hallo {Vorname},\n\ndanke für Ihre Meldung {Ticket}. Wir kümmern uns darum.",
            "isPersonal" to false),
        mapOf("id" to "0193a1b2-de00-7000-8000-00000000f202", "name" to "Abgleich im WLAN", "text" to "Bitte die App im WLAN öffnen und unter Mehr › Synchronisation „Jetzt abgleichen“ tippen.",
            "category" to "sync", "isPersonal" to false),
    )

    fun reporters(q: String?) = listOf("Lukas Brandl" to "l.brandl", "Jonas Wirth" to "j.wirth", "Sabine Wagner" to "s.wagner")
        .filter { q.isNullOrBlank() || it.first.contains(q, ignoreCase = true) || it.second.contains(q, ignoreCase = true) }
        .mapIndexed { i, (name, login) -> mapOf("id" to "0193a1b2-de00-7000-8000-00000000f30$i", "displayName" to name, "userName" to login) }

    fun article(id: String) = if (id == "0193a1b2-de00-7000-8000-00000000e001") json("id" to id, "title" to "Fotos werden nicht übertragen", "category" to "sync",
        "body" to "So bringen Sie wartende Fotos auf den Server:\n\n1. WLAN oder mobile Daten einschalten.\n2. In der App Mehr › Synchronisation öffnen.\n" +
            "3. „Jetzt abgleichen“ tippen und warten, bis „Alles übertragen“ erscheint.\n\nHilft das nicht, bitte die Meldung beantworten. Die IT sieht dann die " +
            "technischen Angaben.", "isPublished" to true) else null

    fun createOnBehalf(body: JsonObject): JsonObject {
        counter++
        val reporter = body.str("reporterName") ?: reporters(null).firstOrNull { it["id"] == body.str("reporterUserId") }?.get("displayName") as? String ?: "Melder"
        val t = Ticket(body.str("id") ?: Ids.v7(), "T-2026-%04d".format(20 + counter), body.str("title") ?: "Meldung", body.str("description"),
            body.str("category") ?: "other", if (body.str("assigneeUserId") == DemoData.USER_ID) "inProgress" else "new", 0, mutableListOf(),
            priority = body.str("priority") ?: "normal", assignee = body.str("assigneeUserId"), group = null, reporter = reporter,
            channel = body.str("channel") ?: "phone")
        tickets.add(0, t)
        return detail(t)
    }

    fun create(body: JsonObject): JsonObject {
        counter++
        val t = Ticket(body.str("id") ?: Ids.v7(), "T-2026-%04d".format(20 + counter), body.str("title") ?: "Meldung", body.str("description"),
            body.str("category") ?: "other", "new", 0, mutableListOf())
        tickets.add(0, t)
        return detail(t)
    }

    fun handle(method: String, parts: List<String>, body: JsonObject): Pair<Int, Any?> {
        val t = tickets.firstOrNull { it.id == parts[1] } ?: return 404 to json("code" to "NOT_FOUND", "detail" to "Nicht gefunden")
        return when (parts.getOrNull(2)) {
            "comments" -> {
                t.comments.add(Triple(DemoData.USER_NAME, body.str("text") ?: "", 0L))
                if (body["isInternal"]?.toString() == "true") t.internal += t.comments.lastIndex
                val internal = body["isInternal"]?.toString() == "true"
                if (t.status == "waitingForReporter" && t.reporter == DemoData.USER_NAME) t.status = "waitingForSupport"
                else if (t.status == "waitingForSupport" && !internal) t.status = "inProgress"
                200 to detail(t)
            }
            null -> {
                body.str("status")?.let { t.status = it; body.str("resolution")?.let { r -> t.resolution = r } }
                body.str("priority")?.let { t.priority = it }
                body.str("category")?.let { if (it != t.category) { t.category = it; t.subcategory = null } }
                body.str("subcategoryId")?.let { t.subcategory = it }
                if (body["clearSubcategory"]?.toString() == "true") t.subcategory = null
                body.str("assigneeUserId")?.let { t.assignee = it }
                if (body["unassign"]?.toString() == "true") t.assignee = null
                body.str("groupId")?.let { t.group = it }
                if (body["clearGroup"]?.toString() == "true") t.group = null
                200 to detail(t)
            }
            "reopen" -> { t.status = "inProgress"; 200 to detail(t) }
            "rating" -> { t.rating = body.long("rating")?.toInt(); 200 to detail(t) }
            "seen" -> 204 to null
            else -> 200 to detail(t)
        }
    }
}

/** Chat im Demomodus: Baustellen-, Kolonnen- und Ankündigungsgruppe sowie Einzelchats (wie DemoChat.swift). */
class DemoChat {
    companion object {
        const val SITE = "0193a1b2-de00-7000-8000-00000000d005"
        const val CREW = "0193a1b2-de00-7000-8000-00000000d002"
        const val ALL = "0193a1b2-de00-7000-8000-00000000d006"
        const val OFFICE = "0193a1b2-de00-7000-8000-00000000d001"
        const val COLLEAGUE = "0193a1b2-de00-7000-8000-00000000d003"
        const val PHOTO_CHAT = "0193a1b2-de00-7000-8000-00000000d007"
        private const val SABINE = "0193a1b2-de00-7000-8000-00000000a0a2"
        private const val LUKAS = "0193a1b2-0000-7000-8000-00000000bbbb"
        private const val ANNA = "0193a1b2-de00-7000-8000-00000000a0a4"
        private const val JONAS = "0193a1b2-de00-7000-8000-00000000a0a5"
    }

    private val names = mapOf(DemoData.USER_ID to DemoData.USER_NAME, SABINE to "Sabine Wagner", LUKAS to "Lukas Brandl", ANNA to "Anna Lechner", JONAS to "Jonas Wirth")

    private data class Conv(val id: String, val title: String, val kind: String, val members: List<String>, var unread: Int,
        val bauakteId: String? = null, val crewId: String? = null, val announcementOnly: Boolean = false, val description: String? = null, var muted: Boolean = false)

    private data class Msg(val id: String, val conversationId: String, val sender: String, var text: String?, val minutesAgo: Double,
        var attachments: List<Map<String, Any?>> = emptyList(), var reactions: Map<String, String> = emptyMap(), var replyTo: Map<String, Any?>? = null,
        var deleted: Boolean = false, var edited: Boolean = false, val created: Instant = Instant.now().minusSeconds((minutesAgo * 60).toLong()),
        var location: Map<String, Any?>? = null, val clientMessageId: String? = null)

    private val conversations = mutableListOf(
        Conv(SITE, "Praxis Dr. Maier, Sanierung", "group", listOf(DemoData.USER_ID, SABINE, LUKAS, ANNA), 1, bauakteId = DemoData.PRAXIS,
            description = "Baustellengruppe der Bauakte 2026-038"),
        Conv(OFFICE, "Sabine Wagner (Büro)", "direct", listOf(DemoData.USER_ID, SABINE), 1),
        Conv(CREW, "Kolonne Huber", "group", listOf(DemoData.USER_ID, LUKAS, SABINE), 1, crewId = "0193a1b2-de00-7000-8000-0000000e0001",
            description = "Alles rund um Einsätze, Material und Fahrzeuge der Kolonne."),
        Conv(ALL, "Alle Mitarbeiter", "group", listOf(DemoData.USER_ID, SABINE, LUKAS, ANNA, JONAS), 0, announcementOnly = true,
            description = "Ankündigungen der Geschäftsleitung. Nur Admins schreiben."),
        Conv(COLLEAGUE, "Lukas Brandl", "direct", listOf(DemoData.USER_ID, LUKAS), 0),
        // Letzte Nachricht ist ein Foto (Symbol in der Chat-Liste).
        Conv(PHOTO_CHAT, "Jonas Wirth", "direct", listOf(DemoData.USER_ID, JONAS), 0),
    )

    private fun photo(id: String) = mapOf("id" to id, "kind" to "photo", "fileName" to "Foto.jpg", "contentType" to "image/jpeg", "sizeBytes" to 412_000,
        "width" to 1600, "height" to 1200, "hasThumbnail" to true)

    private val messages = mutableListOf(
        Msg("0193a1b2-de00-7000-8000-0000000e0101", SITE, ANNA, "Guten Morgen zusammen! Schlüssel liegt ab 6:45 beim Empfang, Zufahrt über den Hof.", 60 * 20.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0102", SITE, SABINE, "Lieferschein vom Fließestrich für heute.", 60 * 19.5,
            attachments = listOf(mapOf("id" to DemoData.PDF, "kind" to "document", "fileName" to "Lieferschein 4711.pdf", "contentType" to "application/pdf",
                "sizeBytes" to 184_320, "hasThumbnail" to false))),
        Msg("0193a1b2-de00-7000-8000-0000000e0103", SITE, DemoData.USER_ID, "Behandlungsraum 1 ist verlegt.", 95.0,
            attachments = listOf(photo("0193a1b2-de00-7000-8000-00000000a007"), photo("0193a1b2-de00-7000-8000-00000000a003")),
            reactions = mapOf(ANNA to "👍", SABINE to "👍")),
        Msg("0193a1b2-de00-7000-8000-0000000e0104", SITE, ANNA, "Sieht sauber aus 👍 Bitte Raum 2 genauso, Randstreifen erst nach dem Abziehen kürzen.", 80.0,
            replyTo = mapOf("id" to "0193a1b2-de00-7000-8000-0000000e0103", "senderName" to DemoData.USER_NAME, "text" to "Behandlungsraum 1 ist verlegt.",
                "deleted" to false, "attachment" to "photo"), edited = true),
        Msg("0193a1b2-de00-7000-8000-0000000e0105", SITE, LUKAS, "Ich stehe mit dem Silo hier:", 40.0,
            location = mapOf("latitude" to 48.5361, "longitude" to 12.1498, "label" to "Silo am Hof")),
        Msg("0193a1b2-de00-7000-8000-0000000e0106", SITE, ANNA, "@Max Huber kannst du heute noch die CM-Messung in Raum 2 eintragen?", 12.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0201", CREW, LUKAS, "Pumpe 2 ist getankt und steht am Lager.", 240.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0202", CREW, DemoData.USER_ID, "Super, ich hole sie um 6:45 ab.", 236.0, reactions = mapOf(LUKAS to "🙏")),
        Msg("0193a1b2-de00-7000-8000-0000000e0203", CREW, SABINE, "Morgen bitte zwei Sack Randdämmstreifen extra mitnehmen.", 32.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0301", ALL, SABINE, "Betriebsversammlung am Freitag um 14 Uhr in der Halle. Danach gibt es Leberkäs 🙂", 60 * 26.0,
            reactions = mapOf(LUKAS to "👍", JONAS to "😂", DemoData.USER_ID to "👍")),
        Msg("0193a1b2-de00-7000-8000-0000000e0001", OFFICE, DemoData.USER_ID, "Guten Morgen, wir sind um 7:20 an der Praxis Dr. Maier.", 95.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0002", OFFICE, SABINE, "Danke! Der Hausmeister ist ab 7 Uhr da.", 88.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0003", OFFICE, SABINE, "Kurze Info: Die Rechnung für den Kran ist da, liegt im Büro.", 14.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0007", COLLEAGUE, LUKAS, "Hast du den Laser noch im Wagen?", 60 * 26.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0008", COLLEAGUE, DemoData.USER_ID, "Ja, bringe ich morgen mit.", 60 * 25.5),
        Msg("0193a1b2-de00-7000-8000-0000000e0009", PHOTO_CHAT, DemoData.USER_ID, "Wie sieht der Untergrund im Keller aus?", 60 * 75.0),
        Msg("0193a1b2-de00-7000-8000-0000000e0010", PHOTO_CHAT, JONAS, null, 60 * 74.0, attachments = listOf(photo("0193a1b2-de00-7000-8000-00000000a003"))),
    )
    private val uploads = HashMap<String, Pair<ByteArray, Map<String, Any?>>>()

    private fun message(m: Msg): Map<String, Any?> {
        val conv = conversations.first { it.id == m.conversationId }
        val recipients = conv.members.size - 1
        return mapOf(
            "id" to m.id, "conversationId" to m.conversationId, "senderUserId" to m.sender, "senderName" to (names[m.sender] ?: ""),
            "text" to if (m.deleted) null else m.text, "createdAt" to ApiDate.format(m.created), "mine" to (m.sender == DemoData.USER_ID), "deleted" to m.deleted,
            "status" to if (m.sender == DemoData.USER_ID) "read" else null, "readBy" to recipients, "recipients" to recipients, "clientMessageId" to m.clientMessageId, "replyTo" to m.replyTo,
            "attachments" to m.attachments,
            "reactions" to m.reactions.entries.groupBy { it.value }.map { (emoji, list) ->
                mapOf("emoji" to emoji, "count" to list.size, "mine" to list.any { it.key == DemoData.USER_ID }, "names" to list.map { names[it.key] })
            },
            "editedAt" to if (m.edited) ApiDate.format(m.created.plusSeconds(120)) else null, "forwarded" to false, "pinnedAt" to null, "location" to m.location,
            "canEdit" to (m.sender == DemoData.USER_ID),
        )
    }

    private fun summary(c: Conv): Map<String, Any?> {
        val last = messages.filter { it.conversationId == c.id }.maxByOrNull { it.created }
        return mapOf(
            "id" to c.id, "kind" to c.kind, "title" to c.title, "crewId" to c.crewId, "members" to c.members.map { mapOf("id" to it, "name" to names[it]) },
            "lastMessage" to last?.let(::message), "lastActivityAt" to last?.let { ApiDate.format(it.created) }, "unreadCount" to c.unread,
            "muted" to c.muted, "partnerUserId" to c.members.firstOrNull { it != DemoData.USER_ID }.takeIf { c.kind == "direct" },
            "description" to c.description, "bauakteId" to c.bauakteId, "announcementOnly" to c.announcementOnly, "isAdmin" to false,
            "canPost" to !c.announcementOnly, "unreadMentions" to if (c.id == SITE) 1 else 0,
        )
    }

    fun handle(method: String, path: String, query: Map<String, String?>, body: JsonObject, raw: ByteArray?, content: (String) -> ByteArray?): Pair<Int, Any?> {
        val parts = path.split('/')
        return when {
            path == "status" -> 200 to json("enabled" to true, "canUse" to true, "canAdmin" to false, "unreadCount" to conversations.sumOf { it.unread },
                "unreadConversations" to conversations.count { it.unread > 0 }, "retentionDays" to 365, "showPreview" to true, "privacyAccepted" to true,
                "editWindowMinutes" to 15, "attachmentsEnabled" to false, "filesViaTeams" to true, "readReceipts" to true)
            path == "contacts" -> 200 to names.filterKeys { it != DemoData.USER_ID }.map { mapOf("id" to it.key, "name" to it.value) }
            path == "conversations" -> 200 to conversations.sortedByDescending { c -> messages.filter { it.conversationId == c.id }.maxOfOrNull { it.created } }.map(::summary)
            path == "conversations/direct" -> {
                val partner = body.str("userId") ?: ""
                val existing = conversations.firstOrNull { it.kind == "direct" && partner in it.members }
                val conv = existing ?: Conv(Ids.v7(), names[partner] ?: "Unterhaltung", "direct", listOf(DemoData.USER_ID, partner), 0).also { conversations.add(it) }
                200 to summary(conv)
            }
            // Chat einer Baustelle: vorhandenen öffnen bzw. mit Büro und Kolonne neu eröffnen.
            parts.size == 3 && parts[0] == "bauakten" && parts[2] == "group" && method == "POST" -> {
                val conv = conversations.firstOrNull { it.bauakteId == parts[1] }
                    ?: Conv(Ids.v7(), "Neue Baustelle", "group", listOf(DemoData.USER_ID, SABINE, LUKAS, ANNA), 0, bauakteId = parts[1]).also { conversations.add(it) }
                200 to summary(conv)
            }
            path == "search" -> {
                val q = (query["q"] ?: "").lowercase()
                200 to json("items" to messages.filter { !it.deleted && (it.text ?: "").lowercase().contains(q) }.map { m ->
                    mapOf("conversationId" to m.conversationId, "conversationTitle" to conversations.first { it.id == m.conversationId }.title,
                        "messageId" to m.id, "senderName" to names[m.sender], "snippet" to m.text, "createdAt" to ApiDate.format(m.created))
                })
            }
            parts.size == 3 && parts[0] == "attachments" && parts[2] == "content" -> (uploads[parts[1]]?.first ?: content(parts[1]))?.let { 200 to it }
                ?: (404 to json("code" to "NOT_FOUND"))
            parts.size >= 2 && parts[0] == "conversations" -> {
                val conv = conversations.firstOrNull { it.id == parts[1] } ?: return 404 to json("code" to "NOT_FOUND", "detail" to "Unterhaltung nicht gefunden")
                when (parts.getOrNull(2)) {
                    null -> 200 to json("conversation" to summary(conv), "canManage" to false, "pinned" to emptyList<String>(),
                        "bauakteTitle" to if (conv.bauakteId != null) conv.title else null,
                        "members" to conv.members.map { mapOf("userId" to it, "name" to names[it], "isAdmin" to (it == SABINE), "fromCrew" to (conv.crewId != null)) })
                    "messages" -> if (method == "POST") {
                        val m = Msg(Ids.v7(), conv.id, DemoData.USER_ID, body.str("text"), 0.0, clientMessageId = body.str("clientMessageId"),
                            attachments = body.strings("attachmentFileIds").mapNotNull { uploads[it]?.second },
                            replyTo = body.str("replyToId")?.let { rid -> messages.firstOrNull { it.id == rid }?.let { r ->
                                mapOf("id" to r.id, "senderName" to names[r.sender], "text" to r.text, "deleted" to r.deleted) } })
                        messages.add(m)
                        200 to message(m)
                    } else {
                        200 to json("items" to messages.filter { it.conversationId == conv.id }.sortedBy { it.created }.map(::message), "hasMore" to false,
                            "members" to conv.members.map { mapOf("userId" to it, "name" to names[it]) })
                    }
                    "read" -> { conv.unread = 0; 204 to null }
                    "mute" -> { conv.muted = body.bool("muted") ?: false; 204 to null }
                    "attachments" -> {
                        val id = Ids.v7()
                        val meta = mapOf("id" to id, "kind" to "photo", "fileName" to (query["fileName"] ?: "Foto.jpg"), "contentType" to "image/jpeg",
                            "sizeBytes" to (raw?.size ?: 0), "hasThumbnail" to true)
                        uploads[id] = (raw ?: ByteArray(0)) to meta
                        200 to meta
                    }
                    else -> 204 to null
                }
            }
            parts.size >= 2 && parts[0] == "messages" -> {
                val m = messages.firstOrNull { it.id == parts[1] } ?: return 404 to json("code" to "NOT_FOUND")
                when {
                    parts.getOrNull(2) == "reaction" -> {
                        val emoji = body.str("emoji")
                        m.reactions = if (emoji == null || m.reactions[DemoData.USER_ID] == emoji) m.reactions - DemoData.USER_ID else m.reactions + (DemoData.USER_ID to emoji)
                        200 to message(m)
                    }
                    method == "DELETE" -> { m.deleted = true; 204 to null }
                    method == "PUT" -> { m.text = body.str("text"); m.edited = true; 200 to message(m) }
                    else -> 200 to message(m)
                }
            }
            else -> 204 to null
        }
    }
}

/** Tankbelege im Demomodus (wie DemoFuel.swift): Fahrzeuge wie in der Disposition, Belege in allen Ständen. */
private class DemoFuel {
    private fun id(number: Int) = "0193a1b2-de00-7000-8000-%012d".format(number)
    private val vehicles = listOf(
        json("id" to id(5003), "kind" to "vehicle", "name" to "Pritsche", "identifier" to "LA-EO 7", "tankCapacityLiters" to 80.0, "lastOdometerKm" to 48_000,
            "lastFuelType" to "diesel"),
        json("id" to id(5002), "kind" to "vehicle", "name" to "Sprinter", "identifier" to "LA-EO 12", "tankCapacityLiters" to 75.0, "lastOdometerKm" to 61_420,
            "lastFuelType" to "diesel"),
        json("id" to id(5001), "kind" to "machine", "name" to "Estrichpumpe 1", "identifier" to "Mixokret M3", "tankCapacityLiters" to 60.0),
    )
    private var counter = 18
    private val receipts = mutableListOf<JsonObject>()

    init {
        val today = LocalDate.now(Dates.zone)
        fun receipt(n: Int, number: String, vehicle: Int, name: String, plate: String, days: Long, km: Int, liters: Double, amount: Double, fuel: String,
                    payment: String, status: String, text: String, consumption: Double? = null, reason: String? = null) = json(
            "id" to id(n), "number" to number, "vehicleId" to id(vehicle), "vehicleName" to name, "vehicleIdentifier" to plate,
            "date" to today.minusDays(days).toString(), "odometerKm" to km, "liters" to liters, "amountGross" to amount, "fuelType" to fuel,
            "paymentMethod" to payment, "station" to "Aral Landshut Nord", "status" to status, "statusText" to text, "rejectionReason" to reason,
            "consumptionPer100Km" to consumption, "warnings" to emptyList<Any>())
        receipts += receipt(9101, "TB-2026-0017", 5003, "Pritsche", "LA-EO 7", 2, 47_380, 58.2, 98.88, "diesel", "fuelCard", "new", "Neu")
        receipts += receipt(9102, "TB-2026-0014", 5003, "Pritsche", "LA-EO 7", 9, 46_790, 61.0, 104.92, "diesel", "private", "checked", "Geprüft", 10.3)
        receipts += receipt(9103, "TB-2026-0011", 5002, "Sprinter", "LA-EO 12", 15, 61_420, 12.0, 11.88, "adBlue", "fuelCard", "settled", "Gebucht")
        receipts += receipt(9104, "TB-2026-0008", 5003, "Pritsche", "LA-EO 7", 21, 46_200, 64.5, 107.07, "diesel", "private", "rejected", "Abgelehnt",
            reason = "Der Betrag auf dem Foto ist nicht lesbar. Bitte neu fotografieren.")
        receipts += receipt(9105, "TB-2026-0005", 5003, "Pritsche", "LA-EO 7", 28, 45_600, 59.1, 99.29, "diesel", "private", "settled", "Erstattet")
    }

    fun options() = json("vehicles" to vehicles, "suggestedVehicleId" to id(5003), "today" to LocalDate.now(Dates.zone).toString(),
        "stations" to listOf("Aral Landshut Nord", "Shell Ergolding", "Esso Altdorf"), "lastOwnOdometerKm" to null,
        "now" to java.time.LocalTime.now(Dates.zone).withSecond(0).withNano(0).toString() + ":00")

    fun mine(): List<JsonObject> = receipts.toList()

    fun add(id: String, payload: JsonObject): JsonObject {
        counter++
        val vehicle = vehicles.firstOrNull { it.str("id") == payload.str("vehicleId")?.lowercase() }
        val entity = payload.merged(mapOf(
            "id" to JsonPrimitive(id), "number" to JsonPrimitive("TB-2026-%04d".format(counter)),
            "vehicleName" to JsonPrimitive(vehicle?.str("name") ?: "Ohne Fahrzeug"), "vehicleIdentifier" to (vehicle?.get("identifier") ?: JsonNull),
            "status" to JsonPrimitive("new"), "statusText" to JsonPrimitive("Neu"), "warnings" to JsonArray(emptyList()),
        ) + ((payload["items"] as? JsonArray)?.let { items ->
            // Summe aller Positionen (Fahrzeug, Kanister, Wäsche) wie auf dem Server.
            val total = items.sumOf { (it as? JsonObject)?.get("amount")?.let { a -> (a as? JsonPrimitive)?.content?.toDoubleOrNull() } ?: 0.0 }
            mapOf("amountGross" to JsonPrimitive(Math.round(total * 100) / 100.0))
        } ?: emptyMap()))
        receipts.add(0, entity)
        return entity
    }
}

/** Materialanforderungen im Demomodus (wie DemoRequests.swift): Artikel, eine Anforderung in jeder Bauakte, neue aus der App. */
private class DemoRequests {
    private fun id(number: Int) = "0193a1b2-de00-7000-8000-0000000d%04d".format(number)
    private val added = mutableListOf<JsonObject>()
    private val deleted = mutableSetOf<String>()
    private val decided = mutableMapOf<String, String>()
    private val merchants = mutableMapOf<String, String>()

    private fun line(n: Int, position: Int, description: String, number: String?, quantity: Double, unit: String, status: String, order: String? = null,
                     delivery: String? = null, note: String? = null, id: String = id(n), notes: String? = null,
                     from: String? = null) = json(
        "id" to id, "position" to position, "articleNumber" to number, "description" to description, "quantity" to quantity, "unit" to unit,
        "notes" to notes, "status" to status, "orderId" to order?.let { this.id(401) }, "orderNumber" to order, "deliveryDate" to delivery, "decisionNote" to note,
        "orderedFrom" to from)

    private fun seed(bauakteId: String): JsonObject {
        val day = LocalDate.now(Dates.zone).plusDays(2).toString()
        return json("id" to id(101), "bauakteId" to bauakteId, "requestedByName" to "Max Huber", "requestedAt" to ApiDate.format(Instant.now().minusSeconds(86_400)),
            "neededBy" to day, "notes" to "Für den Heizestrich im EG", "canEdit" to false,
            "lines" to listOf(
                line(201, 1, "Zementestrich CT-C25-F4 Sackware 40 kg", "ZE-2540", 60.0, "Sack", "ordered", order = "B-2026-0012", delivery = day),
                line(202, 2, "Randdämmstreifen 10 mm", "RD-10", 8.0, "Rolle", "fromStock", note = "Regal 4"),
                line(203, 3, "PE-Folie 0,2 mm", "PE-02", 2.0, "Rolle", "requested"),
                line(204, 4, "Sand 0/8", null, 5.0, "t", "ordered", from = "Kieswerk Muster"),
            ))
    }

    fun catalog() = json(
        "source" to "both", "allowFreeLines" to true,
        "articles" to listOf(
            json("id" to id(301), "source" to "lexware", "name" to "Zementestrich CT-C25-F4 Sackware 40 kg", "articleNumber" to "ZE-2540", "unit" to "Sack",
                "supplierName" to "Baustoffhandel Isartal KG"),
            json("id" to id(302), "source" to "lexware", "name" to "Randdämmstreifen 10 mm", "articleNumber" to "RD-10", "unit" to "Rolle",
                "supplierName" to "Baustoffhandel Isartal KG"),
            json("id" to id(303), "source" to "lexware", "name" to "PE-Folie 0,2 mm", "articleNumber" to "PE-02", "unit" to "Rolle"),
            json("id" to id(304), "source" to "material", "name" to "EPS 035 DEO 40 mm", "articleNumber" to "EPS-40", "unit" to "m²",
                "supplierName" to "Dämmstoffe Süd GmbH"),
        ),
    )

    /** Einkaufsliste: die Beispielzeilen plus Zeilen aus der App, in jeder Bauakte. */
    fun list(bauakteId: String?): List<JsonObject> {
        val id = bauakteId?.lowercase() ?: return emptyList()
        val seed = seed(id)
        val changed = added.mapNotNull { it.str("id") }.toSet()
        val lines = (seed.arr("lines")?.mapNotNull { it as? JsonObject }.orEmpty().filter { it.str("id") !in changed } + added).filter { it.str("id") !in deleted }
        return listOf(seed.merged(mapOf("lines" to kotlinx.serialization.json.JsonArray(lines.map(::current)))))
    }

    /** Zeile mit dem zuletzt gesetzten Stand. */
    private fun current(line: JsonObject): JsonObject =
        decided[line.str("id")]?.let { line.merged(mapOf("status" to JsonPrimitive(it), "decisionNote" to JsonNull,
            "orderedFrom" to if (it == "ordered") merchants[line.str("id")]?.let(::JsonPrimitive) ?: line["orderedFrom"] ?: JsonNull else JsonNull)) } ?: line

    /** „Bestellt“, „Aus Lager“ bzw. wieder offen. */
    fun decide(body: JsonObject?): Int {
        val ids = body?.arr("lineIds").orEmpty().mapNotNull { (it as? JsonPrimitive)?.content }
        ids.forEach { id ->
            decided[id] = body?.str("decision") ?: "requested"
            body?.str("orderedFrom")?.let { merchants[id] = it }
        }
        return ids.size
    }

    /** Liste aller Baustellen: die Beispielanforderung am Einfamilienhaus und Positionen einer zweiten Baustelle. */
    fun overview(status: String?): List<JsonObject> {
        val today = LocalDate.now(Dates.zone)
        fun view(line: JsonObject, bauakte: String, number: String, title: String, address: String, by: String, needed: LocalDate) = json(
            "line" to line, "requestId" to id(101), "bauakteId" to bauakte, "bauakteNumber" to number, "bauakteTitle" to title, "bauakteAddress" to address,
            "requestedByName" to by, "requestedAt" to ApiDate.format(Instant.now().minusSeconds(86_400)), "neededBy" to needed.toString())
        val first = list(DemoData.EFH).flatMap { it.arr("lines").orEmpty() }.mapNotNull { it as? JsonObject }
            .map { view(it, DemoData.EFH, "2026-041", "EFH Schneider, Neubau", "Ahornweg 3, 84028 Landshut", "Max Huber", today.plusDays(2)) }
        val second = listOf(
            line(211, 1, "Trennlage PE 0,2 mm", null, 6.0, "Rolle", "requested", notes = "4 m breit"),
            line(212, 2, "Bewegungsfugenprofil 10 mm", null, 24.0, "Stk", "requested"),
            line(213, 3, "Haftgrund", null, 3.0, "Eimer", "ordered", from = "Baustoffhandel Muster"),
        ).map { view(current(it), DemoData.HALLE, "2026-042", "Halle Gewerbering", "Gewerbering 3, 84030 Ergolding", "Lukas Bauer", today.minusDays(1)) }
        return (second + first).filter { row ->
            val value = (row["line"] as? JsonObject)?.str("status")
            when (status) { "all" -> true; null, "", "open" -> value == "requested"; else -> value == status }
        }
    }

    fun apply(type: String, id: String, payload: JsonObject) {
        added.removeAll { it.str("id") == id }
        decided -= id
        if (type.endsWith(".delete")) {
            deleted += id
            return
        }
        added += line(900 + added.size, added.size + 4, payload.str("description") ?: "", payload.str("articleNumber"), payload.num("quantity") ?: 1.0,
            payload.str("unit") ?: "Stk", payload.str("status") ?: "requested", id = id, notes = payload.str("notes"), from = payload.str("orderedFrom"))
    }
}

/** Rechte der Standardrolle „Baustelle“ (Bauarbeiter) wie auf dem Server. */
val SITE_WORKER_PERMISSIONS = listOf("bauakten.read", "diary.write", "files.upload", "materials.request", "planning.own", "chat.use", "devices.self_enroll")
