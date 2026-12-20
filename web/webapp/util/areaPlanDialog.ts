import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Select from "sap/m/Select";
import MultiComboBox from "sap/m/MultiComboBox";
import DatePicker from "sap/m/DatePicker";
import TimePicker from "sap/m/TimePicker";
import Switch from "sap/m/Switch";
import TextArea from "sap/m/TextArea";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import MessageStrip from "sap/m/MessageStrip";
import Item from "sap/ui/core/Item";
import { addDays, parseDay } from "./days";
import { session } from "./session";
import type { InternalEntry, PersonDay, PlanArea } from "./cockpitModels";

export interface AreaPlanOptions {
	areas: PlanArea[];
	people: { id: string; name: string }[];
	areaId: string;
	day: string;
	/** Vorhandener Eintrag: bearbeiten oder entfernen. */
	entry: InternalEntry | null;
	/** Tagesstatus der Personen (abwesend, schon eingeplant) für Hinweise in der Auswahl. */
	status: (day: string) => PersonDay[];
	showWeekend: boolean;
}

export type AreaPlanResult =
	| { kind: "save"; areaId: string; userIds: string[]; days: string[]; start: string | null; end: string | null; notes: string | null }
	| { kind: "delete" };

/** Tage von bis (einschließlich), ohne Samstag und Sonntag, wenn das Wochenende ausgeblendet ist. */
export function areaDays(from: string, to: string, showWeekend: boolean): string[] {
	const days: string[] = [];
	for (let day = from; day <= to && days.length < 62; day = addDays(day, 1)) {
		const weekday = parseDay(day).getDay();
		if (showWeekend || (weekday !== 0 && weekday !== 6)) days.push(day);
	}
	return days;
}

/** Dialog „Intern einplanen“: Personen auf einen internen Bereich (z. B. VERW) für einen Tag oder Zeitraum, ganztägig oder mit Uhrzeit. */
export function openAreaPlan(options: AreaPlanOptions): Promise<AreaPlanResult | null> {
	const { entry } = options;
	return new Promise((resolve) => {
		let result: AreaPlanResult | null = null;
		const area = new Select({ width: "100%", selectedKey: options.areaId });
		for (const a of options.areas) area.addItem(new Item({ key: a.id, text: `${a.code}  ${a.name}` }));
		const status = new Map(options.status(options.day).map((p) => [p.id, p]));
		const people = new MultiComboBox({ width: "100%", placeholder: "Personen wählen", selectedKeys: entry?.people.map((p) => p.id) ?? [] });
		for (const p of options.people) {
			const s = status.get(p.id);
			const hint = s?.state === "absent" ? "abwesend" : s?.state === "busy" ? s.text : "";
			people.addItem(new Item({ key: p.id, text: hint ? `${p.name} (${hint})` : p.name }));
		}
		const from = new DatePicker({ value: entry?.day ?? options.day, valueFormat: "yyyy-MM-dd", displayFormat: "EEE, dd.MM.yyyy", width: "100%" });
		const to = new DatePicker({ value: entry?.day ?? options.day, valueFormat: "yyyy-MM-dd", displayFormat: "EEE, dd.MM.yyyy", width: "100%", enabled: !entry });
		const allDay = new Switch({ state: !entry?.startTime, customTextOn: "Ja", customTextOff: "Nein" });
		const start = new TimePicker({ value: entry?.startTime ?? session.workday().start, valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 5, width: "100%", support2400: false });
		const end = new TimePicker({ value: entry?.endTime ?? session.workday().end, valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 5, width: "100%", support2400: false });
		const times = new HBox({ items: [start, end], renderType: "Bare", width: "100%", visible: !!entry?.startTime }).addStyleClass("eoDateTimePair");
		allDay.attachChange(() => times.setVisible(!allDay.getState()));
		const notes = new TextArea({ value: entry?.notes ?? "", rows: 2, width: "100%", maxLength: 500, placeholder: "z. B. Angebote, Schulung, Lager aufräumen" });
		const error = new MessageStrip({ type: "Error", visible: false, showIcon: true });
		const fail = (text: string) => { error.setText(text); error.setVisible(true); };

		const save = () => {
			const userIds = people.getSelectedKeys();
			if (!userIds.length) return fail("Bitte mindestens eine Person wählen.");
			const first = from.getValue();
			const last = entry ? first : to.getValue() || first;
			if (!first || last < first) return fail("Bitte einen gültigen Zeitraum wählen.");
			const days = entry ? [first] : areaDays(first, last, options.showWeekend);
			if (!days.length) return fail("Im Zeitraum liegt kein Arbeitstag.");
			const timed = !allDay.getState();
			if (timed && (!start.getValue() || !end.getValue() || end.getValue() <= start.getValue())) return fail("Die Endzeit muss nach der Startzeit liegen.");
			result = {
				kind: "save", areaId: area.getSelectedKey(), userIds, days, start: timed ? start.getValue() : null, end: timed ? end.getValue() : null,
				notes: notes.getValue().trim() || null,
			};
			dialog.close();
		};
		const field = (text: string, control: Select | MultiComboBox | DatePicker | Switch | TextArea | HBox, required = false) =>
			new VBox({ items: [new Label({ text, required, labelFor: control as never, wrapping: true }), control], renderType: "Bare" }).addStyleClass("sapUiSmallMarginBottom");
		const dialog = new Dialog({
			title: entry ? `${entry.areaCode} bearbeiten` : "Intern einplanen",
			contentWidth: "28rem",
			content: [
				new VBox({
					items: [
						error,
						field("Bereich", area, true),
						field("Personen", people, true),
						field(entry ? "Tag" : "Von", from, true),
						...(entry ? [] : [field("Bis", to)]),
						field("Ganztägig", allDay),
						field("Uhrzeit von bis", times),
						field("Hinweis", notes),
					],
				}).addStyleClass("sapUiSmallMargin"),
			],
			buttons: [
				new Button({ text: entry ? "Speichern" : "Einplanen", type: "Emphasized", press: save }),
				...(entry ? [new Button({ text: "Entfernen", type: "Reject", press: () => { result = { kind: "delete" }; dialog.close(); } })] : []),
				new Button({ text: "Abbrechen", press: () => dialog.close() }),
			],
			afterClose: () => { dialog.destroy(); resolve(result); },
		});
		dialog.open();
	});
}
