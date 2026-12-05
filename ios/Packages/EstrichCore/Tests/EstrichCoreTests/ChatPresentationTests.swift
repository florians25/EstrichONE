import Foundation
import Testing
@testable import EstrichCore

@Suite("Chat: Darstellung wie im Messenger (Liste, Datums-Trenner, Gruppierung)")
struct ChatPresentationTests {
    private var calendar: Calendar {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.locale = Locale(identifier: "de_DE")
        return calendar
    }

    /// Samstag, 5. Dezember 2026, 15:00 Uhr in Berlin.
    private let now = APIDate.parse("2026-12-05T14:00:00Z")!

    private func at(_ text: String) -> Date { APIDate.parse(text)! }

    @Test("Chat-Liste: heute Uhrzeit, gestern, Wochentag, sonst Datum")
    func listTime() {
        #expect(ChatPresentation.listTime(at("2026-12-05T08:41:00Z"), now: now, calendar: calendar) == "09:41")
        #expect(ChatPresentation.listTime(at("2026-12-04T23:05:00Z"), now: now, calendar: calendar) == "00:05")
        #expect(ChatPresentation.listTime(at("2026-12-04T22:30:00Z"), now: now, calendar: calendar) == "Gestern")
        #expect(ChatPresentation.listTime(at("2026-12-01T10:00:00Z"), now: now, calendar: calendar) == "Dienstag")
        #expect(ChatPresentation.listTime(at("2026-11-29T10:00:00Z"), now: now, calendar: calendar) == "Sonntag")
        #expect(ChatPresentation.listTime(at("2026-11-28T10:00:00Z"), now: now, calendar: calendar) == "28.11.26")
        #expect(ChatPresentation.listTime(at("2025-06-15T10:00:00Z"), now: now, calendar: calendar) == "15.06.25")
    }

    @Test("Verlauf: Datums-Trenner Heute, Gestern, Wochentag, Datum")
    func dayLabel() {
        #expect(ChatPresentation.dayLabel(at("2026-12-05T06:00:00Z"), now: now, calendar: calendar) == "Heute")
        #expect(ChatPresentation.dayLabel(at("2026-12-04T06:00:00Z"), now: now, calendar: calendar) == "Gestern")
        #expect(ChatPresentation.dayLabel(at("2026-11-30T06:00:00Z"), now: now, calendar: calendar) == "Montag")
        #expect(ChatPresentation.dayLabel(at("2026-11-28T06:00:00Z"), now: now, calendar: calendar) == "Samstag, 28. November")
        #expect(ChatPresentation.dayLabel(at("2025-12-24T06:00:00Z"), now: now, calendar: calendar) == "24. Dezember 2025")
    }

    private func message(_ index: Int, _ sender: UUID?, _ time: String) -> ChatMessage {
        ChatMessage(id: UUID(), conversationId: nil, senderId: sender, senderName: nil, text: "Text \(index)", createdAt: at(time), state: .sent,
                    isSystem: sender == nil)
    }

    @Test("Verlauf: Nachrichten desselben Absenders werden gruppiert, Tag, Pause und Systemhinweis trennen")
    func layout() {
        let anna = UUID(), max = UUID()
        let list = [
            message(1, anna, "2026-12-04T16:00:00Z"),
            message(2, anna, "2026-12-05T07:00:00Z"),
            message(3, anna, "2026-12-05T07:04:00Z"),
            message(4, max, "2026-12-05T07:05:00Z"),
            message(5, max, "2026-12-05T07:06:00Z"),
            message(6, max, "2026-12-05T07:30:00Z"),
            message(7, nil, "2026-12-05T07:31:00Z"),
            message(8, anna, "2026-12-05T07:32:00Z"),
        ]
        let rows = ChatPresentation.layout(list, calendar: calendar)
        #expect(rows.map(\.showsDay) == [true, true, false, false, false, false, false, false])
        #expect(rows.map(\.startsRun) == [true, true, false, true, false, true, true, true])
        #expect(rows.map(\.endsRun) == [true, false, true, false, true, true, true, true])
        #expect(ChatPresentation.layout([], calendar: calendar).isEmpty)
    }

    @Test("Chat-Liste: Vorschau mit „Sie:“, Absender in Gruppen, Symbol und Häkchen aus der Serverantwort")
    func preview() throws {
        let list = try JSONCoding.decoder.decode([ChatConversation].self, from: Data("""
        [{"id":"0193a1b2-0000-7000-8000-0000000c0a01","kind":"group","title":"Kolonne Süd","crewId":"0193a1b2-0000-7000-8000-0000000c0e01",
          "lastMessage":{"id":"0193a1b2-0000-7000-8000-0000000c0b01","senderUserId":"0193a1b2-0000-7000-8000-0000000c0c02","senderName":"Anna Lechner",
            "text":null,"createdAt":"2026-12-05T08:00:00Z","mine":false,"deleted":false,"attachment":"photo","location":false,"status":null},
          "lastActivityAt":"2026-12-05T08:00:00Z","unreadCount":2},
         {"id":"0193a1b2-0000-7000-8000-0000000c0a02","kind":"direct","title":"Anna Lechner",
          "lastMessage":{"id":"0193a1b2-0000-7000-8000-0000000c0b02","senderUserId":"0193a1b2-0000-7000-8000-0000000c0c01","senderName":"Max Huber",
            "text":"Bin da\\nbis gleich","createdAt":"2026-12-05T08:00:00Z","mine":true,"deleted":false,"location":false,"status":"delivered"},
          "lastActivityAt":"2026-12-05T08:00:00Z","unreadCount":0},
         {"id":"0193a1b2-0000-7000-8000-0000000c0a03","kind":"direct","title":"Lukas Brandl",
          "lastMessage":{"id":"0193a1b2-0000-7000-8000-0000000c0b03","senderUserId":"0193a1b2-0000-7000-8000-0000000c0c03","senderName":"Lukas Brandl",
            "text":null,"createdAt":"2026-12-05T08:00:00Z","mine":false,"deleted":false,"location":true},
          "lastActivityAt":"2026-12-05T08:00:00Z","unreadCount":0}]
        """.utf8))
        let group = list[0], own = list[1], place = list[2]
        #expect(group.lastMessageKind == .photo && group.lastMessageText == "Foto")
        #expect(group.lastMessagePrefix == "Anna: " && group.lastMessageState == nil)
        #expect(own.lastMessageMine && own.lastMessagePrefix == "Sie: " && own.lastMessageState == .delivered)
        #expect(own.lastMessageText == "Bin da bis gleich" && own.lastMessageKind == .text)
        #expect(place.lastMessageKind == .location && place.lastMessageText == "Standort" && place.lastMessagePrefix.isEmpty)
    }

    @Test("Chat: Farbe je Person stabil (wie Android), Zähler gekürzt")
    func colorsAndBadges() {
        let first = ChatPresentation.colorIndex("0193a1b2-de00-7000-8000-00000000a0a4", count: 6)
        #expect(first == ChatPresentation.colorIndex("0193A1B2-DE00-7000-8000-00000000A0A4", count: 6))
        #expect((0..<6).contains(first))
        #expect(ChatPresentation.colorIndex(nil, count: 0) == 0)
        #expect(ChatPresentation.colorIndex("abc", count: 7) == ((97 * 31 + 98) * 31 + 99) % 7)
        #expect(ChatPresentation.badge(0) == nil && ChatPresentation.badge(12) == "12" && ChatPresentation.badge(1200) == "999+")
    }
}
