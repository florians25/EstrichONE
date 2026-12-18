import EstrichCore
import SwiftUI
import UIKit

// MARK: Terminübersicht

/// Terminübersicht: fortlaufende Liste nach Tagen, die Tagesüberschrift bleibt beim Scrollen oben stehen. Heute ist
/// hervorgehoben (mit Linie für die aktuelle Uhrzeit), leere Tage sind zusammengefasst („Keine Termine bis 18. Dez.“).
/// Oben und unten lädt die Liste beim Scrollen den angrenzenden Monat nach; ein leerer Zeitraum ist kein Fehlerzustand.
struct CalendarAgendaList: View {
    let rows: [CalendarAgendaFeed.Row]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    let jump: CalendarAgendaJump?
    let select: (CalendarEntry) -> Void
    let reachedStart: () -> Void
    let reachedEnd: () -> Void
    /// Oberster sichtbarer Tag (für den Monat in der Kopfzeile).
    let topDay: (Date) -> Void

    @State private var visible: Set<String> = []
    /// Geladen, aber schon oben aus dem Bild gescrollt (die Liste lädt Zeilen vor): zählt nicht als oberster Tag.
    @State private var above: Set<String> = []
    @State private var ready = false
    @State private var topId: String?

    var body: some View {
        let privateCalendars = Set((snapshot?.calendars ?? []).filter(\.isPrivateCalendar).map(\.id))
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0, pinnedViews: [.sectionHeaders]) {
                    Color.clear
                        .frame(height: 1)
                        .onAppear { if ready { reachedStart() } }
                    ForEach(rows) { row in
                        rowView(row, privateCalendars: privateCalendars)
                    }
                    Color.clear
                        .frame(height: 1)
                        .onAppear { if ready { reachedEnd() } }
                    // Platz für den Knopf „Neuer Termin“.
                    Color.clear.frame(height: 96)
                }
            }
            .background(Theme.canvas)
            .accessibilityIdentifier("calendarAgendaList")
            .task {
                // Erst zum Tag springen, dann das Nachladen an den Rändern zulassen.
                try? await Task.sleep(for: .milliseconds(60))
                if let id = target(for: jump?.day ?? CalendarClock.now) { proxy.scrollTo(id, anchor: .top) }
                try? await Task.sleep(for: .milliseconds(500))
                ready = true
            }
            .onChange(of: jump) { _, new in
                guard let new, let id = target(for: new.day) else { return }
                withAnimation(.snappy) { proxy.scrollTo(id, anchor: .top) }
            }
            .onChange(of: rows.first?.id) { old, _ in
                // Vorn angefügter Monat: an der bisherigen Stelle bleiben statt nach oben zu springen.
                if old != nil, let topId { proxy.scrollTo(topId, anchor: .top) }
            }
        }
    }

    @ViewBuilder
    private func rowView(_ row: CalendarAgendaFeed.Row, privateCalendars: Set<UUID>) -> some View {
        switch row {
        case let .month(month):
            tracked(row) {
                Text(month.formatted(.dateTime.month(.wide).year()))
                    .font(Typo.title)
                    .foregroundStyle(Theme.textPrimary)
                    .padding(.horizontal, Space.l)
                    .padding(.top, Space.xl)
                    .padding(.bottom, Space.s)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .accessibilityAddTraits(.isHeader)
            }
        case let .gap(from, to):
            tracked(row) {
                Text(CalendarAgendaFeed.gapText(from: from, to: to, calendar: calendar))
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textTertiary)
                    .padding(.horizontal, Space.l)
                    .padding(.vertical, Space.s)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .accessibilityIdentifier("calendarAgendaGap")
            }
        case let .day(day, items):
            Section {
                dayEntries(day, items, privateCalendars: privateCalendars)
            } header: {
                tracked(row) {
                    CalendarAgendaDayHeader(day: day, holiday: snapshot?.holiday(on: day, calendar: calendar), calendar: calendar)
                }
            }
        }
    }

    private func tracked<Content: View>(_ row: CalendarAgendaFeed.Row, @ViewBuilder content: () -> Content) -> some View {
        content()
            .id(row.id)
            .onAppear {
                visible.insert(row.id)
                updateTop()
            }
            .onDisappear {
                visible.remove(row.id)
                updateTop()
            }
            .onGeometryChange(for: Bool.self, of: { $0.frame(in: .scrollView).maxY <= 4 }) { gone in
                if gone { above.insert(row.id) } else { above.remove(row.id) }
                updateTop()
            }
    }

    private func updateTop() {
        guard let row = rows.first(where: { visible.contains($0.id) && !above.contains($0.id) })
            ?? rows.first(where: { visible.contains($0.id) }) else { return }
        topId = row.id
        topDay(row.day)
    }

    /// Zeile zu einem Tag: der Tag selbst, sonst die Lücke, in der er liegt.
    private func target(for day: Date) -> String? {
        let start = calendar.startOfDay(for: day)
        for row in rows {
            switch row {
            case let .day(date, _) where date == start: return row.id
            case let .gap(from, to) where from <= start && start <= to: return row.id
            default: continue
            }
        }
        return rows.last { $0.day <= start }?.id ?? rows.first?.id
    }

    private func dayEntries(_ day: Date, _ list: [CalendarEntry], privateCalendars: Set<UUID>) -> some View {
        CalendarAgendaDayCard(day: day, entries: list, privateCalendars: privateCalendars, calendar: calendar, select: select)
            .padding(.horizontal, Space.l)
            .padding(.bottom, Space.m)
    }
}

/// Tagesüberschrift der Übersicht (bleibt beim Scrollen oben): Tageszahl, heute im gefüllten Kreis, Wochentag und Datum.
struct CalendarAgendaDayHeader: View {
    let day: Date
    let holiday: String?
    let calendar: Calendar
    @ScaledMetric(relativeTo: .title3) private var circle: CGFloat = 38

    var body: some View {
        let today = calendar.isDateInToday(day)
        let tomorrow = calendar.isDateInTomorrow(day)
        HStack(spacing: Space.m) {
            Text(day.formatted(.dateTime.day()))
                .font(.title3.weight(.semibold).monospacedDigit())
                .foregroundStyle(today ? Theme.onAccent : Theme.textPrimary)
                .lineLimit(1)
                .frame(minWidth: circle, minHeight: circle)
                .background { Circle().fill(today ? Theme.accentFill : Color.clear) }
            VStack(alignment: .leading, spacing: 0) {
                Text(today ? "Heute" : tomorrow ? "Morgen" : day.formatted(.dateTime.weekday(.wide)))
                    .font(Typo.subheadStrong)
                    .foregroundStyle(today ? Theme.accent : Theme.textPrimary)
                Text(today || tomorrow ? day.formatted(.dateTime.weekday(.wide).day().month(.wide)) : day.formatted(.dateTime.day().month(.wide)))
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
            Spacer(minLength: Space.s)
            if let holiday {
                Text(holiday)
                    .font(Typo.label)
                    .foregroundStyle(Theme.danger)
                    .multilineTextAlignment(.trailing)
            }
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.xs)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Theme.canvas)
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isHeader)
        .accessibilityIdentifier(today ? "calendarTodayRow" : "calendarDayHeader")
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
        .accessibilityLabel("Jetzt, \(CalendarClock.now.formatted(date: .omitted, time: .shortened))")
    }
}

/// Termine eines Tages als Karte mit Zeilen (Liste und Tagesliste unter dem Monat): links die Uhrzeit, daneben ein Farbbalken,
/// Titel und Ort bzw. Bauvorhaben. Heute steht die Linie für die aktuelle Uhrzeit zwischen den Zeilen.
struct CalendarAgendaDayCard: View {
    let day: Date
    let entries: [CalendarEntry]
    var privateCalendars: Set<UUID> = []
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    /// Text ohne Termine (heute bzw. gewählter Tag im Monat).
    var emptyText = "Heute keine Termine"

    var body: some View {
        // Doppelte Kennungen in einer verzögert geladenen Liste bringen SwiftUI zum Absturz.
        let items = CalendarEntry.unique(entries)
        let now = CalendarClock.now
        let nowIndex: Int? = calendar.isDate(day, inSameDayAs: now)
            ? items.firstIndex { !$0.allDay && !$0.isBanner(calendar: calendar) && $0.start > now } ?? items.count : nil
        VStack(alignment: .leading, spacing: 0) {
            if items.isEmpty {
                Text(emptyText)
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textTertiary)
                    .padding(.horizontal, Space.m)
                    .padding(.vertical, Space.m)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            ForEach(Array(items.enumerated()), id: \.element.id) { index, entry in
                if index == nowIndex { CalendarNowLine().padding(.horizontal, Space.s) }
                else if index > 0 { Rectangle().fill(Theme.separator).frame(height: 0.5).padding(.leading, Space.m) }
                Button { select(entry) } label: {
                    CalendarAgendaRow(entry: entry, day: day, calendar: calendar,
                                      isPrivate: entry.occurrence.map { privateCalendars.contains($0.calendarId) } ?? false)
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("calendarAgendaRow")
            }
            if nowIndex == items.count, !items.isEmpty { CalendarNowLine().padding(.horizontal, Space.s).padding(.vertical, Space.xs) }
        }
        .background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(Theme.surface))
        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
    }
}

/// Zeile der Liste: Uhrzeit links (Beginn und Ende untereinander bzw. „ganztägig“), Farbbalken, Titel, darunter Ort bzw.
/// Bauvorhaben, Einladung und Übertragung. Abgesagte Termine durchgestrichen.
struct CalendarAgendaRow: View {
    let entry: CalendarEntry
    let day: Date
    let calendar: Calendar
    /// Termin aus einem privaten Kalender (Schloss).
    var isPrivate = false
    @ScaledMetric(relativeTo: .subheadline) private var timeWidth: CGFloat = 52
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let time = CalendarPhone.timeColumn(entry, day: day, calendar: calendar)
        let invited = entry.occurrence?.myResponse == "needsAction"
        let declined = entry.occurrence?.myResponse == "declined"
        // Sehr große Schrift: die Uhrzeit steht über dem Titel, damit der Titel die volle Breite behält.
        let stacked = typeSize.isAccessibilitySize
        HStack(alignment: .top, spacing: Space.s) {
            if !stacked {
                VStack(alignment: .leading, spacing: 1) {
                    // „ganztägig“, „ab 07:00“: kleiner, damit es ungekürzt in die Zeitspalte passt.
                    Text(time.primary)
                        .font(time.primary.first?.isNumber == true ? Typo.subheadStrong.monospacedDigit()
                              : Typo.metaStrong.monospacedDigit())
                        .foregroundStyle(Theme.textPrimary)
                    if let secondary = time.secondary {
                        Text(secondary)
                            .font(Typo.meta.monospacedDigit())
                            .foregroundStyle(Theme.textSecondary)
                    }
                }
                .lineLimit(1)
                .minimumScaleFactor(0.7)
                .frame(width: timeWidth, alignment: .leading)
            }
            RoundedRectangle(cornerRadius: 2, style: .continuous)
                .fill(entry.tint.opacity(entry.pending ? 0.5 : 1))
                .frame(width: 4)
                .frame(maxHeight: .infinity)
            VStack(alignment: .leading, spacing: 2) {
                if stacked {
                    Text([time.primary, time.secondary].compactMap { $0 }.joined(separator: " bis "))
                        .font(Typo.metaStrong.monospacedDigit())
                        .foregroundStyle(Theme.textSecondary)
                }
                HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
                    if entry.isOverlay {
                        Image(systemName: entry.overlayItem?.layer == "absences" ? "person.crop.circle.badge.xmark" : "hammer.fill")
                            .font(Typo.meta)
                            .foregroundStyle(entry.tint)
                            .accessibilityLabel(entry.isAssignment ? "Einsatz" : "Abwesenheit")
                    }
                    Text(CalendarSelection.title(entry))
                        .font(Typo.bodyStrong)
                        .foregroundStyle(declined ? Theme.textTertiary : Theme.textPrimary)
                        .strikethrough(declined)
                        .lineLimit(typeSize.isAccessibilitySize ? 4 : 2)
                        .multilineTextAlignment(.leading)
                    Spacer(minLength: 0)
                    if isPrivate { Image(systemName: "lock.fill").font(Typo.meta).foregroundStyle(Theme.textSecondary).accessibilityLabel("Privat") }
                }
                if let subtitle = entry.subtitle, !subtitle.isEmpty {
                    Text(subtitle)
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                        .lineLimit(typeSize.isAccessibilitySize ? 2 : 1)
                }
                if invited {
                    Label("Einladung offen", systemImage: "envelope.badge")
                        .font(Typo.labelStrong)
                        .foregroundStyle(Theme.warning)
                } else if declined, let response = CalendarResponseChoice.text(entry.occurrence?.myResponse) {
                    Text(response).font(Typo.label).foregroundStyle(Theme.textTertiary)
                }
                if entry.pending {
                    Label("wird übertragen", systemImage: "arrow.up.circle")
                        .font(Typo.label)
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(.horizontal, Space.m)
        .padding(.vertical, 10)
        .frame(minHeight: 52)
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
                        Image(systemName: entry.overlayItem?.layer == "absences" ? "person.crop.circle.badge.xmark" : "hammer")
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
    /// Gewählter Tag (dessen Termine stehen unter dem Raster).
    var selectedDay: Date? = nil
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
                let capacity = CalendarGridMath.textRows(height: Double(rowHeight - dayHeader), lineHeight: Double(laneHeight), padding: 0)
                VStack(spacing: 0) {
                    // Sechs Wochen; fehlt ein Tag (Datumsberechnung), fällt die Woche weg statt außerhalb des Bereichs zu lesen.
                    ForEach(0 ..< min(6, days.count / 7), id: \.self) { row in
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
        let shown = CalendarDayLayout.visibleBars(bars, dayCount: days.count, capacity: capacity)
        let visible = shown.visible
        let hiddenCount = days.indices.map { $0 < shown.hidden.count ? shown.hidden[$0] : 0 }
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
        let chosen = selectedDay.map { calendar.isDate($0, inSameDayAs: day) } ?? false
        return Text(day.formatted(.dateTime.day()))
            .font(Typo.labelStrong.monospacedDigit())
            .foregroundStyle(today ? Theme.onAccent : inMonth ? Theme.textPrimary : Theme.textTertiary)
            .frame(width: 22, height: 22)
            .background { if today { Circle().fill(Theme.accentFill) } }
            .padding(.top, 2)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            .background { if chosen { Rectangle().fill(Theme.accentSoft) } }
            .overlay { if chosen { Rectangle().strokeBorder(Theme.accent, lineWidth: 1.5) } }
            .contentShape(Rectangle())
            .onTapGesture { openDay(day) }
            .accessibilityLabel(CalendarDayTitle.text(day, calendar: calendar))
            .accessibilityAddTraits(chosen ? [.isButton, .isSelected] : .isButton)
    }
}

/// Monatsraster am Telefon: je Tag die Tageszahl, darunter höchstens zwei farbige Balken und „+n“ (`CalendarPhone.dayMarks`).
/// Ohne Text in den Zellen bleibt das Raster ruhig und lesbar; die Termine des gewählten Tages stehen darunter als Liste.
struct CalendarMonthMarks: View {
    let month: Date
    let entries: [CalendarEntry]
    let calendar: Calendar
    var selectedDay: Date? = nil
    let openDay: (Date) -> Void

    static let rowHeight: CGFloat = 52
    static let headerHeight: CGFloat = 26
    private let weekdays = ["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"]

    var body: some View {
        let days = CalendarGrid.monthDays(month, calendar: calendar)
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                ForEach(Array(weekdays.enumerated()), id: \.offset) { index, day in
                    Text(day)
                        .font(Typo.labelStrong)
                        .foregroundStyle(index >= 5 ? Theme.textTertiary : Theme.textSecondary)
                        .frame(maxWidth: .infinity)
                }
            }
            .frame(height: Self.headerHeight)
            .accessibilityHidden(true)
            ForEach(0 ..< min(6, days.count / 7), id: \.self) { row in
                HStack(spacing: 0) {
                    ForEach(days[row * 7 ..< row * 7 + 7], id: \.self) { day in
                        cell(day)
                    }
                }
                .frame(height: Self.rowHeight)
                .overlay(alignment: .top) { Rectangle().fill(Theme.separator).frame(height: 0.5) }
            }
        }
        .background(Theme.surface)
        .dynamicTypeSize(...DynamicTypeSize.xLarge)
    }

    private func cell(_ day: Date) -> some View {
        let inMonth = calendar.isDate(day, equalTo: month, toGranularity: .month)
        let today = calendar.isDate(day, inSameDayAs: CalendarClock.now)
        let chosen = selectedDay.map { calendar.isDate($0, inSameDayAs: day) } ?? false
        let marks = CalendarPhone.dayMarks(entries, day: day, calendar: calendar)
        return VStack(spacing: 3) {
            Text(day.formatted(.dateTime.day()))
                .font(.system(size: 15, weight: today || chosen ? .bold : .regular).monospacedDigit())
                .foregroundStyle(today ? Theme.onAccent : chosen ? Theme.accent : inMonth ? Theme.textPrimary : Theme.textTertiary)
                .frame(width: 28, height: 28)
                .background {
                    if today { Circle().fill(Theme.accentFill) } else if chosen { Circle().fill(Theme.accentSoft) }
                }
                .overlay { if chosen, today { Circle().strokeBorder(Theme.accent.opacity(0.35), lineWidth: 3).padding(-3) } }
            HStack(spacing: 2) {
                ForEach(marks.shown) { entry in
                    Capsule().fill(entry.tint.opacity(inMonth ? 1 : 0.45)).frame(height: 4)
                }
            }
            .frame(height: 4)
            .padding(.horizontal, 7)
            Text(marks.more > 0 ? "+\(marks.more)" : " ")
                .font(.system(size: 10, weight: .semibold).monospacedDigit())
                .foregroundStyle(Theme.textSecondary)
                .frame(height: 11)
        }
        .padding(.top, 3)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .contentShape(Rectangle())
        .onTapGesture { openDay(day) }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(accessibilityText(day, count: marks.shown.count + marks.more))
        .accessibilityAddTraits(chosen ? [.isButton, .isSelected] : .isButton)
        .accessibilityIdentifier("calendarMonthDay")
    }

    private func accessibilityText(_ day: Date, count: Int) -> String {
        let title = CalendarDayTitle.text(day, calendar: calendar)
        return count == 0 ? "\(title), keine Termine" : count == 1 ? "\(title), 1 Termin" : "\(title), \(count) Termine"
    }
}

/// Einzeiliger Chip bzw. Balken (Monat, Kopfzeile): volle Kalenderfarbe, Text am Rand abgeschnitten statt umbrochen.
struct CalendarChip: View {
    let entry: CalendarEntry
    /// Schmale Spalte (Woche auf dem iPhone): kleinere Schrift, ohne Symbol.
    var compact = false

    var body: some View {
        let invited = entry.occurrence?.myResponse == "needsAction"
        HStack(spacing: 2) {
            if entry.isOverlay, !compact {
                Image(systemName: entry.isAssignment ? "hammer.fill" : "sun.max")
                    .font(.system(size: 8, weight: .bold))
            }
            // Voller Titel, wenn er passt; sonst ohne Bauakten-Nummer (die steht im Detail).
            ViewThatFits(in: .horizontal) {
                label(CalendarSelection.title(entry))
                label(CalendarSelection.shortTitle(entry))
            }
        }
            .foregroundStyle(invited ? entry.tint : entry.textOnTint)
            .padding(.horizontal, compact ? 3 : 4)
            .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity, alignment: .leading)
            .background {
                RoundedRectangle(cornerRadius: 4, style: .continuous).fill(invited ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.85 : 1))
            }
            .overlay { if invited { RoundedRectangle(cornerRadius: 4, style: .continuous).strokeBorder(entry.tint, lineWidth: 1) } }
            .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(entry.isAssignment ? "Einsatz, \(CalendarSelection.title(entry))" : CalendarSelection.title(entry))
            .accessibilityAddTraits(.isButton)
    }

    private func label(_ text: String) -> some View {
        Text(text)
            .font(compact ? Font.system(size: 10, weight: .semibold) : Font.caption2.weight(.semibold))
            .lineLimit(1)
            .fixedSize()
    }
}

/// Wort im schmalen Terminblock: erst bis auf 80 % verkleinern, dann am Rand abschneiden (ohne „…“), damit das erste Wort
/// möglichst vollständig lesbar bleibt.
struct CalendarFittingText: View {
    let text: String
    var size: CGFloat = 10
    var weight: Font.Weight = .semibold
    var declined = false

    var body: some View {
        ViewThatFits(in: .horizontal) {
            word(size)
            word(size * 0.9)
            word(size * 0.8)
        }
        .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
        .clipped()
    }

    private func word(_ points: CGFloat) -> some View {
        Text(text)
            .font(.system(size: points, weight: weight))
            .lineLimit(1)
            .fixedSize()
            .strikethrough(declined)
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
            ForEach(CalendarDayLayout.sortedForDay(CalendarEntry.unique(entries))) { entry in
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

/// Zeitraster: oben Wochentag und Tageszahl, darunter ganztägige und mehrtägige Einträge als durchgehende Balken (bleiben
/// beim senkrechten Scrollen oben stehen), darunter die Stunden. Die Zeitspalte bleibt beim Blättern stehen, die Tage
/// folgen dem Finger und rasten auf den nächsten Zeitraum ein; die Nachbarzeiträume sind schon gezeichnet.
///
/// Antippen eines freien Felds legt einen Platzhalter (eine Stunde) an, der sich vor dem Sichern verschieben lässt. Langes
/// Drücken auf einen Termin hebt ihn an (mit Haptik): Ziehen verschiebt ihn in 15-Minuten-Schritten, in der Woche auch
/// auf andere Tage; der Griff am unteren Rand ändert die Dauer. Zwei Finger ändern die Stundenhöhe.
/// Überschneidende Termine: fast gleichzeitige nebeneinander, spätere eingerückt darüber, zu viele als „+N“.
///
/// Schmale Spalten (Woche auf dem iPhone hochkant): kompakte Kopfzeile „Mo“ über der Tageszahl, schmale Zeitspalte, kleinere
/// Schrift in den Kacheln (am Rand abgeschnitten statt Buchstaben einzeln umbrochen), ganztägige Einträge in höchstens zwei Zeilen.
/// Alle Rechenwerte kommen begrenzt aus `CalendarGridMath` (keine Division durch null, kein NaN in Lage oder Größe).
struct CalendarTimeGrid: View {
    let days: [Date]
    /// Tage je Zeitraum (1, 3 oder 7): Nachbarzeiträume liegen so weit davor bzw. danach.
    let step: Int
    let entries: [CalendarEntry]
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    @Binding var hourHeight: Double
    @Binding var pagerOffset: CGFloat
    /// Platzhalter eines neuen Termins (Beginn, Ende).
    var placeholder: (start: Date, end: Date)?
    let canMove: (CalendarEntry) -> Bool
    let select: (CalendarEntry) -> Void
    let create: (Date) -> Void
    let openDay: (Date) -> Void
    /// „+N“: alle Termine des Tages zeigen.
    let showMore: (Date) -> Void
    /// Nach dem Wischen: einen Zeitraum vor (1) oder zurück (-1).
    let page: (Int) -> Void
    /// Termin verschoben oder in der Dauer geändert (neuer Beginn, neues Ende).
    let move: (CalendarEntry, Date, Date) -> Void
    /// Platzhalter verschoben (neuer Beginn).
    let movePlaceholder: (Date) -> Void

    /// Angehobener Termin beim Ziehen. Als Gestenzustand setzt er sich von selbst zurück, auch wenn das System die Geste
    /// abbricht (Scrollen, Anruf, Blatt): kein Termin bleibt angehoben hängen.
    private struct Lift: Equatable {
        let id: String
        var delta: CGSize
    }

    @GestureState private var lift: Lift? = nil
    /// Termin mit Griff für die Dauer (nach dem Anheben).
    @State private var active: String?
    @State private var resizeDelta: CGFloat = 0
    @State private var placeholderDelta: CGFloat = 0
    /// Stundenhöhe während der Zwei-Finger-Geste (gespeichert wird erst am Ende).
    @State private var liveHour: Double?
    @State private var zoomBase: Double?

    private var hour: CGFloat { CGFloat(liveHour ?? CalendarGridMath.clampedHourHeight(hourHeight)) }
    private var lifted: String? { lift?.id }

    /// Maße je nach Breite: auf dem iPhone hochkant ist die Woche kompakt.
    private struct Metrics {
        let gutter: CGFloat
        let compact: Bool
        let laneHeight: CGFloat
        let laneLimit: Int
        let dayHeader: CGFloat
    }

    private func layoutMetrics(width: CGFloat) -> Metrics {
        let narrowScreen = width < 500
        let gutter: CGFloat = narrowScreen ? 38 : 50
        let column = CalendarGridMath.columnWidth(total: Double(width - gutter), count: days.count)
        let compact = days.count > 1 && CalendarGridMath.isCompact(columnWidth: column)
        return Metrics(gutter: gutter, compact: compact, laneHeight: compact ? 19 : 22, laneLimit: compact ? 2 : 3, dayHeader: compact ? 48 : 62)
    }

    var body: some View {
        GeometryReader { geometry in
            let metrics = layoutMetrics(width: geometry.size.width)
            let width = max(1, geometry.size.width - metrics.gutter)
            VStack(spacing: 0) {
                HStack(spacing: 0) {
                    Color.clear.frame(width: metrics.gutter, height: 1)
                    CalendarPager(offset: pagerOffset, width: width) { offset in
                        VStack(spacing: 0) {
                            dayHeader(daysFor(offset), metrics: metrics)
                            banners(daysFor(offset), metrics: metrics)
                        }
                        .frame(maxHeight: .infinity, alignment: .top)
                    }
                }
                .frame(height: headerHeight(metrics))
                Divider()
                ScrollViewReader { proxy in
                    ScrollView {
                        HStack(alignment: .top, spacing: 0) {
                            hourLabels(metrics)
                            CalendarPager(offset: pagerOffset, width: width) { offset in
                                AnyView(gridPage(daysFor(offset), interactive: offset == 0, metrics: metrics))
                            }
                        }
                        .frame(height: hour * 24)
                    }
                    .accessibilityIdentifier("calendarTimeGrid")
                    // Heute sichtbar: eine Stunde vor jetzt, sonst ab 7 Uhr. Erst nach dem ersten Layout, sonst bleibt es bei 0 Uhr.
                    .onAppear { scrollToStart(proxy, visible: geometry.size.height - headerHeight(metrics)) }
                    .task {
                        try? await Task.sleep(for: .milliseconds(50))
                        scrollToStart(proxy, visible: geometry.size.height - headerHeight(metrics))
                    }
                }
                .simultaneousGesture(zoom)
            }
            .modifier(CalendarSwipePaging(offset: $pagerOffset, width: width, enabled: lift == nil && active == nil, onPage: page))
        }
        .background(Theme.surface)
        // Große Schrift: Raster bleibt lesbar (Text wird gekürzt, nicht mitten im Wort umbrochen); voller Text im Detail und für VoiceOver.
        .dynamicTypeSize(...DynamicTypeSize.xxLarge)
        .sensoryFeedback(.impact(weight: .medium), trigger: lifted) { _, new in new != nil }
    }

    private func daysFor(_ offset: Int) -> [Date] {
        guard offset != 0 else { return days }
        return days.compactMap { calendar.date(byAdding: .day, value: offset * step, to: $0) }
    }

    /// Erste sichtbare Stunde oben, mit etwas Luft darüber: die Beschriftung steht halb über der Linie und wäre sonst
    /// angeschnitten.
    private func scrollToStart(_ proxy: ScrollViewProxy, visible: CGFloat) {
        let free = max(1, visible - hour)
        proxy.scrollTo(startHour(visible), anchor: UnitPoint(x: 0, y: min(1, 12 / free)))
    }

    private func startHour(_ height: CGFloat) -> Int {
        let visible = Int(max(1, min(24, Double(height) / Double(max(1, hour)))))
        return CalendarGridMath.startHour(days: days, now: CalendarClock.now, calendar: calendar, visibleHours: visible)
    }

    /// Kopfhöhe: höchste der drei gezeichneten Zeiträume, damit beim Wischen nichts springt.
    private func headerHeight(_ metrics: Metrics) -> CGFloat {
        let lanes = (-1 ... 1).map { bannerLanes(daysFor($0), metrics: metrics) }.max() ?? 0
        let holiday = (-1 ... 1).contains { offset in daysFor(offset).contains { snapshot?.holiday(on: $0, calendar: calendar) != nil } }
        return metrics.dayHeader + (holiday ? 13 : 0) + (lanes > 0 ? CGFloat(lanes) * metrics.laneHeight + Space.xs : 0)
    }

    private var zoom: some Gesture {
        MagnifyGesture()
            .onChanged { value in
                let base = zoomBase ?? CalendarGridMath.clampedHourHeight(hourHeight)
                if zoomBase == nil { zoomBase = base }
                liveHour = CalendarGridMath.zoomed(base: base, magnification: Double(value.magnification))
            }
            .onEnded { _ in
                if let liveHour { hourHeight = liveHour }
                liveHour = nil
                zoomBase = nil
            }
    }

    /// Wochentag und Tageszahl; heute als gefüllter Kreis. Kompakt „Mo“ über „14“ (zwei Zeilen), sonst größer.
    private func dayHeader(_ days: [Date], metrics: Metrics) -> some View {
        HStack(spacing: 0) {
            ForEach(days, id: \.self) { day in
                let today = calendar.isDateInToday(day)
                let weekend = calendar.isDateInWeekend(day)
                Button { openDay(day) } label: {
                    VStack(spacing: metrics.compact ? 1 : 2) {
                        Text(weekdayText(day, days: days, compact: metrics.compact))
                            .font(metrics.compact ? Font.system(size: 11, weight: .semibold) : Typo.label)
                            .foregroundStyle(today ? Theme.accent : weekend ? Theme.textTertiary : Theme.textSecondary)
                            .lineLimit(1)
                            .minimumScaleFactor(0.8)
                        Text(day.formatted(.dateTime.day()))
                            .font(metrics.compact ? Font.system(size: 16, weight: today ? .bold : .medium).monospacedDigit() : Font.title3.monospacedDigit())
                            .foregroundStyle(today ? Theme.onAccent : Theme.textPrimary)
                            .lineLimit(1)
                            .minimumScaleFactor(0.7)
                            .frame(width: metrics.compact ? 28 : 36, height: metrics.compact ? 28 : 36)
                            .background { if today { Circle().fill(Theme.accentFill) } }
                        if let holiday = snapshot?.holiday(on: day, calendar: calendar) {
                            Text(holiday)
                                .font(.system(size: metrics.compact ? 9 : 11))
                                .foregroundStyle(Theme.danger)
                                .lineLimit(1)
                                .truncationMode(.tail)
                                .padding(.horizontal, 1)
                        }
                    }
                    .frame(maxWidth: .infinity)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(CalendarDayTitle.text(day, calendar: calendar))
                .accessibilityAddTraits(today ? [.isSelected] : [])
            }
        }
        .padding(.vertical, metrics.compact ? 4 : Space.xs)
    }

    private func weekdayText(_ day: Date, days: [Date], compact: Bool) -> String {
        if compact || days.count > 3 {
            // „Mo“ statt „Mo.“ bzw. nur „M“: in schmalen Spalten eindeutig und lesbar.
            return day.formatted(.dateTime.weekday(.abbreviated)).replacingOccurrences(of: ".", with: "")
        }
        return day.formatted(.dateTime.weekday(.abbreviated)).replacingOccurrences(of: ".", with: "").uppercased()
    }

    private func headerEntries(_ days: [Date]) -> [CalendarEntry] {
        entries.filter { entry in entry.inHeader(calendar: calendar) && days.contains { entry.touches(day: $0, calendar: calendar) } }
    }

    private func bannerLanes(_ days: [Date], metrics: Metrics) -> Int {
        let header = headerEntries(days)
        guard !header.isEmpty else { return 0 }
        return CalendarDayLayout.laneCount(CalendarDayLayout.bars(header, days: days, calendar: calendar), limit: metrics.laneLimit)
    }

    /// Ganztägige, mehrtägige und Einträge der Ebenen: durchgehende Balken, höchstens zwei bzw. drei Zeilen, sonst „+n“ je Tag.
    @ViewBuilder
    private func banners(_ days: [Date], metrics: Metrics) -> some View {
        let header = headerEntries(days)
        if !header.isEmpty, !days.isEmpty {
            let bars = CalendarDayLayout.bars(header, days: days, calendar: calendar)
            let byId = Dictionary(header.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
            let shown = CalendarDayLayout.visibleBars(bars, dayCount: days.count, capacity: metrics.laneLimit)
            let lanes = CalendarDayLayout.laneCount(bars, limit: metrics.laneLimit)
            let laneHeight = metrics.laneHeight
            GeometryReader { geometry in
                let width = CGFloat(CalendarGridMath.columnWidth(total: Double(geometry.size.width), count: days.count))
                ZStack(alignment: .topLeading) {
                    ForEach(shown.visible, id: \.id) { bar in
                        if let entry = byId[bar.id] {
                            Button { select(entry) } label: { CalendarChip(entry: entry, compact: metrics.compact) }
                                .buttonStyle(.plain)
                                .frame(width: max(0, width * CGFloat(bar.last - bar.first + 1) - 3), height: max(0, laneHeight - 3))
                                .offset(x: width * CGFloat(bar.first) + 1.5, y: CGFloat(bar.lane) * laneHeight)
                        }
                    }
                    ForEach(Array(days.enumerated()), id: \.offset) { index, day in
                        let hidden = index < shown.hidden.count ? shown.hidden[index] : 0
                        if hidden > 0 {
                            Button { showMore(day) } label: {
                                Text("+\(hidden)")
                                    .font(.system(size: metrics.compact ? 10 : 11, weight: .semibold).monospacedDigit())
                                    .foregroundStyle(Theme.textSecondary)
                                    .frame(width: max(0, width - 3), height: max(0, laneHeight - 3))
                                    .background { RoundedRectangle(cornerRadius: 4, style: .continuous).fill(Theme.fill) }
                            }
                            .buttonStyle(.plain)
                            .accessibilityLabel("\(hidden) weitere ganztägige Einträge")
                            .accessibilityIdentifier("calendarBannerMore")
                            .offset(x: width * CGFloat(index) + 1.5, y: CGFloat(metrics.laneLimit - 1) * laneHeight)
                        }
                    }
                }
            }
            .frame(height: CGFloat(lanes) * laneHeight)
            .padding(.bottom, Space.xs)
            .dynamicTypeSize(...DynamicTypeSize.large)
        }
    }

    /// Zeitspalte: bleibt beim Blättern stehen. Kompakt mit kleiner Schrift.
    private func hourLabels(_ metrics: Metrics) -> some View {
        VStack(spacing: 0) {
            ForEach(0 ..< 24, id: \.self) { hour in
                Text(hour == 0 ? "" : String(format: "%02d:00", hour))
                    .font(.system(size: metrics.compact ? 10 : 11).monospacedDigit())
                    .foregroundStyle(Theme.textTertiary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
                    .frame(width: metrics.gutter - 5, alignment: .trailing)
                    .offset(y: -7)
                    .frame(width: metrics.gutter, height: self.hour, alignment: .topLeading)
                    .id(hour)
            }
        }
        .background(Theme.surface)
        .zIndex(1)
    }

    private func gridPage(_ days: [Date], interactive: Bool, metrics: Metrics) -> some View {
        GeometryReader { geometry in
            let column = CGFloat(CalendarGridMath.columnWidth(total: Double(geometry.size.width), count: days.count))
            ZStack(alignment: .topLeading) {
                VStack(spacing: 0) {
                    ForEach(0 ..< 24, id: \.self) { _ in
                        Rectangle().fill(Theme.separator).frame(height: 0.5).frame(maxHeight: .infinity, alignment: .top)
                    }
                }
                if column > 0 {
                    HStack(spacing: 0) {
                        ForEach(Array(days.enumerated()), id: \.offset) { index, day in
                            AnyView(dayColumn(day, index: index, days: days, column: column, interactive: interactive, compact: metrics.compact))
                                .frame(width: column)
                                .overlay(alignment: .leading) { Rectangle().fill(Theme.separator).frame(width: 0.5) }
                                .zIndex(holdsLifted(day) ? 10 : 0)
                        }
                    }
                    nowLine(days, column: column, total: geometry.size.width)
                }
            }
        }
    }

    private func holdsLifted(_ day: Date) -> Bool {
        guard let id = lifted ?? active else { return false }
        return entries.contains { $0.id == id && $0.touches(day: day, calendar: calendar) }
    }

    /// Jetzt-Linie: dünn über alle Tage, kräftig mit Punkt am heutigen Tag.
    @ViewBuilder
    private func nowLine(_ days: [Date], column: CGFloat, total: CGFloat) -> some View {
        if let today = days.firstIndex(where: { calendar.isDateInToday($0) }) {
            let now = CalendarClock.now
            let offset = CGFloat(CalendarGridMath.points(minutes: Double(CalendarGridMath.minuteOfDay(now, day: now, calendar: calendar)),
                                                         hourHeight: Double(hour)))
            ZStack(alignment: .topLeading) {
                if days.count > 1 {
                    Rectangle().fill(Theme.danger.opacity(0.35))
                        .frame(width: max(0, total), height: 1)
                        .offset(y: offset - 0.5)
                }
                HStack(spacing: 0) {
                    Circle().fill(Theme.danger).frame(width: 9, height: 9)
                    Rectangle().fill(Theme.danger).frame(height: 2)
                }
                .frame(width: column + 5)
                .offset(x: column * CGFloat(today) - 5, y: offset - 4.5)
            }
            .allowsHitTesting(false)
            .accessibilityHidden(true)
        }
    }

    private func createAt(_ day: Date, slot: Int) {
        // Erst den angehobenen Termin loslassen.
        if active != nil {
            withAnimation(.snappy) { active = nil }
            return
        }
        let slot = max(0, min(47, slot))
        if let start = calendar.date(bySettingHour: slot / 2, minute: (slot % 2) * 30, second: 0, of: calendar.startOfDay(for: day)) { create(start) }
    }

    private func dayColumn(_ day: Date, index: Int, days: [Date], column: CGFloat, interactive: Bool, compact: Bool) -> some View {
        let width = column
        let placements = CalendarDayLayout.layout(entries, day: day, maxColumns: CalendarDayLayout.maxColumns(width: Double(width)),
                                                  indent: min(0.2, 14 / max(1, Double(width))), calendar: calendar)
        let byId = Dictionary(entries.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        return ZStack(alignment: .topLeading) {
            // Halbstündige Felder: Antippen oder lange Drücken legt dort einen Termin an.
            VStack(spacing: 0) {
                ForEach(0 ..< 48, id: \.self) { slot in
                    Color.clear
                        .frame(height: hour / 2)
                        .contentShape(Rectangle())
                        .onTapGesture { if interactive { createAt(day, slot: slot) } }
                        .onLongPressGesture(minimumDuration: 0.35) { if interactive { createAt(day, slot: slot) } }
                        .accessibilityHidden(true)
                }
            }
            ForEach(placements, id: \.id) { placement in
                let minutes = max(0, placement.endMinute - placement.startMinute)
                let height = CGFloat(CalendarGridMath.length(CalendarGridMath.points(minutes: Double(minutes), hourHeight: Double(hour)) - 1, minimum: 18))
                let tileWidth = CGFloat(CalendarGridMath.length(placement.widthFraction * Double(width) - 1, minimum: 6))
                let top = CGFloat(CalendarGridMath.points(minutes: Double(placement.startMinute), hourHeight: Double(hour)))
                Group {
                    if placement.isMore {
                        let hidden = placement.more.compactMap { byId[$0] }
                        CalendarMoreBlock(count: hidden.count, tints: hidden.map(\.tint))
                            .onTapGesture { showMore(day) }
                            .accessibilityElement(children: .ignore)
                            .accessibilityLabel("\(hidden.count) weitere Termine: \(hidden.map(\.title).joined(separator: ", "))")
                            .accessibilityAddTraits(.isButton)
                    } else if let entry = byId[placement.id] {
                        AnyView(eventBlock(entry, day: day, index: index, days: days, column: column, minutes: minutes,
                                           height: height, width: tileWidth, cascaded: placement.depth > 0, interactive: interactive, compact: compact))
                    }
                }
                .frame(width: tileWidth, height: height, alignment: .top)
                .offset(x: CGFloat(CalendarGridMath.length(placement.leadingFraction * Double(width))) + 1, y: top)
                // „+N“ bleibt über eingerückten Terminen erreichbar; der angehobene Termin liegt über allem.
                .zIndex(placement.id == lifted || placement.id == active ? 200 : placement.isMore ? 100 : Double(placement.depth))
            }
            if let placeholder, calendar.isDate(placeholder.start, inSameDayAs: day) {
                placeholderBlock(placeholder, width: width, compact: compact)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    /// Termin mit Antippen (Detail) und, wenn änderbar, Anheben, Ziehen und Griff für die Dauer.
    @ViewBuilder
    private func eventBlock(_ entry: CalendarEntry, day: Date, index: Int, days: [Date], column: CGFloat, minutes: Int, height: CGFloat,
                            width: CGFloat, cascaded: Bool, interactive: Bool, compact: Bool) -> some View {
        let isLifted = lift?.id == entry.id
        let isActive = active == entry.id
        let movable = interactive && canMove(entry)
        let delta = isLifted ? (lift?.delta ?? .zero) : .zero
        // Verschiebung in Rasterschritten: Minuten senkrecht, Tage waagrecht (nur innerhalb des Zeitraums).
        let minuteShift = isLifted ? CalendarGridMath.snapped(points: Double(delta.height), hourHeight: Double(hour)) : 0
        let dayShift = isLifted ? CalendarGridMath.dayShift(translation: Double(delta.width), column: Double(column), index: index, count: days.count) : 0
        let extra = isActive ? CGFloat(CalendarGridMath.points(minutes: Double(CalendarGridMath.snapped(points: Double(resizeDelta), hourHeight: Double(hour))),
                                                                hourHeight: Double(hour))) : 0
        let shown = max(18, height + extra)
        let shiftY = CGFloat(CalendarGridMath.points(minutes: Double(minuteShift), hourHeight: Double(hour)))
        let block = CalendarEventBlock(entry: entry, day: day, minutes: minutes, height: shown, width: width, cascaded: cascaded, compact: compact,
                                       showsTime: CalendarGridMath.showsTime(dayCount: days.count, phone: UIDevice.current.userInterfaceIdiom == .phone),
                                       calendar: calendar)
            .frame(height: shown, alignment: .top)
            .overlay(alignment: .bottom) {
                if isActive, movable { resizeHandle(entry) }
            }
            .scaleEffect(isLifted ? 1.04 : 1, anchor: .top)
            .shadow(color: .black.opacity(isLifted || isActive ? 0.3 : 0), radius: 8, y: 4)
            .offset(x: CGFloat(dayShift) * column, y: shiftY)
            .overlay(alignment: .topLeading) {
                if isLifted, let start = calendar.date(byAdding: .minute, value: minuteShift, to: entry.start) {
                    Text(start.formatted(date: .omitted, time: .shortened))
                        .font(.caption2.weight(.bold).monospacedDigit())
                        .fixedSize()
                        .padding(.horizontal, 5)
                        .padding(.vertical, 2)
                        .background(Capsule().fill(entry.tint))
                        .foregroundStyle(entry.textOnTint)
                        .offset(x: CGFloat(dayShift) * column, y: shiftY - 20)
                }
            }
            .contentShape(Rectangle())
            .onTapGesture {
                if active != nil, active != entry.id { withAnimation(.snappy) { active = nil } }
                select(entry)
            }
            .accessibilityIdentifier("calendarEventBlock")
        if movable {
            block
                // Erst nach dem langen Drücken anheben: ein kurzes Antippen öffnet nur den Termin und verändert nichts.
                .gesture(LongPressGesture(minimumDuration: 0.35)
                    .sequenced(before: DragGesture(minimumDistance: 0))
                    .updating($lift) { value, state, _ in
                        if case let .second(true, drag) = value { state = Lift(id: entry.id, delta: drag?.translation ?? .zero) }
                    }
                    .onEnded { value in
                        guard case let .second(true, drag) = value else { return }
                        let translation = drag?.translation ?? .zero
                        let minuteChange = CalendarGridMath.snapped(points: Double(translation.height), hourHeight: Double(hour))
                        let dayChange = CalendarGridMath.dayShift(translation: Double(translation.width), column: Double(column), index: index, count: days.count)
                        withAnimation(.snappy) { active = entry.id }
                        guard let moved = CalendarGridMath.shifted(start: entry.start, end: entry.end, days: dayChange, minutes: minuteChange,
                                                                    calendar: calendar) else { return }
                        move(entry, moved.start, moved.end)
                    })
                .accessibilityAction(named: "Eine Viertelstunde später") {
                    if let moved = CalendarGridMath.shifted(start: entry.start, end: entry.end, days: 0, minutes: CalendarGridMath.snapMinutes, calendar: calendar) {
                        move(entry, moved.start, moved.end)
                    }
                }
                .accessibilityAction(named: "Eine Viertelstunde früher") {
                    if let moved = CalendarGridMath.shifted(start: entry.start, end: entry.end, days: 0, minutes: -CalendarGridMath.snapMinutes, calendar: calendar) {
                        move(entry, moved.start, moved.end)
                    }
                }
        } else {
            block
        }
    }

    /// Griff am unteren Rand: Dauer in 15-Minuten-Schritten ändern (mindestens 15 Minuten).
    private func resizeHandle(_ entry: CalendarEntry) -> some View {
        Capsule()
            .fill(Theme.surface)
            .overlay { Capsule().strokeBorder(entry.tint, lineWidth: 2) }
            .frame(width: 26, height: 10)
            .frame(width: 44, height: 24)
            .contentShape(Rectangle())
            .offset(y: 10)
            .gesture(DragGesture(minimumDistance: 1)
                .onChanged { value in resizeDelta = value.translation.height }
                .onEnded { value in
                    let change = CalendarGridMath.snapped(points: Double(value.translation.height), hourHeight: Double(hour))
                    resizeDelta = 0
                    guard let end = CalendarGridMath.resizedEnd(start: entry.start, end: entry.end, minutes: change) else { return }
                    move(entry, entry.start, end)
                })
            .accessibilityLabel("Dauer ändern")
            .accessibilityIdentifier("calendarResizeHandle")
    }

    /// Platzhalter „Neuer Termin“: sofort sichtbar, senkrecht ziehbar (15-Minuten-Schritte), solange das Blatt offen ist.
    private func placeholderBlock(_ placeholder: (start: Date, end: Date), width: CGFloat, compact: Bool) -> some View {
        let span = CalendarGridMath.minutes(of: placeholder.start, placeholder.end, day: placeholder.start, calendar: calendar)
        let length = max(30, span.end - span.start)
        let shift = CalendarGridMath.snapped(points: Double(placeholderDelta), hourHeight: Double(hour))
        let shown = calendar.date(byAdding: .minute, value: shift, to: placeholder.start) ?? placeholder.start
        return VStack(alignment: .leading, spacing: 0) {
            Text("Neuer Termin").font(.system(size: compact ? 10 : 12, weight: .semibold)).lineLimit(compact ? 2 : 1)
            Text(shown.formatted(date: .omitted, time: .shortened)).font(.system(size: compact ? 9 : 11).monospacedDigit()).lineLimit(1)
        }
        .foregroundStyle(Theme.onAccent)
        .padding(.horizontal, compact ? 3 : 5)
        .padding(.vertical, 3)
        .frame(width: max(0, width - 2), height: CGFloat(CalendarGridMath.length(CalendarGridMath.points(minutes: Double(length), hourHeight: Double(hour)) - 1)),
               alignment: .topLeading)
        .background(RoundedRectangle(cornerRadius: 6, style: .continuous).fill(Theme.accentFill))
        .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
        .shadow(color: .black.opacity(0.25), radius: 6, y: 3)
        .offset(x: 1, y: CGFloat(CalendarGridMath.points(minutes: Double(span.start + shift), hourHeight: Double(hour))))
        .gesture(DragGesture(minimumDistance: 1)
            .onChanged { placeholderDelta = $0.translation.height }
            .onEnded { value in
                let change = CalendarGridMath.snapped(points: Double(value.translation.height), hourHeight: Double(hour))
                placeholderDelta = 0
                if change != 0, let start = calendar.date(byAdding: .minute, value: change, to: placeholder.start),
                   calendar.isDate(start, inSameDayAs: placeholder.start) {
                    movePlaceholder(start)
                }
            })
        .zIndex(300)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("calendarPlaceholder")
    }
}

/// Drei Zeiträume nebeneinander (davor, aktuell, danach), um `offset` verschoben: folgt beim Wischen dem Finger.
struct CalendarPager<Page: View>: View {
    let offset: CGFloat
    let width: CGFloat
    @ViewBuilder let page: (Int) -> Page

    var body: some View {
        HStack(spacing: 0) {
            ForEach(-1 ... 1, id: \.self) { index in
                page(index)
                    .frame(width: width)
                    .accessibilityHidden(index != 0)
                    .allowsHitTesting(index == 0)
            }
        }
        .frame(width: width, alignment: .leading)
        .offset(x: -width + offset)
        .frame(width: width, alignment: .leading)
        .clipped()
    }
}

/// Waagrechtes Wischen blättert: der Inhalt folgt dem Finger 1:1 und rastet auf den nächsten Zeitraum ein (oder zurück).
/// Senkrechtes Scrollen bleibt davon unberührt.
struct CalendarSwipePaging: ViewModifier {
    @Binding var offset: CGFloat
    let width: CGFloat
    var enabled = true
    let onPage: (Int) -> Void
    @State private var horizontal: Bool?

    func body(content: Content) -> some View {
        content.simultaneousGesture(
            DragGesture(minimumDistance: 14)
                .onChanged { value in
                    guard enabled else { return }
                    if horizontal == nil { horizontal = abs(value.translation.width) > abs(value.translation.height) * 1.2 }
                    if horizontal == true { offset = value.translation.width }
                }
                .onEnded { value in
                    let wasHorizontal = horizontal == true
                    horizontal = nil
                    guard wasHorizontal, width > 0 else { return }
                    let moved = value.translation.width
                    let predicted = value.predictedEndTranslation.width
                    let direction = moved < -width * 0.2 || predicted < -width * 0.45 ? 1 : (moved > width * 0.2 || predicted > width * 0.45 ? -1 : 0)
                    CalendarSwipePaging.settle(offset: $offset, width: width, direction: direction, onPage: onPage)
                }
        )
    }

    /// Auf den Nachbarzeitraum einrasten und danach ohne Animation umschalten (nichts springt, nichts blitzt leer auf).
    @MainActor
    static func settle(offset: Binding<CGFloat>, width: CGFloat, direction: Int, onPage: @escaping (Int) -> Void) {
        withAnimation(.snappy(duration: 0.24)) {
            offset.wrappedValue = CGFloat(-direction) * width
        } completion: {
            guard direction != 0 else { return }
            var transaction = Transaction()
            transaction.disablesAnimations = true
            withTransaction(transaction) {
                onPage(direction)
                offset.wrappedValue = 0
            }
        }
    }
}

/// Sammelkachel „+N“ für Termine, die nicht mehr lesbar nebeneinander passen.
struct CalendarMoreBlock: View {
    let count: Int
    /// Farben der verdeckten Termine (höchstens vier als Punkte), damit die Kachel zeigt, was dahinter liegt.
    var tints: [Color] = []

    var body: some View {
        VStack(spacing: 4) {
            Text("+\(count)")
                .font(.caption.weight(.semibold).monospacedDigit())
                .lineLimit(1)
                .minimumScaleFactor(0.7)
                .foregroundStyle(Theme.textPrimary)
            VStack(spacing: 3) {
                ForEach(Array(tints.prefix(4).enumerated()), id: \.offset) { _, tint in
                    Circle().fill(tint).frame(width: 6, height: 6)
                }
            }
        }
        .padding(.horizontal, 2)
        .padding(.top, 3)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .clipped()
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
    /// Höchstens so hoch (Zeilen für den Titel); die Höhe richtet sich sonst nach dem Inhalt.
    var maxHeight: CGFloat = .infinity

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
        let maxHeight = min(proposal.height ?? .infinity, self.maxHeight)
        let found = rows(maxWidth: maxWidth, maxHeight: maxHeight, subviews: subviews)
        let height = found.reduce(0) { $0 + $1.height }
        return CGSize(width: proposal.width ?? (found.map(\.width).max() ?? 0), height: min(height, maxHeight))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let found = rows(maxWidth: bounds.width, maxHeight: min(bounds.height, maxHeight), subviews: subviews)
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
/// Kompakt (Woche auf dem iPhone): kleinere Schrift, Wörter am Rand abgeschnitten statt mit „…“ zerstückelt, so viele
/// Zeilen wie Platz ist (mindestens zwei, wenn die Höhe reicht), Uhrzeit nur bei genug Höhe.
/// Der vollständige Text steht im Detail und für VoiceOver.
struct CalendarEventBlock: View {
    let entry: CalendarEntry
    let day: Date
    let minutes: Int
    let height: CGFloat
    let width: CGFloat
    var cascaded = false
    var compact = false
    /// Woche auf dem Handy: nur der Titel, die Uhrzeit steht im Detail.
    var showsTime = true
    let calendar: Calendar
    @ScaledMetric(relativeTo: .caption) private var lineHeight: CGFloat = 15
    @ScaledMetric(relativeTo: .caption) private var captionSize: CGFloat = 12

    private var start: String { entry.start.formatted(date: .omitted, time: .shortened) }

    /// Breite des breitesten Worts in Punkten (halbfett).
    private static func widestWord(_ words: [String], size: CGFloat) -> Double {
        let font = UIFont.systemFont(ofSize: size, weight: .semibold)
        return words.map { Double(($0 as NSString).size(withAttributes: [.font: font]).width) }.max() ?? 0
    }

    var body: some View {
        let declined = entry.occurrence?.myResponse == "declined"
        let invited = entry.occurrence?.myResponse == "needsAction"
        let title = CalendarSelection.title(entry)
        // Schmale Spalte: ohne führende Bauakten-Nummer, damit die Bezeichnung lesbar bleibt.
        let shown = compact ? CalendarSelection.shortTitle(entry) : title
        let words = shown.split(separator: " ").map(String.init)
        // Ein Faktor für alle Wörter: das breiteste Wort passt möglichst ganz, die Schrift bleibt im Block einheitlich.
        let baseSize = compact ? 10 : captionSize
        let wordSize = baseSize * CGFloat(CalendarGridMath.fittedScale(widestWord: Self.widestWord(words, size: baseSize),
                                                                       available: Double(width) - (compact || width < 50 ? 6 : 10)))
        let line = compact ? CGFloat(12.5) : lineHeight
        let rows = CalendarGridMath.textRows(height: Double(height), lineHeight: Double(line))
        let lines = CalendarDayLayout.textLines(minutes: minutes)
        let single = rows < 2 || (!compact && lines == 1)
        let showTime = showsTime && !single && (compact ? rows >= 4 && width >= 40 : width >= 44)
        let showSubtitle = !compact && showTime && lines >= 3 && entry.subtitle != nil && rows >= 4
        let titleRows = max(1, rows - (showTime ? 1 : 0) - (showSubtitle ? 1 : 0))
        Group {
            if Double(width) < CalendarDayLayout.colorOnlyWidth {
                Color.clear
            } else if single, compact {
                CalendarFittingText(text: shown, declined: declined)
            } else if single {
                (Text(title).fontWeight(.semibold) + Text(width < 70 || compact || !showsTime ? "" : ", \(start)"))
                    .font(compact ? Font.system(size: 10) : Font.caption)
                    .lineLimit(1)
                    .truncationMode(.tail)
                    .strikethrough(declined)
                    .fixedSize(horizontal: compact, vertical: false)
                    .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
                    .clipped()
            } else {
                VStack(alignment: .leading, spacing: 0) {
                    // Nur so hoch wie der Titel: die Uhrzeit steht direkt darunter, nicht am Ende eines langen Blocks.
                    CalendarWordWrap(spacing: compact ? 2 : 3, maxHeight: CGFloat(titleRows) * line) {
                        ForEach(Array(words.enumerated()), id: \.offset) { _, word in
                            // Eine Schriftgröße für alle Wörter des Blocks; ein zu langes Wort endet am Rand statt „E…“,
                            // der Wortanfang bleibt lesbar.
                            Text(word)
                                .font(.system(size: wordSize, weight: .semibold))
                                .lineLimit(1)
                                .fixedSize()
                                .strikethrough(declined)
                                .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
                                .clipped()
                        }
                    }
                    if showTime {
                        Text(compact ? start : CalendarGrid.timeText(entry, on: day, calendar: calendar))
                            .font(compact ? Font.system(size: 9).monospacedDigit() : Font.caption2.monospacedDigit())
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
        .accessibilityLabel([title, CalendarGrid.timeText(entry, on: day, calendar: calendar), entry.subtitle].compactMap { $0 }.joined(separator: ", "))
        .accessibilityAddTraits(.isButton)
        .foregroundStyle(invited || declined ? entry.tint : entry.textOnTint)
        .padding(.horizontal, compact || width < 50 ? 3 : 5)
        .padding(.vertical, compact ? 1.5 : 2)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background {
            RoundedRectangle(cornerRadius: compact ? 4 : 6, style: .continuous)
                .fill(invited || declined ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.85 : 1))
        }
        .overlay {
            if invited || declined {
                RoundedRectangle(cornerRadius: compact ? 4 : 6, style: .continuous).strokeBorder(entry.tint, lineWidth: 1.5)
            } else if cascaded {
                RoundedRectangle(cornerRadius: compact ? 4 : 6, style: .continuous).strokeBorder(Theme.surface, lineWidth: 1)
            }
        }
        .overlay(alignment: .topTrailing) {
            if entry.pending, !compact {
                Image(systemName: "arrow.up.circle.fill").font(.caption2).foregroundStyle(entry.textOnTint).padding(2)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: compact ? 4 : 6, style: .continuous))
        .contentShape(Rectangle())
    }
}
