import Foundation

/// Vorschau, Filter, Detailabschnitte, Rechte zum Bearbeiten und Vorlage für das Bautagebuch in der App.
public enum DiaryDetail {
    /// Ein Abschnitt der Detailansicht: Überschrift und Fließtext (Zeilen mit Zeilenumbruch, ohne Aufzählungspunkte).
    public struct Block: Equatable, Sendable, Identifiable {
        public let key: String
        public let title: String
        public let text: String
        /// Warnfarbe (Behinderung, Bedenken, noch zu tun).
        public let isWarning: Bool
        public var id: String { key }
    }

    // MARK: Vorschau in der Liste

    /// Tätigkeit in einer Zeile: erster Absatz des Textes, sonst die ausgeführten Leistungen.
    public static func activity(_ entry: DiaryEntry, limit: Int = 140) -> String? {
        let text = entry.text.trimmingCharacters(in: .whitespacesAndNewlines)
        let first = text.split(whereSeparator: \.isNewline).map { $0.trimmingCharacters(in: .whitespaces) }.first { !$0.isEmpty }
        if let first {
            return first.count > limit ? String(first.prefix(limit - 1)).trimmingCharacters(in: .whitespaces) + "…" : first
        }
        let rooms = entry.journal.work.map(\.room).compactMap { DiaryJournal.clean($0) }
        return rooms.isEmpty ? nil : "Leistung: " + rooms.joined(separator: ", ")
    }

    /// „3 Personen, 24 Std., 4 Fotos, 1 Video“ (Personen aus dem Personal, sonst die Anzahl vor Ort).
    public static func previewFacts(_ entry: DiaryEntry) -> String? {
        var parts: [String] = []
        let journal = entry.journal
        if !journal.staff.isEmpty {
            let people = journal.staff.count == 1 ? "1 Person" : "\(journal.staff.count) Personen"
            parts.append(journal.totalHours > 0 ? "\(people), \(number(journal.totalHours)) Std." : people)
        } else if let workers = entry.workersPresent, workers > 0 {
            parts.append(workers == 1 ? "1 Person" : "\(workers) Personen")
        }
        let media = DiaryReportList.mediaText(photos: entry.photoFileIds.count, videos: entry.videoFileIds.count)
        if !entry.photoFileIds.isEmpty || !entry.videoFileIds.isEmpty { parts.append(media) }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    // MARK: Detailansicht

    /// Alle Textangaben des Tages in fester Reihenfolge; leere entfallen. Wetter und Lieferungen stehen separat (dezent).
    public static func blocks(_ entry: DiaryEntry) -> [Block] {
        let j = entry.journal
        var result: [Block] = []
        func add(_ key: String, _ title: String, _ text: String?, warning: Bool = false) {
            if let text = DiaryJournal.clean(text.map(FreeText.withoutBullets)) {
                result.append(Block(key: key, title: title, text: text, isWarning: warning))
            }
        }
        add("text", "Was wurde gemacht?", entry.text)
        let time = [j.startTime.map(clock), j.endTime.map(clock)].compactMap { $0 }
        if !time.isEmpty || DiaryJournal.clean(j.crew) != nil {
            let span = time.count == 2 ? "\(time[0]) bis \(time[1]) Uhr" : time.first.map { "ab \($0) Uhr" }
            add("time", "Arbeitszeit und Kolonne", [span, DiaryJournal.clean(j.crew)].compactMap { $0 }.joined(separator: ", "))
        }
        add("staff", "Personal", j.staff.map { person in
            [person.name, DiaryJournal.clean(person.role), person.hours.map { "\(number($0)) Std." }].compactMap { $0 }.joined(separator: ", ")
        }.joined(separator: "\n"))
        add("work", "Leistungen", j.work.map { work in
            [work.room, work.areaSquareMeters.map { "\(number($0)) m²" }, DiaryJournal.clean(work.screedType),
             work.thicknessMm.map { "\($0) mm" }, DiaryJournal.clean(work.note)].compactMap { $0 }.joined(separator: ", ")
        }.joined(separator: "\n"))
        add("equipment", "Geräte und Fahrzeuge", j.equipment.joined(separator: ", "))
        add("hindrances", j.hindranceNotice ? "Behinderung (Behinderungsanzeige)" : "Behinderungen", j.hindrances, warning: true)
        add("concerns", "Bedenken", j.concerns, warning: true)
        add("incidents", "Besondere Vorkommnisse", j.incidents, warning: true)
        add("instructions", "Anordnungen", j.instructions)
        add("visitors", "Besucher", j.visitors)
        add("openTasks", "Noch zu tun", j.openTasks, warning: true)
        add("remarks", "Anmerkungen", j.remarks)
        return result
    }

    /// Wetter dezent in einer Zeile: „Regen, 9 °C, mittags 12 °C, Niederschlag leicht, Wind schwach“.
    public static func weatherText(_ entry: DiaryEntry) -> String? {
        let j = entry.journal
        let parts = [entry.weather?.title, entry.temperatureCelsius.map { "\($0) °C" }, j.temperatureNoonCelsius.map { "mittags \($0) °C" },
                     j.precipitation.map { "Niederschlag \($0.title)" }, j.wind.map { "Wind \($0.title)" }].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// Materialeingang dezent: je Lieferung eine Zeile mit Menge, Lieferant und Lieferschein.
    public static func deliveriesText(_ entry: DiaryEntry) -> String? {
        let lines = entry.journal.deliveries.map { delivery in
            let amount = delivery.quantity.map { [number($0), delivery.unit].compactMap { $0 }.joined(separator: " ") }
            return [delivery.material, amount, DiaryJournal.clean(delivery.supplier),
                    DiaryJournal.clean(delivery.deliveryNote).map { "Lieferschein \($0)" }].compactMap { $0 }.joined(separator: ", ")
        }
        return lines.isEmpty ? nil : lines.joined(separator: "\n")
    }

    // MARK: Rechte

    /// Wer was am Eintrag darf (der Server prüft dasselbe: nur Verfasser oder „Alle Bauakten bearbeiten“).
    public struct Abilities: Equatable, Sendable {
        /// Text und Angaben ändern: eigener Eintrag am selben Tag, Büro und Bauleitung immer.
        public let edit: Bool
        /// Fotos und eine Notiz nachträglich ergänzen: eigener Eintrag, Büro und Bauleitung.
        public let amend: Bool

        public init(edit: Bool, amend: Bool) {
            self.edit = edit
            self.amend = amend
        }
    }

    public static func abilities(_ entry: DiaryEntry, userId: UUID?, canWriteDiary: Bool, canEditAll: Bool, today: String) -> Abilities {
        guard canWriteDiary || canEditAll else { return Abilities(edit: false, amend: false) }
        let own = userId != nil && entry.authorUserId == userId
        return Abilities(edit: canEditAll || (own && entry.day == today), amend: canEditAll || own)
    }

    /// Nachtrag an die Anmerkungen anhängen: „Nachtrag 21.12.2026, 16:05: Text“.
    public static func appendingNote(_ note: String, to remarks: String?, at date: Date) -> String? {
        guard let text = DiaryJournal.clean(note) else { return remarks }
        let stamp = date.formatted(.dateTime.day(.twoDigits).month(.twoDigits).year().hour(.twoDigits(amPM: .omitted)).minute(.twoDigits))
        let line = "Nachtrag \(stamp): \(text)"
        guard let old = DiaryJournal.clean(remarks) else { return line }
        return old + "\n" + line
    }

    // MARK: Filter

    public enum Period: String, CaseIterable, Identifiable, Sendable {
        case all, week, month

        public var id: String { rawValue }

        public var title: String {
            switch self {
            case .all: "Alle Tage"
            case .week: "Letzte 7 Tage"
            case .month: "Letzte 30 Tage"
            }
        }

        fileprivate var days: Int? {
            switch self {
            case .all: nil
            case .week: 7
            case .month: 30
            }
        }
    }

    /// Filter nach Verfasser (`nil` = alle) und Zeitraum.
    public struct Filter: Equatable, Sendable {
        public var author: UUID?
        public var period: Period

        public init(author: UUID? = nil, period: Period = .all) {
            self.author = author
            self.period = period
        }

        public var isActive: Bool { author != nil || period != .all }

        public func apply(_ entries: [DiaryEntry], today: Date = .now) -> [DiaryEntry] {
            let start = period.days.flatMap { Calendar.current.date(byAdding: .day, value: -($0 - 1), to: Calendar.current.startOfDay(for: today)) }
            return entries.filter { entry in
                if let author, entry.authorUserId != author { return false }
                if let start, let day = CalendarDay.date(entry.day), day < start { return false }
                return true
            }
        }
    }

    /// Verfasser im Filter.
    public struct Author: Identifiable, Equatable, Sendable {
        public let id: UUID
        public let name: String
    }

    /// Verfasser für den Filter: Name und ID, nach Name sortiert; unbekannte Namen entfallen.
    public static func authors(_ entries: [DiaryEntry], names: [UUID: String]) -> [Author] {
        let ids = Set(entries.compactMap(\.authorUserId))
        return ids.compactMap { id in names[id].map { Author(id: id, name: $0) } }.sorted { $0.name.localizedCompare($1.name) == .orderedAscending }
    }

    // MARK: Vorlage

    /// „Letzten Bericht übernehmen“: Arbeitszeit, Kolonne, Personal mit Stunden und Geräte des letzten Eintrags. Text, Behinderungen,
    /// Lieferungen, Fotos und Unterschrift gehören zum Tag und werden nicht übernommen.
    public static func template(from previous: DiaryEntry, into journal: DiaryJournal) -> DiaryJournal {
        var result = journal
        let old = previous.journal
        if DiaryJournal.clean(result.startTime) == nil { result.startTime = old.startTime }
        if DiaryJournal.clean(result.endTime) == nil { result.endTime = old.endTime }
        if DiaryJournal.clean(result.crew) == nil { result.crew = old.crew }
        for person in old.staff where !result.staff.contains(where: { ($0.userId != nil && $0.userId == person.userId) || $0.name == person.name }) {
            result.staff.append(DiaryStaff(userId: person.userId, name: person.name, hours: person.hours, role: person.role))
        }
        for item in old.equipment where !result.equipment.contains(item) { result.equipment.append(item) }
        return result
    }

    /// Letzter Eintrag vor dem Tag (für die Vorlage), sonst `nil`.
    public static func previous(_ entries: [DiaryEntry], before day: String) -> DiaryEntry? {
        entries.filter { $0.day < day }.max { ($0.day, $0.createdAt ?? .distantPast) < ($1.day, $1.createdAt ?? .distantPast) }
    }

    // MARK: Hilfen

    static func number(_ value: Double) -> String {
        value.formatted(.number.precision(.fractionLength(0...2)).locale(Locale(identifier: "de_DE")))
    }

    /// „07:30:00“ wird „07:30“.
    static func clock(_ text: String) -> String {
        let parts = text.split(separator: ":")
        return parts.count >= 2 ? "\(parts[0]):\(parts[1])" : text
    }
}

extension BauakteService {
    /// Eintrag ändern (feldweise, `diary.update`); der Server lässt nur den Verfasser oder Büro und Bauleitung zu.
    public func updateDiaryEntry(_ id: UUID, changes: [String: JSONValue]) async throws(SiteRecordError) {
        do {
            try await store.update(.diaryEntry, id: id, changes: changes)
        } catch {
            throw .from(error)
        }
    }

    /// Nachtrag: Fotos und Videos verknüpfen und eine Notiz an die Anmerkungen anhängen.
    public func amendDiaryEntry(_ entry: DiaryEntry, note: String, photoFileIds: [UUID] = [], videoFileIds: [UUID] = [],
                                at date: Date = .now) async throws(SiteRecordError) {
        var changes: [String: JSONValue] = [:]
        func unique(_ ids: [UUID]) -> [UUID] {
            var seen = Set<UUID>()
            return ids.filter { seen.insert($0).inserted }
        }
        let photos = unique(entry.photoFileIds + photoFileIds), videos = unique(entry.videoFileIds + videoFileIds)
        guard photos.count <= NewDiaryEntry.maxPhotos, videos.count <= NewDiaryEntry.maxVideos else { throw .tooManyMedia }
        if !photoFileIds.isEmpty { changes["photoFileIds"] = .array(photos.map { JSONValue($0) }) }
        if !videoFileIds.isEmpty { changes["videoFileIds"] = .array(videos.map { JSONValue($0) }) }
        if let remarks = DiaryDetail.appendingNote(note, to: entry.journal.remarks, at: date), DiaryJournal.clean(note) != nil {
            changes["remarks"] = .string(remarks)
        }
        guard !changes.isEmpty else { throw .textRequired }
        try await updateDiaryEntry(entry.id, changes: changes)
    }
}
