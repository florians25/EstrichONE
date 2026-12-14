import SinglePlanningCalendarView from "sap/m/SinglePlanningCalendarView";

/**
 * Ansicht „3 Tage“ für den SinglePlanningCalendar (wie Google Kalender): drei Tage ab dem gewählten Tag, vor und zurück
 * jeweils um drei Tage. Überschneidende Termine stehen wie in der Wochenansicht nebeneinander.
 * @namespace estrichone.control
 */
export default class ThreeDayView extends SinglePlanningCalendarView {
	getEntityCount(): number {
		return 3;
	}

	getScrollEntityCount(): number {
		return 3;
	}

	calculateStartDate(date: Date): Date {
		return date;
	}
}
