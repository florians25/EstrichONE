package de.estrichone.core

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonPrimitive
import java.time.Instant
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import java.util.Locale

// Einkaufsliste der Bauakte (Modul „Bestellungen“): Zeilen offline über die Outbox `materialRequestLine.save` und `.delete`.
// Ob das Material aus dem Lager kommt oder bestellt wird, entscheidet das Büro.

@Serializable
enum class MaterialRequestStatus(val title: String) {
    @SerialName("requested") Requested("Angefordert"),
    @SerialName("fromStock") FromStock("Aus Lager bereitgestellt"),
    @SerialName("ordered") Ordered("Bestellt"),
    @SerialName("delivered") Delivered("Geliefert"),
    @SerialName("done") Done("Erledigt"),
    @SerialName("rejected") Rejected("Abgelehnt"),
}

/** Angeforderte Position (`MaterialRequestLineResponse`). */
@Serializable
data class MaterialRequestLine(
    val id: String,
    val position: Int = 0,
    val catalogItemId: String? = null,
    val materialId: String? = null,
    val orderId: String? = null,
    val neededBy: String? = null,
    val articleNumber: String? = null,
    val description: String = "",
    val quantity: Double = 0.0,
    val unit: String = "",
    val notes: String? = null,
    val status: MaterialRequestStatus = MaterialRequestStatus.Requested,
    val orderNumber: String? = null,
    val deliveryDate: String? = null,
    val decisionNote: String? = null,
) {
    /** „Bestellung B-2026-0012, Lieferung 07.12.2026“ bzw. „Lager“. */
    val sourceText: String?
        get() = when {
            orderNumber != null -> "Bestellung $orderNumber" + (deliveryDate?.let { d ->
                runCatching { LocalDate.parse(d).format(DateTimeFormatter.ofPattern("dd.MM.yyyy")) }.getOrNull()?.let { ", Lieferung $it" } } ?: "")
            status == MaterialRequestStatus.FromStock -> listOfNotNull("Lager", decisionNote).joinToString(", ")
            else -> decisionNote
        }
}

/** Materialanforderung einer Bauakte (`MaterialRequestResponse`). */
@Serializable
data class MaterialRequest(
    val id: String,
    val bauakteId: String = "",
    val requestedByName: String? = null,
    val requestedAt: String = "",
    val neededBy: String? = null,
    val notes: String? = null,
    val lines: List<MaterialRequestLine> = emptyList(),
    val canEdit: Boolean = false,
) {
    val neededText: String
        get() = neededBy?.let { runCatching { LocalDate.parse(it) }.getOrNull() }
            ?.let { "benötigt bis ${it.format(DateTimeFormatter.ofPattern("EE, dd.MM.yyyy", Locale.GERMANY))}" } ?: "ohne Termin"
}

/** Artikel zur Auswahl: aus Lexware Office (`lexware`) oder dem Materialstamm (`material`). */
@Serializable
data class OrderArticle(
    val id: String,
    val source: String = "material",
    val name: String = "",
    val articleNumber: String? = null,
    val unit: String = "Stk",
    val supplierName: String? = null,
) {
    val isLexware: Boolean get() = source == "lexware"
    val sourceTitle: String get() = if (isLexware) "Lexware Office" else "Materialstamm"
}

/** `GET material-orders/catalog`: Artikel je nach Einstellung (Lexware Office, Materialstamm oder beides). */
@Serializable
data class OrderCatalog(val source: String = "materials", val allowFreeLines: Boolean = true, val articles: List<OrderArticle> = emptyList()) {
    /** Suche in Bezeichnung, Artikelnummer und Lieferant. */
    fun search(text: String): List<OrderArticle> {
        val words = text.lowercase(Locale.GERMANY).split(" ").filter { it.isNotBlank() }
        return articles.filter { a ->
            val haystack = listOf(a.name, a.articleNumber ?: "", a.supplierName ?: "").joinToString(" ").lowercase(Locale.GERMANY)
            words.all { it in haystack }
        }
    }

    val sourceHint: String
        get() = when (source) {
            "lexware" -> "Material kommt ausschließlich aus Lexware Office."
            "both" -> "Artikel aus dem Materialstamm und aus Lexware Office."
            else -> "Artikel aus dem Materialstamm."
        }
}

/** Zeile der Einkaufsliste, wie die App sie zeigt: vom Server oder noch nicht übertragen. */
data class ShoppingLine(
    val id: String = Ids.v7(),
    val catalogItemId: String? = null,
    val materialId: String? = null,
    val articleNumber: String? = null,
    val description: String,
    val quantity: Double = 1.0,
    val unit: String = "Stk",
    val notes: String = "",
    val neededBy: String? = null,
    val status: MaterialRequestStatus = MaterialRequestStatus.Requested,
    /** In einer Bestellung: ändern nur noch durch das Büro. */
    val orderNumber: String? = null,
    val locked: Boolean = false,
    /** Noch nicht übertragen. */
    val pending: Boolean = false,
) {
    val statusText: String
        get() = when (status) {
            MaterialRequestStatus.Requested -> "Angefordert"
            MaterialRequestStatus.FromStock -> "Auf Lager"
            MaterialRequestStatus.Ordered -> "Bestellt"
            MaterialRequestStatus.Delivered -> "Erhalten"
            MaterialRequestStatus.Done -> "Erledigt"
            MaterialRequestStatus.Rejected -> "Abgelehnt"
        }

    /** Abgehakt (auf Lager, erhalten, erledigt). */
    val isChecked: Boolean get() = status == MaterialRequestStatus.FromStock || status == MaterialRequestStatus.Delivered || status == MaterialRequestStatus.Done

    /** Reihenfolge nach Stand: offene oben, abgehakte unten. */
    val sortRank: Int get() = listOf(MaterialRequestStatus.Requested, MaterialRequestStatus.Ordered, MaterialRequestStatus.FromStock,
        MaterialRequestStatus.Delivered, MaterialRequestStatus.Done, MaterialRequestStatus.Rejected).indexOf(status)

    /** Gruppe in der Liste (Abschnitte nach Stand). */
    val group: ShoppingGroup
        get() = when (status) {
            MaterialRequestStatus.Requested -> ShoppingGroup.Open
            MaterialRequestStatus.Ordered -> ShoppingGroup.Ordered
            MaterialRequestStatus.FromStock, MaterialRequestStatus.Delivered, MaterialRequestStatus.Done -> ShoppingGroup.Done
            MaterialRequestStatus.Rejected -> ShoppingGroup.Rejected
        }

    /** Menge mit Einheit („4 Stk“, „2,5 m²“). */
    val quantityText: String get() = "${text(quantity)} $unit"

    /** Dezente Zusatzzeile: Artikelnummer, Bestellung, Bemerkung, noch nicht übertragen; `null`, wenn nichts davon vorliegt. */
    val metaText: String?
        get() = listOfNotNull(articleNumber?.let { "Art.-Nr. $it" }, orderNumber?.let { "Bestellung $it" }, notes.trim().ifEmpty { null },
            if (pending) "wird übertragen" else null).joinToString(", ").ifEmpty { null }

    /**
     * Kreis antippen bzw. wischen: offene Zeile abhaken (erhalten), abgehakte wieder öffnen (bestellt, wenn sie in einer Bestellung steht,
     * sonst angefordert). Eine abgelehnte Zeile wird erneut angefordert.
     */
    fun toggled(): ShoppingLine = copy(status = when {
        isChecked -> if (orderNumber != null) MaterialRequestStatus.Ordered else MaterialRequestStatus.Requested
        status == MaterialRequestStatus.Rejected -> MaterialRequestStatus.Requested
        else -> MaterialRequestStatus.Delivered
    })

    /** Menge mit Plus und Minus: ganze Schritte, nie unter 1. */
    fun step(delta: Double): ShoppingLine = copy(quantity = maxOf(1.0, Math.round((quantity + delta) * 1000) / 1000.0))

    /** Nutzdaten für `materialRequestLine.save` bzw. `PUT material-requests/lines/{id}`. */
    fun payload(bauakteId: String, source: String = "android") = json(
        "bauakteId" to bauakteId, "catalogItemId" to catalogItemId, "materialId" to materialId, "articleNumber" to articleNumber,
        "description" to description.trim(), "quantity" to Math.round(quantity * 1000) / 1000.0, "unit" to unit, "notes" to notes.trim().ifEmpty { null },
        "neededBy" to neededBy, "status" to status.name.replaceFirstChar { it.lowercase() }, "source" to source,
    )

    companion object {
        fun of(article: OrderArticle?, text: String, quantity: Double = 1.0) = ShoppingLine(
            catalogItemId = article?.takeIf { it.isLexware }?.id, materialId = article?.takeIf { !it.isLexware }?.id, articleNumber = article?.articleNumber,
            description = article?.name ?: text.trim(), quantity = quantity, unit = article?.unit ?: "Stk")

        fun of(line: MaterialRequestLine) = ShoppingLine(line.id, line.catalogItemId, line.materialId, line.articleNumber, line.description, line.quantity, line.unit,
            line.notes.orEmpty(), line.neededBy, line.status, line.orderNumber, locked = line.orderId != null)

        /** Deutsche Schreibweise ohne unnötige Nachkommastellen („60“, „2,5“). */
        fun text(value: Double): String = String.format(Locale.GERMANY, "%.3f", value).trimEnd('0').trimEnd(',')
    }
}

/**
 * Einkaufsliste der Bauakte: lokal zuerst über die Outbox (`materialRequestLine.save`, `materialRequestLine.delete`), auch offline. Der zuletzt
 * geladene Stand des Servers liegt verschlüsselt auf dem Gerät, noch nicht übertragene Änderungen liegen darüber.
 */
class ShoppingListRecorder(private val store: LocalStore) {
    fun save(line: ShoppingLine, bauakteId: String, source: String = "android") {
        require(line.description.isNotBlank() && line.quantity > 0) { "Bitte Material und eine Menge größer als 0 angeben." }
        val payload = line.payload(bauakteId, source)
        val type = EntityTypes.MATERIAL_REQUEST_LINE
        if (store.backend.getEntity(type, line.id.lowercase()) != null) {
            store.operation(type, line.id, "materialRequestLine.save", payload, payload.toMap())
        } else {
            store.create(type, line.id, payload, payload, "materialRequestLine.save")
        }
    }

    fun delete(id: String) = store.delete(EntityTypes.MATERIAL_REQUEST_LINE, id)

    private fun key(bauakteId: String) = "shopping_list_${bauakteId.lowercase()}"

    fun remember(requests: List<MaterialRequest>, bauakteId: String) =
        store.backend.setMeta(key(bauakteId), EstrichOneApi.json.encodeToString(kotlinx.serialization.builtins.ListSerializer(MaterialRequest.serializer()), requests))

    /** Liste zum Anzeigen: Serverstand (frisch oder zwischengespeichert) mit den noch nicht übertragenen Änderungen darüber. */
    fun lines(bauakteId: String, server: List<MaterialRequest>? = null): List<ShoppingLine> {
        val base = server ?: store.backend.meta(key(bauakteId))?.let {
            runCatching { EstrichOneApi.json.decodeFromString(kotlinx.serialization.builtins.ListSerializer(MaterialRequest.serializer()), it) }.getOrNull()
        } ?: emptyList()
        val result = base.flatMap { it.lines }.map { ShoppingLine.of(it) }.toMutableList()
        store.entities(EntityTypes.MATERIAL_REQUEST_LINE)
            .filter { it.data.str("bauakteId")?.lowercase() == bauakteId.lowercase() && it.syncState != SyncState.Synced }
            .forEach { entity ->
                val d = entity.data
                val local = ShoppingLine(entity.id, d.str("catalogItemId"), d.str("materialId"), d.str("articleNumber"), d.str("description") ?: return@forEach,
                    d.num("quantity") ?: 1.0, d.str("unit") ?: "Stk", d.str("notes").orEmpty(), d.str("neededBy"),
                    MaterialRequestStatus.entries.firstOrNull { it.name.equals(d.str("status"), ignoreCase = true) } ?: MaterialRequestStatus.Requested,
                    pending = true)
                val index = result.indexOfFirst { it.id.equals(local.id, ignoreCase = true) }
                if (index >= 0) result[index] = local.copy(orderNumber = result[index].orderNumber, locked = result[index].locked) else result += local
            }
        val deleted = store.backend.outbox().filter { it.type == "materialRequestLine.delete" }.map { it.entityId.lowercase() }.toSet()
        return result.filter { it.id.lowercase() !in deleted }
    }

    fun cachedCatalog(): OrderCatalog? =
        store.backend.meta(CATALOG_KEY)?.let { runCatching { EstrichOneApi.json.decodeFromString(OrderCatalog.serializer(), it) }.getOrNull() }

    fun rememberCatalog(catalog: OrderCatalog) = store.backend.setMeta(CATALOG_KEY, EstrichOneApi.json.encodeToString(OrderCatalog.serializer(), catalog))

    companion object {
        const val CATALOG_KEY = "order_catalog"
    }
}

suspend fun EstrichOneApi.orderCatalog(): OrderCatalog = send("GET", "material-orders/catalog", null)

suspend fun EstrichOneApi.materialRequests(bauakteId: String): List<MaterialRequest> =
    send("GET", "material-requests", null, query = mapOf("bauakteId" to bauakteId))

/** Materialliste der Bauakte als PDF (zum Ansehen, Drucken und Teilen). */
suspend fun EstrichOneApi.materialListPdf(bauakteId: String): ByteArray? = bytes("material-requests/list.pdf", mapOf("bauakteId" to bauakteId))

/**
 * Wer den Materialbedarf sieht und anfordert (wie MaterialAccess auf iOS): Modul „Bestellungen“ und die Rechte `materials.read`,
 * `materials.request` bzw. `materials.manage`. Ohne Modul oder Recht erscheint „Material anfordern“ nirgends; nur mit Leserecht
 * gibt es die Ansicht ohne Eingabe. In einer stornierten Bauakte wird nichts mehr angefordert.
 */
data class MaterialAccess(val canSee: Boolean, val canRequest: Boolean, val canManage: Boolean) {
    /** Eintrag „Material anfordern“ (Erfassen, Heute, Schnellaktion der Bauakte). */
    val offersRequest: Boolean get() = canRequest

    companion object {
        const val READ = "materials.read"
        const val REQUEST = "materials.request"
        const val MANAGE = "materials.manage"

        fun of(modules: AppModules, permissions: Set<String>, cancelled: Boolean = false): MaterialAccess {
            if (!modules.isOn(AppModules.ORDERS)) return MaterialAccess(canSee = false, canRequest = false, canManage = false)
            val manage = MANAGE in permissions
            val request = manage || REQUEST in permissions
            return MaterialAccess(canSee = request || READ in permissions, canRequest = request && !cancelled, canManage = manage && !cancelled)
        }
    }
}

/**
 * Eingabezeile „Material anfordern“: Material (frei oder aus der Artikelsuche), Menge mit Plus und Minus, Einheit. [line] ergibt die
 * neue Zeile, danach beginnt die Eingabe mit [cleared] von vorn.
 */
data class ShoppingDraft(val text: String = "", val quantity: Double = 1.0, val unit: String = DEFAULT_UNIT, val article: OrderArticle? = null) {
    val canAdd: Boolean get() = text.isNotBlank() && quantity > 0

    /** Freitext ändern; weicht er vom gewählten Artikel ab, gilt die Zeile wieder als frei. */
    fun typed(value: String) = copy(text = value.take(300), article = article?.takeIf { it.name == value })

    /** Artikel aus der Suche übernehmen: Bezeichnung und Einheit des Artikels. */
    fun picked(value: OrderArticle) = copy(text = value.name, unit = value.unit.ifBlank { DEFAULT_UNIT }, article = value)

    /** Menge mit Plus und Minus: ganze Schritte, nie unter 1. */
    fun step(delta: Double) = copy(quantity = maxOf(1.0, Math.round((quantity + delta) * 1000) / 1000.0))

    fun withQuantity(value: String) = FuelReceiptDraft.number(value)?.takeIf { it > 0 }?.let { copy(quantity = it) } ?: this

    fun withUnit(value: String) = copy(unit = value.take(20))

    /** Neue Zeile oder `null`, solange kein Material eingetragen ist. */
    fun line(): ShoppingLine? = if (!canAdd) null
        else ShoppingLine.of(article, text, quantity).copy(unit = unit.trim().ifEmpty { article?.unit ?: DEFAULT_UNIT })

    /** Nach dem Hinzufügen: leeres Feld, Menge 1; die Einheit bleibt für die nächste Zeile stehen. */
    fun cleared() = ShoppingDraft(unit = if (article != null) DEFAULT_UNIT else unit)

    companion object {
        const val DEFAULT_UNIT = "Stk"

        /** Übliche Einheiten auf der Baustelle zur Auswahl (frei änderbar). */
        val UNITS = listOf("Stk", "Sack", "Eimer", "Rolle", "Palette", "kg", "t", "l", "m", "m²", "m³")
    }
}

/** Abschnitte der Einkaufsliste nach Stand, in dieser Reihenfolge. */
enum class ShoppingGroup(val title: String) {
    Open("Offen"),
    Ordered("Bestellt"),
    Done("Erledigt"),
    Rejected("Abgelehnt"),
}

/** Abschnitt der Einkaufsliste: Gruppe und ihre Zeilen (alphabetisch). */
data class ShoppingSection(val group: ShoppingGroup, val lines: List<ShoppingLine>) {
    /** Abschnittskopf mit Anzahl („Offen (3)“). */
    val title: String get() = "${group.title} (${lines.size})"
}

/** Kurzfassung für die Bauakte: offene Zeilen (angefordert, bestellt) und eine Zeile zum Stand. */
object ShoppingOverview {
    fun open(lines: List<ShoppingLine>): List<ShoppingLine> =
        lines.filter { it.status == MaterialRequestStatus.Requested || it.status == MaterialRequestStatus.Ordered }
            .sortedWith(compareBy({ it.sortRank }, { it.description }))

    /** „2 offen, 1 erledigt“ bzw. „Noch nichts angefordert“. */
    fun summary(lines: List<ShoppingLine>): String {
        if (lines.isEmpty()) return "Noch nichts angefordert"
        val open = open(lines).size
        val done = lines.count { it.isChecked }
        return listOfNotNull("$open offen", if (done > 0) "$done erledigt" else null).joinToString(", ")
    }

    /** Zeilen nach Stand gruppiert (offen, bestellt, erledigt, abgelehnt); leere Gruppen entfallen. */
    fun sections(lines: List<ShoppingLine>): List<ShoppingSection> =
        ShoppingGroup.entries.mapNotNull { group ->
            lines.filter { it.group == group }.sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.description })
                .takeIf { it.isNotEmpty() }?.let { ShoppingSection(group, it) }
        }
}
