import EstrichCore
import SwiftUI
import UIKit

// MARK: Terminplan

/// Terminplan: fortlaufende Liste in beide Richtungen. Links das Datum (Wochentag klein, Tageszahl groß, heute im
/// gefüllten Kreis), rechts die Termine als volle Karten in Kalenderfarbe mit Titel, Zeit und Ort. Monatsüberschriften,
/// Wochentrenner („14. bis 20. Dezember“), leere Tage zusammengefasst; heute mit Linie für die aktuelle Uhrzeit. Oben und
/// unten lädt die Liste beim Scrollen den angrenzenden Monat nach; vorn angefügte Zeilen verschieben nichts.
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
    @ScaledMetric(relativeTo: .title2) private var dateWidth: CGFloat = 46

    var body: some View {
        let privateCalendars = Set((snapshot?.calendars ?? []).filter(\.isPrivateCalendar).map(\.id))
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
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

    /// Einzug der Zeilen rechts der Datumsspalte (Wochentrenner, Lücken).
    private var contentInset: CGFloat { Space.l + dateWidth + Space.s }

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
                    .padding(.bottom, Space.xs)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .accessibilityAddTraits(.isHeader)
            }
        case let .week(from, to):
            tracked(row) {
                Text(CalendarAgendaFeed.weekText(from: from, to: to, calendar: calendar))
                    .font(Typo.metaStrong)
                    .foregroundStyle(Theme.textSecondary)
                    .padding(.leading, contentInset)
                    .padding(.trailing, Space.l)
                    .padding(.top, Space.m)
                    .padding(.bottom, Space.xs)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .accessibilityIdentifier("calendarAgendaWeek")
            }
        case let .gap(from, to):
            tracked(row) {
                Text(CalendarAgendaFeed.gapText(from: from, to: to, calendar: calendar))
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textTertiary)
                    .padding(.leading, contentInset)
                    .padding(.trailing, Space.l)
                    .padding(.vertical, Space.s)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .accessibilityIdentifier("calendarAgendaGap")
            }
        case let .day(day, items):
            tracked(row) {
                CalendarScheduleDay(day: day, entries: items, holiday: snapshot?.holiday(on: day, calendar: calendar),
                                    privateCalendars: privateCalendars, dateWidth: dateWidth, calendar: calendar, select: select)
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
}

/// Ein Tag im Terminplan: links Wochentag und Tageszahl (heute im gefüllten Kreis), rechts die Karten. Heute steht die
/// Linie für die aktuelle Uhrzeit zwischen den Karten; ohne Termine ein ruhiger Hinweis.
struct CalendarScheduleDay: View {
    let day: Date
    let entries: [CalendarEntry]
    let holiday: String?
    var privateCalendars: Set<UUID> = []
    let dateWidth: CGFloat
    let calendar: Calendar
    let select: (CalendarEntry) -> Void
    @ScaledMetric(relativeTo: .title2) private var circle: CGFloat = 38

    var body: some View {
        let today = calendar.isDate(day, inSameDayAs: CalendarClock.now)
        let weekend = calendar.isDateInWeekend(day)
        HStack(alignment: .top, spacing: Space.s) {
            VStack(spacing: 0) {
                Text(day.formatted(.dateTime.weekday(.abbreviated)).replacingOccurrences(of: ".", with: ""))
                    .font(Typo.labelStrong)
                    .foregroundStyle(today ? Theme.accent : weekend ? Theme.textTertiary : Theme.textSecondary)
                    .lineLimit(1)
                Text(day.formatted(.dateTime.day()))
                    .font(.title2.weight(today ? .bold : .regular).monospacedDigit())
                    .foregroundStyle(today ? Theme.onAccent : Theme.textPrimary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.7)
                    .frame(width: circle, height: circle)
                    .background { if today { Circle().fill(Theme.accentFill) } }
            }
            .frame(width: dateWidth)
            .padding(.top, 2)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(CalendarDayTitle.text(day, calendar: calendar) + (holiday.map { ", \($0)" } ?? ""))
            .accessibilityAddTraits(.isHeader)
            .accessibilityIdentifier(today ? "calendarTodayRow" : "calendarDayHeader")
            CalendarScheduleCards(day: day, entries: entries, holiday: holiday, privateCalendars: privateCalendars, calendar: calendar,
                                  emptyText: today ? "Heute keine Termine" : "Keine Termine", select: select)
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, 6)
    }
}

/// Karten eines Tages (Terminplan und Tagesliste unter dem Monat), heute mit Linie für die aktuelle Uhrzeit.
struct CalendarScheduleCards: View {
    let day: Date
    let entries: [CalendarEntry]
    var holiday: String?
    var privateCalendars: Set<UUID> = []
    let calendar: Calendar
    var emptyText = "Keine Termine"
    let select: (CalendarEntry) -> Void

    var body: some View {
        // Doppelte Kennungen in einer verzögert geladenen Liste bringen SwiftUI zum Absturz.
        let items = CalendarEntry.unique(entries)
        let now = CalendarClock.now
        let nowIndex: Int? = calendar.isDate(day, inSameDayAs: now)
            ? items.firstIndex { !$0.allDay && !$0.isBanner(calendar: calendar) && $0.start > now } ?? items.count : nil
        VStack(alignment: .leading, spacing: 6) {
            if let holiday {
                Text(holiday)
                    .font(Typo.labelStrong)
                    .foregroundStyle(Theme.danger)
                    .padding(.top, 2)
            }
            if items.isEmpty {
                Text(emptyText)
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textTertiary)
                    .padding(.horizontal, Space.m)
                    .padding(.vertical, 12)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(Theme.surface))
            }
            ForEach(Array(items.enumerated()), id: \.element.id) { index, entry in
                if index == nowIndex { CalendarNowLine() }
                Button { select(entry) } label: {
                    CalendarScheduleCard(entry: entry, day: day, calendar: calendar,
                                         isPrivate: entry.occurrence.map { privateCalendars.contains($0.calendarId) } ?? false)
                }
                .buttonStyle(CalendarPressStyle())
                .accessibilityIdentifier("calendarAgendaRow")
            }
            if nowIndex == items.count, !items.isEmpty { CalendarNowLine() }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// Leichtes Nachgeben beim Antippen einer Karte.
struct CalendarPressStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .scaleEffect(configuration.isPressed ? 0.98 : 1)
            .opacity(configuration.isPressed ? 0.85 : 1)
            .animation(.snappy(duration: 0.15), value: configuration.isPressed)
    }
}

/// Karte eines Termins im Terminplan: volle Kalenderfarbe, Titel (bis zwei Zeilen), darunter Zeit und Ort. Offene
/// Einladungen und abgesagte Termine als Umriss in Kalenderfarbe (abgesagt durchgestrichen), noch nicht übertragene
/// blasser mit Hinweis. Einsätze und Abwesenheiten mit Symbol.
struct CalendarScheduleCard: View {
    let entry: CalendarEntry
    let day: Date
    let calendar: Calendar
    var isPrivate = false
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let invited = entry.occurrence?.myResponse == "needsAction"
        let declined = entry.occurrence?.myResponse == "declined"
        let outlined = invited || declined
        let primary: Color = outlined ? (declined ? Theme.textTertiary : Theme.textPrimary) : entry.textOnTint
        let secondary: Color = outlined ? Theme.textSecondary : entry.textOnTint.opacity(0.88)
        HStack(alignment: .top, spacing: Space.s) {
            VStack(alignment: .leading, spacing: 2) {
                HStack(alignment: .firstTextBaseline, spacing: 5) {
                    if entry.isOverlay {
                        Image(systemName: entry.overlayItem?.layer == "absences" ? "person.crop.circle.badge.xmark" : "hammer.fill")
                            .font(Typo.meta)
                            .accessibilityLabel(entry.isAssignment ? "Einsatz" : "Abwesenheit")
                    }
                    Text(CalendarSelection.title(entry))
                        .font(Typo.subheadStrong)
                        .strikethrough(declined)
                        .lineLimit(typeSize.isAccessibilitySize ? 4 : 2)
                        .multilineTextAlignment(.leading)
                }
                .foregroundStyle(primary)
                Text(detail)
                    .font(Typo.meta.monospacedDigit())
                    .foregroundStyle(secondary)
                    .lineLimit(typeSize.isAccessibilitySize ? 3 : 1)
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
                        .foregroundStyle(secondary)
                }
            }
            Spacer(minLength: 0)
            if isPrivate {
                Image(systemName: "lock.fill").font(Typo.meta).foregroundStyle(secondary).accessibilityLabel("Privat")
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 9)
        .frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
        .background {
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .fill(outlined ? Theme.surface : entry.tint.opacity(entry.pending ? 0.6 : 1))
        }
        .overlay {
            if outlined {
                RoundedRectangle(cornerRadius: 10, style: .continuous).strokeBorder(entry.tint, lineWidth: 1.5)
            }
        }
        .contentShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
        .accessibilityElement(children: .combine)
    }

    /// „08:00 bis 10:00, Musterstraße 12“, „Ganztägig“, „ab 18:00“.
    private var detail: String {
        let time = CalendarPhone.timeColumn(entry, day: day, calendar: calendar)
        var text = time.secondary.map { "\(time.primary) bis \($0)" } ?? time.primary
        if let first = text.first { text = first.uppercased() + text.dropFirst() }
        if let subtitle = entry.subtitle, !subtitle.isEmpty { text += ", \(subtitle)" }
        return text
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
        if let item = entry.overlayItem { return item.layer == "absences" ? "Abwesenheit" : (item.kind == "internal" ? "Interner Bereich" : "Baustellenplanung") }
        return entry.occurrence?.calendarName ?? ""
    }
}

// MARK: Text in Kacheln

/// Misst Text für `CalendarTextFit` (Systemschrift wie in den Kacheln).
enum CalendarTextMeasure {
    static func measure(size: CGFloat, weight: UIFont.Weight) -> (String) -> Double {
        let attributes: [NSAttributedString.Key: Any] = [.font: UIFont.systemFont(ofSize: size, weight: weight)]
        return { text in Double(ceil((text as NSString).size(withAttributes: attributes).width)) }
    }
}

/// Zeilen aus ganzen Wörtern (Ergebnis von `CalendarTextFit`), jede einzeilig; nie mitten im Wort getrennt.
struct CalendarFittedLines: View {
    let lines: [String]
    let size: CGFloat
    var weight: Font.Weight = .semibold
    var declined = false

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            ForEach(Array(lines.enumerated()), id: \.offset) { _, line in
                Text(line)
                    .font(.system(size: size, weight: weight))
                    .strikethrough(declined)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
        }
    }
}

// MARK: Monat

/// Monatsraster wie in gewohnten Kalender-Apps: so viele Wochen wie der Monat braucht, je Tag die Termine als kleine
/// farbige Zeilen mit Titel (nur ganze Wörter), mehrtägige als durchgehende Balken, bei Überlauf „+n“. Heute als gefüllter
/// Kreis, der gewählte Tag hinterlegt. Am Telefon wählt ein Tippen den Tag (seine Termine stehen darunter), ein zweites
/// Tippen öffnet ihn; auf dem iPad öffnet ein Tippen auf einen Termin diesen direkt.
struct CalendarMonthGrid: View {
    let month: Date
    let index: CalendarDayIndex
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    var selectedDay: Date? = nil
    /// Telefon: kleinere Zeilen, Termine nicht einzeln antippbar (die Zelle wählt den Tag).
    var compact = false
    let select: (CalendarEntry) -> Void
    let pickDay: (Date) -> Void

    private var laneHeight: CGFloat { compact ? 16 : 19 }
    private var numberHeight: CGFloat { compact ? 26 : 28 }
    private let weekdays = ["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"]

    var body: some View {
        let days = CalendarMonthLayout.days(month, calendar: calendar)
        let weeks = max(1, days.count / 7)
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                ForEach(Array(weekdays.enumerated()), id: \.offset) { position, day in
                    Text(day)
                        .font(Typo.labelStrong)
                        .foregroundStyle(position >= 5 ? Theme.textTertiary : Theme.textSecondary)
                        .frame(maxWidth: .infinity)
                }
            }
            .frame(height: 24)
            .accessibilityHidden(true)
            GeometryReader { geometry in
                let rowHeight = geometry.size.height / CGFloat(weeks)
                let capacity = CalendarMonthLayout.lanes(cellHeight: Double(rowHeight), numberHeight: Double(numberHeight) + 2,
                                                         laneHeight: Double(laneHeight))
                let column = CGFloat(CalendarGridMath.columnWidth(total: Double(geometry.size.width), count: 7))
                VStack(spacing: 0) {
                    ForEach(0 ..< weeks, id: \.self) { row in
                        AnyView(week(Array(days[row * 7 ..< min(days.count, row * 7 + 7)]), capacity: capacity, column: column))
                            .frame(height: rowHeight)
                            .overlay(alignment: .top) { Rectangle().fill(Theme.separator).frame(height: 0.5) }
                    }
                }
            }
        }
        .background(Theme.surface)
        .dynamicTypeSize(...DynamicTypeSize.xLarge)
        .accessibilityIdentifier("calendarMonthGrid")
    }

    private func week(_ days: [Date], capacity: Int, column: CGFloat) -> some View {
        let weekEntries = index.entries(touching: days)
        let bars = CalendarDayLayout.bars(weekEntries, days: days, calendar: calendar)
        let byId = Dictionary(weekEntries.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        let shown = CalendarDayLayout.visibleBars(bars, dayCount: days.count, capacity: capacity)
        return ZStack(alignment: .topLeading) {
            HStack(spacing: 0) {
                ForEach(Array(days.enumerated()), id: \.offset) { position, day in
                    dayCell(day, count: index.entries(on: day).count)
                        .frame(width: column)
                        .frame(maxHeight: .infinity, alignment: .top)
                        .overlay(alignment: .trailing) { if position < 6 { Rectangle().fill(Theme.separator).frame(width: 0.5) } }
                }
            }
            ForEach(shown.visible, id: \.id) { bar in
                if let entry = byId[bar.id] {
                    let width = max(0, column * CGFloat(bar.last - bar.first + 1) - 3)
                    let chip = CalendarChip(entry: entry, width: width, compact: compact)
                        .frame(width: width, height: laneHeight - 2)
                        .offset(x: column * CGFloat(bar.first) + 1.5, y: numberHeight + CGFloat(bar.lane) * laneHeight)
                    if compact {
                        chip.allowsHitTesting(false).accessibilityHidden(true)
                    } else {
                        Button { select(entry) } label: { chip }.buttonStyle(.plain)
                    }
                }
            }
            ForEach(Array(days.enumerated()), id: \.offset) { position, day in
                let hidden = position < shown.hidden.count ? shown.hidden[position] : 0
                if hidden > 0 {
                    Text("+\(hidden)")
                        .font(.system(size: compact ? 10 : 11, weight: .semibold).monospacedDigit())
                        .foregroundStyle(Theme.textSecondary)
                        .padding(.leading, 4)
                        .frame(width: max(0, column - 3), height: laneHeight - 2, alignment: .leading)
                        .offset(x: column * CGFloat(position) + 1.5, y: numberHeight + CGFloat(capacity - 1) * laneHeight)
                        .allowsHitTesting(!compact)
                        .onTapGesture { pickDay(day) }
                        .accessibilityLabel("\(hidden) weitere Termine")
                        .accessibilityIdentifier("calendarMoreButton")
                }
            }
        }
        .clipped()
    }

    private func dayCell(_ day: Date, count: Int) -> some View {
        let inMonth = calendar.isDate(day, equalTo: month, toGranularity: .month)
        let today = calendar.isDate(day, inSameDayAs: CalendarClock.now)
        let chosen = selectedDay.map { calendar.isDate($0, inSameDayAs: day) } ?? false
        let holiday = snapshot?.holiday(on: day, calendar: calendar) != nil
        return Text(day.formatted(.dateTime.day()))
            .font(.system(size: compact ? 13 : 14, weight: today || chosen ? .bold : .medium).monospacedDigit())
            .foregroundStyle(today ? Theme.onAccent : holiday ? Theme.danger : inMonth ? Theme.textPrimary : Theme.textTertiary)
            .frame(width: 24, height: 24)
            .background { if today { Circle().fill(Theme.accentFill) } }
            .padding(.top, 2)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            .background { if chosen { Rectangle().fill(Theme.accentSoft) } else if !inMonth { Rectangle().fill(Theme.fill.opacity(0.5)) } }
            .overlay { if chosen { Rectangle().strokeBorder(Theme.accent, lineWidth: 1.5) } }
            .contentShape(Rectangle())
            .onTapGesture { pickDay(day) }
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(accessibilityText(day, count: count))
            .accessibilityHint(compact && chosen ? "Zweimal tippen öffnet den Tag" : "")
            .accessibilityAddTraits(chosen ? [.isButton, .isSelected] : .isButton)
            .accessibilityIdentifier("calendarMonthDay")
    }

    private func accessibilityText(_ day: Date, count: Int) -> String {
        let title = CalendarDayTitle.text(day, calendar: calendar)
        return count == 0 ? "\(title), keine Termine" : count == 1 ? "\(title), 1 Termin" : "\(title), \(count) Termine"
    }
}

/// Einzeilige Terminzeile bzw. Balken (Monat, ganztägige Leiste): volle Kalenderfarbe, Titel aus ganzen Wörtern
/// (`CalendarTextFit.title`), sonst der Kurztitel; immer mit Text, nie nur Farbe. Offene Einladungen als Umriss.
struct CalendarChip: View {
    let entry: CalendarEntry
    /// Verfügbare Breite (für die Wortwahl).
    let width: CGFloat
    /// Schmal (Telefon): kleinere Schrift, ohne Symbol.
    var compact = false

    var body: some View {
        let invited = entry.occurrence?.myResponse == "needsAction"
        let size: CGFloat = compact ? 10 : 11
        let icon = entry.isOverlay && !compact && width > 60
        let available = Double(width) - (compact ? 6 : 8) - (icon ? 12 : 0)
        let measure = CalendarTextMeasure.measure(size: size, weight: .semibold)
        let fit = CalendarTextFit.title(CalendarSelection.title(entry), short: CalendarSelection.shortTitle(entry), available: available,
                                        maxLines: 1, measure: measure)
        HStack(spacing: 3) {
            if icon {
                Image(systemName: entry.isAssignment ? "hammer.fill" : "sun.max")
                    .font(.system(size: 8, weight: .bold))
            }
            if case let .lines(lines, scale) = fit {
                CalendarFittedLines(lines: Array(lines.prefix(1)), size: size * CGFloat(scale))
            }
        }
        .foregroundStyle(invited ? entry.tint : entry.textOnTint)
        .padding(.horizontal, compact ? 3 : 4)
        .frame(minWidth: 0, maxWidth: .infinity, minHeight: 0, maxHeight: .infinity, alignment: .leading)
        .background {
            RoundedRectangle(cornerRadius: 4, style: .continuous).fill(invited ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.88 : 1))
        }
        .overlay { if invited { RoundedRectangle(cornerRadius: 4, style: .continuous).strokeBorder(entry.tint, lineWidth: 1) } }
        .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(entry.isAssignment ? "Einsatz, \(CalendarSelection.title(entry))" : CalendarSelection.title(entry))
        .accessibilityAddTraits(.isButton)
    }
}

/// Sammelkachel im Zeitraster: steht für gleichzeitige Termine, die nicht mehr in Mindestbreite nebeneinander passen.
/// Trägt immer Text („+3 Termine“ bzw. „+3“); Antippen öffnet die Liste des Tages.
struct CalendarMoreTile: View {
    let count: Int
    let width: CGFloat
    let height: CGFloat
    var compact = false

    var body: some View {
        // Schmal (Woche am Telefon): „+“ über der Zahl, mittig.
        let narrow = width < 30
        let size: CGFloat = narrow ? 9 : max(9, min(compact ? 11 : 12, (height - 2) / 1.24))
        let line = ceil(size * 1.24)
        let horizontal: CGFloat = narrow ? 0.5 : 4
        let measure = CalendarTextMeasure.measure(size: size, weight: .semibold)
        let lines = CalendarColumns.moreLines(count, available: Double(width - 2 * horizontal) - 1,
                                              maxLines: max(1, Int((height - 2) / line)), measure: measure)
        VStack(alignment: narrow ? .center : .leading, spacing: 0) {
            ForEach(Array(lines.enumerated()), id: \.offset) { _, text in
                Text(text)
                    .font(.system(size: size, weight: .semibold).monospacedDigit())
                    .lineLimit(1)
                    .minimumScaleFactor(0.7)
            }
        }
            .foregroundStyle(Theme.textPrimary)
            .padding(.horizontal, horizontal)
            .padding(.vertical, min(3, max(0, (height - line) / 2)))
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: narrow ? .top : .topLeading)
            .background(RoundedRectangle(cornerRadius: compact ? 4 : 6, style: .continuous).fill(Theme.fillStrong))
            .overlay(RoundedRectangle(cornerRadius: compact ? 4 : 6, style: .continuous).strokeBorder(Theme.separator, lineWidth: 1))
            .contentShape(Rectangle())
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(count == 1 ? "1 weiterer Termin" : "\(count) weitere Termine")
            .accessibilityHint("Öffnet die Liste des Tages")
            .accessibilityAddTraits(.isButton)
            .accessibilityIdentifier("calendarMoreTile")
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

/// Zeitraster: oben Wochentag und Tageszahl, darunter die ganztägige Leiste (ganztägige und mehrtägige Einträge sowie
/// Einsätze als durchgehende Balken, ab drei Zeilen auf- und zuklappbar, bleibt beim senkrechten Scrollen stehen), darunter
/// die Stunden. Die Zeitspalte bleibt beim Blättern stehen, die Tage folgen dem Finger und rasten auf den nächsten Zeitraum
/// ein; die Nachbarzeiträume sind schon gezeichnet (nur diese drei, nichts darüber hinaus).
///
/// Gleichzeitige Termine stehen in Spalten mit Mindestbreite (`CalendarColumns`): reicht der Platz nicht, liegen sie
/// gestaffelt übereinander statt als dünne Streifen. Text nur aus ganzen Wörtern (`CalendarTextFit`), sonst nur die Farbe.
///
/// Antippen einer freien Zeit legt einen Entwurf an (eine Stunde ab der Viertelstunde); langes Drücken und Ziehen zeichnet
/// den Entwurf mit der gewünschten Länge. Der Entwurf lässt sich verschieben (auch auf andere Tage) und am Griff in der
/// Länge ziehen, beides in 15-Minuten-Schritten. Langes Drücken auf einen Termin hebt ihn an (Haptik je Schritt): Ziehen
/// verschiebt ihn, der Griff ändert die Dauer. Zwei Finger ändern die Stundenhöhe (bleibt gespeichert).
/// Alle Rechenwerte kommen begrenzt aus `CalendarGridMath` (keine Division durch null, kein NaN in Lage oder Größe).
struct CalendarTimeGrid: View {
    let days: [Date]
    /// Tage je Zeitraum (1, 3 oder 7): Nachbarzeiträume liegen so weit davor bzw. danach.
    let step: Int
    let index: CalendarDayIndex
    let snapshot: CalendarAgenda.Snapshot?
    let calendar: Calendar
    @Binding var hourHeight: Double
    @Binding var pagerOffset: CGFloat
    /// Ganztägige Leiste aufgeklappt (bleibt gespeichert).
    @Binding var allDayExpanded: Bool
    /// Entwurf eines neuen Termins (Beginn, Ende).
    var placeholder: (start: Date, end: Date)?
    let canMove: (CalendarEntry) -> Bool
    let select: (CalendarEntry) -> Void
    let create: (Date, Date?) -> Void
    let openDay: (Date) -> Void
    /// „+n“ in der ganztägigen Leiste: alle Termine des Tages zeigen.
    let showMore: (Date) -> Void
    /// Nach dem Wischen: einen Zeitraum vor (1) oder zurück (-1).
    let page: (Int) -> Void
    /// Termin verschoben oder in der Dauer geändert (neuer Beginn, neues Ende).
    let move: (CalendarEntry, Date, Date) -> Void
    /// Entwurf verschoben bzw. in der Länge geändert (neuer Beginn, neues Ende).
    let movePlaceholder: (Date, Date) -> Void

    /// Angehobener Termin beim Ziehen.
    private struct Lift: Equatable {
        let id: String
        var delta: CGSize
    }

    /// Langes Drücken in freie Zeit: Beginn und aktuelle Fingerlage (Punkte im Tag).
    private struct Sketch: Equatable {
        let day: Date
        let startY: CGFloat
        var currentY: CGFloat
    }

    /// Angehobener Termin bzw. gezeichneter Entwurf. Die UIKit-Gesten melden immer ein Ende oder einen Abbruch
    /// (`CalendarTouchSurface`), danach ist der Zustand wieder leer: nichts bleibt angehoben hängen.
    @State private var lift: Lift?
    @State private var sketch: Sketch?
    /// Zuletzt angetippter Termin liegt oben (auch wenn er teils von einem späteren verdeckt war).
    @State private var front: String?
    /// Termin mit Griff für die Dauer (nach dem Anheben).
    @State private var active: String?
    @State private var resizeDelta: CGFloat = 0
    @State private var draftDelta: CGSize = .zero
    @State private var draftResize: CGFloat = 0
    /// Stundenhöhe während der Zwei-Finger-Geste (gespeichert wird erst am Ende).
    @State private var liveHour: Double?
    @State private var zoomBase: Double?

    @Environment(\.shotScene) private var shotScene

    private var hour: CGFloat { CGFloat(liveHour ?? CalendarGridMath.clampedHourHeight(hourHeight)) }
    private var lifted: String? { lift?.id }
    private var isPhone: Bool { UIDevice.current.userInterfaceIdiom == .phone }

    /// Maße je nach Breite: auf dem iPhone hochkant ist die Woche kompakt.
    private struct Metrics {
        let gutter: CGFloat
        let compact: Bool
        let laneHeight: CGFloat
        let dayHeader: CGFloat
    }

    private func layoutMetrics(width: CGFloat) -> Metrics {
        let narrowScreen = width < 500
        let compactGuess = days.count > 3 && narrowScreen
        let gutter: CGFloat = compactGuess ? 30 : (narrowScreen ? 42 : 52)
        let column = CalendarGridMath.columnWidth(total: Double(width - gutter), count: days.count)
        let compact = days.count > 1 && CalendarGridMath.isCompact(columnWidth: column)
        return Metrics(gutter: gutter, compact: compact, laneHeight: compact ? 19 : 22, dayHeader: compact ? 50 : 62)
    }

    /// Schritt beim Ziehen (für die Haptik je Viertelstunde bzw. Tag).
    private var dragStep: Int {
        if let lift { return CalendarGridMath.snapped(points: Double(lift.delta.height), hourHeight: Double(hour)) * 10 + Int(lift.delta.width / 40) }
        if let sketch { return CalendarGridMath.snapped(points: Double(sketch.currentY - sketch.startY), hourHeight: Double(hour)) }
        return CalendarGridMath.snapped(points: Double(draftDelta.height + draftResize), hourHeight: Double(hour)) * 10 + Int(draftDelta.width / 40)
    }

    var body: some View {
        GeometryReader { geometry in
            let metrics = layoutMetrics(width: geometry.size.width)
            let width = max(1, geometry.size.width - metrics.gutter)
            let lanes = (-1 ... 1).map { bannerLanes(daysFor($0)) }.max() ?? 0
            let rows = CalendarGridMath.bannerRows(lanes: lanes, expanded: allDayExpanded, collapsed: metrics.compact ? 2 : 3)
            let header = metrics.dayHeader + holidayExtra(metrics) + (rows.rows > 0 ? CGFloat(rows.rows) * metrics.laneHeight + Space.xs : 0)
            VStack(spacing: 0) {
                HStack(alignment: .bottom, spacing: 0) {
                    allDayToggle(rows.toggle, metrics: metrics)
                        .frame(width: metrics.gutter, height: max(0, header - metrics.dayHeader - holidayExtra(metrics)), alignment: .center)
                    CalendarPager(offset: pagerOffset, width: width) { offset in
                        VStack(spacing: 0) {
                            dayHeader(daysFor(offset), metrics: metrics)
                            banners(daysFor(offset), metrics: metrics, capacity: rows.rows)
                        }
                        .frame(maxHeight: .infinity, alignment: .top)
                    }
                }
                .frame(height: header)
                // Kopf: Blättern mit SwiftUI (keine ScrollView darin); im Raster blättert `CalendarTouchSurface`.
                .modifier(CalendarSwipePaging(offset: $pagerOffset, width: width, enabled: lift == nil && active == nil && sketch == nil, onPage: page))
                Divider()
                ScrollViewReader { proxy in
                    ScrollView {
                        HStack(alignment: .top, spacing: 0) {
                            hourLabels(metrics)
                            CalendarPager(offset: pagerOffset, width: width) { offset in
                                AnyView(gridPage(daysFor(offset), interactive: offset == 0, metrics: metrics, pageWidth: width))
                            }
                        }
                        .frame(height: hour * 24)
                        .background { CalendarScrollPinch { zoom($0) } }
                        // Mit Entwurf Platz unter 24 Uhr: auch ein später Entwurf lässt sich über das kurze Anlegen holen.
                        .padding(.bottom, placeholder == nil ? 0 : 320)
                    }
                    .scrollDisabled(lift != nil || sketch != nil)
                    .accessibilityIdentifier("calendarTimeGrid")
                    // Heute sichtbar: eine Stunde vor jetzt, sonst ab 7 Uhr. Erst nach dem ersten Layout, sonst bleibt es bei 0 Uhr.
                    .onAppear { scrollToStart(proxy, visible: geometry.size.height - header) }
                    .task {
                        try? await Task.sleep(for: .milliseconds(50))
                        scrollToStart(proxy, visible: geometry.size.height - header)
                    }
                    // Neuer Entwurf: in den oberen Bereich holen, damit er über dem kurzen Anlegen sichtbar bleibt.
                    .onChange(of: placeholder?.start) { old, new in
                        guard old == nil, let new else { return }
                        let hourOfDay = calendar.component(.hour, from: new)
                        withAnimation(.snappy) { proxy.scrollTo(max(0, hourOfDay - 1), anchor: .top) }
                    }
                }
            }
        }
        .background(Theme.surface)
        // Große Schrift: Raster bleibt lesbar (nur ganze Wörter); voller Text im Detail und für VoiceOver.
        .dynamicTypeSize(...DynamicTypeSize.xxLarge)
        .sensoryFeedback(.impact(weight: .medium), trigger: lifted) { _, new in new != nil }
        // Nach dem Blättern gilt die Reihenfolge der Kacheln wieder wie angeordnet.
        .onChange(of: days.first) { front = nil }
        .sensoryFeedback(.impact(weight: .medium), trigger: sketch?.day) { _, new in new != nil }
        .sensoryFeedback(.selection, trigger: dragStep)
    }

    private func daysFor(_ offset: Int) -> [Date] {
        guard offset != 0 else { return days }
        return days.compactMap { calendar.date(byAdding: .day, value: offset * step, to: $0) }
    }

    private func holidayExtra(_ metrics: Metrics) -> CGFloat {
        let holiday = (-1 ... 1).contains { offset in daysFor(offset).contains { snapshot?.holiday(on: $0, calendar: calendar) != nil } }
        return holiday ? 13 : 0
    }

    /// Erste sichtbare Stunde oben, mit etwas Luft darüber: die Beschriftung steht halb über der Linie und wäre sonst
    /// angeschnitten.
    private func scrollToStart(_ proxy: ScrollViewProxy, visible: CGFloat) {
        let free = max(1, visible - hour)
        proxy.scrollTo(startHour(visible), anchor: UnitPoint(x: 0, y: min(1, 12 / free)))
    }

    private func startHour(_ height: CGFloat) -> Int {
        let visible = Int(max(1, min(24, Double(height) / Double(max(1, hour)))))
        // Screenshot „gescrollt“: der späte Tag bis Mitternacht (zeigt, dass die Tagesansicht ganz durchscrollt).
        if shotScene == "kalender-tag-gescrollt" { return max(0, 24 - visible) }
        return CalendarGridMath.startHour(days: days, now: CalendarClock.now, calendar: calendar, visibleHours: visible)
    }

    /// Zwei Finger: Stundenhöhe live ändern, gespeichert wird am Ende (`scale` nil).
    private func zoom(_ scale: CGFloat?) {
        guard let scale else {
            if let liveHour { hourHeight = liveHour }
            liveHour = nil
            zoomBase = nil
            return
        }
        let base = zoomBase ?? CalendarGridMath.clampedHourHeight(hourHeight)
        if zoomBase == nil { zoomBase = base }
        liveHour = CalendarGridMath.zoomed(base: base, magnification: Double(scale))
    }

    /// Auf- und Zuklappen der ganztägigen Leiste (links in der Zeitspalte).
    @ViewBuilder
    private func allDayToggle(_ visible: Bool, metrics: Metrics) -> some View {
        if visible {
            Button {
                withAnimation(.snappy) { allDayExpanded.toggle() }
            } label: {
                Image(systemName: allDayExpanded ? "chevron.up" : "chevron.down")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(Theme.textSecondary)
                    .frame(width: max(28, metrics.gutter), height: 28)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel(allDayExpanded ? "Ganztägige Termine zuklappen" : "Ganztägige Termine aufklappen")
            .accessibilityIdentifier("calendarAllDayToggle")
        } else {
            Color.clear
        }
    }

    /// Wochentag und Tageszahl; heute als gefüllter Kreis. Kompakt „Mo“ über „14“.
    private func dayHeader(_ days: [Date], metrics: Metrics) -> some View {
        HStack(spacing: 0) {
            ForEach(days, id: \.self) { day in
                let today = calendar.isDate(day, inSameDayAs: CalendarClock.now)
                let weekend = calendar.isDateInWeekend(day)
                Button { openDay(day) } label: {
                    VStack(spacing: metrics.compact ? 1 : 2) {
                        Text(day.formatted(.dateTime.weekday(.abbreviated)).replacingOccurrences(of: ".", with: ""))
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

    private func headerEntries(_ days: [Date]) -> [CalendarEntry] {
        index.entries(touching: days).filter { $0.inHeader(calendar: calendar) }
    }

    private func bannerLanes(_ days: [Date]) -> Int {
        let header = headerEntries(days)
        guard !header.isEmpty else { return 0 }
        return CalendarDayLayout.laneCount(CalendarDayLayout.bars(header, days: days, calendar: calendar), limit: 40)
    }

    /// Ganztägige, mehrtägige und Einträge der Ebenen: durchgehende Balken in `capacity` Zeilen, sonst „+n“ je Tag.
    @ViewBuilder
    private func banners(_ days: [Date], metrics: Metrics, capacity: Int) -> some View {
        let header = headerEntries(days)
        if !header.isEmpty, !days.isEmpty, capacity > 0 {
            let bars = CalendarDayLayout.bars(header, days: days, calendar: calendar)
            let byId = Dictionary(header.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
            let shown = CalendarDayLayout.visibleBars(bars, dayCount: days.count, capacity: capacity)
            let laneHeight = metrics.laneHeight
            GeometryReader { geometry in
                let width = CGFloat(CalendarGridMath.columnWidth(total: Double(geometry.size.width), count: days.count))
                ZStack(alignment: .topLeading) {
                    ForEach(shown.visible, id: \.id) { bar in
                        if let entry = byId[bar.id] {
                            let chipWidth = max(0, width * CGFloat(bar.last - bar.first + 1) - 3)
                            Button { select(entry) } label: { CalendarChip(entry: entry, width: chipWidth, compact: metrics.compact) }
                                .buttonStyle(.plain)
                                .frame(width: chipWidth, height: max(0, laneHeight - 3))
                                .offset(x: width * CGFloat(bar.first) + 1.5, y: CGFloat(bar.lane) * laneHeight)
                        }
                    }
                    ForEach(Array(days.enumerated()), id: \.offset) { position, day in
                        let hidden = position < shown.hidden.count ? shown.hidden[position] : 0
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
                            .offset(x: width * CGFloat(position) + 1.5, y: CGFloat(capacity - 1) * laneHeight)
                        }
                    }
                }
            }
            .frame(height: CGFloat(min(capacity, CalendarDayLayout.laneCount(bars, limit: capacity))) * laneHeight)
            .padding(.bottom, Space.xs)
            .dynamicTypeSize(...DynamicTypeSize.large)
        }
    }

    /// Zeitspalte: bleibt beim Blättern stehen. Schmal nur die Stunde („07“).
    private func hourLabels(_ metrics: Metrics) -> some View {
        VStack(spacing: 0) {
            ForEach(0 ..< 24, id: \.self) { hour in
                Text(hour == 0 ? "" : CalendarGridMath.hourLabel(hour, compact: metrics.gutter < 36))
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

    private func gridPage(_ days: [Date], interactive: Bool, metrics: Metrics, pageWidth: CGFloat) -> some View {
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
                        ForEach(Array(days.enumerated()), id: \.offset) { position, day in
                            AnyView(dayColumn(day, position: position, days: days, column: column, interactive: interactive, compact: metrics.compact,
                                              pageWidth: pageWidth))
                                .frame(width: column)
                                .overlay(alignment: .leading) { Rectangle().fill(Theme.separator).frame(width: 0.5) }
                                .zIndex(holdsActive(day) ? 10 : 0)
                        }
                    }
                    nowLine(days, column: column, total: geometry.size.width)
                }
            }
        }
    }

    private func holdsActive(_ day: Date) -> Bool {
        if let placeholder, calendar.isDate(placeholder.start, inSameDayAs: day) { return true }
        guard let id = lifted ?? active else { return false }
        return index.entries(on: day).contains { $0.id == id }
    }

    /// Jetzt-Linie: dünn über alle Tage, kräftig mit Punkt am heutigen Tag.
    @ViewBuilder
    private func nowLine(_ days: [Date], column: CGFloat, total: CGFloat) -> some View {
        if let today = days.firstIndex(where: { calendar.isDate($0, inSameDayAs: CalendarClock.now) }) {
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

    /// Beginn in freier Zeit an der Stelle `y` (auf die Viertelstunde abgerundet).
    private func start(on day: Date, y: CGFloat) -> Date? {
        let minute = CalendarGridMath.tapStart(minute: CalendarGridMath.minutes(points: Double(y), hourHeight: Double(hour)))
        return calendar.date(byAdding: .minute, value: minute, to: calendar.startOfDay(for: day))
    }

    private func tapFree(_ day: Date, y: CGFloat) {
        // Erst den angehobenen Termin loslassen.
        if active != nil {
            withAnimation(.snappy) { active = nil }
            return
        }
        if let begin = start(on: day, y: y) { create(begin, nil) }
    }

    /// Langes Drücken und Ziehen in freier Zeit: Entwurf von der Druckstelle bis zum Finger (mindestens 15 Minuten).
    private func sketchRange(_ sketch: Sketch) -> (start: Date, end: Date)? {
        let top = min(sketch.startY, sketch.currentY)
        let bottom = max(sketch.startY, sketch.currentY)
        guard let begin = start(on: sketch.day, y: top) else { return nil }
        let minutes = max(CalendarGridMath.snapMinutes,
                          CalendarGridMath.snapped(points: Double(bottom - top), hourHeight: Double(hour)))
        let length = Double(bottom - top) < 8 ? 60 : minutes
        guard let end = calendar.date(byAdding: .minute, value: length, to: begin) else { return nil }
        return (begin, end)
    }

    private func dayColumn(_ day: Date, position: Int, days: [Date], column: CGFloat, interactive: Bool, compact: Bool,
                           pageWidth: CGFloat) -> some View {
        let dayEntries = index.entries(on: day)
        let usable = max(0, Double(column) - 3)
        // Gleichzeitige Termine überlappend (`CalendarOverlap`): spätere eingerückt darüber, jede Kachel mit Titel.
        let tiles = CalendarOverlap.layout(dayEntries, day: day, width: usable, minimumWidth: CalendarColumns.minimumWidth(columnWidth: usable),
                                           titleMinutes: CalendarOverlap.titleMinutes(hourHeight: Double(hour)), calendar: calendar)
        let byId = Dictionary(dayEntries.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        let swipe: (CalendarSwipe) -> Void = { value in if interactive { self.swipe(value, width: pageWidth) } }
        return ZStack(alignment: .topLeading) {
            // Freie Zeit: Antippen legt einen Entwurf an, langes Drücken und Ziehen zeichnet ihn; senkrecht scrollt es.
            CalendarTouchSurface(tap: { location in if interactive { tapFree(day, y: location.y) } },
                                 press: interactive ? { sketchPress(day, $0) } : nil, swipe: swipe)
            ForEach(tiles, id: \.id) { tile in
                let minutes = max(0, tile.endMinute - tile.startMinute)
                let height = CGFloat(CalendarGridMath.length(CalendarGridMath.points(minutes: Double(minutes), hourHeight: Double(hour)) - 1,
                                                             minimum: CalendarColumns.textMinimumHeight))
                let width = CGFloat(CalendarGridMath.length(tile.width - 1, minimum: 4))
                let top = CGFloat(CalendarGridMath.points(minutes: Double(tile.startMinute), hourHeight: Double(hour)))
                if tile.isMore {
                    CalendarMoreTile(count: tile.hidden.count, width: width, height: height, compact: compact)
                        .frame(width: width, height: height, alignment: .top)
                        .overlay { CalendarTouchSurface(tap: { _ in if interactive { showMore(day) } }, swipe: swipe) }
                        .accessibilityAction { if interactive { showMore(day) } }
                        .stackedTile(tile.isStacked, compact: compact)
                        .offset(x: CGFloat(CalendarGridMath.length(tile.leading)) + 1, y: top)
                        .zIndex(Double(tile.z))
                } else if let entry = byId[tile.id] {
                    AnyView(eventBlock(entry, day: day, position: position, days: days, column: column, height: height, width: width,
                                       interactive: interactive, compact: compact, stacked: tile.isStacked, swipe: swipe))
                        .frame(width: width, height: height, alignment: .top)
                        .offset(x: CGFloat(CalendarGridMath.length(tile.leading)) + 1, y: top)
                        .zIndex(tile.id == lifted || tile.id == active ? 200 : tile.id == front ? 150 : Double(tile.z))
                }
            }
            if let sketch, calendar.isDate(sketch.day, inSameDayAs: day), let range = sketchRange(sketch) {
                draftShape(range, width: column, compact: compact, live: true)
                    .allowsHitTesting(false)
            }
            if let placeholder, calendar.isDate(placeholder.start, inSameDayAs: day) {
                placeholderBlock(placeholder, position: position, days: days, column: column, compact: compact)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    /// Langes Drücken und Ziehen in freier Zeit: Entwurf von der Druckstelle bis zum Finger.
    private func sketchPress(_ day: Date, _ value: CalendarPress) {
        switch value {
        case let .began(point):
            if active != nil { active = nil }
            sketch = Sketch(day: day, startY: point.y, currentY: point.y)
        case let .changed(point, _):
            sketch?.currentY = point.y
        case let .ended(point, _):
            guard let current = sketch else { return }
            sketch = nil
            if let range = sketchRange(Sketch(day: day, startY: current.startY, currentY: point.y)) { create(range.start, range.end) }
        case .cancelled:
            sketch = nil
        }
    }

    /// Langes Drücken auf einen Termin: anheben, ziehen (Minuten senkrecht, Tage waagrecht), loslassen verschiebt ihn.
    private func liftPress(_ entry: CalendarEntry, position: Int, days: [Date], column: CGFloat, _ value: CalendarPress) {
        switch value {
        case .began:
            lift = Lift(id: entry.id, delta: .zero)
        case let .changed(_, delta):
            lift = Lift(id: entry.id, delta: delta)
        case let .ended(_, translation):
            lift = nil
            let minuteChange = CalendarGridMath.snapped(points: Double(translation.height), hourHeight: Double(hour))
            let dayChange = CalendarGridMath.dayShift(translation: Double(translation.width), column: Double(column), index: position, count: days.count)
            withAnimation(.snappy) { active = entry.id }
            guard let moved = CalendarGridMath.shifted(start: entry.start, end: entry.end, days: dayChange, minutes: minuteChange,
                                                        calendar: calendar) else { return }
            move(entry, moved.start, moved.end)
        case .cancelled:
            lift = nil
        }
    }

    /// Waagrechtes Wischen im Raster: folgt dem Finger und rastet auf den Nachbarzeitraum ein (nicht beim Ziehen eines Termins).
    private func swipe(_ value: CalendarSwipe, width: CGFloat) {
        let busy = lift != nil || active != nil || sketch != nil
        switch value {
        case let .changed(translation):
            guard !busy else { return }
            pagerOffset = translation
        case let .ended(translation, predicted):
            let direction = busy || width <= 0 ? 0 : CalendarGridMath.pageDirection(translation: Double(translation), predicted: Double(predicted),
                                                                                    width: Double(width))
            CalendarSwipePaging.settle(offset: $pagerOffset, width: width, direction: direction, onPage: page)
        case .cancelled:
            CalendarSwipePaging.settle(offset: $pagerOffset, width: width, direction: 0, onPage: page)
        }
    }

    /// Termin mit Antippen (Detail) und, wenn änderbar, Anheben, Ziehen und Griff für die Dauer.
    @ViewBuilder
    private func eventBlock(_ entry: CalendarEntry, day: Date, position: Int, days: [Date], column: CGFloat, height: CGFloat,
                            width: CGFloat, interactive: Bool, compact: Bool, stacked: Bool, swipe: @escaping (CalendarSwipe) -> Void) -> some View {
        let isLifted = lift?.id == entry.id
        let isActive = active == entry.id
        let movable = interactive && canMove(entry)
        let delta = isLifted ? (lift?.delta ?? .zero) : .zero
        // Verschiebung in Rasterschritten: Minuten senkrecht, Tage waagrecht (nur innerhalb des Zeitraums).
        let minuteShift = isLifted ? CalendarGridMath.snapped(points: Double(delta.height), hourHeight: Double(hour)) : 0
        let dayShift = isLifted ? CalendarGridMath.dayShift(translation: Double(delta.width), column: Double(column), index: position, count: days.count) : 0
        let extra = isActive ? CGFloat(CalendarGridMath.points(minutes: Double(CalendarGridMath.snapped(points: Double(resizeDelta), hourHeight: Double(hour))),
                                                                hourHeight: Double(hour))) : 0
        let shown = max(CGFloat(CalendarColumns.textMinimumHeight), height + extra)
        let shiftY = CGFloat(CalendarGridMath.points(minutes: Double(minuteShift), hourHeight: Double(hour)))
        let block = CalendarEventBlock(entry: entry, day: day, height: shown, width: width, compact: compact,
                                       showsTime: CalendarGridMath.showsTime(dayCount: days.count, phone: isPhone), calendar: calendar)
            .frame(height: shown, alignment: .top)
            .stackedTile(stacked, compact: compact)
            // Antippen öffnet (und holt den Termin nach vorn), langes Drücken hebt ihn an; senkrecht scrollt es weiter.
            .overlay {
                CalendarTouchSurface(tap: { _ in tapEntry(entry) },
                                     press: movable ? { liftPress(entry, position: position, days: days, column: column, $0) } : nil,
                                     swipe: swipe)
            }
            .overlay(alignment: .bottom) {
                if isActive, movable { resizeHandle(entry) }
            }
            .scaleEffect(isLifted ? 1.04 : 1, anchor: .top)
            .shadow(color: .black.opacity(isLifted || isActive ? 0.3 : 0), radius: 8, y: 4)
            .offset(x: CGFloat(dayShift) * column, y: shiftY)
            .overlay(alignment: .topLeading) {
                if isLifted, let start = calendar.date(byAdding: .minute, value: minuteShift, to: entry.start) {
                    Text(CalendarPhone.clock(start, calendar: calendar))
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
            .accessibilityAction { tapEntry(entry) }
            .accessibilityIdentifier("calendarEventBlock")
        if movable {
            block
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

    /// Termin angetippt: nach vorn holen und öffnen (ein angehobener anderer Termin wird losgelassen).
    private func tapEntry(_ entry: CalendarEntry) {
        if active != nil, active != entry.id { withAnimation(.snappy) { active = nil } }
        front = entry.id
        select(entry)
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

    /// Aussehen des Entwurfs: Akzentfarbe, „Neuer Termin“ und die Zeit.
    private func draftShape(_ range: (start: Date, end: Date), width: CGFloat, compact: Bool, live: Bool) -> some View {
        let span = CalendarGridMath.minutes(of: range.start, range.end, day: range.start, calendar: calendar)
        let length = max(15, span.end - span.start)
        let height = CGFloat(CalendarGridMath.length(CalendarGridMath.points(minutes: Double(length), hourHeight: Double(hour)) - 1, minimum: CalendarColumns.textMinimumHeight))
        let time = "\(CalendarPhone.clock(range.start, calendar: calendar)) bis \(CalendarPhone.clock(range.end, calendar: calendar))"
        return VStack(alignment: .leading, spacing: 0) {
            Text("Neuer Termin").font(.system(size: compact ? 10 : 12, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.7)
            if height > 26 {
                ViewThatFits(in: .horizontal) {
                    Text(time)
                    Text(CalendarPhone.clock(range.start, calendar: calendar))
                }
                .font(.system(size: compact ? 9 : 11).monospacedDigit())
                .lineLimit(1)
            }
        }
        .foregroundStyle(Theme.onAccent)
        .padding(.horizontal, compact ? 3 : 5)
        .padding(.vertical, height < 20 ? 1 : 2)
        .frame(width: max(0, width - 3), height: height, alignment: .topLeading)
        .background(RoundedRectangle(cornerRadius: 6, style: .continuous).fill(Theme.accentFill.opacity(live ? 0.85 : 1)))
        .overlay { RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(Theme.surface, lineWidth: 1) }
        .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
        .shadow(color: .black.opacity(0.25), radius: 6, y: 3)
        .offset(x: 1.5, y: CGFloat(CalendarGridMath.points(minutes: Double(span.start), hourHeight: Double(hour))))
    }

    /// Entwurf eines neuen Termins: sofort sichtbar; Ziehen verschiebt ihn (auch auf andere Tage des Zeitraums), der Griff
    /// unten ändert die Länge, beides in 15-Minuten-Schritten, solange das Blatt offen ist.
    private func placeholderBlock(_ placeholder: (start: Date, end: Date), position: Int, days: [Date], column: CGFloat, compact: Bool) -> some View {
        let minuteShift = CalendarGridMath.snapped(points: Double(draftDelta.height), hourHeight: Double(hour))
        let dayShift = CalendarGridMath.dayShift(translation: Double(draftDelta.width), column: Double(column), index: position, count: days.count)
        let resize = CalendarGridMath.snapped(points: Double(draftResize), hourHeight: Double(hour))
        let moved = CalendarGridMath.shifted(start: placeholder.start, end: placeholder.end, days: dayShift, minutes: minuteShift, calendar: calendar)
            ?? (placeholder.start, placeholder.end)
        let end = CalendarGridMath.resizedEnd(start: moved.start, end: moved.end, minutes: resize) ?? moved.end
        // Gezeichnet in der Spalte des ursprünglichen Tages, waagrecht um die Tage verschoben.
        let shownStart = calendar.date(byAdding: .day, value: -dayShift, to: moved.start) ?? moved.start
        let shownEnd = calendar.date(byAdding: .day, value: -dayShift, to: end) ?? end
        let span = CalendarGridMath.minutes(of: shownStart, shownEnd, day: shownStart, calendar: calendar)
        let bottom = CGFloat(CalendarGridMath.points(minutes: Double(span.end), hourHeight: Double(hour)))
        return ZStack(alignment: .topLeading) {
            draftShape((shownStart, shownEnd), width: column, compact: compact, live: false)
                .gesture(DragGesture(minimumDistance: 1)
                    .onChanged { draftDelta = $0.translation }
                    .onEnded { value in
                        let minutes = CalendarGridMath.snapped(points: Double(value.translation.height), hourHeight: Double(hour))
                        let dayChange = CalendarGridMath.dayShift(translation: Double(value.translation.width), column: Double(column), index: position,
                                                                  count: days.count)
                        draftDelta = .zero
                        guard let result = CalendarGridMath.shifted(start: placeholder.start, end: placeholder.end, days: dayChange, minutes: minutes,
                                                                    calendar: calendar),
                              calendar.isDate(result.start, inSameDayAs: calendar.date(byAdding: .day, value: dayChange, to: placeholder.start) ?? result.start)
                        else { return }
                        movePlaceholder(result.start, result.end)
                    })
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("calendarPlaceholder")
            Capsule()
                .fill(Theme.surface)
                .overlay { Capsule().strokeBorder(Theme.accentFill, lineWidth: 2) }
                .frame(width: 26, height: 10)
                .frame(width: 44, height: 24)
                .contentShape(Rectangle())
                .offset(x: max(0, column / 2 - 22), y: bottom - 12)
                .gesture(DragGesture(minimumDistance: 1)
                    .onChanged { draftResize = $0.translation.height }
                    .onEnded { value in
                        let change = CalendarGridMath.snapped(points: Double(value.translation.height), hourHeight: Double(hour))
                        draftResize = 0
                        if let newEnd = CalendarGridMath.resizedEnd(start: placeholder.start, end: placeholder.end, minutes: change) {
                            movePlaceholder(placeholder.start, newEnd)
                        }
                    })
                .accessibilityLabel("Länge des neuen Termins ändern")
                .accessibilityIdentifier("calendarPlaceholderHandle")
        }
        .offset(x: CGFloat(dayShift) * column)
        .zIndex(300)
        .accessibilityAction(named: "Eine Viertelstunde später") {
            if let result = CalendarGridMath.shifted(start: placeholder.start, end: placeholder.end, days: 0, minutes: 15, calendar: calendar) {
                movePlaceholder(result.start, result.end)
            }
        }
        .accessibilityAction(named: "Eine Viertelstunde länger") {
            if let newEnd = CalendarGridMath.resizedEnd(start: placeholder.start, end: placeholder.end, minutes: 15) { movePlaceholder(placeholder.start, newEnd) }
        }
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

/// Waagrechtes Wischen blättert: der Inhalt folgt dem Finger 1:1 und rastet auf den nächsten Zeitraum ein (oder zurück,
/// `CalendarGridMath.pageDirection`). Senkrechtes Scrollen bleibt davon unberührt.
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
                    let direction = CalendarGridMath.pageDirection(translation: Double(value.translation.width),
                                                                   predicted: Double(value.predictedEndTranslation.width), width: Double(width))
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

/// Termin im Zeitraster: volle Kalenderfarbe, Titel fett oben links in Kontrastschrift, ganze Wörter in Zeilen
/// (`CalendarTextFit.title`, sonst Kurztitel); jede Kachel trägt Text, nie nur Farbe. Darunter, wenn Platz ist,
/// „9:00 bis 10:30“ (nicht in der Woche am Telefon) und der Ort. Offene Einladungen und abgesagte Termine als Umriss. Der
/// vollständige Text steht im Detail und für VoiceOver.
struct CalendarEventBlock: View {
    let entry: CalendarEntry
    let day: Date
    let height: CGFloat
    let width: CGFloat
    var compact = false
    /// Woche auf dem Handy: nur der Titel, die Uhrzeit steht im Detail.
    var showsTime = true
    let calendar: Calendar
    @ScaledMetric(relativeTo: .caption) private var captionSize: CGFloat = 12

    var body: some View {
        let declined = entry.occurrence?.myResponse == "declined"
        let invited = entry.occurrence?.myResponse == "needsAction"
        let radius: CGFloat = compact ? 4 : 6
        AnyView(content(declined: declined))
            .accessibilityElement(children: .ignore)
            .accessibilityLabel([CalendarSelection.title(entry), CalendarGrid.timeText(entry, on: day, calendar: calendar), entry.subtitle]
                .compactMap { $0 }.joined(separator: ", "))
            .accessibilityAddTraits(.isButton)
            .foregroundStyle(invited || declined ? entry.tint : entry.textOnTint)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .background {
                RoundedRectangle(cornerRadius: radius, style: .continuous)
                    .fill(invited || declined ? Theme.surface : entry.tint.opacity(entry.isOverlay ? 0.85 : entry.pending ? 0.7 : 1))
            }
            .overlay {
                if invited || declined {
                    RoundedRectangle(cornerRadius: radius, style: .continuous).strokeBorder(entry.tint, lineWidth: 1.5)
                }
            }
            .overlay(alignment: .topTrailing) {
                if entry.pending, width >= 60 {
                    Image(systemName: "arrow.up.circle.fill").font(.caption2).foregroundStyle(entry.textOnTint).padding(2)
                }
            }
            .clipShape(RoundedRectangle(cornerRadius: radius, style: .continuous))
            .contentShape(Rectangle())
    }

    @ViewBuilder
    private func content(declined: Bool) -> some View {
        if width < CGFloat(CalendarColumns.textMinimumWidth) - 2 {
            narrowContent(declined: declined)
        } else {
            regularContent(declined: declined)
        }
    }

    /// Schmale Kachel (Woche am Telefon, zwei oder mehr Termine nebeneinander): Titel in Wortstücken über mehrere Zeilen,
    /// kleine Schrift (Dynamic Type bis 10 pt), mindestens zwei Buchstaben je Zeile (`CalendarTextFit.narrowTitle`).
    private func narrowContent(declined: Bool) -> some View {
        let size: CGFloat = min(10, max(9, captionSize - 3))
        let horizontal: CGFloat = 1.5
        let line = ceil(size * 1.24)
        let vertical: CGFloat = min(2, max(0, (height - line) / 2))
        let rows = CalendarGridMath.textRows(height: Double(height - 2 * vertical), lineHeight: Double(line), padding: 0)
        let fit = CalendarTextFit.narrowTitle(CalendarSelection.title(entry), short: CalendarSelection.shortTitle(entry),
                                              available: Double(width - 2 * horizontal) - 1, maxLines: rows,
                                              measure: CalendarTextMeasure.measure(size: size, weight: .semibold))
        return VStack(alignment: .leading, spacing: 0) {
            if case let .lines(lines, scale) = fit {
                CalendarFittedLines(lines: lines, size: size * CGFloat(scale), declined: declined)
            }
        }
        .padding(.horizontal, horizontal)
        .padding(.vertical, vertical)
    }

    private func regularContent(declined: Bool) -> some View {
        // Kurze Termine: Schrift so weit kleiner, dass eine Zeile in die Mindesthöhe passt (nie nur Farbe).
        let size: CGFloat = max(9, min(compact ? 11 : min(captionSize, 16), (height - 2) / 1.24))
        let horizontal: CGFloat = width < 50 ? 3 : 5
        let line = ceil(size * 1.24)
        let vertical: CGFloat = min(compact ? 2 : 3, max(0, (height - line) / 2))
        let rows = CalendarGridMath.textRows(height: Double(height - 2 * vertical), lineHeight: Double(line), padding: 0)
        let available = Double(width - 2 * horizontal) - 1
        let start = CalendarPhone.clock(entry.start, calendar: calendar)
        let measure = CalendarTextMeasure.measure(size: size, weight: .semibold)
        let title = compact ? CalendarSelection.shortTitle(entry) : CalendarSelection.title(entry)
        // Kurz (eine Zeile): Titel, im breiten Raster mit Beginn dahinter.
        let inlineTime = rows < 2 && showsTime && !compact && width >= 110
        let timeRows = showsTime && rows >= 2 && width >= 44 ? 1 : 0
        let subtitleRows = !compact && entry.subtitle?.isEmpty == false && rows >= timeRows + 3 ? 1 : 0
        let titleRows = max(1, rows - timeRows - subtitleRows)
        let titleFit = CalendarTextFit.title(title, short: CalendarSelection.shortTitle(entry),
                                             available: max(1, available - (inlineTime ? measure(" " + start) + 4 : 0)), maxLines: titleRows, measure: measure)
        let subtitleFit = subtitleRows > 0
            ? CalendarTextFit.fit(entry.subtitle ?? "", available: available, maxLines: 1,
                                  measure: CalendarTextMeasure.measure(size: size - 1, weight: .regular)) : .colorOnly
        return VStack(alignment: .leading, spacing: 0) {
            if case let .lines(lines, scale) = titleFit {
                if inlineTime {
                    HStack(alignment: .firstTextBaseline, spacing: 4) {
                        CalendarFittedLines(lines: lines, size: size * CGFloat(scale), declined: declined)
                        Text(start).font(.system(size: size - 1).monospacedDigit()).lineLimit(1).opacity(0.9)
                    }
                } else {
                    CalendarFittedLines(lines: lines, size: size * CGFloat(scale), declined: declined)
                }
                if timeRows > 0 {
                    ViewThatFits(in: .horizontal) {
                        Text(CalendarGrid.timeText(entry, on: day, calendar: calendar))
                        Text(start)
                    }
                    .font(.system(size: size - 1).monospacedDigit())
                    .lineLimit(1)
                    .opacity(0.9)
                }
                if case let .lines(subtitle, scale) = subtitleFit {
                    Text(subtitle.joined(separator: " ")).font(.system(size: (size - 1) * CGFloat(scale))).lineLimit(1).opacity(0.9)
                }
            }
        }
        .padding(.horizontal, horizontal)
        .padding(.vertical, vertical)
    }
}


extension View {
    /// Überlappende Kachel: Rand in Flächenfarbe und leichter Schatten, damit sie sich von der darunter abhebt.
    @ViewBuilder
    func stackedTile(_ stacked: Bool, compact: Bool) -> some View {
        if stacked {
            overlay {
                RoundedRectangle(cornerRadius: compact ? 4 : 6, style: .continuous).strokeBorder(Theme.surface, lineWidth: 1.5)
            }
            .shadow(color: .black.opacity(0.22), radius: 3, x: -1, y: 1)
        } else {
            self
        }
    }
}

/// Langes Drücken im Zeitraster: Beginn (Lage in der Fläche), Bewegung (Lage und Verschiebung seit dem Beginn), Ende.
enum CalendarPress {
    case began(CGPoint)
    case changed(CGPoint, CGSize)
    case ended(CGPoint, CGSize)
    case cancelled
}

/// Waagrechtes Wischen im Zeitraster: Verschiebung, am Ende mit der vorhergesagten Verschiebung (Schwung).
enum CalendarSwipe {
    case changed(CGFloat)
    case ended(CGFloat, predicted: CGFloat)
    case cancelled
}

/// Berührungen im Zeitraster über UIKit-Gesten statt SwiftUI-Gesten. Eine SwiftUI-Geste aus langem Drücken und Ziehen
/// (`LongPressGesture.sequenced(before: DragGesture)`) in einer `ScrollView` übernimmt ab iOS 18 jede Berührung, die
/// senkrechte Bewegung erreicht die ScrollView dann nicht mehr: Tag und 3 Tage ließen sich nicht scrollen, weil die ganze
/// freie Fläche und jeder Termin eine solche Geste trugen.
///
/// UIKit regelt den Vorrang wie in der Kalender-App: Bewegt sich der Finger vor 0,35 Sekunden, scheitert das lange Drücken
/// und die ScrollView scrollt; bleibt er liegen, beginnt das lange Drücken (Anlegen bzw. Verschieben) und das Scrollen
/// ruht, bis der Finger loslässt. Antippen wartet nur so lange, bis das lange Drücken gescheitert ist (beim Loslassen).
/// Waagrechtes Wischen blättert (nur bei überwiegend waagrechter Bewegung) und läuft gleichzeitig mit der ScrollView.
struct CalendarTouchSurface: UIViewRepresentable {
    var tap: ((CGPoint) -> Void)?
    var press: ((CalendarPress) -> Void)?
    var swipe: ((CalendarSwipe) -> Void)?

    func makeCoordinator() -> Coordinator { Coordinator(self) }

    func makeUIView(context: Context) -> UIView {
        let view = UIView()
        view.backgroundColor = .clear
        // Für VoiceOver und UI-Tests zählen die Termine darüber, nicht diese Fläche.
        view.isAccessibilityElement = false
        view.accessibilityElementsHidden = true
        let coordinator = context.coordinator
        let long = UILongPressGestureRecognizer(target: coordinator, action: #selector(Coordinator.pressed(_:)))
        long.minimumPressDuration = 0.35
        long.allowableMovement = 10
        long.delegate = coordinator
        let tap = UITapGestureRecognizer(target: coordinator, action: #selector(Coordinator.tapped(_:)))
        tap.require(toFail: long)
        let pan = UIPanGestureRecognizer(target: coordinator, action: #selector(Coordinator.panned(_:)))
        pan.delegate = coordinator
        coordinator.long = long
        coordinator.pan = pan
        [long, tap, pan].forEach(view.addGestureRecognizer)
        return view
    }

    func updateUIView(_ view: UIView, context: Context) {
        context.coordinator.surface = self
    }

    final class Coordinator: NSObject, UIGestureRecognizerDelegate {
        var surface: CalendarTouchSurface
        weak var long: UILongPressGestureRecognizer?
        weak var pan: UIPanGestureRecognizer?
        private var origin: CGPoint = .zero

        init(_ surface: CalendarTouchSurface) { self.surface = surface }

        @objc func tapped(_ recognizer: UITapGestureRecognizer) {
            guard recognizer.state == .ended else { return }
            surface.tap?(recognizer.location(in: recognizer.view))
        }

        @objc func pressed(_ recognizer: UILongPressGestureRecognizer) {
            let local = recognizer.location(in: recognizer.view)
            // Verschiebung im Fenster: Die Fläche eines angehobenen Termins wandert mit, ihre eigenen Koordinaten nicht.
            let global = recognizer.location(in: nil)
            let delta = CGSize(width: global.x - origin.x, height: global.y - origin.y)
            switch recognizer.state {
            case .began:
                origin = global
                surface.press?(.began(local))
            case .changed: surface.press?(.changed(local, delta))
            case .ended: surface.press?(.ended(local, delta))
            default: surface.press?(.cancelled)
            }
        }

        @objc func panned(_ recognizer: UIPanGestureRecognizer) {
            let translation = recognizer.translation(in: nil).x
            switch recognizer.state {
            case .changed: surface.swipe?(.changed(translation))
            case .ended: surface.swipe?(.ended(translation, predicted: translation + recognizer.velocity(in: nil).x * 0.2))
            case .cancelled, .failed: surface.swipe?(.cancelled)
            default: break
            }
        }

        func gestureRecognizerShouldBegin(_ recognizer: UIGestureRecognizer) -> Bool {
            if recognizer === long { return surface.press != nil }
            guard recognizer === pan, surface.swipe != nil, let pan else { return true }
            // Nur überwiegend waagrecht: senkrecht bleibt es beim Scrollen.
            let velocity = pan.velocity(in: nil)
            return abs(velocity.x) > abs(velocity.y) * 1.2
        }

        /// Blättern läuft neben dem Scrollen der ScrollView her (wie bisher mit der SwiftUI-Geste); sonst nichts gleichzeitig.
        func gestureRecognizer(_ recognizer: UIGestureRecognizer, shouldRecognizeSimultaneouslyWith other: UIGestureRecognizer) -> Bool {
            recognizer === pan && other.view is UIScrollView
        }
    }
}

/// Zwei Finger im Zeitraster: Pinch-Geste direkt an der ScrollView, damit sie überall greift, auch wenn die Finger auf
/// verschiedenen Terminen bzw. Tagen liegen (Gesten der einzelnen Flächen sähen nur ihre eigenen Finger). Liefert den
/// Faktor seit Beginn der Geste, am Ende `nil`.
struct CalendarScrollPinch: UIViewRepresentable {
    let onChange: (CGFloat?) -> Void

    func makeCoordinator() -> Coordinator { Coordinator(onChange) }

    func makeUIView(context: Context) -> PinchHost {
        let view = PinchHost()
        view.coordinator = context.coordinator
        view.isUserInteractionEnabled = false
        view.isAccessibilityElement = false
        view.accessibilityElementsHidden = true
        return view
    }

    func updateUIView(_ view: PinchHost, context: Context) {
        context.coordinator.onChange = onChange
    }

    static func dismantleUIView(_ view: PinchHost, coordinator: Coordinator) {
        coordinator.detach()
    }

    /// Unsichtbare Ansicht in der ScrollView: hängt die Pinch-Geste an die nächste umgebende ScrollView.
    final class PinchHost: UIView {
        weak var coordinator: Coordinator?

        override func didMoveToWindow() {
            super.didMoveToWindow()
            guard window != nil else { return }
            var parent = superview
            while let current = parent, !(current is UIScrollView) { parent = current.superview }
            if let scroll = parent as? UIScrollView { coordinator?.attach(to: scroll) }
        }
    }

    final class Coordinator: NSObject, UIGestureRecognizerDelegate {
        var onChange: (CGFloat?) -> Void
        private var recognizer: UIPinchGestureRecognizer?

        init(_ onChange: @escaping (CGFloat?) -> Void) { self.onChange = onChange }

        func attach(to scroll: UIScrollView) {
            guard recognizer?.view !== scroll else { return }
            detach()
            let pinch = UIPinchGestureRecognizer(target: self, action: #selector(pinched(_:)))
            pinch.delegate = self
            scroll.addGestureRecognizer(pinch)
            recognizer = pinch
        }

        func detach() {
            if let recognizer { recognizer.view?.removeGestureRecognizer(recognizer) }
            recognizer = nil
        }

        @objc func pinched(_ recognizer: UIPinchGestureRecognizer) {
            switch recognizer.state {
            case .began, .changed: onChange(recognizer.scale)
            default: onChange(nil)
            }
        }

        func gestureRecognizer(_ recognizer: UIGestureRecognizer, shouldRecognizeSimultaneouslyWith other: UIGestureRecognizer) -> Bool { true }
    }
}
