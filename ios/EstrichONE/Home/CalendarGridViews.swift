import EstrichCore
import SwiftUI

// MARK: Terminübersicht

/// Terminübersicht wie im Google Kalender: links Wochentag und Tageszahl (heute im Kreis), rechts je Termin eine farbige
/// Karte; ganztägige einzeilig, Zeittermine mit Zeit darunter. Zwischen den Wochen eine dezente Überschrift, heute eine Linie
/// für die aktuelle Uhrzeit. Leere Tage entfallen; am Ende lädt die Liste von selbst weiter.
struct CalendarAgendaList: View {
    let from: Date
    let to: Date
    let entries: [CalendarEntry]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    let loadMore: () -> Void

    struct DayGroup: Identifiable {
        let day: Date
        let entries: [CalendarEntry]
        /// Erster Tag einer neuen Woche in der Liste: Überschrift „14. bis 20. Dezember“.
        var weekTitle: String?
        var id: Date { day }
    }

    private var days: [DayGroup] {
        var result: [DayGroup] = []
        var day = calendar.startOfDay(for: from)
        var lastWeek: Date?
        while day <= to {
            let items = CalendarDayLayout.sortedForDay(entries.filter { $0.touches(day: day, calendar: calendar) })
            if !items.isEmpty || calendar.isDateInToday(day) {
                let week = CalendarGrid.startOfWeek(day, calendar: calendar)
                var group = DayGroup(day: day, entries: items)
                if week != lastWeek {
                    group.weekTitle = Self.weekTitle(week, calendar: calendar)
                    lastWeek = week
                }
                result.append(group)
            }
            guard let next = calendar.date(byAdding: .day, value: 1, to: day) else { break }
            day = next
        }
        return result
    }

    static func weekTitle(_ monday: Date, calendar: Calendar) -> String {
        let sunday = calendar.date(byAdding: .day, value: 6, to: monday) ?? monday
        if calendar.isDate(monday, equalTo: sunday, toGranularity: .month) {
            return "\(monday.formatted(.dateTime.day())). bis \(sunday.formatted(.dateTime.day().month(.wide)))"
        }
        return "\(monday.formatted(.dateTime.day().month(.wide))) bis \(sunday.formatted(.dateTime.day().month(.wide)))"
    }

    var body: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 0) {
                let groups = days
                if groups.isEmpty {
                    ContentUnavailableView("Keine Termine", systemImage: "calendar", description: Text("In diesem Zeitraum ist nichts eingetragen."))
                }
                ForEach(groups) { group in
                    if let title = group.weekTitle {
                        Text(title.uppercased())
                            .font(Typo.label)
                            .foregroundStyle(Theme.textSecondary)
                            .padding(.leading, 64)
                            .padding(.top, Space.l)
                            .padding(.bottom, Space.xs)
                            .accessibilityAddTraits(.isHeader)
                    }
                    dayRow(group)
                }
                Button("Weitere Termine anzeigen", action: loadMore)
                    .buttonStyle(.bordered)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, Space.l)
                    .padding(.bottom, 72)
            }
            .padding(.trailing, Space.m)
        }
        .background(Theme.canvas)
    }

    private func dayRow(_ group: DayGroup) -> some View {
        let today = calendar.isDateInToday(group.day)
        let nowIndex: Int? = today ? group.entries.firstIndex { !$0.allDay && !$0.isBanner(calendar: calendar) && $0.start > .now } ?? group.entries.count : nil
        return HStack(alignment: .top, spacing: Space.s) {
            VStack(spacing: 2) {
                Text(group.day.formatted(.dateTime.weekday(.abbreviated)).uppercased())
                    .font(Typo.label)
                    .foregroundStyle(today ? Theme.accent : Theme.textSecondary)
                Text(group.day.formatted(.dateTime.day()))
                    .font(.title3.monospacedDigit())
                    .foregroundStyle(today ? Theme.onAccent : Theme.textPrimary)
                    .frame(width: 38, height: 38)
                    .background { if today { Circle().fill(Theme.accentFill) } }
                if let holiday = snapshot?.holiday(on: group.day, calendar: calendar) {
                    Text(holiday).font(.caption2).foregroundStyle(Theme.danger).lineLimit(2).multilineTextAlignment(.center)
                }
            }
            .frame(width: 56)
            .accessibilityElement(children: .combine)
            VStack(alignment: .leading, spacing: 6) {
                if group.entries.isEmpty {
                    Text("Nichts geplant")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textTertiary)
                        .padding(.vertical, Space.s)
                }
                ForEach(Array(group.entries.enumerated()), id: \.element.id) { index, entry in
                    if index == nowIndex { CalendarNowLine() }
                    Button { select(entry) } label: { CalendarAgendaCard(entry: entry, day: group.day, calendar: calendar) }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("calendarAgendaRow")
                }
                if nowIndex == group.entries.count, !group.entries.isEmpty { CalendarNowLine() }
            }
        }
        .padding(.top, Space.s)
    }
}

/// Linie mit Punkt für die aktuelle Uhrzeit.
struct CalendarNowLine: View {
    var body: some View {
        HStack(spacing: 0) {
            Circle().fill(Theme.danger).frame(width: 9, height: 9)
            Rectangle().fill(Theme.danger).frame(height: 1.5)
        }
        .padding(.leading, -4)
        .accessibilityLabel("Jetzt, \(Date.now.formatted(date: .omitted, time: .shortened))")
    }
}

/// Karte der Terminübersicht: volle Kalenderfarbe, Schrift mit Kontrast. Ganztägige einzeilig, sonst Titel und Zeit.
struct CalendarAgendaCard: View {
    let entry: CalendarEntry
    let day: Date
    let calendar: Calendar

    var body: some View {
        let banner = entry.allDay || entry.isBanner(calendar: calendar)
        let invited = entry.occurrence?.myResponse == "needsAction"
        let declined = entry.occurrence?.myResponse == "declined"
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: Space.xs) {
                if entry.isOverlay {
                    Image(systemName: entry.overlayItem?.layer == "absences" ? "sun.max" : "hammer").font(Typo.meta)
                }
                Text(entry.title)
                    .font(Typo.bodyStrong)
                    .lineLimit(banner ? 1 : 2)
                    .truncationMode(.tail)
                    .strikethrough(declined)
                if entry.pending { Image(systemName: "arrow.up.circle").font(Typo.meta).accessibilityLabel("wird übertragen") }
            }
            if !banner {
                Text(CalendarGrid.timeText(entry, on: day, calendar: calendar))
                    .font(Typo.subhead.monospacedDigit())
                    .opacity(0.9)
                if let subtitle = entry.subtitle {
                    Text(subtitle).font(Typo.meta).lineLimit(1).opacity(0.9)
                }
            }
            if let response = CalendarResponseChoice.text(entry.occurrence?.myResponse), invited {
                Text(response).font(Typo.labelStrong)
            }
        }
        .foregroundStyle(invited || declined ? entry.tint : entry.textOnTint)
        .padding(.horizontal, Space.m)
        .padding(.vertical, banner ? 6 : Space.s)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background {
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(invited || declined ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.85 : 1))
        }
        .overlay {
            if invited || declined { RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(entry.tint, lineWidth: 1.5) }
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

enum CalendarDayTitle {
    static func text(_ day: Date, calendar: Calendar) -> String {
        let text = day.formatted(.dateTime.weekday(.wide).day().month(.wide))
        if calendar.isDateInToday(day) { return "Heute, \(text)" }
        if calendar.isDateInTomorrow(day) { return "Morgen, \(text)" }
        return text
    }
}

/// Zeile eines Eintrags: Farbe, Zeit, Titel, Ort bzw. Kolonne, Kalender und Antwort.
struct CalendarEntryRow: View {
    let entry: CalendarEntry
    let day: Date
    let calendar: Calendar

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            RoundedRectangle(cornerRadius: 2, style: .continuous)
                .fill(entry.tint)
                .frame(width: 4)
                .frame(minHeight: 36)
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: Space.xs) {
                    if entry.isOverlay {
                        Image(systemName: entry.overlayItem?.layer == "absences" ? "sun.max" : "hammer")
                            .font(Typo.meta)
                            .foregroundStyle(entry.tint)
                    }
                    Text(entry.title)
                        .font(Typo.bodyStrong)
                        .foregroundStyle(entry.occurrence?.myResponse == "declined" ? Theme.textTertiary : Theme.textPrimary)
                        .strikethrough(entry.occurrence?.myResponse == "declined")
                        .lineLimit(2)
                }
                Text(CalendarGrid.timeText(entry, on: day, calendar: calendar))
                    .font(Typo.subhead.monospacedDigit())
                    .foregroundStyle(Theme.textSecondary)
                if let subtitle = entry.subtitle {
                    Text(subtitle).font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(1)
                }
                HStack(spacing: Space.s) {
                    Text(source).font(Typo.label).foregroundStyle(Theme.textTertiary)
                    if let response = CalendarResponseChoice.text(entry.occurrence?.myResponse) {
                        Text(response).font(Typo.labelStrong).foregroundStyle(entry.occurrence?.myResponse == "needsAction" ? Theme.warning : Theme.textSecondary)
                    }
                    if entry.pending {
                        Label("wird übertragen", systemImage: "arrow.up.circle").font(Typo.label).foregroundStyle(Theme.textSecondary)
                    }
                }
            }
            Spacer(minLength: 0)
        }
        .padding(.vertical, Space.xxs)
        .contentShape(Rectangle())
    }

    private var source: String {
        if let item = entry.overlayItem { return item.layer == "absences" ? "Abwesenheit" : "Baustellenplanung" }
        return entry.occurrence?.calendarName ?? ""
    }
}

// MARK: Monat

/// Monatsraster wie im Google Kalender: mehrtägige Einträge als durchgehende Balken je Woche, Einzeltermine als einzeilige
/// farbige Chips (am Rand abgeschnitten, nie umbrochen), bei Überlauf „+N“. Heute als gefüllter Kreis.
struct CalendarMonthGrid: View {
    let month: Date
    let entries: [CalendarEntry]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    let openDay: (Date) -> Void

    private let weekdays = ["M", "D", "M", "D", "F", "S", "S"]
    private let laneHeight: CGFloat = 18
    private let dayHeader: CGFloat = 26

    var body: some View {
        let days = CalendarGrid.monthDays(month, calendar: calendar)
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                ForEach(Array(weekdays.enumerated()), id: \.offset) { _, day in
                    Text(day)
                        .font(Typo.labelStrong)
                        .foregroundStyle(Theme.textSecondary)
                        .frame(maxWidth: .infinity)
                }
            }
            .padding(.vertical, Space.xs)
            .accessibilityHidden(true)
            GeometryReader { geometry in
                let rowHeight = geometry.size.height / 6
                let capacity = max(1, Int((rowHeight - dayHeader) / laneHeight))
                VStack(spacing: 0) {
                    ForEach(0 ..< 6, id: \.self) { row in
                        week(Array(days[row * 7 ..< row * 7 + 7]), capacity: capacity, width: geometry.size.width / 7)
                            .frame(height: rowHeight)
                            .overlay(alignment: .top) { Rectangle().fill(Theme.separator).frame(height: 0.5) }
                    }
                }
            }
        }
        .background(Theme.surface)
    }

    private func week(_ days: [Date], capacity: Int, width: CGFloat) -> some View {
        let weekEntries = entries.filter { entry in days.contains { entry.touches(day: $0, calendar: calendar) } }
        let bars = CalendarDayLayout.bars(weekEntries, days: days, calendar: calendar)
        let byId = Dictionary(weekEntries.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        // Je Tag: Anzahl der Einträge, die nicht in die Zelle passen.
        let overflowing = days.indices.map { index in bars.contains { $0.first <= index && $0.last >= index && $0.lane >= capacity } }
        let visible = bars.filter { bar in
            bar.lane < capacity - 1 || (bar.lane == capacity - 1 && !(bar.first ... bar.last).contains { overflowing[$0] })
        }
        let hiddenCount = days.indices.map { index in bars.filter { $0.first <= index && $0.last >= index }.count - visible.filter { $0.first <= index && $0.last >= index }.count }
        return ZStack(alignment: .topLeading) {
            HStack(spacing: 0) {
                ForEach(Array(days.enumerated()), id: \.offset) { index, day in
                    dayCell(day)
                        .frame(width: width)
                        .frame(maxHeight: .infinity, alignment: .top)
                        .overlay(alignment: .trailing) { if index < 6 { Rectangle().fill(Theme.separator).frame(width: 0.5) } }
                }
            }
            ForEach(visible, id: \.id) { bar in
                if let entry = byId[bar.id] {
                    Button { select(entry) } label: { CalendarChip(entry: entry) }
                        .buttonStyle(.plain)
                        .frame(width: width * CGFloat(bar.last - bar.first + 1) - 3, height: laneHeight - 2)
                        .offset(x: width * CGFloat(bar.first) + 1.5, y: dayHeader + CGFloat(bar.lane) * laneHeight)
                }
            }
            ForEach(Array(days.enumerated()), id: \.offset) { index, day in
                if hiddenCount[index] > 0 {
                    Button { openDay(day) } label: {
                        Text("+\(hiddenCount[index])")
                            .font(.caption2.weight(.semibold).monospacedDigit())
                            .foregroundStyle(Theme.textSecondary)
                            .frame(width: width - 3, height: laneHeight - 2)
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("\(hiddenCount[index]) weitere Termine")
                    .accessibilityIdentifier("calendarMoreButton")
                    .offset(x: width * CGFloat(index) + 1.5, y: dayHeader + CGFloat(capacity - 1) * laneHeight)
                }
            }
        }
        .clipped()
    }

    private func dayCell(_ day: Date) -> some View {
        let inMonth = calendar.isDate(day, equalTo: month, toGranularity: .month)
        let today = calendar.isDateInToday(day)
        return Text(day.formatted(.dateTime.day()))
            .font(Typo.labelStrong.monospacedDigit())
            .foregroundStyle(today ? Theme.onAccent : inMonth ? Theme.textPrimary : Theme.textTertiary)
            .frame(width: 22, height: 22)
            .background { if today { Circle().fill(Theme.accentFill) } }
            .padding(.top, 2)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            .contentShape(Rectangle())
            .onTapGesture { openDay(day) }
            .accessibilityLabel(CalendarDayTitle.text(day, calendar: calendar))
            .accessibilityAddTraits(.isButton)
    }
}

/// Einzeiliger Chip bzw. Balken (Monat, Kopfzeile): volle Kalenderfarbe, Text am Rand abgeschnitten statt umbrochen.
struct CalendarChip: View {
    let entry: CalendarEntry

    var body: some View {
        let invited = entry.occurrence?.myResponse == "needsAction"
        Text(entry.title)
            .font(.caption2.weight(.semibold))
            .lineLimit(1)
            .fixedSize()
            .foregroundStyle(invited ? entry.tint : entry.textOnTint)
            .padding(.horizontal, 4)
            .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity, alignment: .leading)
            .background {
                RoundedRectangle(cornerRadius: 4, style: .continuous).fill(invited ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.85 : 1))
            }
            .overlay { if invited { RoundedRectangle(cornerRadius: 4, style: .continuous).strokeBorder(entry.tint, lineWidth: 1) } }
            .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(entry.title)
            .accessibilityAddTraits(.isButton)
    }
}

/// „+n weitere“: alle Einträge eines Tages.
struct CalendarDayListView: View {
    let day: Date
    let entries: [CalendarEntry]
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    let openDay: () -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        List {
            ForEach(CalendarDayLayout.sortedForDay(entries)) { entry in
                Button { select(entry) } label: { CalendarEntryRow(entry: entry, day: day, calendar: calendar) }
                    .buttonStyle(.plain)
            }
        }
        .listStyle(.plain)
        .navigationTitle(CalendarDayTitle.text(day, calendar: calendar))
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .cancellationAction) { Button("Schließen") { dismiss() } }
            ToolbarItem(placement: .primaryAction) { Button("Tag öffnen", action: openDay) }
        }
    }
}

// MARK: Tag, 3 Tage, Woche

/// Zeitraster wie im Google Kalender: oben Wochentag und Tageszahl, darunter ganztägige und mehrtägige Einträge als
/// durchgehende Balken, darunter die Stunden. Überschneidende Termine: fast gleichzeitige nebeneinander, spätere eingerückt
/// darüber, zu viele als „+N“ (siehe `CalendarDayLayout`).
struct CalendarTimeGrid: View {
    let days: [Date]
    let entries: [CalendarEntry]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    let create: (Date) -> Void
    let openDay: (Date) -> Void
    /// „+N“: alle Termine des Tages zeigen.
    let showMore: (Date) -> Void

    private let hourHeight: CGFloat = 56
    private let gutter: CGFloat = 46
    private let laneHeight: CGFloat = 22
    private let laneLimit = 3

    var body: some View {
        VStack(spacing: 0) {
            dayHeader
            banners
            Divider()
            ScrollViewReader { proxy in
                ScrollView {
                    ZStack(alignment: .topLeading) {
                        hourLines
                        HStack(spacing: 0) {
                            Color.clear.frame(width: gutter)
                            ForEach(days, id: \.self) { day in
                                dayColumn(day)
                                    .overlay(alignment: .leading) { Rectangle().fill(Theme.separator).frame(width: 0.5) }
                            }
                        }
                        nowLine
                    }
                    .frame(height: hourHeight * 24)
                }
                .onAppear { proxy.scrollTo(7, anchor: .top) }
            }
        }
        .background(Theme.surface)
        // Große Schrift: Raster bleibt lesbar (Text wird gekürzt, nicht mitten im Wort umbrochen); voller Text im Detail und für VoiceOver.
        .dynamicTypeSize(...DynamicTypeSize.xxLarge)
    }

    private var dayHeader: some View {
        HStack(spacing: 0) {
            Color.clear.frame(width: gutter, height: 1)
            ForEach(days, id: \.self) { day in
                let today = calendar.isDateInToday(day)
                Button { openDay(day) } label: {
                    VStack(spacing: 2) {
                        Text(days.count > 3 ? String(day.formatted(.dateTime.weekday(.narrow))) : day.formatted(.dateTime.weekday(.abbreviated)).uppercased())
                            .font(Typo.label)
                            .foregroundStyle(today ? Theme.accent : Theme.textSecondary)
                        Text(day.formatted(.dateTime.day()))
                            .font(.title3.monospacedDigit())
                            .foregroundStyle(today ? Theme.onAccent : Theme.textPrimary)
                            .frame(width: 36, height: 36)
                            .background { if today { Circle().fill(Theme.accentFill) } }
                        if let holiday = snapshot?.holiday(on: day, calendar: calendar) {
                            Text(holiday).font(.caption2).foregroundStyle(Theme.danger).lineLimit(1)
                        }
                    }
                    .frame(maxWidth: .infinity)
                }
                .buttonStyle(.plain)
                .accessibilityLabel(CalendarDayTitle.text(day, calendar: calendar))
            }
        }
        .padding(.vertical, Space.xs)
    }

    /// Ganztägige, mehrtägige und Einträge der Ebenen: durchgehende Balken, höchstens drei Zeilen, sonst „+N“ je Tag.
    @ViewBuilder
    private var banners: some View {
        let header = entries.filter { entry in entry.inHeader(calendar: calendar) && days.contains { entry.touches(day: $0, calendar: calendar) } }
        if !header.isEmpty {
            let bars = CalendarDayLayout.bars(header, days: days, calendar: calendar)
            let byId = Dictionary(header.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
            let overflowing = days.indices.map { index in bars.contains { $0.first <= index && $0.last >= index && $0.lane >= laneLimit } }
            let visible = bars.filter { bar in bar.lane < laneLimit - 1 || (bar.lane == laneLimit - 1 && !(bar.first ... bar.last).contains { overflowing[$0] }) }
            let lanes = min(laneLimit, (bars.map(\.lane).max() ?? 0) + 1)
            GeometryReader { geometry in
                let width = (geometry.size.width - gutter) / CGFloat(days.count)
                ZStack(alignment: .topLeading) {
                    ForEach(visible, id: \.id) { bar in
                        if let entry = byId[bar.id] {
                            Button { select(entry) } label: { CalendarChip(entry: entry) }
                                .buttonStyle(.plain)
                                .frame(width: width * CGFloat(bar.last - bar.first + 1) - 3, height: laneHeight - 3)
                                .offset(x: gutter + width * CGFloat(bar.first) + 1.5, y: CGFloat(bar.lane) * laneHeight)
                        }
                    }
                    ForEach(Array(days.enumerated()), id: \.offset) { index, day in
                        let hidden = bars.filter { $0.first <= index && $0.last >= index }.count - visible.filter { $0.first <= index && $0.last >= index }.count
                        if hidden > 0 {
                            Button { showMore(day) } label: {
                                Text("+\(hidden)").font(.caption2.weight(.semibold)).foregroundStyle(Theme.textSecondary)
                                    .frame(width: width - 3, height: laneHeight - 3)
                            }
                            .buttonStyle(.plain)
                            .accessibilityLabel("\(hidden) weitere ganztägige Einträge")
                            .offset(x: gutter + width * CGFloat(index) + 1.5, y: CGFloat(laneLimit - 1) * laneHeight)
                        }
                    }
                }
            }
            .frame(height: CGFloat(lanes) * laneHeight)
            .padding(.bottom, Space.xs)
            .dynamicTypeSize(...DynamicTypeSize.large)
        }
    }

    private var hourLines: some View {
        VStack(spacing: 0) {
            ForEach(0 ..< 24, id: \.self) { hour in
                HStack(alignment: .top, spacing: 0) {
                    Text(hour == 0 ? "" : String(format: "%02d:00", hour))
                        .font(.caption2.monospacedDigit())
                        .foregroundStyle(Theme.textTertiary)
                        .frame(width: gutter - 4, alignment: .trailing)
                        .offset(y: -7)
                    Rectangle().fill(Theme.separator).frame(height: 0.5).padding(.leading, 4)
                }
                .frame(height: hourHeight, alignment: .top)
                .id(hour)
            }
        }
    }

    @ViewBuilder
    private var nowLine: some View {
        if let today = days.firstIndex(where: { calendar.isDateInToday($0) }) {
            let minutes = calendar.dateComponents([.hour, .minute], from: .now)
            let offset = CGFloat((minutes.hour ?? 0) * 60 + (minutes.minute ?? 0)) / 60 * hourHeight
            GeometryReader { geometry in
                let width = (geometry.size.width - gutter) / CGFloat(days.count)
                HStack(spacing: 0) {
                    Circle().fill(Theme.danger).frame(width: 9, height: 9)
                    Rectangle().fill(Theme.danger).frame(height: 2)
                }
                .frame(width: width + 5)
                .offset(x: gutter + width * CGFloat(today) - 5, y: offset - 4.5)
            }
            .allowsHitTesting(false)
            .accessibilityHidden(true)
        }
    }

    private func dayColumn(_ day: Date) -> some View {
        GeometryReader { geometry in
            let width = geometry.size.width
            let placements = CalendarDayLayout.layout(entries, day: day, maxColumns: CalendarDayLayout.maxColumns(width: Double(width)),
                                                      indent: min(0.2, 14 / max(1, Double(width))), calendar: calendar)
            let byId = Dictionary(entries.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
            ZStack(alignment: .topLeading) {
                Color.clear
                    .contentShape(Rectangle())
                    .gesture(SpatialTapGesture().onEnded { value in
                        let minutes = max(0, min(23 * 60 + 30, Int(value.location.y / hourHeight * 60) / 30 * 30))
                        if let start = calendar.date(byAdding: .minute, value: minutes, to: calendar.startOfDay(for: day)) { create(start) }
                    })
                ForEach(placements, id: \.id) { placement in
                    let height = max(18, CGFloat(placement.endMinute - placement.startMinute) / 60 * hourHeight - 1)
                    let tileWidth = max(6, placement.widthFraction * width - 1)
                    Group {
                        if placement.isMore {
                            let hidden = placement.more.compactMap { byId[$0] }
                            CalendarMoreBlock(count: hidden.count)
                                .onTapGesture { showMore(day) }
                                .accessibilityElement(children: .ignore)
                                .accessibilityLabel("\(hidden.count) weitere Termine: \(hidden.map(\.title).joined(separator: ", "))")
                                .accessibilityAddTraits(.isButton)
                        } else if let entry = byId[placement.id] {
                            CalendarEventBlock(entry: entry, day: day, minutes: placement.endMinute - placement.startMinute, height: height,
                                               width: tileWidth, cascaded: placement.depth > 0, calendar: calendar)
                                .onTapGesture { select(entry) }
                                .accessibilityIdentifier("calendarEventBlock")
                        }
                    }
                    .frame(width: tileWidth, height: height)
                    .offset(x: placement.leadingFraction * width + 1, y: CGFloat(placement.startMinute) / 60 * hourHeight)
                    // „+N“ bleibt über eingerückten Terminen erreichbar.
                    .zIndex(placement.isMore ? 100 : Double(placement.depth))
                }
            }
        }
        .frame(maxWidth: .infinity)
    }
}

/// Sammelkachel „+N“ für Termine, die nicht mehr lesbar nebeneinander passen.
struct CalendarMoreBlock: View {
    let count: Int

    var body: some View {
        Text("+\(count)")
            .font(.caption.weight(.semibold).monospacedDigit())
            .lineLimit(1)
            .minimumScaleFactor(0.7)
            .foregroundStyle(Theme.textPrimary)
            .padding(.horizontal, 2)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            .padding(.top, 3)
            .background { RoundedRectangle(cornerRadius: 6, style: .continuous).fill(Theme.fillStrong) }
            .overlay { RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(Theme.separator, lineWidth: 1) }
            .contentShape(Rectangle())
    }
}

/// Bricht nur an Wortgrenzen um, nie mitten im Wort. Passt ein einzelnes Wort nicht in die Breite, wird es leicht verkleinert
/// und sonst mit „…“ gekürzt. Zeilen, die nicht mehr in die Höhe passen, entfallen; das nächste Wort zeigt dann, wenn Platz
/// ist, seinen Anfang mit „…“.
struct CalendarWordWrap: Layout {
    var spacing: CGFloat = 3

    private struct Row {
        var items: [(index: Int, width: CGFloat)] = []
        var width: CGFloat = 0
        var height: CGFloat = 0
    }

    private func rows(maxWidth: CGFloat, maxHeight: CGFloat, subviews: Subviews) -> [Row] {
        var rows: [Row] = []
        var current = Row()
        var used: CGFloat = 0
        for index in subviews.indices {
            let size = subviews[index].sizeThatFits(.unspecified)
            if !current.items.isEmpty, current.width + spacing + size.width > maxWidth {
                if used + current.height + size.height > maxHeight + 0.5 {
                    let rest = maxWidth - current.width - spacing
                    if rest >= 18 {
                        current.items.append((index, rest))
                        current.width = maxWidth
                    }
                    rows.append(current)
                    return rows
                }
                used += current.height
                rows.append(current)
                current = Row()
            }
            let width = min(size.width, maxWidth)
            current.width = current.items.isEmpty ? width : current.width + spacing + width
            current.items.append((index, width))
            current.height = max(current.height, size.height)
        }
        if !current.items.isEmpty { rows.append(current) }
        return rows
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let maxWidth = proposal.width ?? .infinity
        let maxHeight = proposal.height ?? .infinity
        let found = rows(maxWidth: maxWidth, maxHeight: maxHeight, subviews: subviews)
        let height = found.reduce(0) { $0 + $1.height }
        return CGSize(width: proposal.width ?? (found.map(\.width).max() ?? 0), height: min(height, maxHeight))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let found = rows(maxWidth: bounds.width, maxHeight: bounds.height, subviews: subviews)
        var placed = Set<Int>()
        var y = bounds.minY
        for row in found {
            var x = bounds.minX
            for item in row.items {
                subviews[item.index].place(at: CGPoint(x: x, y: y), proposal: ProposedViewSize(width: item.width, height: row.height))
                x += item.width + spacing
                placed.insert(item.index)
            }
            y += row.height
        }
        for index in subviews.indices where !placed.contains(index) {
            subviews[index].place(at: CGPoint(x: bounds.minX, y: bounds.maxY + 10000), proposal: ProposedViewSize(width: 0, height: 0))
        }
    }
}

/// Termin im Zeitraster: volle Kalenderfarbe, Titel fett oben links in Kontrastschrift. Kurze Termine als eine Zeile
/// „Titel, 9:00“; längere mit Titel (Umbruch nur an Wortgrenzen), darunter „9:00 bis 10:30“ und, wenn Platz ist, der Ort.
/// Unter 24 pt Breite nur die Farbe. Eingerückt darübergelegte Termine haben einen dünnen Rand in Hintergrundfarbe.
/// Der vollständige Text steht im Detail und für VoiceOver.
struct CalendarEventBlock: View {
    let entry: CalendarEntry
    let day: Date
    let minutes: Int
    let height: CGFloat
    let width: CGFloat
    var cascaded = false
    let calendar: Calendar
    @ScaledMetric(relativeTo: .caption) private var lineHeight: CGFloat = 15

    private var start: String { entry.start.formatted(date: .omitted, time: .shortened) }

    var body: some View {
        let declined = entry.occurrence?.myResponse == "declined"
        let invited = entry.occurrence?.myResponse == "needsAction"
        let rows = max(1, Int((height - 4) / lineHeight))
        let single = CalendarDayLayout.textLines(minutes: minutes) == 1 || rows < 2
        let showTime = !single && width >= 44
        let showSubtitle = showTime && CalendarDayLayout.textLines(minutes: minutes) >= 3 && entry.subtitle != nil && rows >= 4
        let titleRows = max(1, rows - (showTime ? 1 : 0) - (showSubtitle ? 1 : 0))
        Group {
            if Double(width) < CalendarDayLayout.colorOnlyWidth {
                Color.clear
            } else if single {
                (Text(entry.title).fontWeight(.semibold) + Text(width < 70 ? "" : ", \(start)"))
                    .font(.caption)
                    .lineLimit(1)
                    .truncationMode(.tail)
                    .strikethrough(declined)
            } else {
                VStack(alignment: .leading, spacing: 0) {
                    CalendarWordWrap {
                        ForEach(Array(entry.title.split(separator: " ").enumerated()), id: \.offset) { _, word in
                            Text(word)
                                .font(.caption.weight(.semibold))
                                .lineLimit(1)
                                .truncationMode(.tail)
                                .minimumScaleFactor(0.9)
                                .strikethrough(declined)
                        }
                    }
                    .frame(maxHeight: CGFloat(titleRows) * lineHeight, alignment: .topLeading)
                    if showTime {
                        Text(CalendarGrid.timeText(entry, on: day, calendar: calendar))
                            .font(.caption2.monospacedDigit())
                            .lineLimit(1)
                            .truncationMode(.tail)
                            .opacity(0.9)
                    }
                    if showSubtitle, let subtitle = entry.subtitle {
                        Text(subtitle).font(.caption2).lineLimit(1).truncationMode(.tail).opacity(0.9)
                    }
                }
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel([entry.title, CalendarGrid.timeText(entry, on: day, calendar: calendar), entry.subtitle].compactMap { $0 }.joined(separator: ", "))
        .accessibilityAddTraits(.isButton)
        .foregroundStyle(invited || declined ? entry.tint : entry.textOnTint)
        .padding(.horizontal, width < 50 ? 3 : 5)
        .padding(.vertical, 2)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background {
            RoundedRectangle(cornerRadius: 6, style: .continuous)
                .fill(invited || declined ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.85 : 1))
        }
        .overlay {
            if invited || declined {
                RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(entry.tint, lineWidth: 1.5)
            } else if cascaded {
                RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(Theme.surface, lineWidth: 1)
            }
        }
        .overlay(alignment: .topTrailing) {
            if entry.pending {
                Image(systemName: "arrow.up.circle.fill").font(.caption2).foregroundStyle(entry.textOnTint).padding(2)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
        .contentShape(Rectangle())
    }
}
