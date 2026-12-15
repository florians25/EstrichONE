import EstrichCore
import SwiftUI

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
                if let id = target(for: jump?.day ?? .now) { proxy.scrollTo(id, anchor: .top) }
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
                    .padding(.leading, 64)
                    .padding(.trailing, Space.l)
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
    }

    private func updateTop() {
        guard let row = rows.first(where: { visible.contains($0.id) }) else { return }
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

    private func dayEntries(_ day: Date, _ items: [CalendarEntry], privateCalendars: Set<UUID>) -> some View {
        let today = calendar.isDateInToday(day)
        let nowIndex: Int? = today ? items.firstIndex { !$0.allDay && !$0.isBanner(calendar: calendar) && $0.start > .now } ?? items.count : nil
        return VStack(alignment: .leading, spacing: 6) {
            if items.isEmpty {
                Text("Heute keine Termine")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textTertiary)
                    .padding(.vertical, Space.xs)
            }
            ForEach(Array(items.enumerated()), id: \.element.id) { index, entry in
                if index == nowIndex { CalendarNowLine() }
                Button { select(entry) } label: {
                    CalendarAgendaCard(entry: entry, day: day, calendar: calendar,
                                       isPrivate: entry.occurrence.map { privateCalendars.contains($0.calendarId) } ?? false)
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("calendarAgendaRow")
            }
            if nowIndex == items.count, !items.isEmpty { CalendarNowLine() }
        }
        .padding(.leading, 64)
        .padding(.trailing, Space.l)
        .padding(.bottom, Space.m)
    }
}

/// Tagesüberschrift der Übersicht (bleibt beim Scrollen oben): Tageszahl, heute im gefüllten Kreis, Wochentag und Datum.
struct CalendarAgendaDayHeader: View {
    let day: Date
    let holiday: String?
    let calendar: Calendar

    var body: some View {
        let today = calendar.isDateInToday(day)
        let tomorrow = calendar.isDateInTomorrow(day)
        HStack(spacing: Space.m) {
            Text(day.formatted(.dateTime.day()))
                .font(.title3.weight(.semibold).monospacedDigit())
                .foregroundStyle(today ? Theme.onAccent : Theme.textPrimary)
                .frame(minWidth: 38, minHeight: 38)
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
        .accessibilityLabel("Jetzt, \(Date.now.formatted(date: .omitted, time: .shortened))")
    }
}

/// Karte der Terminübersicht: volle Kalenderfarbe, Schrift mit Kontrast. Ganztägige einzeilig, sonst Titel und Zeit.
struct CalendarAgendaCard: View {
    let entry: CalendarEntry
    let day: Date
    let calendar: Calendar
    /// Termin aus einem privaten Kalender (Schloss).
    var isPrivate = false

    var body: some View {
        let banner = entry.allDay || entry.isBanner(calendar: calendar)
        let invited = entry.occurrence?.myResponse == "needsAction"
        let declined = entry.occurrence?.myResponse == "declined"
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: Space.xs) {
                if entry.isOverlay {
                    Image(systemName: entry.overlayItem?.layer == "absences" ? "person.crop.circle.badge.xmark" : "hammer.fill")
                        .font(Typo.meta)
                        .accessibilityLabel(entry.isAssignment ? "Einsatz" : "Abwesenheit")
                }
                Text(entry.title)
                    .font(Typo.bodyStrong)
                    .lineLimit(banner ? 2 : 3)
                    .truncationMode(.tail)
                    .strikethrough(declined)
                Spacer(minLength: 0)
                if isPrivate { Image(systemName: "lock.fill").font(Typo.meta).accessibilityLabel("Privat") }
                if entry.pending { Image(systemName: "arrow.up.circle").font(Typo.meta).accessibilityLabel("wird übertragen") }
            }
            if !banner {
                Text(CalendarGrid.timeText(entry, on: day, calendar: calendar))
                    .font(Typo.subhead.monospacedDigit())
                    .opacity(0.9)
                if let subtitle = entry.subtitle {
                    Text(subtitle).font(Typo.meta).lineLimit(2).opacity(0.9)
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

/// Einzeiliger Chip bzw. Balken (Monat, Kopfzeile): volle Kalenderfarbe, Text am Rand abgeschnitten statt umbrochen.
struct CalendarChip: View {
    let entry: CalendarEntry

    var body: some View {
        let invited = entry.occurrence?.myResponse == "needsAction"
        HStack(spacing: 2) {
            if entry.isOverlay {
                Image(systemName: entry.isAssignment ? "hammer.fill" : "sun.max")
                    .font(.system(size: 8, weight: .bold))
            }
            Text(entry.title)
                .font(.caption2.weight(.semibold))
                .lineLimit(1)
        }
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
            .accessibilityLabel(entry.isAssignment ? "Einsatz, \(entry.title)" : entry.title)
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

/// Zeitraster: oben Wochentag und Tageszahl, darunter ganztägige und mehrtägige Einträge als durchgehende Balken (bleiben
/// beim senkrechten Scrollen oben stehen), darunter die Stunden. Die Zeitspalte bleibt beim Blättern stehen, die Tage
/// folgen dem Finger und rasten auf den nächsten Zeitraum ein; die Nachbarzeiträume sind schon gezeichnet.
///
/// Antippen eines freien Felds legt einen Platzhalter (eine Stunde) an, der sich vor dem Sichern verschieben lässt. Langes
/// Drücken auf einen Termin hebt ihn an (mit Haptik): Ziehen verschiebt ihn in 15-Minuten-Schritten, in der Woche auch
/// auf andere Tage; der Griff am unteren Rand ändert die Dauer. Zwei Finger ändern die Stundenhöhe.
/// Überschneidende Termine: fast gleichzeitige nebeneinander, spätere eingerückt darüber, zu viele als „+N“.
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

    private let gutter: CGFloat = 46
    private let laneHeight: CGFloat = 22
    private let laneLimit = 3
    /// Raster beim Ziehen: 15 Minuten.
    private let snapMinutes = 15

    /// Angehobener Termin und Verschiebung beim Ziehen.
    @State private var lifted: String?
    @State private var liftDelta: CGSize = .zero
    /// Termin mit Griff für die Dauer (nach dem Anheben).
    @State private var active: String?
    @State private var resizeDelta: CGFloat = 0
    @State private var placeholderDelta: CGFloat = 0
    @State private var zoomBase: Double?

    private var hour: CGFloat { CGFloat(hourHeight) }

    var body: some View {
        GeometryReader { geometry in
            let width = max(1, geometry.size.width - gutter)
            VStack(spacing: 0) {
                HStack(spacing: 0) {
                    Color.clear.frame(width: gutter, height: 1)
                    CalendarPager(offset: pagerOffset, width: width) { offset in
                        VStack(spacing: 0) {
                            dayHeader(daysFor(offset))
                            banners(daysFor(offset))
                        }
                        .frame(maxHeight: .infinity, alignment: .top)
                    }
                }
                .frame(height: headerHeight)
                Divider()
                ScrollViewReader { proxy in
                    ScrollView {
                        HStack(alignment: .top, spacing: 0) {
                            hourLabels
                            CalendarPager(offset: pagerOffset, width: width) { offset in
                                AnyView(gridPage(daysFor(offset), interactive: offset == 0))
                            }
                        }
                        .frame(height: hour * 24)
                    }
                    .accessibilityIdentifier("calendarTimeGrid")
                    // Heute sichtbar: eine Stunde vor jetzt, sonst ab 7 Uhr.
                    .onAppear { proxy.scrollTo(startHour, anchor: .top) }
                }
                .simultaneousGesture(zoom)
            }
            .modifier(CalendarSwipePaging(offset: $pagerOffset, width: width, enabled: lifted == nil && active == nil, onPage: page))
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

    private var startHour: Int {
        guard days.contains(where: { calendar.isDateInToday($0) }) else { return 7 }
        return max(0, min(16, calendar.component(.hour, from: .now) - 1))
    }

    /// Kopfhöhe: höchste der drei gezeichneten Zeiträume, damit beim Wischen nichts springt.
    private var headerHeight: CGFloat {
        let lanes = (-1 ... 1).map { bannerLanes(daysFor($0)) }.max() ?? 0
        let holiday = (-1 ... 1).contains { offset in daysFor(offset).contains { snapshot?.holiday(on: $0, calendar: calendar) != nil } }
        return 62 + (holiday ? 14 : 0) + (lanes > 0 ? CGFloat(lanes) * laneHeight + Space.xs : 0)
    }

    private var zoom: some Gesture {
        MagnifyGesture()
            .onChanged { value in
                let base = zoomBase ?? hourHeight
                if zoomBase == nil { zoomBase = base }
                hourHeight = min(120, max(32, base * value.magnification))
            }
            .onEnded { _ in zoomBase = nil }
    }

    private func dayHeader(_ days: [Date]) -> some View {
        HStack(spacing: 0) {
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

    private func headerEntries(_ days: [Date]) -> [CalendarEntry] {
        entries.filter { entry in entry.inHeader(calendar: calendar) && days.contains { entry.touches(day: $0, calendar: calendar) } }
    }

    private func bannerLanes(_ days: [Date]) -> Int {
        let header = headerEntries(days)
        guard !header.isEmpty else { return 0 }
        return min(laneLimit, (CalendarDayLayout.bars(header, days: days, calendar: calendar).map(\.lane).max() ?? 0) + 1)
    }

    /// Ganztägige, mehrtägige und Einträge der Ebenen: durchgehende Balken, höchstens drei Zeilen, sonst „+N“ je Tag.
    @ViewBuilder
    private func banners(_ days: [Date]) -> some View {
        let header = headerEntries(days)
        if !header.isEmpty {
            let bars = CalendarDayLayout.bars(header, days: days, calendar: calendar)
            let byId = Dictionary(header.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
            let overflowing = days.indices.map { index in bars.contains { $0.first <= index && $0.last >= index && $0.lane >= laneLimit } }
            let visible = bars.filter { bar in bar.lane < laneLimit - 1 || (bar.lane == laneLimit - 1 && !(bar.first ... bar.last).contains { overflowing[$0] }) }
            let lanes = min(laneLimit, (bars.map(\.lane).max() ?? 0) + 1)
            GeometryReader { geometry in
                let width = geometry.size.width / CGFloat(days.count)
                ZStack(alignment: .topLeading) {
                    ForEach(visible, id: \.id) { bar in
                        if let entry = byId[bar.id] {
                            Button { select(entry) } label: { CalendarChip(entry: entry) }
                                .buttonStyle(.plain)
                                .frame(width: width * CGFloat(bar.last - bar.first + 1) - 3, height: laneHeight - 3)
                                .offset(x: width * CGFloat(bar.first) + 1.5, y: CGFloat(bar.lane) * laneHeight)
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
                            .offset(x: width * CGFloat(index) + 1.5, y: CGFloat(laneLimit - 1) * laneHeight)
                        }
                    }
                }
            }
            .frame(height: CGFloat(lanes) * laneHeight)
            .padding(.bottom, Space.xs)
            .dynamicTypeSize(...DynamicTypeSize.large)
        }
    }

    /// Zeitspalte: bleibt beim Blättern stehen.
    private var hourLabels: some View {
        VStack(spacing: 0) {
            ForEach(0 ..< 24, id: \.self) { hour in
                Text(hour == 0 ? "" : String(format: "%02d:00", hour))
                    .font(.caption2.monospacedDigit())
                    .foregroundStyle(Theme.textTertiary)
                    .frame(width: gutter - 6, alignment: .trailing)
                    .offset(y: -7)
                    .frame(width: gutter, height: self.hour, alignment: .topLeading)
                    .id(hour)
            }
        }
        .background(Theme.surface)
        .zIndex(1)
    }

    private func gridPage(_ days: [Date], interactive: Bool) -> some View {
        GeometryReader { geometry in
            let column = geometry.size.width / CGFloat(max(1, days.count))
            ZStack(alignment: .topLeading) {
                VStack(spacing: 0) {
                    ForEach(0 ..< 24, id: \.self) { _ in
                        Rectangle().fill(Theme.separator).frame(height: 0.5).frame(maxHeight: .infinity, alignment: .top)
                    }
                }
                HStack(spacing: 0) {
                    ForEach(Array(days.enumerated()), id: \.element) { index, day in
                        AnyView(dayColumn(day, index: index, days: days, column: column, interactive: interactive))
                            .frame(width: column)
                            .overlay(alignment: .leading) { Rectangle().fill(Theme.separator).frame(width: 0.5) }
                            .zIndex(lifted.map { id in entries.contains { $0.id == id && $0.touches(day: day, calendar: calendar) } } == true ? 10 : 0)
                    }
                }
                nowLine(days, column: column)
            }
        }
    }

    @ViewBuilder
    private func nowLine(_ days: [Date], column: CGFloat) -> some View {
        if let today = days.firstIndex(where: { calendar.isDateInToday($0) }) {
            let minutes = calendar.dateComponents([.hour, .minute], from: .now)
            let offset = CGFloat((minutes.hour ?? 0) * 60 + (minutes.minute ?? 0)) / 60 * hour
            HStack(spacing: 0) {
                Circle().fill(Theme.danger).frame(width: 9, height: 9)
                Rectangle().fill(Theme.danger).frame(height: 2)
            }
            .frame(width: column + 5)
            .offset(x: column * CGFloat(today) - 5, y: offset - 4.5)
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
        if let start = calendar.date(byAdding: .minute, value: slot * 30, to: calendar.startOfDay(for: day)) { create(start) }
    }

    private func snapped(_ minutes: CGFloat) -> Int {
        Int((minutes / CGFloat(snapMinutes)).rounded()) * snapMinutes
    }

    private func minutes(_ points: CGFloat) -> CGFloat { points / hour * 60 }

    private func dayColumn(_ day: Date, index: Int, days: [Date], column: CGFloat, interactive: Bool) -> some View {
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
                        .onTapGesture { createAt(day, slot: slot) }
                        .onLongPressGesture(minimumDuration: 0.35) { createAt(day, slot: slot) }
                        .accessibilityHidden(true)
                }
            }
            ForEach(placements, id: \.id) { placement in
                let height = max(18, CGFloat(placement.endMinute - placement.startMinute) / 60 * hour - 1)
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
                        AnyView(eventBlock(entry, day: day, index: index, days: days, column: column, minutes: placement.endMinute - placement.startMinute,
                                           height: height, width: tileWidth, cascaded: placement.depth > 0, interactive: interactive))
                    }
                }
                .frame(width: tileWidth, height: height, alignment: .top)
                .offset(x: placement.leadingFraction * width + 1, y: CGFloat(placement.startMinute) / 60 * hour)
                // „+N“ bleibt über eingerückten Terminen erreichbar; der angehobene Termin liegt über allem.
                .zIndex(placement.id == lifted || placement.id == active ? 200 : placement.isMore ? 100 : Double(placement.depth))
            }
            if let placeholder, calendar.isDate(placeholder.start, inSameDayAs: day) {
                placeholderBlock(placeholder, width: width)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    /// Termin mit Antippen (Detail) und, wenn änderbar, Anheben, Ziehen und Griff für die Dauer.
    @ViewBuilder
    private func eventBlock(_ entry: CalendarEntry, day: Date, index: Int, days: [Date], column: CGFloat, minutes: Int, height: CGFloat,
                            width: CGFloat, cascaded: Bool, interactive: Bool) -> some View {
        let isLifted = lifted == entry.id
        let isActive = active == entry.id
        let movable = interactive && canMove(entry)
        // Verschiebung in Rasterschritten: Minuten senkrecht, Tage waagrecht (nur innerhalb des Zeitraums).
        let minuteShift = isLifted ? snapped(self.minutes(liftDelta.height)) : 0
        let dayShift = isLifted ? max(-index, min(days.count - 1 - index, Int((liftDelta.width / max(1, column)).rounded()))) : 0
        let extra = isActive ? CGFloat(snapped(self.minutes(resizeDelta))) / 60 * hour : 0
        let block = CalendarEventBlock(entry: entry, day: day, minutes: minutes, height: max(18, height + extra), width: width,
                                       cascaded: cascaded, calendar: calendar)
            .frame(height: max(18, height + extra), alignment: .top)
            .overlay(alignment: .bottom) {
                if isActive, movable { resizeHandle(entry) }
            }
            .scaleEffect(isLifted ? 1.04 : 1, anchor: .top)
            .shadow(color: .black.opacity(isLifted || isActive ? 0.3 : 0), radius: 8, y: 4)
            .offset(x: CGFloat(dayShift) * column, y: CGFloat(minuteShift) / 60 * hour)
            .overlay(alignment: .topLeading) {
                if isLifted, let start = calendar.date(byAdding: .minute, value: minuteShift, to: entry.start) {
                    Text(start.formatted(date: .omitted, time: .shortened))
                        .font(.caption2.weight(.bold).monospacedDigit())
                        .padding(.horizontal, 5)
                        .padding(.vertical, 2)
                        .background(Capsule().fill(entry.tint))
                        .foregroundStyle(entry.textOnTint)
                        .offset(x: CGFloat(dayShift) * column, y: CGFloat(minuteShift) / 60 * hour - 20)
                }
            }
            .onTapGesture {
                if active != nil, active != entry.id { withAnimation(.snappy) { active = nil } }
                select(entry)
            }
            .accessibilityIdentifier("calendarEventBlock")
        if movable {
            block
                .gesture(LongPressGesture(minimumDuration: 0.35)
                    .sequenced(before: DragGesture(minimumDistance: 0))
                    .onChanged { value in
                        switch value {
                        case .first(true):
                            if lifted != entry.id {
                                withAnimation(.snappy(duration: 0.15)) { lifted = entry.id }
                                liftDelta = .zero
                            }
                        case let .second(true, drag):
                            if lifted != entry.id { withAnimation(.snappy(duration: 0.15)) { lifted = entry.id } }
                            liftDelta = drag?.translation ?? .zero
                        default:
                            break
                        }
                    }
                    .onEnded { value in
                        var translation = CGSize.zero
                        if case let .second(true, drag) = value { translation = drag?.translation ?? .zero }
                        let minuteChange = snapped(self.minutes(translation.height))
                        let dayChange = max(-index, min(days.count - 1 - index, Int((translation.width / max(1, column)).rounded())))
                        withAnimation(.snappy) {
                            lifted = nil
                            liftDelta = .zero
                            active = entry.id
                        }
                        guard minuteChange != 0 || dayChange != 0,
                              let start = calendar.date(byAdding: .minute, value: minuteChange + dayChange * 24 * 60, to: entry.start),
                              let end = calendar.date(byAdding: .minute, value: minuteChange + dayChange * 24 * 60, to: entry.end) else { return }
                        move(entry, start, end)
                    })
                .accessibilityAction(named: "Eine Viertelstunde später") {
                    if let start = calendar.date(byAdding: .minute, value: snapMinutes, to: entry.start),
                       let end = calendar.date(byAdding: .minute, value: snapMinutes, to: entry.end) { move(entry, start, end) }
                }
                .accessibilityAction(named: "Eine Viertelstunde früher") {
                    if let start = calendar.date(byAdding: .minute, value: -snapMinutes, to: entry.start),
                       let end = calendar.date(byAdding: .minute, value: -snapMinutes, to: entry.end) { move(entry, start, end) }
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
                    let change = snapped(minutes(value.translation.height))
                    resizeDelta = 0
                    guard change != 0, let end = calendar.date(byAdding: .minute, value: change, to: entry.end),
                          end.timeIntervalSince(entry.start) >= Double(snapMinutes * 60) else { return }
                    move(entry, entry.start, end)
                })
            .accessibilityLabel("Dauer ändern")
            .accessibilityIdentifier("calendarResizeHandle")
    }

    /// Platzhalter „Neuer Termin“: sofort sichtbar, senkrecht ziehbar (15-Minuten-Schritte), solange das Blatt offen ist.
    private func placeholderBlock(_ placeholder: (start: Date, end: Date), width: CGFloat) -> some View {
        let dayStart = calendar.startOfDay(for: placeholder.start)
        let startMinute = CGFloat(placeholder.start.timeIntervalSince(dayStart) / 60)
        let length = max(30, CGFloat(placeholder.end.timeIntervalSince(placeholder.start) / 60))
        let shift = snapped(minutes(placeholderDelta))
        let shown = calendar.date(byAdding: .minute, value: shift, to: placeholder.start) ?? placeholder.start
        return VStack(alignment: .leading, spacing: 0) {
            Text("Neuer Termin").font(.caption.weight(.semibold)).lineLimit(1)
            Text(shown.formatted(date: .omitted, time: .shortened)).font(.caption2.monospacedDigit()).lineLimit(1)
        }
        .foregroundStyle(Theme.onAccent)
        .padding(.horizontal, 5)
        .padding(.vertical, 3)
        .frame(width: width - 2, height: length / 60 * hour - 1, alignment: .topLeading)
        .background(RoundedRectangle(cornerRadius: 6, style: .continuous).fill(Theme.accentFill))
        .shadow(color: .black.opacity(0.25), radius: 6, y: 3)
        .offset(x: 1, y: (startMinute + CGFloat(shift)) / 60 * hour)
        .gesture(DragGesture(minimumDistance: 1)
            .onChanged { placeholderDelta = $0.translation.height }
            .onEnded { value in
                let change = snapped(minutes(value.translation.height))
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
