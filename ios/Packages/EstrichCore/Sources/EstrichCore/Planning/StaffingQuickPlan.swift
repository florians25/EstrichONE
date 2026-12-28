import Foundation

/// „Einsatz anlegen“ in wenigen Tipps (Bauakte, Heute, Disposition): Baustelle, Tag oder mehrere Tage, Kolonne auf Wunsch,
/// Personen, Uhrzeit und Tätigkeit. Je Tag wird der vorhandene Einsatz der Baustelle um die gewählten Personen ergänzt
/// (`PlanChange.staff`), sonst ein neuer Einsatz mit dieser Besetzung angelegt (`PlanChange.staffNew`).
/// Gesendet wird über dieselben Endpunkte wie die Tagesbesetzung; ohne Verbindung vorgemerkt.
public enum StaffingQuickPlan {
    /// Höchstens so viele Tage in einem Schritt.
    public static let maxDays = 10

    /// Tage ab `start`: `count` Tage, Samstag und Sonntag auf Wunsch übersprungen (zählen dann nicht mit).
    public static func days(from start: Date, count: Int, skipWeekends: Bool, calendar: Calendar = .current) -> [String] {
        var result: [String] = []
        var date = calendar.startOfDay(for: start)
        var guardSteps = 0
        while result.count < max(1, min(count, maxDays)), guardSteps < 40 {
            if !(skipWeekends && calendar.isDateInWeekend(date)) {
                result.append(CalendarDay.string(date, calendar: calendar))
            }
            date = calendar.date(byAdding: .day, value: 1, to: date) ?? date
            guardSteps += 1
        }
        return result
    }

    /// Vorhandener Einsatz der Baustelle am Tag (der erste in der Reihenfolge des Tages).
    public static func existingJob(of bauakteId: UUID, in staffing: StaffingDay?) -> StaffingDay.Job? {
        staffing?.jobs.filter { $0.bauakteId == bauakteId }.min { $0.order < $1.order }
    }

    /// Änderung für einen Tag; `nil`, wenn alle gewählten Personen dort schon eingeteilt sind oder niemand gewählt ist. Mit
    /// `allowsEmpty` entsteht auch ohne Personen ein Einsatz (Besetzung folgt später).
    public static func change(bauakteId: UUID, title: String, day: String, staffing: StaffingDay?, people: [StaffingDay.Person],
                              activity: String, startTime: String?, endTime: String?, crewId: UUID? = nil, allowsEmpty: Bool = false,
                              newId: UUID = UUID.v7()) -> PlanChange? {
        guard !people.isEmpty || allowsEmpty else { return nil }
        let names = peopleText(people)
        if let job = existingJob(of: bauakteId, in: staffing) {
            let added = people.filter { !job.contains($0.id) }
            guard !added.isEmpty else { return nil }
            return .staff(day: day, assignments: [PlanChange.StaffAssignment(id: job.assignmentId, userIds: job.people.map(\.id) + added.map(\.id))],
                          text: "\(peopleText(added)) bei \(title) einteilen (\(PlanChange.dayText(day)))")
        }
        var seen = Set<UUID>()
        let ids = people.map(\.id).filter { seen.insert($0).inserted }
        let trimmed = activity.trimmingCharacters(in: .whitespacesAndNewlines)
        return .staffNew(id: newId, bauakteId: bauakteId, title: title, day: day, activity: trimmed.isEmpty ? QuickPlan.activities[0] : trimmed,
                         startTime: startTime, endTime: endTime, userIds: ids,
                         text: people.isEmpty ? "\(title) einplanen (\(PlanChange.dayText(day)))"
                             : "\(names) bei \(title) einplanen (\(PlanChange.dayText(day)))",
                         crewId: crewId)
    }

    /// „Max Huber“, „Max Huber und Anna Koller“, „3 Personen“.
    public static func peopleText(_ people: [StaffingDay.Person]) -> String {
        switch people.count {
        case 0: "Niemand"
        case 1: PersonName.short(people[0].name)
        case 2: PersonName.short(people.map(\.name)).joined(separator: " und ")
        default: "\(people.count) Personen"
        }
    }

    /// Hinweise zu den gewählten Personen am Tag: abwesend, Termin, schon bei einer anderen Baustelle oder auf einem
    /// internen Bereich (z. B. VERW). Ziel ist eine Baustelle (`bauakteId`) oder ein interner Bereich (`areaId`).
    public static func hints(for people: [StaffingDay.Person], bauakteId: UUID?, areaId: UUID? = nil, in staffing: StaffingDay) -> [String] {
        people.flatMap { person -> [String] in
            var list: [String] = []
            if let absent = staffing.absent.first(where: { $0.id == person.id }) {
                list.append(DailyStaffing.absenceConflict(person.name, absent).text)
            }
            for other in staffing.jobs where other.bauakteId != bauakteId && other.contains(person.id) {
                list.append(DailyStaffing.doubleText(person.name, other))
            }
            for slot in staffing.internalSlots where slot.areaId != areaId && slot.contains(person.id) {
                list.append(internalText(person.name, slot))
            }
            return list
        }
    }

    /// „Max Huber ist für VERW eingeplant (ganztags).“
    public static func internalText(_ name: String, _ slot: InternalSlot) -> String {
        "\(name) ist für \(slot.areaCode) eingeplant (\(slot.timeText))."
    }

    /// Bestätigung für einen internen Bereich: „2 Personen auf VERW eingeplant“, „Max Huber für 3 Tage auf VERW eingeplant“.
    public static func internalConfirmation(people: [StaffingDay.Person], area: String, days: Int) -> String {
        "\(peopleText(people))\(days > 1 ? " für \(days) Tage" : "") auf \(area) eingeplant"
    }

    /// Bestätigung: „2 Personen für 3 Tage eingeplant“, „Max Huber eingeplant“.
    public static func confirmation(people: Int, days: Int) -> String {
        if people == 0 { return days > 1 ? "\(days) Einsätze ohne Besetzung angelegt" : "Einsatz ohne Besetzung angelegt" }
        let who = people == 1 ? "1 Person" : "\(people) Personen"
        return days > 1 ? "\(who) für \(days) Tage eingeplant" : "\(who) eingeplant"
    }
}
