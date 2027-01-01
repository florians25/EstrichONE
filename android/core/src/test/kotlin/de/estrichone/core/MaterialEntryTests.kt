package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

/** Gleiche Fälle wie `MaterialEntryTests` in EstrichCore. */
@DisplayName("Materialbedarf: Positionen aus Text und Diktat")
class MaterialEntryTests {
    private fun read(text: String) = MaterialEntryParser.parse(text).map { "${ShoppingLine.text(it.quantity)}|${it.unit ?: ""}|${it.name}" }

    private fun check(text: String, vararg expected: String) = assertEquals(expected.toList(), read(text), text)

    @Test
    fun `Mehrere Positionen in einem Satz`() {
        check("10 Rollen Randdämmstreifen, 5 Sack Zement und 2 Paletten EPS 40 mm", "10|Rolle|Randdämmstreifen", "5|Sack|Zement", "2|Palette|EPS 40 mm")
        check("Wir brauchen noch zehn Rollen Randdämmstreifen fünf Sack Zement und eine Palette Kies", "10|Rolle|Randdämmstreifen", "5|Sack|Zement",
            "1|Palette|Kies")
        check("3 Eimer Haftgrund. 20 kg Quarzsand. Bitte noch 4 Kartuschen Silikon.", "3|Eimer|Haftgrund", "20|kg|Quarzsand", "4|Kartusche|Silikon")
        check("Folie\n- 2,5 m² Trittschall\n3x Kantenschutz; Kleber", "1||Folie", "2,5|m²|Trittschall", "3||Kantenschutz", "1||Kleber")
        check("Randdämmstreifen 10 Rollen Folie", "1||Randdämmstreifen", "10|Rolle|Folie")
        check("Randdämmstreifen 10 Rollen und Folie 2 Rollen", "10|Rolle|Randdämmstreifen", "2|Rolle|Folie")
    }

    @Test
    fun `Maße bleiben in der Bezeichnung`() {
        check("Randdämmstreifen 8 mm", "1||Randdämmstreifen 8 mm")
        check("10 mm Randdämmstreifen", "1||10 mm Randdämmstreifen")
        check("2 Rollen Folie, 4 m breit", "2|Rolle|Folie, 4 m breit")
        check("2 Rollen Folie 4 m breit", "2|Rolle|Folie 4 m breit")
        check("5 Sack Zement 25 kg", "5|Sack|Zement 25 kg")
        check("1 Palette Estrich mit 40 Sack", "1|Palette|Estrich mit 40 Sack")
        check("Schrauben und Dübel", "1||Schrauben und Dübel")
        check("Schrauben und 8 mm Dübel", "1||Schrauben und 8 mm Dübel")
    }

    @Test
    fun `Mengen hinten, ohne Zahl und ohne Bezeichnung`() {
        check("Randdämmstreifen 10 Rollen", "10|Rolle|Randdämmstreifen")
        check("Zement: 5 Sack", "5|Sack|Zement")
        check("Sack Zement", "1|Sack|Zement")
        check("5 Eimer", "5||Eimer")
        check("kantenschutz", "1||Kantenschutz")
        check("eine halbe Palette Kies", "0,5|Palette|Kies")
        check("1.000 Stück Dübel", "1000|Stk|Dübel")
        check("12 x Fugenprofil", "12||Fugenprofil")
        check(" , ; \n")
        check("bitte")
    }

    @Test
    fun `Zahlwörter`() {
        listOf("zwölf" to 12.0, "fünfundzwanzig" to 25.0, "hundert" to 100.0, "zweihundertfünfzig" to 250.0, "anderthalb" to 1.5, "zweieinhalb" to 2.5,
            "tausend" to 1000.0, "einundzwanzig" to 21.0, "½" to 0.5).forEach { (word, value) -> assertEquals(value, MaterialEntryParser.number(word), word) }
        listOf("hund", "bund", "undzwanzig", "Kies", "", "10er", "1.").forEach { assertEquals(null, MaterialEntryParser.number(it), it) }
    }

    @Test
    fun `Übernahme auf die Liste, Artikel nur bei gleicher Bezeichnung`() {
        val known = listOf(ShoppingSuggestion.of(OrderArticle("a1", "material", "Haftgrund", "HG-1", "Eimer")))
        var basket = ShoppingBasket().added(MaterialEntryParser.parse("3 Haftgrund, 5 Sack Zement"), "EG", known)
        assertEquals(listOf("3 Eimer", "5 Sack"), basket.lines.map { it.quantityText })
        assertEquals(listOf("a1", null), basket.lines.map { it.materialId })
        assertEquals(listOf("EG", "EG"), basket.lines.map { it.floor })
        basket = basket.added(MaterialEntryParser.parse("noch 2 Sack zement"), "EG", known)
        assertEquals(listOf("3 Eimer", "7 Sack"), basket.lines.map { it.quantityText })
        basket = basket.added(MaterialEntryParser.parse("2 Sack Zement"), "OG", known)
        assertEquals(3, basket.count)
    }

    @Test
    fun `Liste aller Baustellen gruppiert, sucht und kennt überfällige Termine`() {
        fun item(akte: String, name: String, needed: String?, status: MaterialRequestStatus = MaterialRequestStatus.Requested) = MaterialOverviewLine(
            MaterialRequestLine("l-$name", 1, description = name, quantity = 2.0, unit = "Rolle", status = status), akte, "2026-$akte", "Halle $akte", null, "Max Huber",
            neededBy = needed)
        val items = listOf(item("1", "Folie", "2026-12-01"), item("2", "Kleber", null), item("1", "Zement", "2026-12-20", MaterialRequestStatus.Ordered))
        assertEquals(listOf("2026-1 Halle 1" to 2, "2026-2 Halle 2" to 1), MaterialOverview.groups(items).map { it.title to it.lines.size })
        assertEquals(listOf("Kleber"), MaterialOverview.groups(items, "halle 2 kleb").flatMap { it.lines }.map { it.line.description })
        assertEquals(0, MaterialOverview.groups(items, "xyz").size)
        val today = java.time.LocalDate.parse("2026-12-10")
        assertEquals("überfällig seit 01.12.", items[0].neededText(today))
        assertEquals(null, items[1].neededText(today))
        assertEquals(false, items[2].isOverdue(today))
        val on = AppModules()
        assertEquals(true, MaterialOverview.visible(on, setOf("materials.read")))
        assertEquals(false, MaterialOverview.visible(on, setOf("materials.request")))
        assertEquals(listOf("Offen", "Bestellt", "Aus Lager", "Alle"), MaterialOverviewFilter.entries.map { it.title })
    }

    @Test fun groupAddsNameAndUsualUnit() {
        fun check(key: String, text: String, vararg expected: String) = assertEquals(expected.toList(),
            MaterialEntryParser.parse(text, MaterialGroup.defaults.first { it.key == key }).map { "${ShoppingLine.text(it.quantity)}|${it.unit ?: ""}|${it.name}" }, text)
        check("sand", "", "1|t|Sand")
        check("sand", "5 t", "5|t|Sand")
        check("sand", "5 t 0/8", "5|t|Sand 0/8")
        check("sand", "0/8 5 t", "5|t|Sand 0/8")
        check("sand", "2,5 m³ Quarzsand", "2,5|m³|Quarzsand")
        check("cement", "20", "20|Sack|Zement")
        check("cement", "zwanzig Sack", "20|Sack|Zement")
        check("cement", "20 Sack CEM II", "20|Sack|Zement CEM II")
        check("insulation", "120 EPS 40 mm", "120|m²|Dämmung EPS 40 mm")
        check("insulation", "10 Rollen Randdämmstreifen", "10|Rolle|Randdämmstreifen")
        check("sand", "5 t Sand und 10 Rollen Folie", "5|t|Sand", "10|Rolle|Folie")
        check("other", "10 Rollen Folie", "10|Rolle|Folie")
        check("other", "")
        assertEquals(listOf(MaterialEntry(3.0, null, "Haftgrund")),
            MaterialEntryParser.parse("3 Haftgrund", MaterialGroup.defaults[1], known = listOf(ShoppingSuggestion.of("Haftgrund", "Eimer"))))
        assertEquals(MaterialGroup.defaults, MaterialGroup.all(ValueLists(emptyList())))
    }

    @Test fun singleKeepsOnePosition() {
        fun check(key: String, text: String, expected: String?) = assertEquals(expected,
            MaterialEntryParser.single(text, MaterialGroup.defaults.first { it.key == key })?.let { "${ShoppingLine.text(it.quantity)}|${it.unit ?: ""}|${it.name}" }, text)
        check("other", "10 Rollen Folie und Klebeband", "10|Rolle|Folie und Klebeband")
        check("other", "Folie, 4 m breit", "1||Folie, 4 m breit")
        check("other", "noch 5 Sack Zement", "5|Sack|Zement")
        check("other", "", null)
        check("sand", "", "1|t|Sand")
        check("sand", "0/8", "1|t|Sand 0/8")
        check("sand", "5 t 0/8", "5|t|Sand 0/8")
        check("cement", "20", "20|Sack|Zement")
    }

    @Test fun orderedWithMerchant() {
        val line = ShoppingLine(description = "Sand 0/8", quantity = 5.0, unit = "t")
        val ordered = line.ordered(true).orderedFrom(" Baustoffhandel Muster ")
        assertEquals(MaterialRequestStatus.Ordered, ordered.status)
        assertEquals("bestellt bei Baustoffhandel Muster", ordered.metaText)
        assertEquals(null, ordered.metaText(merchant = false))
        assertEquals("Baustoffhandel Muster", ordered.payload("b").str("orderedFrom"))
        assertEquals("", ordered.ordered(false).payload("b").str("orderedFrom"))
        assertEquals(null, ordered.ordered(false).orderedFrom)
        assertEquals(null, ordered.copyForRequest().orderedFrom)
        assertEquals(MaterialRequestStatus.Ordered, ordered.requested().status, "Vom Büro schon bestellt")
        assertEquals("Baustoffhandel Muster", ordered.requested().orderedFrom)
        assertEquals(listOf(ShoppingGroup.Ordered), ShoppingOverview.sections(listOf(ordered)).map { it.group })
        assertEquals(listOf(ShoppingGroup.Requested), ShoppingOverview.sections(listOf(ordered), mapOf(ordered.id to ShoppingGroup.Requested)).map { it.group })
        val list = MaterialMerchants.remember("Kieswerk Muster", listOf("Baustoffhandel Muster", "kieswerk muster"))
        assertEquals(listOf("Kieswerk Muster", "Baustoffhandel Muster"), list)
        assertEquals(list, MaterialMerchants.matches(list, ""))
        assertEquals(listOf("Kieswerk Muster"), MaterialMerchants.matches(list, "kies"))
        assertEquals(emptyList<String>(), MaterialMerchants.matches(list, "Kieswerk Muster"))
    }
}
