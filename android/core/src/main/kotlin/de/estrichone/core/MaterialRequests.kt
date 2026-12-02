package de.estrichone.core

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonPrimitive
import java.time.Instant
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import java.util.Locale

// Materialanforderungen (Modul „Bestellungen“): auf der Baustelle anfordern, offline über die Outbox `materialRequest.create`.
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

/** Position einer Anforderung; Menge als Text wie getippt. */
data class RequestLineDraft(val id: String = Ids.v7(), val article: OrderArticle?, val description: String = article?.name ?: "", val quantity: String = "",
    val unit: String = article?.unit ?: "Stk", val notes: String = "") {
    val quantityValue: Double? get() = FuelReceiptDraft.number(quantity)
}

/** Eingaben „Material anfordern“: Positionen, benötigt bis, Bemerkung. Lieferant und Lager wählt das Büro. */
data class MaterialRequestDraft(val lines: List<RequestLineDraft> = emptyList(), val neededBy: LocalDate? = null, val notes: String = "") {
    /** Artikel übernehmen (jeder nur einmal). */
    fun add(article: OrderArticle): MaterialRequestDraft =
        if (lines.any { it.article?.id == article.id }) this else copy(lines = lines + RequestLineDraft(article = article))

    /** Erster Fehler als Text oder `null`. */
    fun validate(): String? {
        if (lines.isEmpty()) return "Bitte mindestens einen Artikel mit Menge erfassen."
        lines.forEachIndexed { index, line ->
            val value = line.quantityValue
            if (value == null || value <= 0 || value > 1_000_000) return "Position ${index + 1}: Bitte eine Menge größer als 0 angeben."
            if (line.description.isBlank()) return "Bitte mindestens einen Artikel mit Menge erfassen."
        }
        return null
    }

    /** Nutzdaten für `materialRequest.create` (wie `PUT material-requests/{id}`, ohne `id`). */
    fun payload(bauakteId: String, source: String = "android") = json(
        "bauakteId" to bauakteId, "neededBy" to neededBy?.toString(), "notes" to notes.trim().ifEmpty { null }, "source" to source,
        "lines" to lines.map { line ->
            mapOf(
                "id" to line.id, "materialId" to line.article?.takeIf { !it.isLexware }?.id, "catalogItemId" to line.article?.takeIf { it.isLexware }?.id,
                "articleNumber" to line.article?.articleNumber, "description" to line.description.trim(),
                "quantity" to line.quantityValue?.let { Math.round(it * 1000) / 1000.0 }, "unit" to line.unit, "notes" to line.notes.trim().ifEmpty { null },
            )
        },
    )

    companion object {
        /** Deutsche Schreibweise ohne unnötige Nachkommastellen („60“, „2,5“). */
        fun text(value: Double): String = String.format(Locale.GERMANY, "%.3f", value).trimEnd('0').trimEnd(',')
    }
}

/** Anforderung auf dem Gerät, die noch übertragen wird. */
data class PendingMaterialRequest(val id: String, val summary: String, val state: SyncState)

/** Material anfordern: lokal zuerst über die Outbox (`materialRequest.create`), auch offline; Artikel für unterwegs zwischenspeichern. */
class MaterialRequestRecorder(private val store: LocalStore, private val now: () -> Instant = Instant::now) {
    fun record(draft: MaterialRequestDraft, bauakteId: String, source: String = "android"): String {
        draft.validate()?.let { throw IllegalArgumentException(it) }
        val id = Ids.v7()
        val payload = draft.payload(bauakteId, source)
        val local = payload.merged(mapOf("id" to JsonPrimitive(id), "createdAt" to JsonPrimitive(ApiDate.format(now()))))
        store.create(EntityTypes.MATERIAL_REQUEST, id, local, payload, "materialRequest.create")
        return id
    }

    /** Noch nicht übertragene Anforderungen dieser Bauakte. */
    fun pending(bauakteId: String): List<PendingMaterialRequest> = store.entities(EntityTypes.MATERIAL_REQUEST)
        .filter { it.data.str("bauakteId")?.lowercase() == bauakteId.lowercase() && it.syncState != SyncState.Synced }
        .map { entity ->
            val summary = entity.data.arr("lines").orEmpty().mapNotNull { it as? kotlinx.serialization.json.JsonObject }
                .joinToString(", ") { "${MaterialRequestDraft.text(it.num("quantity") ?: 0.0)} ${it.str("unit").orEmpty()} ${it.str("description").orEmpty()}" }
            PendingMaterialRequest(entity.id, summary, entity.syncState)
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
