/**
 * Tagesbericht im Web ergänzen (Büro und Bauleitung, auch der Verfasser), als Bearbeitungsbereich im Fenster des Tages:
 * Personal und Stunden je Person, Leistungen und Tätigkeiten,
 * Behinderungen, Bedenken und Mängel, Anordnungen und Besonderheiten, besondere Vorkommnisse und Bemerkungen. Materialeingang mit
 * Lieferscheinen und Wetter haben geringe Relevanz und stehen eingeklappt. Welche Bereiche erscheinen, legt die Verwaltung unter
 * Stammdaten › Tagesbericht fest. Gespeichert wird über den Sync (diary.update), die Apps zeigen die Angaben nicht an, verlieren sie aber nicht.
 */
import Button from "sap/m/Button";
import CheckBox from "sap/m/CheckBox";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Input from "sap/m/Input";
import Label from "sap/m/Label";
import MessageStrip from "sap/m/MessageStrip";
import Panel from "sap/m/Panel";
import Select from "sap/m/Select";
import SuggestionItem from "sap/m/SuggestionItem";
import Table from "sap/m/Table";
import Text from "sap/m/Text";
import TextArea from "sap/m/TextArea";
import Title from "sap/m/Title";
import Toolbar from "sap/m/Toolbar";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import VBox from "sap/m/VBox";
import Item from "sap/ui/core/Item";
import type Control from "sap/ui/core/Control";
import JSONModel from "sap/ui/model/json/JSONModel";
import { parseNumber, weatherNames } from "./format";
import { precipitationNames, windNames, WEB_SECTIONS, workFromRoom, type DiaryDelivery, type DiaryStaff, type DiaryWork, type RoomLike } from "./diary";
import type { DiaryEntry } from "./models";

export interface DiaryOfficeOptions {
	entry: DiaryEntry;
	/** Sichtbare Zusatzangaben (Stammdaten › Tagesbericht). */
	sections: string[];
	/** Räume der Bauakte (Vorschläge für Leistungen). */
	rooms: RoomLike[];
	/** Vorschläge für Personal (Mitarbeiter). */
	people: string[];
}

/** Bearbeitungsbereich „Tagesbericht ergänzen“: Inhalt, gesammelte Änderungen und Ungespeichert-Prüfung. */
export interface DiaryOfficeEditor {
	content: VBox;
	/** Änderungen für diary.update; Fehlertext, wenn eine Angabe nicht passt (wird zugleich im Bereich angezeigt). */
	collect(): { changes: Record<string, unknown> } | { error: string };
	/** Zeigt einen Fehler (z. B. vom Speichern) oben im Bereich. */
	showError(text: string): void;
	/** Wurde seit dem Öffnen etwas geändert? */
	dirty(): boolean;
	destroy(): void;
}

interface Model {
	staff: DiaryStaff[]; work: DiaryWork[]; deliveries: DiaryDelivery[]; equipment: string;
	hindrances: string; hindranceNotice: boolean; concerns: string; instructions: string; incidents: string; remarks: string; visitors: string;
	weather: string; temperatureCelsius: number | null; temperatureNoonCelsius: number | null; precipitation: string; wind: string;
}

const trimOrNull = (v: string) => v.trim() || null;

/** Zahl in deutscher Schreibweise; leer ergibt null. */
export function numberInput(model: JSONModel, path: string, width = "100%", integer = false): Input {
	return new Input({
		value: { path: `d>${path}`, formatter: (v: unknown) => (typeof v === "number" ? v.toLocaleString("de-DE", { maximumFractionDigits: 2, useGrouping: false }) : "") } as unknown as string,
		width, textAlign: "End",
		change: (ev) => {
			const source = ev.getSource() as Input;
			const n = parseNumber(source.getValue());
			const valid = n === null || (Number.isFinite(n) && (!integer || Number.isInteger(n)));
			source.setValueState(valid ? "None" : "Error");
			source.setValueStateText(valid ? "" : "Bitte eine Zahl eingeben, z. B. 8,5");
			const context = source.getBindingContext("d");
			const target = context ? `${context.getPath()}/${path}` : path;
			if (valid) model.setProperty(target, n);
		},
	});
}

/** Zeilentabelle mit „Zeile hinzufügen“ und Entfernen je Zeile. */
export function rowTable(id: string, model: JSONModel, path: string, columns: { title: string; width?: string; hAlign?: "Begin" | "End" }[], cells: () => Control[],
	empty: () => object, addText: string): VBox {
	const table = new Table(id, {
		columns: [...columns.map((c) => new Column({ header: new Text({ text: c.title }), width: c.width, hAlign: c.hAlign ?? "Begin" })),
			new Column({ width: "3rem" })],
		noDataText: "Noch keine Zeile",
	});
	table.bindItems({ path: `d>${path}`, templateShareable: false, template: new ColumnListItem({ cells: [...cells(), new Button({ icon: "sap-icon://decline", type: "Transparent",
		tooltip: "Zeile entfernen", press: (ev) => {
			const context = (ev.getSource() as Control).getBindingContext("d");
			const index = Number(context?.getPath().split("/").pop());
			const rows = [...(model.getProperty(path) as object[])];
			rows.splice(index, 1);
			model.setProperty(path, rows);
		} })] }) });
	return new VBox({ renderType: "Bare", items: [table, new Button(`${id}Add`, { text: addText, icon: "sap-icon://add", type: "Transparent",
		press: () => model.setProperty(path, [...(model.getProperty(path) as object[]), empty()]) })] });
}

/** Baut den Bereich „Tagesbericht ergänzen“ für das Fenster des Tages (Speichern und Abbrechen liegen in dessen Fußleiste). */
export function createDiaryOfficeEditor(o: DiaryOfficeOptions): DiaryOfficeEditor {
	const e = o.entry;
	const shown = new Set(o.sections);
	const data: Model = {
		staff: (e.staff ?? []).map((s) => ({ ...s })), work: (e.work ?? []).map((w) => ({ ...w })), deliveries: (e.deliveries ?? []).map((d) => ({ ...d })),
		equipment: (e.equipment ?? []).join("\n"), hindrances: e.hindrances ?? "", hindranceNotice: !!e.hindranceNotice, concerns: e.concerns ?? "",
		instructions: e.instructions ?? "", incidents: e.incidents ?? "", remarks: e.remarks ?? "", visitors: e.visitors ?? "",
		weather: e.weather ?? "", temperatureCelsius: e.temperatureCelsius ?? null, temperatureNoonCelsius: e.temperatureNoonCelsius ?? null,
		precipitation: e.precipitation ?? "", wind: e.wind ?? "",
	};
	const model = new JSONModel(data);
	model.setSizeLimit(500);
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");
	const content = new VBox("diaryOfficeEditor", { renderType: "Bare", items: [strip] }).addStyleClass("eoDiaryOfficeEditor");
	content.setModel(model, "d");
	const initial = JSON.stringify(data);
	const label = (key: string) => WEB_SECTIONS.find((s) => s.key === key)?.label ?? key;
	const block = (key: string, ...items: Control[]) => {
		if (!shown.has(key)) {
			// Nicht eingestellte Bereiche: Steuerelemente gleich wieder freigeben (feste IDs beim nächsten Öffnen).
			for (const item of items) item.destroy();
			return;
		}
		const collapsed = WEB_SECTIONS.find((s) => s.key === key)?.collapsed === true;
		content.addItem(new Panel(`diaryOffice-${key}`, { headerText: label(key), expandable: collapsed, expanded: !collapsed, content: items, width: "100%" })
			.addStyleClass("sapUiTinyMarginBottom"));
	};
	const area = (path: string, id: string, placeholder = "", rows = 2) => new TextArea(id, { value: `{d>${path}}`, rows, width: "100%", growing: true,
		growingMaxLines: 10, maxLength: 4000, placeholder });

	const staffName = () => new Input({ value: "{d>name}", width: "100%", maxLength: 120, showSuggestion: true,
		suggestionItems: o.people.map((p) => new SuggestionItem({ text: p })) });
	block("staff", rowTable("diaryOfficeStaff", model, "/staff", [{ title: "Name" }, { title: "Funktion", width: "30%" }, { title: "Stunden", width: "7rem", hAlign: "End" }],
		() => [staffName(), new Input({ value: "{d>role}", width: "100%", maxLength: 120, placeholder: "z. B. Kolonnenführer" }), numberInput(model, "hours")],
		() => ({ name: "", role: null, hours: null }), "Person hinzufügen"));

	const roomInput = () => {
		const input = new Input({ value: "{d>room}", width: "100%", maxLength: 120, showSuggestion: true,
			suggestionItems: o.rooms.map((r) => new SuggestionItem({ key: r.id, text: workFromRoom(r).room })),
			suggestionItemSelected: (ev) => {
				const item = ev.getParameter("selectedItem") as SuggestionItem | null;
				const room = o.rooms.find((r) => r.id === item?.getKey());
				const context = input.getBindingContext("d");
				if (room && context) model.setProperty(context.getPath(), { ...workFromRoom(room), note: model.getProperty(`${context.getPath()}/note`) ?? null });
			} });
		return input;
	};
	block("work", rowTable("diaryOfficeWork", model, "/work", [{ title: "Raum, Fläche oder Tätigkeit" }, { title: "Estrichart", width: "18%" },
		{ title: "Dicke (mm)", width: "7rem", hAlign: "End" }, { title: "Fläche (m²)", width: "7rem", hAlign: "End" }, { title: "Bemerkung", width: "22%" }],
		() => [roomInput(), new Input({ value: "{d>screedType}", width: "100%", maxLength: 120 }), numberInput(model, "thicknessMm", "100%", true),
			numberInput(model, "areaSquareMeters"), new Input({ value: "{d>note}", width: "100%", maxLength: 500 })],
		() => ({ room: "", roomId: null, areaSquareMeters: null, screedType: null, thicknessMm: null, note: null }), "Leistung hinzufügen"));

	block("hindrances",
		new Label({ text: "Behinderungen", labelFor: "diaryOfficeHindrances" }), area("/hindrances", "diaryOfficeHindrances", "z. B. Zufahrt gesperrt, Vorgewerk nicht fertig", 3),
		new CheckBox("diaryOfficeNotice", { text: "Behinderungsanzeige nach § 6 Abs. 1 VOB/B erforderlich bzw. erstattet", selected: "{d>/hindranceNotice}" }),
		new Label({ text: "Bedenken und Mängel", labelFor: "diaryOfficeConcerns" }).addStyleClass("sapUiTinyMarginTop"),
		area("/concerns", "diaryOfficeConcerns", "z. B. Bedenken gegen Vorleistungen, festgestellte Mängel"));
	block("instructions", area("/instructions", "diaryOfficeInstructions", "Anordnungen des Auftraggebers, Besonderheiten des Tages"));
	block("incidents", area("/incidents", "diaryOfficeIncidents", "z. B. Unfall, Diebstahl, Schaden"));
	block("remarks", area("/remarks", "diaryOfficeRemarks", "Bemerkungen von Büro oder Bauleitung"));
	block("equipment", area("/equipment", "diaryOfficeEquipment", "Ein Gerät oder Fahrzeug je Zeile"));
	block("visitors", area("/visitors", "diaryOfficeVisitors", "z. B. Bauherr, Architekt, Prüfer"));
	block("deliveries", rowTable("diaryOfficeDeliveries", model, "/deliveries", [{ title: "Material" }, { title: "Menge", width: "6rem", hAlign: "End" },
		{ title: "Einheit", width: "5rem" }, { title: "Lieferant", width: "20%" }, { title: "Lieferschein", width: "16%" }],
		() => [new Input({ value: "{d>material}", width: "100%", maxLength: 120 }), numberInput(model, "quantity"), new Input({ value: "{d>unit}", width: "100%", maxLength: 20 }),
			new Input({ value: "{d>supplier}", width: "100%", maxLength: 120 }), new Input({ value: "{d>deliveryNote}", width: "100%", maxLength: 60 })],
		() => ({ material: "", quantity: null, unit: null, supplier: null, deliveryNote: null, fileId: null }), "Lieferung hinzufügen"));
	const options = (names: Record<string, string>) => [new Item({ key: "", text: "" }), ...Object.entries(names).map(([key, text]) => new Item({ key, text }))];
	block("weather", new Toolbar({ style: "Clear", content: [
		new Label({ text: "Wetter", labelFor: "diaryOfficeWeather" }), new Select("diaryOfficeWeather", { selectedKey: "{d>/weather}", forceSelection: false, items: options(weatherNames) }),
		new Label({ text: "Morgens °C" }), numberInput(model, "/temperatureCelsius", "5rem", true),
		new Label({ text: "Mittags °C" }), numberInput(model, "/temperatureNoonCelsius", "5rem", true),
		new Label({ text: "Niederschlag" }), new Select({ selectedKey: "{d>/precipitation}", forceSelection: false, items: options(precipitationNames) }),
		new Label({ text: "Wind" }), new Select({ selectedKey: "{d>/wind}", forceSelection: false, items: options(windNames) }),
		new ToolbarSpacer(),
	] }).addStyleClass("eoWrapToolbar"));
	if (!shown.size) {
		content.addItem(new Title({ text: "Keine Zusatzangaben eingestellt. Bitte unter Verwaltung › Stammdaten › Tagesbericht wählen.", wrapping: true }));
	}

	const fail = (text: string) => {
		strip.setText(text);
		strip.setVisible(true);
		return { error: text };
	};
	return {
		content,
		showError: (text) => void fail(text),
		dirty: () => JSON.stringify(model.getData()) !== initial,
		destroy: () => content.destroy(),
		collect: () => {
			strip.setVisible(false);
			const d = model.getData() as Model;
			const changes: Record<string, unknown> = {};
			if (shown.has("staff")) {
				const staff = d.staff.filter((s) => s.name?.trim()).map((s) => ({ ...s, name: s.name.trim(), role: s.role?.trim() || null }));
				if (staff.some((s) => s.hours != null && (s.hours < 0 || s.hours > 24))) return fail("Die Stunden je Person müssen zwischen 0 und 24 liegen.");
				changes.staff = staff;
			}
			if (shown.has("work")) changes.work = d.work.filter((w) => w.room?.trim());
			if (shown.has("deliveries")) changes.deliveries = d.deliveries.filter((x) => x.material?.trim());
			if (shown.has("equipment")) changes.equipment = d.equipment.split(/\n|,/).map((x) => x.trim()).filter(Boolean);
			if (shown.has("hindrances")) Object.assign(changes, { hindrances: trimOrNull(d.hindrances), hindranceNotice: d.hindranceNotice, concerns: trimOrNull(d.concerns) });
			if (shown.has("instructions")) changes.instructions = trimOrNull(d.instructions);
			if (shown.has("incidents")) changes.incidents = trimOrNull(d.incidents);
			if (shown.has("remarks")) changes.remarks = trimOrNull(d.remarks);
			if (shown.has("visitors")) changes.visitors = trimOrNull(d.visitors);
			if (shown.has("weather")) {
				Object.assign(changes, { weather: d.weather || null, temperatureCelsius: d.temperatureCelsius, temperatureNoonCelsius: d.temperatureNoonCelsius,
					precipitation: d.precipitation || null, wind: d.wind || null });
			}
			return { changes };
		},
	};
}
