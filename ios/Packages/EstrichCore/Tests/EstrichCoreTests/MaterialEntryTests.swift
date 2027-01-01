import Foundation
import Testing
@testable import EstrichCore

/// Gleiche Fälle wie `MaterialEntryTests` in der Android-App.
@Suite("Materialbedarf: Positionen aus Text und Diktat")
struct MaterialEntryTests {
    private func check(_ text: String, _ expected: String...) {
        let read = MaterialEntryParser.parse(text).map { "\(ShoppingQuantity.text($0.quantity))|\($0.unit ?? "")|\($0.name)" }
        #expect(read == expected, "\(text)")
    }

    @Test("Mehrere Positionen in einem Satz")
    func sentence() {
        check("10 Rollen Randdämmstreifen, 5 Sack Zement und 2 Paletten EPS 40 mm", "10|Rolle|Randdämmstreifen", "5|Sack|Zement", "2|Palette|EPS 40 mm")
        check("Wir brauchen noch zehn Rollen Randdämmstreifen fünf Sack Zement und eine Palette Kies", "10|Rolle|Randdämmstreifen", "5|Sack|Zement",
            "1|Palette|Kies")
        check("3 Eimer Haftgrund. 20 kg Quarzsand. Bitte noch 4 Kartuschen Silikon.", "3|Eimer|Haftgrund", "20|kg|Quarzsand", "4|Kartusche|Silikon")
        check("Folie\n- 2,5 m² Trittschall\n3x Kantenschutz; Kleber", "1||Folie", "2,5|m²|Trittschall", "3||Kantenschutz", "1||Kleber")
        check("Randdämmstreifen 10 Rollen Folie", "1||Randdämmstreifen", "10|Rolle|Folie")
        check("Randdämmstreifen 10 Rollen und Folie 2 Rollen", "10|Rolle|Randdämmstreifen", "2|Rolle|Folie")
    }

    @Test("Maße bleiben in der Bezeichnung")
    func dimensions() {
        check("Randdämmstreifen 8 mm", "1||Randdämmstreifen 8 mm")
        check("10 mm Randdämmstreifen", "1||10 mm Randdämmstreifen")
        check("2 Rollen Folie, 4 m breit", "2|Rolle|Folie, 4 m breit")
        check("2 Rollen Folie 4 m breit", "2|Rolle|Folie 4 m breit")
        check("5 Sack Zement 25 kg", "5|Sack|Zement 25 kg")
        check("1 Palette Estrich mit 40 Sack", "1|Palette|Estrich mit 40 Sack")
        check("Schrauben und Dübel", "1||Schrauben und Dübel")
        check("Schrauben und 8 mm Dübel", "1||Schrauben und 8 mm Dübel")
    }

    @Test("Mengen hinten, ohne Zahl und ohne Bezeichnung")
    func trailing() {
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

    @Test("Zahlwörter")
    func numbers() {
        let words: [(String, Double)] = [("zwölf", 12), ("fünfundzwanzig", 25), ("hundert", 100), ("zweihundertfünfzig", 250), ("anderthalb", 1.5),
                                         ("zweieinhalb", 2.5), ("tausend", 1000), ("einundzwanzig", 21), ("½", 0.5)]
        for (word, value) in words { #expect(MaterialEntryParser.number(word) == value, "\(word)") }
        for word in ["hund", "bund", "undzwanzig", "Kies", "", "10er", "1."] { #expect(MaterialEntryParser.number(word) == nil, "\(word)") }
    }

    @Test("Gruppe ergänzt Bezeichnung und übliche Einheit")
    func group() {
        func check(_ key: String, _ text: String, _ expected: String...) {
            let read = MaterialEntryParser.parse(text, group: MaterialGroup.defaults.first { $0.key == key })
                .map { "\(ShoppingQuantity.text($0.quantity))|\($0.unit ?? "")|\($0.name)" }
            #expect(read == expected, "\(text)")
        }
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
        let known = MaterialEntryParser.parse("3 Haftgrund", group: MaterialGroup.defaults[1], known: [ShoppingSuggestion(name: "Haftgrund", unit: "Eimer")])
        #expect(known == [MaterialEntry(quantity: 3, unit: nil, name: "Haftgrund")])
        #expect(MaterialGroup.all(ValueLists([])) == MaterialGroup.defaults)
    }

    @Test("„Bestellt“ mit Händler: Nutzdaten, Anzeige, Abschnitt")
    func merchant() throws {
        let line = ShoppingLine(description: "Sand 0/8", quantity: 5, unit: "t")
        let ordered = line.ordered(true).ordered(from: " Baustoffhandel Muster ")
        #expect(ordered.status == .ordered)
        #expect(ordered.metaText == "bestellt bei Baustoffhandel Muster")
        #expect(ordered.metaText(merchant: false) == nil)
        #expect(ordered.payload(bauakteId: UUID())["orderedFrom"]?.string == "Baustoffhandel Muster")
        #expect(ordered.ordered(false).payload(bauakteId: UUID())["orderedFrom"]?.string == "")
        #expect(ordered.ordered(false).orderedFrom == nil)
        #expect(ordered.copyForRequest().orderedFrom == nil)
        #expect(ordered.requested().status == .ordered, "Vom Büro schon bestellt")
        #expect(ordered.requested().orderedFrom == "Baustoffhandel Muster")
        #expect(ShoppingOverview.sections([ordered]).map(\.group) == [.ordered])
        #expect(ShoppingOverview.sections([ordered], pinned: [ordered.id: .requested]).map(\.group) == [.requested])
        let list = MaterialMerchants.remember("Kieswerk Muster", in: ["Baustoffhandel Muster", "kieswerk muster"])
        #expect(list == ["Kieswerk Muster", "Baustoffhandel Muster"])
        #expect(MaterialMerchants.matches(list, text: "") == list)
        #expect(MaterialMerchants.matches(list, text: "kies") == ["Kieswerk Muster"])
        #expect(MaterialMerchants.matches(list, text: "Kieswerk Muster").isEmpty)
    }

    @Test("Eine Position je Eingabe: Komma und „und“ gehören zur Bezeichnung")
    func single() {
        func check(_ key: String, _ text: String, _ expected: String?) {
            let read = MaterialEntryParser.single(text, group: MaterialGroup.defaults.first { $0.key == key })
            #expect(read.map { "\(ShoppingQuantity.text($0.quantity))|\($0.unit ?? "")|\($0.name)" } == expected, Comment(rawValue: text))
        }
        check("other", "10 Rollen Folie und Klebeband", "10|Rolle|Folie und Klebeband")
        check("other", "Folie, 4 m breit", "1||Folie, 4 m breit")
        check("other", "noch 5 Sack Zement", "5|Sack|Zement")
        check("other", "", nil)
        check("sand", "", "1|t|Sand")
        check("sand", "0/8", "1|t|Sand 0/8")
        check("sand", "5 t 0/8", "5|t|Sand 0/8")
        check("cement", "20", "20|Sack|Zement")
    }

    @Test("Übernahme auf die Liste, Artikel nur bei gleicher Bezeichnung")
    func basket() {
        let article = OrderArticle(id: UUID(), source: "material", name: "Haftgrund", articleNumber: "HG-1", unit: "Eimer")
        let known = [ShoppingSuggestion(article: article)]
        var basket = ShoppingBasket()
        basket.add(MaterialEntryParser.parse("3 Haftgrund, 5 Sack Zement"), floor: "EG", known: known)
        #expect(basket.lines.map(\.quantityText) == ["3 Eimer", "5 Sack"])
        #expect(basket.lines.map(\.materialId) == [article.id, nil])
        #expect(basket.lines.map(\.floor) == ["EG", "EG"])
        basket.add(MaterialEntryParser.parse("noch 2 Sack zement"), floor: "EG", known: known)
        #expect(basket.lines.map(\.quantityText) == ["3 Eimer", "7 Sack"])
        basket.add(MaterialEntryParser.parse("2 Sack Zement"), floor: "OG", known: known)
        #expect(basket.count == 3)
    }

    @Test("Liste aller Baustellen gruppiert, sucht und kennt überfällige Termine")
    func overview() {
        let first = UUID()
        let second = UUID()
        func item(_ site: UUID, _ name: String, _ needed: String?, _ status: MaterialRequestStatus = .requested) -> MaterialOverviewLine {
            MaterialOverviewLine(line: MaterialRequestLine(id: UUID(), position: 1, description: name, quantity: 2, unit: "Rolle", status: status), bauakteId: site,
                                 bauakteNumber: site == first ? "2026-1" : "2026-2", bauakteTitle: site == first ? "Halle 1" : "Halle 2",
                                 requestedByName: "Max Huber", neededBy: needed)
        }
        let items = [item(first, "Folie", "2026-12-01"), item(second, "Kleber", nil), item(first, "Zement", "2026-12-20", .ordered)]
        #expect(MaterialOverview.groups(items).map(\.title) == ["2026-1 Halle 1", "2026-2 Halle 2"])
        #expect(MaterialOverview.groups(items).map(\.lines.count) == [2, 1])
        #expect(MaterialOverview.groups(items, search: "halle 2 kleb").flatMap(\.lines).map(\.line.description) == ["Kleber"])
        #expect(MaterialOverview.groups(items, search: "xyz").isEmpty)
        #expect(items[0].neededText(today: "2026-12-10") == "überfällig seit 01.12.")
        #expect(items[1].neededText(today: "2026-12-10") == nil)
        #expect(items[2].neededText(today: "2026-12-10") == "bis So. 20.12.")
        #expect(MaterialOverview.isVisible(modules: .allOn, permissions: ["materials.read"]))
        #expect(!MaterialOverview.isVisible(modules: .allOn, permissions: ["materials.request"]))
        #expect(MaterialOverviewFilter.allCases.map(\.title) == ["Offen", "Bestellt", "Aus Lager", "Alle"])
    }
}
