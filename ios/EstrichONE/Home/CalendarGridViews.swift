import EstrichCore
import SwiftUI

// MARK: Terminübersicht

/// Liste je Tag (wie die Terminübersicht im Google Kalender): nur Tage mit Terminen, heute immer.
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
        var id: Date { day }
    }

    private var days: [DayGroup] {
        var result: [DayGroup] = []
        var day = calendar.startOfDay(for: from)
        while day <= to {
            let items = CalendarDayLayout.sortedForDay(entries.filter { $0.touches(day: day, calendar: calendar) })
            if !items.isEmpty || calendar.isDateInToday(day) { result.append(DayGroup(day: day, entries: items)) }
            guard let next = calendar.date(byAdding: .day, value: 1, to: day) else { break }
            day = next
        }
        return result
    }

    var body: some View {
        List {
            let groups = days
            if groups.isEmpty {
                ContentUnavailableView("Keine Termine", systemImage: "calendar", description: Text("In diesem Zeitraum ist nichts eingetragen."))
                    .listRowBackground(Color.clear)
            }
            ForEach(groups) { group in
                Section {
                    if group.entries.isEmpty {
                        Text("Keine Termine")
                            .font(Typo.subhead)
                            .foregroundStyle(Theme.textTertiary)
                    }
                    ForEach(group.entries) { entry in
                        Button { select(entry) } label: { CalendarEntryRow(entry: entry, day: group.day, calendar: calendar) }
                            .buttonStyle(.plain)
                            .accessibilityIdentifier("calendarAgendaRow")
                    }
                } header: {
                    HStack {
                        Text(CalendarDayTitle.text(group.day, calendar: calendar))
                        if let holiday = snapshot?.holiday(on: group.day, calendar: calendar) {
                            Text(holiday).foregroundStyle(Theme.danger)
                        }
                    }
                }
            }
            Section {
                Button("Nächsten Monat anzeigen", action: loadMore)
                    .frame(maxWidth: .infinity)
            }
        }
        .listStyle(.insetGrouped)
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

/// Monatsraster: je Tag so viele Termine, wie in die Zelle passen, darunter „+n weitere“.
struct CalendarMonthGrid: View {
    let month: Date
    let entries: [CalendarEntry]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    let openDay: (Date) -> Void

    private let weekdays = ["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"]

    var body: some View {
        let days = CalendarGrid.monthDays(month, calendar: calendar)
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                ForEach(weekdays, id: \.self) { day in
                    Text(day)
                        .font(Typo.labelStrong)
                        .foregroundStyle(Theme.textSecondary)
                        .frame(maxWidth: .infinity)
                }
            }
            .padding(.vertical, Space.xs)
            GeometryReader { geometry in
                let rowHeight = geometry.size.height / 6
                let capacity = max(1, Int((rowHeight - 24) / 18))
                VStack(spacing: 0) {
                    ForEach(0 ..< 6, id: \.self) { row in
                        HStack(spacing: 0) {
                            ForEach(0 ..< 7, id: \.self) { column in
                                let day = days[row * 7 + column]
                                cell(day, capacity: capacity)
                                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                                    .overlay(alignment: .trailing) { if column < 6 { Rectangle().fill(Theme.separator).frame(width: 0.5) } }
                            }
                        }
                        .frame(height: rowHeight)
                        .overlay(alignment: .top) { Rectangle().fill(Theme.separator).frame(height: 0.5) }
                    }
                }
            }
        }
        .background(Theme.surface)
    }

    private func cell(_ day: Date, capacity: Int) -> some View {
        let dayEntries = entries.filter { $0.touches(day: day, calendar: calendar) }
        let (shown, more) = CalendarDayLayout.monthCell(dayEntries, capacity: capacity)
        let inMonth = calendar.isDate(day, equalTo: month, toGranularity: .month)
        let today = calendar.isDateInToday(day)
        return VStack(alignment: .leading, spacing: 2) {
            Text(day.formatted(.dateTime.day()))
                .font(Typo.labelStrong.monospacedDigit())
                .foregroundStyle(today ? Theme.onAccent : inMonth ? Theme.textPrimary : Theme.textTertiary)
                .frame(width: 22, height: 22)
                .background { if today { Circle().fill(Theme.accentFill) } }
                .frame(maxWidth: .infinity)
            ForEach(shown) { entry in
                Button { select(entry) } label: { chip(entry) }
                    .buttonStyle(.plain)
            }
            if more > 0 {
                Button { openDay(day) } label: {
                    Text("+\(more) weitere")
                        .font(.caption2.weight(.semibold))
                        .foregroundStyle(Theme.accent)
                        .lineLimit(1)
                        .padding(.horizontal, 2)
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("calendarMoreButton")
            }
        }
        .padding(.top, 2)
        .padding(.horizontal, 1)
        .contentShape(Rectangle())
        .onTapGesture { openDay(day) }
        .opacity(inMonth ? 1 : 0.65)
    }

    private func chip(_ entry: CalendarEntry) -> some View {
        HStack(spacing: 2) {
            if !entry.allDay && !entry.isBanner(calendar: calendar) {
                Circle().fill(entry.tint).frame(width: 5, height: 5)
            }
            Text(entry.title)
                .font(.caption2.weight(.medium))
                .lineLimit(1)
                .foregroundStyle(entry.allDay || entry.isBanner(calendar: calendar) ? Theme.onAccent : Theme.textPrimary)
        }
        .padding(.horizontal, 3)
        .frame(maxWidth: .infinity, minHeight: 16, alignment: .leading)
        .background {
            if entry.allDay || entry.isBanner(calendar: calendar) {
                RoundedRectangle(cornerRadius: 3, style: .continuous).fill(entry.tint)
            }
        }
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

/// Zeitraster: ganztägige und mehrtägige Einträge oben, darunter die Stunden. Überschneidende Termine nebeneinander.
struct CalendarTimeGrid: View {
    let days: [Date]
    let entries: [CalendarEntry]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    let create: (Date) -> Void
    let openDay: (Date) -> Void

    private let hourHeight: CGFloat = 56
    private let gutter: CGFloat = 46
    private let bannerLimit = 3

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
    }

    private var dayHeader: some View {
        HStack(spacing: 0) {
            Color.clear.frame(width: gutter, height: 1)
            ForEach(days, id: \.self) { day in
                let today = calendar.isDateInToday(day)
                Button { openDay(day) } label: {
                    VStack(spacing: 2) {
                        Text(day.formatted(.dateTime.weekday(.abbreviated)))
                            .font(Typo.label)
                            .foregroundStyle(today ? Theme.accent : Theme.textSecondary)
                        Text(day.formatted(.dateTime.day()))
                            .font(Typo.headline.monospacedDigit())
                            .foregroundStyle(today ? Theme.onAccent : Theme.textPrimary)
                            .frame(width: 32, height: 32)
                            .background { if today { Circle().fill(Theme.accentFill) } }
                        if let holiday = snapshot?.holiday(on: day, calendar: calendar) {
                            Text(holiday).font(.caption2).foregroundStyle(Theme.danger).lineLimit(1)
                        }
                    }
                    .frame(maxWidth: .infinity)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.vertical, Space.xs)
    }

    @ViewBuilder
    private var banners: some View {
        let perDay = days.map { day in CalendarDayLayout.sortedForDay(entries.filter { $0.touches(day: day, calendar: calendar) && $0.inHeader(calendar: calendar) }) }
        if perDay.contains(where: { !$0.isEmpty }) {
            HStack(alignment: .top, spacing: 0) {
                Text("ganztägig")
                    .font(.caption2)
                    .foregroundStyle(Theme.textTertiary)
                    .frame(width: gutter, alignment: .trailing)
                    .padding(.trailing, 2)
                ForEach(Array(days.enumerated()), id: \.offset) { index, day in
                    VStack(spacing: 2) {
                        let items = perDay[index]
                        ForEach(items.prefix(items.count > bannerLimit ? bannerLimit - 1 : bannerLimit)) { entry in
                            Button { select(entry) } label: {
                                Text(entry.title)
                                    .font(.caption2.weight(.semibold))
                                    .foregroundStyle(Theme.onAccent)
                                    .lineLimit(1)
                                    .padding(.horizontal, 4)
                                    .frame(maxWidth: .infinity, minHeight: 18, alignment: .leading)
                                    .background(RoundedRectangle(cornerRadius: 4, style: .continuous).fill(entry.tint))
                            }
                            .buttonStyle(.plain)
                        }
                        if items.count > bannerLimit {
                            Button { openDay(day) } label: {
                                Text("+\(items.count - bannerLimit + 1) weitere").font(.caption2.weight(.semibold)).foregroundStyle(Theme.accent)
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(.horizontal, 1)
                    .frame(maxWidth: .infinity, alignment: .top)
                }
            }
            .padding(.bottom, Space.xs)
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
                    Circle().fill(Theme.danger).frame(width: 8, height: 8)
                    Rectangle().fill(Theme.danger).frame(height: 1.5)
                }
                .frame(width: width + 4)
                .offset(x: gutter + width * CGFloat(today) - 4, y: offset - 4)
            }
            .allowsHitTesting(false)
        }
    }

    private func dayColumn(_ day: Date) -> some View {
        GeometryReader { geometry in
            let placements = CalendarDayLayout.layout(entries, day: day, calendar: calendar)
            let byId = Dictionary(entries.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
            ZStack(alignment: .topLeading) {
                Color.clear
                    .contentShape(Rectangle())
                    .gesture(SpatialTapGesture().onEnded { value in
                        let minutes = max(0, min(23 * 60 + 30, Int(value.location.y / hourHeight * 60) / 30 * 30))
                        if let start = calendar.date(byAdding: .minute, value: minutes, to: calendar.startOfDay(for: day)) { create(start) }
                    })
                ForEach(placements, id: \.id) { placement in
                    if let entry = byId[placement.id] {
                        let width = geometry.size.width
                        CalendarEventBlock(entry: entry, height: CGFloat(placement.endMinute - placement.startMinute) / 60 * hourHeight - 2,
                                           compact: placement.widthFraction * width < 70)
                            .frame(width: max(8, placement.widthFraction * width - 2),
                                   height: max(14, CGFloat(placement.endMinute - placement.startMinute) / 60 * hourHeight - 2))
                            .offset(x: placement.leadingFraction * width + 1, y: CGFloat(placement.startMinute) / 60 * hourHeight + 1)
                            .onTapGesture { select(entry) }
                            .accessibilityIdentifier("calendarEventBlock")
                    }
                }
            }
        }
        .frame(maxWidth: .infinity)
    }
}

/// Termin im Zeitraster: Farbe, Titel, Zeit und Ort, so viel hineinpasst. Einträge der Ebenen gestrichelt umrandet (nur lesend).
struct CalendarEventBlock: View {
    let entry: CalendarEntry
    let height: CGFloat
    let compact: Bool

    var body: some View {
        let declined = entry.occurrence?.myResponse == "declined"
        let invited = entry.occurrence?.myResponse == "needsAction"
        VStack(alignment: .leading, spacing: 1) {
            Text(entry.title)
                .font((compact ? Font.caption2 : Font.caption).weight(.semibold))
                .lineLimit(height > 40 ? 3 : 1)
                .strikethrough(declined)
            if height > 34 && !compact {
                Text(entry.start.formatted(date: .omitted, time: .shortened))
                    .font(.caption2.monospacedDigit())
                    .opacity(0.85)
            }
            if height > 60, !compact, let subtitle = entry.subtitle {
                Text(subtitle).font(.caption2).lineLimit(2).opacity(0.85)
            }
        }
        .foregroundStyle(invited ? entry.tint : Theme.onAccent)
        .padding(.horizontal, compact ? 2 : 4)
        .padding(.vertical, 2)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background {
            RoundedRectangle(cornerRadius: 5, style: .continuous)
                .fill(invited || declined ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.78 : 1))
        }
        .overlay {
            if entry.isOverlay {
                RoundedRectangle(cornerRadius: 5, style: .continuous)
                    .strokeBorder(Theme.surface.opacity(0.9), style: StrokeStyle(lineWidth: 1.5, dash: [4, 3]))
            } else if invited || declined {
                RoundedRectangle(cornerRadius: 5, style: .continuous).strokeBorder(entry.tint, lineWidth: 1.5)
            }
        }
        .overlay(alignment: .topTrailing) {
            if entry.pending {
                Image(systemName: "arrow.up.circle.fill").font(.caption2).foregroundStyle(Theme.onAccent).padding(2)
            }
        }
        .clipped()
        .contentShape(Rectangle())
    }
}
