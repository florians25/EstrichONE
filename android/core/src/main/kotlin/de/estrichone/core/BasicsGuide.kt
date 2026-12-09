package de.estrichone.core

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull
import kotlin.math.ceil
import kotlin.math.floor
import kotlin.math.roundToLong

/**
 * Schritte der geführten Erfassung „Basisdaten erfassen“ (wie iOS `BasicsStep`), in derselben Reihenfolge wie im Web und im
 * Assistenten der Anlage: Objekt und Estrich, Baustellenbedingungen, Termine, Beteiligte, Freitexte.
 */
enum class BasicsStep(val raw: String, val title: String, val shortTitle: String, val question: String, val hint: String) {
    Object("object", "Objekt und Estrich", "Objekt", "Was wird gebaut?", "Objekt, Fläche, Geschosse und Estrich. Antippen genügt, Zahlen mit Plus und Minus."),
    Conditions("conditions", "Baustellenbedingungen", "Bedingungen", "Wie sieht es vor Ort aus?", "Zugang, Mischplatz mit Fotos, Anlieferung, Wasser und Strom, Restsand."),
    Schedule("schedule", "Termine", "Termine", "Wann wünscht der Kunde?", "Wunschtermin und Priorität. Die Ausführung ergibt sich aus der Einsatzplanung."),
    Parties("parties", "Beteiligte", "Beteiligte", "Wer ist beteiligt?", "Kunde, Ansprechpartner vor Ort, Bauleiter und weitere Beteiligte."),
    Texts("texts", "Freitexte", "Freitexte", "Was sollten alle wissen?", "Hinweise und Zugang, Bemerkungen und weitere Freitexte, gern diktiert."),
    ;

    val number: Int get() = ordinal + 1
    val next: BasicsStep? get() = entries.getOrNull(ordinal + 1)
    val previous: BasicsStep? get() = entries.getOrNull(ordinal - 1)

    companion object {
        fun of(raw: String?): BasicsStep? = entries.firstOrNull { it.raw == raw }
    }
}

/** Stand eines Schritts: fehlende Pflicht- und wichtige Angaben (Wichtigste Angaben des Büros), ausgefüllte Felder. */
data class BasicsStepState(val missingRequired: List<String>, val missingImportant: List<String>, val filled: Int, val total: Int) {
    val isMarked: Boolean get() = missingRequired.isNotEmpty() || missingImportant.isNotEmpty()
    val missing: List<String> get() = missingRequired + missingImportant

    /** „Noch offen: Estrichart, Nenndicke“; ohne Lücken `null`. */
    val openText: String? get() = if (missing.isEmpty()) null else "Noch offen: ${missing.joinToString(", ")}"
}

/** Wie ein Feld erfasst wird (wie iOS `BasicsGuide.Input`). */
enum class BasicsInput { Tiles, List, YesNo, Stepper, Date, Floors, Text, LongText }

/**
 * Geführte Erfassung der Basisdaten nach dem Formular-Schema des Büros (wie iOS `BasicsGuide`): Felder je Schritt, Stand je
 * Schritt für die Markierung im Fortschritt, Einstieg aus einem Block der Bauakte und die passende Eingabe je Feld.
 */
class BasicsGuide(val schema: FormSchema) {
    private val parts = schema.creationParts()

    /** Wichtige Felder: die Wichtigsten Angaben des Büros. */
    val importantKeys: Set<String> get() = schema.keyFieldList().map { it.key }.toSet()

    fun groups(step: BasicsStep): List<FormGroup> = when (step) {
        BasicsStep.Object -> parts.objectGroups
        BasicsStep.Conditions -> if (parts.conditions.isEmpty()) emptyList() else listOf(FormGroup("baustelle", "Baustellenbedingungen", parts.conditions))
        BasicsStep.Schedule -> if (parts.schedule.isEmpty()) emptyList() else listOf(FormGroup("termine", "Termine", parts.schedule))
        BasicsStep.Parties -> emptyList()
        BasicsStep.Texts -> if (parts.texts.isEmpty()) emptyList() else listOf(FormGroup("freitexte", "Weitere Freitexte", parts.texts))
    }

    fun fields(step: BasicsStep): List<FormField> = groups(step).flatMap { it.fields }

    /** Schritt, in dem ein Feld erfasst wird; unbekannte Felder: `null`. */
    fun stepContaining(key: String): BasicsStep? = BasicsStep.entries.firstOrNull { step -> fields(step).any { it.key == key } }

    fun state(step: BasicsStep, values: Map<String, JsonElement>): BasicsStepState {
        val shown = fields(step).filter { schema.isShown(it, values) }
        val empty = shown.filter { isEmpty(schema.valueOf(it, values)) }
        val important = importantKeys
        return BasicsStepState(empty.filter { it.required }.map { it.label }, empty.filter { !it.required && it.key in important }.map { it.label },
            shown.size - empty.size, shown.size)
    }

    fun firstOpenStep(values: Map<String, JsonElement>): BasicsStep = BasicsStep.entries.firstOrNull { state(it, values).isMarked } ?: BasicsStep.Object

    fun firstStepMissingRequired(values: Map<String, JsonElement>): BasicsStep? =
        BasicsStep.entries.firstOrNull { state(it, values).missingRequired.isNotEmpty() }

    /** Diktat wie in der Erstbegehung: bei Freitexten und den Textangaben der Baustellenbedingungen. */
    fun offersDictation(field: FormField): Boolean =
        field.type == "textarea" || (field.type == "text" && fields(BasicsStep.Conditions).any { it.key == field.key })

    companion object {
        /** Höchstzahl der Werte, die als Kacheln erscheinen. */
        const val MAX_TILES = 6

        /** Ab dieser Länge (Zeichen) passt ein Wert nicht mehr gut in eine schmale Kachel. */
        const val LONG_TILE_LABEL = 22

        /**
         * Kacheln als Zeilen untereinander (Text umbrechend), sobald ein Wert lang ist, z. B. Produktnamen: In schmalen
         * Kacheln würden lange Bezeichnungen sonst mitten im Wort umbrechen oder abgeschnitten.
         */
        fun tilesAsRows(labels: List<String>): Boolean = labels.any { it.length > LONG_TILE_LABEL }

        fun input(field: FormField, lists: ValueLists): BasicsInput = when (field.type) {
            "select" -> if (lists.items(field.list ?: "").size <= MAX_TILES) BasicsInput.Tiles else BasicsInput.List
            "boolean" -> BasicsInput.YesNo
            "number", "integer" -> BasicsInput.Stepper
            "date" -> BasicsInput.Date
            "textarea" -> BasicsInput.LongText
            else -> if (field.key == "floors" && field.path == "project.floors") BasicsInput.Floors else BasicsInput.Text
        }

        /** Schrittweite für Plus und Minus: Millimeter in 5er-Schritten, sonst 1. */
        fun stepSize(field: FormField): Double = if (field.unit?.lowercase() == "mm") 5.0 else 1.0

        /** Plus und Minus auf dem Raster der Schrittweite, nie unter null; ohne Wert beginnt Plus bei der Schrittweite. */
        fun stepped(value: Double?, delta: Int, field: FormField): Double {
            val size = stepSize(field)
            if (value == null) return if (delta > 0) size else 0.0
            val snapped = if (delta > 0) (floor(value / size) + 1) * size else (ceil(value / size) - 1) * size
            val result = maxOf(0.0, snapped)
            return if (field.type == "integer") result.roundToLong().toDouble() else result
        }

        /** Zahl für das Eingabefeld: ganze Zahlen ohne Komma, sonst mit deutschem Komma. */
        fun numberText(value: Double?): String = when {
            value == null -> ""
            value == floor(value) -> value.toLong().toString()
            else -> value.toString().replace('.', ',')
        }

        /** Wert eines Felds setzen (eigene Felder unter `custom`); `null` oder leer entfernt die Angabe nicht, sondern setzt sie leer. */
        fun setting(field: FormField, value: JsonElement?, values: Map<String, JsonElement>): Map<String, JsonElement> {
            val result = values.toMutableMap()
            val parts = field.projectKey.split('.')
            val stored = value ?: JsonNull
            if (parts.size == 2 && parts[0] == "custom") {
                val custom = ((result["custom"] as? JsonObject) ?: JsonObject(emptyMap())).toMutableMap()
                custom[parts[1]] = stored
                result["custom"] = JsonObject(custom)
            } else {
                result[field.projectKey] = stored
            }
            return result
        }

        fun isEmpty(value: JsonElement?): Boolean = when (value) {
            null, JsonNull -> true
            is JsonPrimitive -> value.isString && value.content.isBlank()
            else -> false
        }
    }
}

/**
 * Entwurf der Basisdaten (wie iOS `BasicsDraft`): Werte, Hinweise und Bemerkungen, der zuletzt geöffnete Schritt und der Stand
 * beim Öffnen. Ohne Änderung leer; für [Drafts] als Textfelder.
 */
data class BasicsDraft(
    val values: Map<String, JsonElement>,
    val siteNotes: String,
    val remarks: String,
    val step: BasicsStep,
    val baseValues: Map<String, JsonElement>,
    val baseSiteNotes: String,
    val baseRemarks: String,
) {
    val hasChanges: Boolean
        get() = normalized(values) != normalized(baseValues) || siteNotes.trim() != baseSiteNotes.trim() || remarks.trim() != baseRemarks.trim()

    /** Geänderte Felder (eigene als „custom.<schlüssel>“). */
    val changedKeys: List<String>
        get() {
            val now = flat(normalized(values))
            val before = flat(normalized(baseValues))
            return (now.keys + before.keys).filter { now[it] != before[it] }.sorted()
        }

    /** Für [Drafts]: ohne Änderung leer (kein Entwurf). */
    fun fields(): Map<String, String> = if (!hasChanges) emptyMap() else allFields()

    /** Immer vollständig, auch ohne Änderung (z. B. vor dem Abstecher in die Kamera, damit der Schritt erhalten bleibt). */
    fun allFields(): Map<String, String> = mapOf(
        "values" to EstrichOneApi.json.encodeToString(JsonObject.serializer(), JsonObject(values)),
        "siteNotes" to siteNotes, "remarks" to remarks, "step" to step.raw,
        "baseValues" to EstrichOneApi.json.encodeToString(JsonObject.serializer(), JsonObject(baseValues)),
        "baseSiteNotes" to baseSiteNotes, "baseRemarks" to baseRemarks,
    )

    companion object {
        fun from(fields: Map<String, String>?): BasicsDraft? {
            val values = fields?.get("values")?.let { runCatching { EstrichOneApi.json.decodeFromString(JsonObject.serializer(), it) }.getOrNull() } ?: return null
            val base = fields["baseValues"]?.let { runCatching { EstrichOneApi.json.decodeFromString(JsonObject.serializer(), it) }.getOrNull() } ?: JsonObject(emptyMap())
            return BasicsDraft(values, fields["siteNotes"].orEmpty(), fields["remarks"].orEmpty(), BasicsStep.of(fields["step"]) ?: BasicsStep.Object,
                base, fields["baseSiteNotes"].orEmpty(), fields["baseRemarks"].orEmpty())
        }

        /** Ohne leere Angaben (auch in `custom`). */
        fun normalized(values: Map<String, JsonElement>): Map<String, JsonElement> = buildMap {
            for ((key, value) in values) {
                when (value) {
                    is JsonObject -> normalized(value).takeIf { it.isNotEmpty() }?.let { put(key, JsonObject(it)) }
                    is JsonArray -> if (value.isNotEmpty()) put(key, value)
                    else -> if (!BasicsGuide.isEmpty(value)) put(key, normalize(value))
                }
            }
        }

        /** Zahlen einheitlich vergleichen (65 und 65.0 sind gleich). */
        private fun normalize(value: JsonElement): JsonElement {
            val primitive = value as? JsonPrimitive ?: return value
            if (primitive.isString) return primitive
            val number = primitive.contentOrNull?.toDoubleOrNull() ?: return primitive
            return JsonPrimitive(number)
        }

        private fun flat(values: Map<String, JsonElement>): Map<String, JsonElement> = buildMap {
            for ((key, value) in values) {
                if (key == "custom" && value is JsonObject) value.forEach { (inner, item) -> put("custom.$inner", item) } else put(key, value)
            }
        }

        const val FORM = "basics"
    }
}
