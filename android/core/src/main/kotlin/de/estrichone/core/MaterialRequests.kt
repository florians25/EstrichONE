package de.estrichone.core

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.serializer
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
    ;

    /** Stand in der Sprache der Baustelle: offen, bestellt (damit erledigt) oder aus dem Lager. */
    val siteTitle: String
        get() = when (this) {
            Requested -> "Offen"
            FromStock -> "Aus Lager"
            Ordered -> "Bestellt"
            Delivered -> "Geliefert"
            Done -> "Erledigt"
            Rejected -> "Abgelehnt"
        }
}

/** Wie das Material auf die Baustelle kommt (Server: `site`, `pickup`). */
@Serializable
enum class MaterialDeliveryMode(val title: String, val shortTitle: String) {
    @SerialName("site") Site("Lieferung auf die Baustelle", "Lieferung"),
    @SerialName("pickup") Pickup("Abholung im Lager", "Abholung"),
    ;

    val wire: String get() = name.lowercase(Locale.ROOT)

    companion object {
        fun of(value: String?): MaterialDeliveryMode? = entries.firstOrNull { it.wire.equals(value, ignoreCase = true) }
    }
}

/** Ein Eintrag im Verlauf einer Position (`MaterialLineEventResponse`). */
@Serializable
data class MaterialLineEvent(
    val status: String,
    val statusText: String? = null,
    val at: String = "",
    val byName: String? = null,
    val note: String? = null,
) {
    /** Stand in der Sprache der Baustelle („Aus Lager“ statt „Aus Lager bereitgestellt“). */
    val title: String get() = MaterialRequestStatus.entries.firstOrNull { it.name.equals(status, ignoreCase = true) }?.siteTitle ?: statusText ?: status
}

/** Ein Schritt im Verlauf, wie die App ihn zeigt. */
data class MaterialTimelineStep(val title: String, val at: Instant?, val detail: String?) {
    /** „21.12., 09:30“ in Ortszeit, sonst leer. */
    val atText: String
        get() = at?.let { DateTimeFormatter.ofPattern("dd.MM., HH:mm", Locale.GERMANY).withZone(java.time.ZoneId.systemDefault()).format(it) } ?: ""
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
    val deliveryMode: MaterialDeliveryMode? = null,
    val photoFileId: String? = null,
    val history: List<MaterialLineEvent>? = null,
    /** Bestellt bei: Händler als freier Text. */
    val orderedFrom: String? = null,
) {
    /** „Bestellung B-2026-0012, Lieferung 07.12.2026“ bzw. „Lager“. */
    val sourceText: String?
        get() = when {
            orderNumber != null -> "Bestellung $orderNumber" + (deliveryDate?.let { d ->
                runCatching { LocalDate.parse(d).format(DateTimeFormatter.ofPattern("dd.MM.yyyy")) }.getOrNull()?.let { ", Lieferung $it" } } ?: "")
            status == MaterialRequestStatus.FromStock -> listOfNotNull("Lager", decisionNote).joinToString(", ")
            else -> listOfNotNull(orderedFrom?.ifBlank { null }?.let { "bestellt bei $it" }, decisionNote).joinToString(", ").ifEmpty { null }
        }

    /** Anderer Stand mit Händler (Anzeige nach einer eigenen Änderung, bis neu geladen wird). */
    fun deciding(status: MaterialRequestStatus, orderedFrom: String?) = copy(status = status, decisionNote = decisionNote.takeIf { status == this.status },
        orderedFrom = orderedFrom.takeIf { status == MaterialRequestStatus.Ordered })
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

/** Zeile der Einkaufsliste, wie die App sie zeigt: vom Server, noch nicht übertragen oder noch nicht angefordert ([draft]). */
@Serializable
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
    /** Noch nicht angefordert (Gruppe „Noch nicht angefordert“): liegt nur auf diesem Gerät, bis „Anfordern“ sie in die Outbox legt. */
    val draft: Boolean = false,
    /** Lieferung auf die Baustelle (Standard) oder Abholung im Lager. */
    val deliveryMode: MaterialDeliveryMode? = null,
    /** Foto zur Position (Datei der Bauakte). */
    val photoFileId: String? = null,
    /** Verlauf vom Server (ältere Server: leer). */
    val history: List<MaterialLineEvent>? = null,
    /** Bestellnummer und Liefertermin bzw. Vermerk des Büros (für den Verlauf). */
    val deliveryDate: String? = null,
    val decisionNote: String? = null,
    /** Bestellt bei: Händler als freier Text, nur bei „Bestellt“. */
    val orderedFrom: String? = null,
) {
    /** Kästchen „Bestellt“ angehakt. */
    val isOrdered: Boolean get() = status == MaterialRequestStatus.Ordered

    /** „bestellt bei Baustoffhandel Muster“; `null` ohne Händler. */
    val merchantText: String? get() = orderedFrom?.trim()?.ifEmpty { null }?.takeIf { isOrdered }?.let { "bestellt bei $it" }

    /** Kästchen „Bestellt“ setzen oder entfernen; ohne Haken ist die Position wieder offen und der Händler leer. */
    fun ordered(on: Boolean): ShoppingLine = deciding(if (on) MaterialRequestStatus.Ordered else MaterialRequestStatus.Requested)

    /** Händler eintragen („Bestellt bei“). */
    fun orderedFrom(merchant: String): ShoppingLine = copy(orderedFrom = merchant.trim().take(200).ifEmpty { null })

    /** Anderer Stand; der Händler gehört nur zu „Bestellt“. */
    fun deciding(status: MaterialRequestStatus): ShoppingLine = copy(status = status, orderedFrom = orderedFrom.takeIf { status == MaterialRequestStatus.Ordered })

    /** Kurze Bezeichnung des Stands: offen, bestellt, aus Lager. */
    val statusText: String get() = status.siteTitle

    /** Lieferart mit Standard (Lieferung auf die Baustelle). */
    val delivery: MaterialDeliveryMode get() = deliveryMode ?: MaterialDeliveryMode.Site

    /** Erledigt: bestellt (bei früheren Anforderungen auch geliefert). */
    val isChecked: Boolean get() = !draft && status in setOf(MaterialRequestStatus.Ordered, MaterialRequestStatus.Delivered, MaterialRequestStatus.Done)

    /** Zurückziehen, solange das Büro noch nichts entschieden hat. */
    val canWithdraw: Boolean get() = !draft && status == MaterialRequestStatus.Requested && !locked

    /** Ändern: Was das Büro bestellt oder bereitgestellt hat, ändert nur noch das Büro. */
    fun canChange(manages: Boolean): Boolean = draft || manages || (!locked && status == MaterialRequestStatus.Requested)

    /** Entfernen bzw. zurückziehen; in einer Bestellung beim Lieferanten nie. */
    fun canRemove(manages: Boolean): Boolean = draft || (!locked && (manages || status == MaterialRequestStatus.Requested))

    /** „Erneut anfordern“: gleiche Position als neue, noch nicht angeforderte Zeile (ohne Foto und Verlauf). */
    fun copyForRequest(): ShoppingLine = ShoppingLine(catalogItemId = catalogItemId, materialId = materialId, articleNumber = articleNumber,
        description = description, quantity = quantity, unit = unit, notes = notes, draft = true, deliveryMode = deliveryMode)

    /** Bestellung oder Vermerk des Büros. */
    val sourceText: String?
        get() = orderNumber?.let { number ->
            "Bestellung $number" + (deliveryDate?.let { d ->
                runCatching { LocalDate.parse(d).format(DateTimeFormatter.ofPattern("dd.MM.yyyy")) }.getOrNull()?.let { ", Lieferung $it" } } ?: "")
        } ?: listOfNotNull(merchantText, decisionNote).joinToString(", ").ifEmpty { null }

    /** Verlauf zum Anzeigen: vom Server, sonst (ältere Server, noch nicht übertragen) der aktuelle Stand. */
    val timeline: List<MaterialTimelineStep>
        get() {
            val events = history.orEmpty()
            if (events.isEmpty()) {
                if (draft) return listOf(MaterialTimelineStep("Noch nicht angefordert", null, null))
                val steps = mutableListOf(MaterialTimelineStep(MaterialRequestStatus.Requested.siteTitle, null, if (pending) "wird übertragen" else null))
                if (status != MaterialRequestStatus.Requested) steps += MaterialTimelineStep(statusText, null, sourceText)
                return steps
            }
            return events.map { e ->
                MaterialTimelineStep(e.title, runCatching { java.time.OffsetDateTime.parse(e.at).toInstant() }.getOrNull(),
                    listOfNotNull(e.byName, e.note).joinToString(", ").ifEmpty { null })
            }
        }

    /** Reihenfolge nach Stand: offene oben, abgehakte unten. */
    val sortRank: Int get() = if (draft) -1 else listOf(MaterialRequestStatus.Requested, MaterialRequestStatus.FromStock, MaterialRequestStatus.Ordered,
        MaterialRequestStatus.Delivered, MaterialRequestStatus.Done, MaterialRequestStatus.Rejected).indexOf(status)

    /** Gruppe in der Liste (Abschnitte nach Stand). */
    val group: ShoppingGroup
        get() = if (draft) ShoppingGroup.Open else when (status) {
            MaterialRequestStatus.Requested -> ShoppingGroup.Requested
            MaterialRequestStatus.FromStock -> ShoppingGroup.InProgress
            MaterialRequestStatus.Ordered -> ShoppingGroup.Ordered
            MaterialRequestStatus.Delivered, MaterialRequestStatus.Done -> ShoppingGroup.Delivered
            MaterialRequestStatus.Rejected -> ShoppingGroup.Rejected
        }

    /** Menge mit Einheit („4 Stk“, „2,5 m²“). */
    val quantityText: String get() = "${text(quantity)} $unit"

    /** Geschoss aus der Bemerkung („OG: Breite 4 m“ → OG). */
    val floor: String? get() = ShoppingNote.split(notes).first

    /** Bemerkung ohne Geschoss. */
    val noteText: String get() = ShoppingNote.split(notes).second

    /** Geschoss und Bemerkung setzen (beides landet in der Bemerkung der Position und damit auch in der Materialliste). */
    fun withNote(floor: String?, note: String) = copy(notes = ShoppingNote.compose(floor, note))

    /** Dezente Zusatzzeile: Geschoss, Artikelnummer, Bestellung, Bemerkung, noch nicht übertragen; `null`, wenn nichts davon vorliegt. */
    val metaText: String? get() = metaText(merchant = true)

    /** Ohne Händler, wenn er darunter im Feld „Bestellt bei“ steht. */
    fun metaText(merchant: Boolean): String? {
            val (floor, note) = ShoppingNote.split(notes)
            val needed = neededBy?.let { runCatching { LocalDate.parse(it) }.getOrNull() }
                ?.let { "bis ${it.format(DateTimeFormatter.ofPattern("EE dd.MM.", Locale.GERMANY))}" }
            return listOfNotNull(floor, if (deliveryMode == MaterialDeliveryMode.Pickup) "Abholung im Lager" else null, needed,
                articleNumber?.let { "Art.-Nr. $it" }, orderNumber?.let { "Bestellung $it" }, if (merchant) merchantText else null, note.ifEmpty { null },
                if (photoFileId != null) "mit Foto" else null, if (pending && !draft) "wird übertragen" else null).joinToString(", ").ifEmpty { null }
        }

    /**
     * „Bestellt“ (Knopf bzw. Wischen, nur im Büro): offene Zeile ist damit erledigt, eine erledigte wird wieder geöffnet, eine abgelehnte
     * erneut angefordert. Noch nicht angeforderte Zeilen und solche in einer Bestellung beim Lieferanten bleiben, wie sie sind.
     */
    fun toggled(): ShoppingLine = if (draft || locked) this else deciding(when {
        isChecked || status == MaterialRequestStatus.Rejected -> MaterialRequestStatus.Requested
        else -> MaterialRequestStatus.Ordered
    })

    /** Für „Anfordern“: nicht mehr nur auf dem Gerät; vom Büro schon angehakte Positionen bleiben bestellt. */
    fun requested(): ShoppingLine = ordered(isOrdered).copy(draft = false, pending = true)

    /** Menge mit Plus und Minus: ganze Schritte, nie unter 1. */
    fun step(delta: Double): ShoppingLine = copy(quantity = maxOf(1.0, Math.round((quantity + delta) * 1000) / 1000.0))

    /** Nutzdaten für `materialRequestLine.save` bzw. `PUT material-requests/lines/{id}`. */
    fun payload(bauakteId: String, source: String = "android") = json(
        "bauakteId" to bauakteId, "catalogItemId" to catalogItemId, "materialId" to materialId, "articleNumber" to articleNumber,
        "description" to description.trim(), "quantity" to Math.round(quantity * 1000) / 1000.0, "unit" to unit, "notes" to notes.trim().ifEmpty { null },
        "neededBy" to neededBy, "status" to status.name.replaceFirstChar { it.lowercase() }, "source" to source,
        "deliveryMode" to delivery.wire, "orderedFrom" to (merchantText?.let { orderedFrom!!.trim() } ?: ""),
        // Ohne Foto die leere ID: der Server entfernt ein vorher verknüpftes Foto (fehlendes Feld ließe es stehen).
        "photoFileId" to (photoFileId ?: NO_PHOTO),
    )

    companion object {
        /** Leere ID: „kein Foto“ für den Server. */
        const val NO_PHOTO = "00000000-0000-0000-0000-000000000000"

        fun of(article: OrderArticle?, text: String, quantity: Double = 1.0) = ShoppingLine(
            catalogItemId = article?.takeIf { it.isLexware }?.id, materialId = article?.takeIf { !it.isLexware }?.id, articleNumber = article?.articleNumber,
            description = article?.name ?: text.trim(), quantity = quantity, unit = article?.unit ?: "Stk")

        fun of(line: MaterialRequestLine) = ShoppingLine(line.id, line.catalogItemId, line.materialId, line.articleNumber, line.description, line.quantity, line.unit,
            line.notes.orEmpty(), line.neededBy, line.status, line.orderNumber, locked = line.orderId != null, deliveryMode = line.deliveryMode,
            photoFileId = line.photoFileId, history = line.history, deliveryDate = line.deliveryDate, decisionNote = line.decisionNote,
            orderedFrom = line.orderedFrom)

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
                    pending = true, deliveryMode = MaterialDeliveryMode.of(d.str("deliveryMode")),
                    photoFileId = d.str("photoFileId")?.takeIf { it != ShoppingLine.NO_PHOTO }, orderedFrom = d.str("orderedFrom")?.ifEmpty { null })
                val index = result.indexOfFirst { it.id.equals(local.id, ignoreCase = true) }
                if (index >= 0) {
                    val known = result[index]
                    result[index] = local.copy(orderNumber = known.orderNumber, locked = known.locked, history = known.history,
                        deliveryDate = known.deliveryDate, decisionNote = known.decisionNote)
                } else {
                    result += local
                }
            }
        val deleted = store.backend.outbox().filter { it.type == "materialRequestLine.delete" }.map { it.entityId.lowercase() }.toSet()
        return result.filter { it.id.lowercase() !in deleted } + basket(bauakteId).lines
    }

    private fun basketKey(bauakteId: String) = "shopping_basket_${bauakteId.lowercase()}"

    /** Noch nicht angeforderte Positionen dieser Bauakte (nur auf diesem Gerät, verschlüsselt). */
    fun basket(bauakteId: String): ShoppingBasket = store.backend.meta(basketKey(bauakteId))
        ?.let { runCatching { EstrichOneApi.json.decodeFromString(ShoppingBasket.serializer(), it) }.getOrNull() } ?: ShoppingBasket()

    fun setBasket(basket: ShoppingBasket, bauakteId: String) =
        store.backend.setMeta(basketKey(bauakteId), EstrichOneApi.json.encodeToString(ShoppingBasket.serializer(), basket))

    /**
     * „Anfordern“: alle offenen Positionen in die Outbox (auch ohne Verbindung), danach aus dem Korb. Ergebnis: Anzahl der Positionen.
     * Schlägt eine Position fehl, bleiben sie und die folgenden offen.
     */
    fun request(bauakteId: String, source: String = "android"): Int {
        var basket = basket(bauakteId)
        var sent = 0
        for (line in basket.lines) {
            save(line.requested(), bauakteId, source)
            basket = basket.removed(line.id)
            setBasket(basket, bauakteId)
            sent++
        }
        return sent
    }

    /** Vorschläge für „Bestellt bei“: zuletzt eingetragene Händler und Lieferanten (auf dem Gerät gemerkt, auch ohne Verbindung). */
    fun merchants(): List<String> = store.backend.meta(MERCHANT_KEY)
        ?.let { runCatching { EstrichOneApi.json.decodeFromString(ListSerializer(serializer<String>()), it) }.getOrNull() } ?: emptyList()

    fun setMerchants(list: List<String>) = store.backend.setMeta(MERCHANT_KEY, EstrichOneApi.json.encodeToString(ListSerializer(serializer<String>()), list))

    /** Eben eingetragenen Händler vorn einreihen. */
    fun rememberMerchant(name: String): List<String> = MaterialMerchants.remember(name, merchants()).also(::setMerchants)

    /** Zuletzt verwendetes Material (über alle Bauakten), neueste zuerst. */
    fun recents(): List<ShoppingSuggestion> = store.backend.meta(RECENT_KEY)
        ?.let { runCatching { EstrichOneApi.json.decodeFromString(ListSerializer(ShoppingSuggestion.serializer()), it) }.getOrNull() } ?: emptyList()

    fun rememberRecent(suggestion: ShoppingSuggestion) = store.backend.setMeta(RECENT_KEY,
        EstrichOneApi.json.encodeToString(ListSerializer(ShoppingSuggestion.serializer()), ShoppingSuggestions.remember(suggestion, recents())))

    fun cachedCatalog(): OrderCatalog? =
        store.backend.meta(CATALOG_KEY)?.let { runCatching { EstrichOneApi.json.decodeFromString(OrderCatalog.serializer(), it) }.getOrNull() }

    fun rememberCatalog(catalog: OrderCatalog) = store.backend.setMeta(CATALOG_KEY, EstrichOneApi.json.encodeToString(OrderCatalog.serializer(), catalog))

    companion object {
        const val CATALOG_KEY = "order_catalog"
        const val RECENT_KEY = "shopping_recent"
        const val MERCHANT_KEY = "shopping_merchants"
    }
}

/** Vorschläge für „Bestellt bei“ (wie iOS). */
object MaterialMerchants {
    fun remember(name: String, list: List<String>): List<String> {
        val text = name.trim()
        return if (text.isEmpty()) list else listOf(text) + list.filter { !it.equals(text, ignoreCase = true) }
    }

    /** Höchstens drei passende Händler; steht der Name schon vollständig da, keiner. */
    fun matches(list: List<String>, text: String, limit: Int = 3): List<String> {
        val wanted = text.trim()
        if (list.any { it.equals(wanted, ignoreCase = true) }) return emptyList()
        return list.filter { it.contains(wanted, ignoreCase = true) }.take(limit)
    }
}

suspend fun EstrichOneApi.orderCatalog(): OrderCatalog = send("GET", "material-orders/catalog", null)

/** Angeforderte Position mit Bauakte, Anforderndem und Termin (`MaterialRequestLineView`, Liste aller Baustellen). */
@Serializable
data class MaterialOverviewLine(
    val line: MaterialRequestLine,
    val bauakteId: String,
    val bauakteNumber: String? = null,
    val bauakteTitle: String? = null,
    val bauakteAddress: String? = null,
    val requestedByName: String? = null,
    val requestedAt: String = "",
    val neededBy: String? = null,
    val requestNotes: String? = null,
) {
    /** „bis Mo., 07.12.“, „überfällig seit 07.12.“; `null` ohne Termin. */
    fun neededText(today: LocalDate): String? {
        val day = neededBy?.let { runCatching { LocalDate.parse(it) }.getOrNull() } ?: return null
        return if (isOverdue(today)) "überfällig seit ${day.format(DateTimeFormatter.ofPattern("dd.MM."))}"
            else "bis ${day.format(DateTimeFormatter.ofPattern("EE dd.MM.", Locale.GERMANY))}"
    }

    /** Noch angefordert, der Termin ist vorbei. */
    fun isOverdue(today: LocalDate): Boolean = line.status == MaterialRequestStatus.Requested &&
        neededBy?.let { runCatching { LocalDate.parse(it) }.getOrNull() }?.isBefore(today) == true

    /** Zusatzzeile: Lieferart, Bestellung, Händler bzw. Lager, Bemerkung, Anfordernder. */
    val detail: String get() = detail(merchant = true)

    /** Ohne Händler, wenn er darunter im Feld „Bestellt bei“ steht. */
    fun detail(merchant: Boolean): String =
        listOfNotNull(if (line.deliveryMode == MaterialDeliveryMode.Pickup) "Abholung im Lager" else null, (if (merchant) line else line.copy(orderedFrom = null)).sourceText,
            line.notes?.trim()?.ifEmpty { null }, requestedByName?.let { "von ${PersonName.short(it)}" }).joinToString(", ")
}

/** Auswahl in der Liste „Materialanforderungen“ (Werte der Schnittstelle wie am Desktop). */
enum class MaterialOverviewFilter(val query: String, val title: String) {
    Open("open", "Offen"), Ordered("ordered", "Bestellt"), FromStock("fromStock", "Aus Lager"), All("all", "Alle")
}

/** Positionen einer Baustelle in der Liste aller Materialanforderungen. */
data class MaterialOverviewGroup(val bauakteId: String, val title: String, val address: String?, val lines: List<MaterialOverviewLine>)

object MaterialOverview {
    /** Liste aller Baustellen: Modul „Bestellungen“ und das Recht „Material sehen“, wie am Desktop. */
    fun visible(modules: AppModules, permissions: Set<String>): Boolean = modules.isOn(AppModules.ORDERS) && MaterialAccess.READ in permissions

    /** Je Baustelle ein Abschnitt; Reihenfolge wie vom Server (nächster Termin zuerst). Die Suche geht über Material, Baustelle, Person und Bestellung. */
    fun groups(items: List<MaterialOverviewLine>, search: String = ""): List<MaterialOverviewGroup> {
        val words = search.lowercase(Locale.GERMANY).split(" ").filter { it.isNotBlank() }
        return items.filter { item ->
            val text = listOfNotNull(item.line.description, item.line.articleNumber, item.line.orderNumber, item.line.orderedFrom, item.line.notes, item.bauakteNumber, item.bauakteTitle,
                item.bauakteAddress, item.requestedByName).joinToString(" ").lowercase(Locale.GERMANY)
            words.all { it in text }
        }.groupBy { it.bauakteId }.map { (id, lines) ->
            val first = lines.first()
            MaterialOverviewGroup(id, listOfNotNull(first.bauakteNumber, first.bauakteTitle).joinToString(" ").ifEmpty { "Baustelle" },
                first.bauakteAddress?.ifBlank { null }, lines)
        }
    }
}

/** Angeforderte Positionen aller Baustellen (Recht „Material sehen“). */
suspend fun EstrichOneApi.materialOverview(filter: MaterialOverviewFilter): List<MaterialOverviewLine> =
    send("GET", "material-requests/lines", null, query = mapOf("status" to filter.query))

/**
 * Stand einer Position setzen („Bestellt“, „Aus Lager“, wieder offen; Recht „Material verwalten“). [orderedFrom]: Händler zu „Bestellt“; `null`
 * lässt ihn, wie er ist, leer entfernt ihn.
 */
suspend fun EstrichOneApi.decideMaterial(lineId: String, status: MaterialRequestStatus, orderedFrom: String? = null): Int =
    send("POST", "material-requests/lines/decide", json("lineIds" to listOf(lineId), "decision" to status.name.replaceFirstChar { it.lowercase() },
        "orderedFrom" to orderedFrom))

/** Vorschläge für „Bestellt bei“: zuletzt eingetragene Händler, dann die Lieferanten (Recht „Material verwalten“). */
suspend fun EstrichOneApi.materialMerchants(): List<String> = send("GET", "material-requests/merchants", null)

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

/** Übliche Einheiten auf der Baustelle zur Auswahl (Einheit eines Artikels bleibt wählbar, auch wenn sie fehlt). */
object ShoppingUnits {
    const val DEFAULT = "Stk"
    val all = listOf("Stk", "Sack", "Eimer", "Rolle", "Palette", "kg", "t", "l", "m", "m²", "m³")

    /** Auswahl mit der aktuellen Einheit (vorne, wenn sie nicht zur üblichen Liste gehört). */
    fun choices(current: String): List<String> = current.trim().let { if (it.isEmpty() || it in all) all else listOf(it) + all }
}

/**
 * Geschoss und Bemerkung einer Position (wie iOS). Der Server kennt kein eigenes Feld: Das Geschoss steht vorn in der Bemerkung
 * („OG: Breite 4 m“, nur „OG“), damit es auch ältere Apps, das Büro und die Materialliste sehen.
 */
object ShoppingNote {
    private val numberedUpper = Regex("^\\d{1,2}\\. OG$")

    fun compose(floor: String?, note: String): String {
        val text = note.trim()
        val f = Floors.normalize(floor) ?: return text
        return if (text.isEmpty()) f else "$f: $text"
    }

    /** Bemerkung zerlegen in Geschoss und Text; als Geschoss gilt nur ein bekanntes (übliche Liste, „UG“, „n. OG“ oder aus [choices]). */
    fun split(notes: String, choices: List<String> = emptyList()): Pair<String?, String> {
        val text = notes.trim()
        if (text.isEmpty()) return null to ""
        val colon = text.indexOf(':')
        val head = if (colon >= 0) text.substring(0, colon) else text
        val rest = if (colon >= 0) text.substring(colon + 1).trim() else ""
        if (!isFloor(head, choices)) return null to text
        return Floors.normalize(head) to rest
    }

    private fun isFloor(text: String, choices: List<String>): Boolean {
        val value = text.trim()
        if (value.isEmpty() || value.length > 20) return false
        if ((Floors.standard + "UG" + choices).any { Floors.same(it, value) }) return true
        return Floors.normalize(value)?.let { numberedUpper.matches(it) } == true
    }
}

/** Vorschlag bei der Suche nach Material: Artikel aus dem Materialstamm bzw. Lexware Office, zuletzt verwendet oder frei getippt. */
@Serializable
data class ShoppingSuggestion(
    val name: String,
    val unit: String = ShoppingUnits.DEFAULT,
    val articleNumber: String? = null,
    val catalogItemId: String? = null,
    val materialId: String? = null,
    val supplierName: String? = null,
    /** Zuletzt verwendet (oben in den Vorschlägen). */
    val recent: Boolean = false,
    /** So oft auf dieser Baustelle angefordert (ganz oben); `null` bei anderen Vorschlägen. */
    val frequentCount: Int? = null,
) {
    val isFrequent: Boolean get() = (frequentCount ?: 0) > 0

    /** Bezeichnung für Kacheln: Zahl und Einheit („10 mm“) bleiben beim Umbruch zusammen. */
    val tileName: String get() = name.replace(Regex("(\\d) (?=(mm|cm|m|kg|g|l|t)(?![\\p{L}\\d]))"), "$1\u00A0")

    /** Ohne Artikel (frei getippt). */
    val isFree: Boolean get() = catalogItemId == null && materialId == null

    val id: String get() = (catalogItemId ?: materialId)?.lowercase() ?: "frei:${name.lowercase(Locale.GERMANY)}"

    /** Zweite Zeile im Vorschlag: „Art.-Nr. ZE-2540, je Sack, Baustoffhandel“ bzw. „Freie Position, je Stk“. */
    val detail: String
        get() = if (isFree) "Freie Position, je $unit"
            else listOfNotNull(articleNumber?.let { "Art.-Nr. $it" }, "je $unit", supplierName).joinToString(", ")

    /** Gleiches Material (Artikel bzw. Bezeichnung) wie die Zeile. */
    fun matches(line: ShoppingLine): Boolean {
        val id = catalogItemId ?: materialId
        if (id != null) return line.catalogItemId.equals(id, ignoreCase = true) || line.materialId.equals(id, ignoreCase = true)
        return line.catalogItemId == null && line.materialId == null && line.description.equals(name, ignoreCase = true)
    }

    /** Neue offene Position (Menge 1, Einheit des Artikels). */
    fun line(floor: String?): ShoppingLine = ShoppingLine(catalogItemId = catalogItemId, materialId = materialId, articleNumber = articleNumber,
        description = name, quantity = 1.0, unit = unit, notes = ShoppingNote.compose(floor, ""), draft = true)

    internal fun found(words: List<String>): Boolean {
        val haystack = listOf(name, articleNumber ?: "", supplierName ?: "").joinToString(" ").lowercase(Locale.GERMANY)
        return words.all { it in haystack }
    }

    companion object {
        fun of(name: String, unit: String = ShoppingUnits.DEFAULT) = ShoppingSuggestion(name.trim(), unit.trim().ifEmpty { ShoppingUnits.DEFAULT })

        fun of(line: ShoppingLine) = ShoppingSuggestion(line.description.trim(), line.unit.trim().ifEmpty { ShoppingUnits.DEFAULT }, line.articleNumber,
            catalogItemId = line.catalogItemId, materialId = line.materialId)

        fun of(article: OrderArticle) = ShoppingSuggestion(article.name.trim(), article.unit.trim().ifEmpty { ShoppingUnits.DEFAULT }, article.articleNumber,
            catalogItemId = article.id.takeIf { article.isLexware }, materialId = article.id.takeIf { !article.isLexware }, supplierName = article.supplierName)
    }
}

/** Vorschläge für die Suche „Material hinzufügen“ (wie iOS). */
object ShoppingSuggestions {
    const val RECENT_LIMIT = 8

    /**
     * Ohne Suchtext: zuletzt verwendet, danach Artikel alphabetisch. Mit Suchtext: passende zuletzt verwendete, dann Artikel (Anfang der
     * Bezeichnung zuerst) und der Suchtext als freie Position (vorn, wenn keine Bezeichnung so beginnt, sonst hinten; entfällt bei
     * gleichnamigem Artikel).
     */
    fun list(query: String, catalog: OrderCatalog?, recents: List<ShoppingSuggestion>, limit: Int = 30,
             frequent: List<ShoppingSuggestion> = emptyList()): List<ShoppingSuggestion> {
        val text = query.trim()
        val lower = text.lowercase(Locale.GERMANY)
        val words = lower.split(" ").filter { it.isNotBlank() }
        val seen = mutableSetOf<String>()
        val result = mutableListOf<ShoppingSuggestion>()
        fun add(s: ShoppingSuggestion) {
            // Ohne Suchtext (Kacheln) auch gleiche Bezeichnung und Einheit nur einmal, z. B. frei angefordert und im Materialstamm.
            if (words.isEmpty() && result.any { it.unit == s.unit && it.name.equals(s.name, ignoreCase = true) }) return
            if (result.size < limit && seen.add(s.id)) result += s
        }
        // Häufig auf dieser Baustelle angefordert: ganz oben.
        frequent.filter { words.isEmpty() || it.found(words) }.forEach { add(it) }
        recents.filter { words.isEmpty() || it.found(words) }.forEach { add(it.copy(recent = true)) }
        (catalog?.articles ?: emptyList()).map { ShoppingSuggestion.of(it) }.filter { words.isEmpty() || it.found(words) }
            .sortedWith(compareBy<ShoppingSuggestion>({ if (it.name.lowercase(Locale.GERMANY).startsWith(lower)) 0 else 1 })
                .thenBy(String.CASE_INSENSITIVE_ORDER) { it.name })
            .forEach { add(it) }
        if (text.isEmpty() || result.any { it.name.equals(text, ignoreCase = true) }) return result
        val free = ShoppingSuggestion.of(text.take(300))
        if (result.any { it.name.lowercase(Locale.GERMANY).startsWith(lower) }) {
            if (result.size >= limit) result.removeAt(result.lastIndex)
            result += free
        } else {
            result.add(0, free)
            if (result.size > limit) result.removeAt(result.lastIndex)
        }
        return result
    }

    /** Eingabetaste: gleichnamiger Vorschlag, sonst der einzige passende Artikel, sonst der Suchtext als freie Position. */
    fun best(query: String, catalog: OrderCatalog?, recents: List<ShoppingSuggestion>): ShoppingSuggestion? {
        val text = query.trim()
        if (text.isEmpty()) return null
        val found = list(text, catalog, recents)
        found.firstOrNull { !it.isFree && it.name.equals(text, ignoreCase = true) }?.let { return it }
        val known = found.filter { !it.isFree }
        if (known.size == 1) return known[0]
        return found.firstOrNull { it.isFree } ?: found.firstOrNull()
    }

    const val FREQUENT_LIMIT = 6

    /** Häufig auf dieser Baustelle: angeforderte Positionen (ohne Entwürfe) nach Anzahl, bei Gleichstand die zuletzt angeforderte zuerst. */
    fun frequent(lines: List<ShoppingLine>, limit: Int = FREQUENT_LIMIT): List<ShoppingSuggestion> {
        data class Count(val suggestion: ShoppingSuggestion, val count: Int, val last: Int)
        val counts = linkedMapOf<String, Count>()
        lines.forEachIndexed { index, line ->
            if (line.draft || line.description.isBlank()) return@forEachIndexed
            val suggestion = ShoppingSuggestion.of(line)
            val known = counts[suggestion.id]
            counts[suggestion.id] = Count(known?.suggestion ?: suggestion, (known?.count ?: 0) + 1, index)
        }
        return counts.values.sortedWith(compareByDescending<Count> { it.count }.thenByDescending { it.last }).take(limit)
            .map { it.suggestion.copy(frequentCount = it.count) }
    }

    /** Zuletzt verwendet: vorn einfügen, ohne Doppelte, höchstens [RECENT_LIMIT]. */
    fun remember(suggestion: ShoppingSuggestion, list: List<ShoppingSuggestion>): List<ShoppingSuggestion> {
        val item = suggestion.copy(recent = false, frequentCount = null)
        return (listOf(item) + list.filter { it.id != item.id }).take(RECENT_LIMIT)
    }
}

/**
 * Offene Positionen einer Bauakte, die noch nicht angefordert sind (Gruppe „Offen“). Schnelles Erfassen: Derselbe Vorschlag im selben
 * Geschoss erhöht die Menge, statt eine zweite Zeile anzulegen.
 */
@Serializable
data class ShoppingBasket(val lines: List<ShoppingLine> = emptyList()) {
    val isEmpty: Boolean get() = lines.isEmpty()
    val count: Int get() = lines.size

    /** Vorschlag übernehmen: neue Zeile bzw. Menge plus 1. */
    fun added(suggestion: ShoppingSuggestion, floor: String?): ShoppingBasket {
        val wanted = Floors.normalize(floor)
        val index = lines.indexOfFirst { suggestion.matches(it) && it.unit == suggestion.unit && it.floor == wanted }
        return if (index >= 0) copy(lines = lines.mapIndexed { i, line -> if (i == index) line.step(1.0) else line })
            else copy(lines = lines + suggestion.line(floor))
    }

    /**
     * Erkannte Positionen aus Text oder Diktat übernehmen. Freitext geht immer; nur bei genau gleicher Bezeichnung wird der Artikel aus
     * [known] verknüpft. Dasselbe Material mit gleicher Einheit im selben Geschoss erhöht die Menge.
     */
    fun added(entries: List<MaterialEntry>, floor: String?, known: List<ShoppingSuggestion> = emptyList()): ShoppingBasket =
        entries.fold(this) { basket, entry ->
            val suggestion = entry.suggestion(known)
            val wanted = Floors.normalize(floor)
            val index = basket.lines.indexOfFirst { suggestion.matches(it) && it.unit == suggestion.unit && it.floor == wanted }
            if (index >= 0) basket.copy(lines = basket.lines.mapIndexed { i, line -> if (i == index) line.step(entry.quantity) else line })
            else basket.copy(lines = basket.lines + suggestion.line(floor).copy(quantity = Math.round(entry.quantity * 1000) / 1000.0))
        }

    /** Zeile ändern (Menge, Einheit, Geschoss, Bemerkung); unbekannte Zeilen ändern nichts. */
    fun updated(line: ShoppingLine): ShoppingBasket = copy(lines = lines.map { if (it.id == line.id) line.copy(draft = true) else it })

    fun removed(id: String): ShoppingBasket = copy(lines = lines.filter { it.id != id })

    /** Lieferart für alle Positionen der Liste. */
    fun withDelivery(mode: MaterialDeliveryMode) = copy(lines = lines.map { it.copy(deliveryMode = mode) })

    /** Wunschtermin (`JJJJ-MM-TT`) für alle Positionen der Liste; `null` entfernt ihn. */
    fun withNeededBy(day: String?) = copy(lines = lines.map { it.copy(neededBy = day) })

    /** Fertige Zeile anhängen (z. B. „Erneut anfordern“); sie bleibt offen, bis angefordert wird. */
    fun appended(line: ShoppingLine): ShoppingBasket = copy(lines = lines + line.copy(draft = true))
}

/** Abschnitte der Liste nach Stand, in dieser Reihenfolge. */
enum class ShoppingGroup(val title: String, val hint: String?) {
    Open("Noch nicht angefordert", "Mit „Anfordern“ geht die Liste ans Büro, auch ohne Verbindung."),
    Requested("Offen", "Das Büro bestellt das Material. Solange offen, können Sie zurückziehen."),
    InProgress("Aus Lager", "Das Büro stellt das Material im Lager bereit."),
    Ordered("Bestellt", null),
    Delivered("Geliefert", null),
    Rejected("Abgelehnt", null),
}

/** Abschnitt der Liste: Gruppe und ihre Zeilen (offene in der Reihenfolge der Erfassung, sonst alphabetisch). */
data class ShoppingSection(val group: ShoppingGroup, val lines: List<ShoppingLine>) {
    /** Abschnittskopf mit Anzahl („Offen (3)“). */
    val title: String get() = "${group.title} (${lines.size})"
}

/** Kurzfassung und Abschnitte der Liste. */
object ShoppingOverview {
    /** „2 offen, 3 bestellt“ bzw. „Noch nichts angefordert“. */
    fun summary(lines: List<ShoppingLine>): String {
        if (lines.isEmpty()) return "Noch nichts angefordert"
        return sections(lines).joinToString(", ") { "${it.lines.size} ${it.group.title.replaceFirstChar(Char::lowercase)}" }
    }

    /**
     * Letzte Anforderung dieser Baustelle: alle Positionen vom jüngsten Tag, an dem etwas angefordert wurde (laut Verlauf). Ältere
     * Server ohne Verlauf: leer.
     */
    fun lastRequest(lines: List<ShoppingLine>): List<ShoppingLine> {
        val dated = lines.filter { !it.draft }.mapNotNull { line ->
            line.history?.firstOrNull()?.at?.let { at -> ApiDate.parse(at) }?.let { line to it.atZone(Dates.zone).toLocalDate() }
        }
        val newest = dated.maxOfOrNull { it.second } ?: return emptyList()
        return dated.filter { it.second == newest }.map { it.first }
    }

    /** Anzahl der noch nicht angeforderten Positionen. */
    fun draftCount(lines: List<ShoppingLine>): Int = lines.count { it.draft }

    /**
     * Zeilen nach Stand gruppiert (offen, angefordert, bestellt, geliefert, abgelehnt); leere Gruppen entfallen. [pinned]: eben angehakte
     * Zeilen bleiben in ihrem bisherigen Abschnitt stehen, damit sich der Händler in Ruhe eintragen lässt.
     */
    fun sections(lines: List<ShoppingLine>, pinned: Map<String, ShoppingGroup> = emptyMap()): List<ShoppingSection> =
        ShoppingGroup.entries.mapNotNull { group ->
            lines.filter { ((if (it.draft) null else pinned[it.id]) ?: it.group) == group }
                .let { if (group == ShoppingGroup.Open) it else it.sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { line -> line.description }) }
                .takeIf { it.isNotEmpty() }?.let { ShoppingSection(group, it) }
        }
}
