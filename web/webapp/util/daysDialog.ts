/**
 * Mehrere Tage wählen (Cockpit „Auf weitere Tage kopieren“, „Einsatz planen“): Wochentags-Kästchen Mo bis Sa der Woche des Tages,
 * optional dieselben Tage der nächsten Woche. Konflikte (Person schon verplant, abwesend) erscheinen vor dem Übernehmen.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import CheckBox from "sap/m/CheckBox";
import HBox from "sap/m/HBox";
import Label from "sap/m/Label";
import MessageStrip from "sap/m/MessageStrip";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import { addDays, mondayOf, parseDay } from "./days";

const label = (d: string) => parseDay(d).toLocaleDateString("de-DE", { weekday: "short", day: "2-digit", month: "2-digit" }).replace(".,", ",");

/** Mo bis Sa der Woche eines Tages. */
export function weekDays(day: string): string[] {
	const monday = mondayOf(day);
	return Array.from({ length: 6 }, (_, i) => addDays(monday, i));
}

/** Gewählte Tage, auf Wunsch um dieselben Tage der Folgewoche ergänzt (ohne den Ausgangstag). */
export function expandDays(selected: string[], nextWeek: boolean, except: string): string[] {
	return [...new Set([...selected, ...(nextWeek ? selected.map((d) => addDays(d, 7)) : [])])].filter((d) => d !== except).sort();
}

export interface DaysOptions {
	title: string;
	subtitle?: string;
	/** Ausgangstag (bereits geplant, nicht wählbar). */
	day: string;
	/** Vorbelegung; ohne Angabe die übrigen Arbeitstage Mo bis Fr nach dem Ausgangstag. */
	preselected?: string[];
	/** Konflikte für die gewählten Tage als Sätze (leer = keine). */
	check?: (days: string[]) => string[];
	confirmText?: string;
}

export function pickDays(options: DaysOptions): Promise<string[] | null> {
	return new Promise((resolve) => {
		let result: string[] | null = null;
		const days = weekDays(options.day);
		const preset = options.preselected ?? days.filter((d) => d > options.day && parseDay(d).getDay() !== 6);
		const boxes = days.map((d) => new CheckBox({ text: label(d), selected: d !== options.day && preset.includes(d), enabled: d !== options.day,
			tooltip: d === options.day ? "Ausgangstag" : undefined }).data("day", d));
		const next = new CheckBox({ text: "Auch nächste Woche (gleiche Wochentage)" });
		const strip = new MessageStrip({ type: "Warning", showIcon: true, visible: false }).addStyleClass("eoLinesStrip");
		const summary = new Text().addStyleClass("eoMuted");
		const chosen = () => expandDays(boxes.filter((b) => b.getSelected()).map((b) => String(b.data("day"))), next.getSelected(), options.day);
		let warned = false;
		const update = () => {
			const list = chosen();
			summary.setText(list.length ? `${list.length} ${list.length === 1 ? "Tag" : "Tage"}: ${list.map(label).join(", ")}` : "Noch kein Tag gewählt.");
			const conflicts = options.check?.(list) ?? [];
			strip.setText(conflicts.length ? `Bitte prüfen:\n${conflicts.slice(0, 6).join("\n")}${conflicts.length > 6 ? `\nund ${conflicts.length - 6} weitere` : ""}` : "");
			strip.setVisible(conflicts.length > 0);
			warned = false;
			confirm.setEnabled(list.length > 0);
			confirm.setText(options.confirmText ?? "Übernehmen");
		};
		for (const b of [...boxes, next]) b.attachSelect(update);
		const confirm = new Button({ text: options.confirmText ?? "Übernehmen", type: "Emphasized", press: () => {
			if (strip.getVisible() && !warned) {
				warned = true;
				confirm.setText("Trotzdem übernehmen");
				return;
			}
			result = chosen();
			dialog.close();
		} });
		const dialog = new Dialog({
			title: options.title, contentWidth: "32rem",
			content: [new VBox({ items: [
				...(options.subtitle ? [new Text({ text: options.subtitle }).addStyleClass("sapUiSmallMarginBottom")] : []),
				new Label({ text: "Tage dieser Woche", wrapping: true }),
				new HBox({ items: boxes, wrap: "Wrap", renderType: "Bare" }).addStyleClass("eoChecks"),
				next, summary, strip,
			] }).addStyleClass("sapUiSmallMargin eoDaysBox")],
			buttons: [confirm, new Button({ text: "Abbrechen", press: () => dialog.close() })],
			afterClose: () => { dialog.destroy(); resolve(result); },
		});
		dialog.addStyleClass("eoDaysDialog");
		update();
		dialog.open();
	});
}
