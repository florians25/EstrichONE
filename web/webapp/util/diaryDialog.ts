/**
 * Tagesbericht im Web (Fiori-Formular): Abschnitte und Baustellenwerte in der Reihenfolge des Formulars „Bautagebuch“ (Verwaltung ›
 * Stammdaten), Personal aus der Tagesbesetzung vorbelegt, Leistungen aus den Räumen, Lieferungen als Tabelle, Behinderungen mit
 * Kennzeichen für die Behinderungsanzeige, optionale Unterschrift des Bauleiters. Gespeichert wird wie in den Apps über den Sync.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Input from "sap/m/Input";
import TextArea from "sap/m/TextArea";
import DatePicker from "sap/m/DatePicker";
import TimePicker from "sap/m/TimePicker";
import Select from "sap/m/Select";
import ComboBox from "sap/m/ComboBox";
import MultiComboBox from "sap/m/MultiComboBox";
import MultiInput from "sap/m/MultiInput";
import Token from "sap/m/Token";
import Panel from "sap/m/Panel";
import CheckBox from "sap/m/CheckBox";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import MessageStrip from "sap/m/MessageStrip";
import Text from "sap/m/Text";
import Title from "sap/m/Title";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import OverflowToolbar from "sap/m/OverflowToolbar";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import CoreTitle from "sap/ui/core/Title";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Control from "sap/ui/core/Control";
import SignaturePad from "../control/SignaturePad";
import { largeDialogSize } from "./dialogSize";
import { dateTime, parseNumber, weatherLine, weatherNames } from "./format";
import type { FormSchema, SchemaField } from "./formSchema";
import type { Option } from "./forms";
import type { DiaryEntry } from "./models";
import { problemMessage } from "./api";
import {
	diaryLayout, missingRequired, precipitationNames, visibleSections, windNames, workFromRoom, workHours,
	type DiaryDelivery, type DiaryPrefill, type DiaryStaff, type DiaryWork, type RoomLike,
} from "./diary";

export interface DiaryDialogOptions {
	entry: DiaryEntry | null;
	schema: FormSchema | null;
	/** Objektart der Bauakte (für Felder „nur für Objektarten“). */
	objectType: string | null;
	day: string;
	rooms: RoomLike[];
	crews: string[];
	people: { id: string; name: string }[];
	/** Vorbelegung aus der Einsatzplanung je Tag. */
	prefill: (day: string) => DiaryPrefill;
	equipmentSuggestions: string[];
	/** Fotos und Videos der Bauakte zur Auswahl. */
	media: Option[];
	photos: Option[];
	/** Name des angemeldeten Benutzers (Vorschlag für die Unterschrift). */
	userName: string;
	/** Video der Bauakte? (auch eben im Dialog hochgeladene Dateien) */
	isVideo: (id: string) => boolean;
	/** Schaltfläche „Foto oder Video hinzufügen“ (lädt hoch und wählt im Feld aus). */
	upload: (dialog: Dialog, field: MultiComboBox) => Control[];
	save: (payload: Record<string, unknown>, day: string) => Promise<void>;
}

const UNITS = ["t", "kg", "Sack", "m³", "Palette", "m", "m²", "Stück", "l"];

interface Model {
	day: string; text: string; weather: string; temperatureCelsius: number | null; temperatureNoonCelsius: number | null; precipitation: string; wind: string;
	startTime: string; endTime: string; crew: string; workersPresent: number | null; staff: DiaryStaff[]; equipment: string[]; work: DiaryWork[];
	deliveries: DiaryDelivery[]; hindrances: string; hindranceNotice: boolean; concerns: string; incidents: string; instructions: string; visitors: string;
	media: string[]; values: Record<string, unknown>; signatureName: string; hasSignature: boolean; removeSignature: boolean;
}

/** Öffnet den Tagesbericht; liefert true nach dem Speichern. */
export function openDiaryDialog(o: DiaryDialogOptions): Promise<boolean> {
	const e = o.entry;
	const layout = diaryLayout(o.schema, o.objectType);
	const sections = visibleSections(layout);
	const prefill = e ? null : o.prefill(o.day);
	const data: Model = {
		day: e?.day ?? o.day, text: e?.text ?? "", weather: e?.weather ?? "", temperatureCelsius: e?.temperatureCelsius ?? null,
		temperatureNoonCelsius: e?.temperatureNoonCelsius ?? null, precipitation: e?.precipitation ?? "", wind: e?.wind ?? "",
		startTime: e?.startTime ?? prefill?.startTime ?? "07:00:00", endTime: e?.endTime ?? prefill?.endTime ?? "", crew: e?.crew ?? prefill?.crew ?? "",
		workersPresent: e?.workersPresent ?? null, staff: structuredClone(e?.staff ?? prefill?.staff ?? []), equipment: [...(e?.equipment ?? prefill?.equipment ?? [])],
		work: structuredClone(e?.work ?? []), deliveries: structuredClone(e?.deliveries ?? []), hindrances: e?.hindrances ?? "", hindranceNotice: !!e?.hindranceNotice,
		concerns: e?.concerns ?? "", incidents: e?.incidents ?? "", instructions: e?.instructions ?? "", visitors: e?.visitors ?? "",
		media: [...(e?.photoFileIds ?? []), ...(e?.videoFileIds ?? [])], values: { ...(e?.values ?? {}) },
		signatureName: e?.signedByName ?? o.userName, hasSignature: !!e?.hasSignature, removeSignature: false,
	};
	const model = new JSONModel(data);
	model.setSizeLimit(500);
	const m = () => model.getData() as Model;
	const form = new SimpleForm("diaryDlgForm", {
		editable: true, layout: "ResponsiveGridLayout", labelSpanXL: 3, labelSpanL: 3, labelSpanM: 3, labelSpanS: 12, columnsXL: 1, columnsL: 1, columnsM: 1,
		singleContainerFullSize: true,
	});
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");
	const add = (label: string, ...controls: Control[]) => {
		form.addContent(new Label({ text: label, wrapping: true, labelFor: controls[0] }));
		for (const c of controls) form.addContent(c);
	};
	const help = (text: string | null | undefined) => {
		if (text) form.addContent(new Text({ text }).addStyleClass("eoMuted"));
	};
	let pad: SignaturePad | null = null;
	let mediaField: MultiComboBox | null = null;

	// Kopf: Tag (beim Bearbeiten fest) und bei neuer Erfassung die Übernahme aus der Planung.
	form.addContent(new CoreTitle({ text: "Tag" }));
	const day = new DatePicker("diaryDlgDay", { value: "{d>/day}", valueFormat: "yyyy-MM-dd", displayFormat: "EEEE, dd.MM.yyyy", editable: !e, required: true,
		change: () => {
			if (e) return;
			const p = o.prefill(m().day);
			if (p.staff.length || p.equipment.length) {
				model.setProperty("/staff", p.staff);
				model.setProperty("/equipment", p.equipment);
				if (p.crew) model.setProperty("/crew", p.crew);
				if (p.startTime) model.setProperty("/startTime", p.startTime);
				if (p.endTime) model.setProperty("/endTime", p.endTime);
				renderTokens();
			}
		} });
	add("Tag", day);
	if (prefill && (prefill.staff.length || prefill.equipment.length)) {
		form.addContent(new Label({ text: "" }));
		form.addContent(new MessageStrip({ type: "Information", showIcon: true,
			text: `Aus der Einsatzplanung übernommen: ${[prefill.staff.length ? `${prefill.staff.length} ${prefill.staff.length === 1 ? "Person" : "Personen"}` : "",
				prefill.equipment.length ? `${prefill.equipment.length} ${prefill.equipment.length === 1 ? "Gerät" : "Geräte"}` : ""].filter(Boolean).join(", ")}. Bitte prüfen und Stunden anpassen.` }));
	}

	// Geräte als Tokens (frei oder aus Fahrzeugen und Maschinen der Planung).
	const equipment = new MultiInput("diaryDlgEquipment", { width: "100%", placeholder: "Gerät oder Fahrzeug eingeben und Enter", showValueHelp: false,
		suggestionItems: o.equipmentSuggestions.map((s) => new Item({ key: s, text: s })) });
	const renderTokens = () => equipment.setTokens(m().equipment.map((t) => new Token({ key: t, text: t })));
	equipment.addValidator(({ text }: { text: string }) => {
		if (text.trim() && !m().equipment.includes(text.trim())) model.setProperty("/equipment", [...m().equipment, text.trim()]);
		return new Token({ key: text.trim(), text: text.trim() });
	});
	equipment.attachTokenUpdate(() => setTimeout(() => model.setProperty("/equipment", equipment.getTokens().map((t) => t.getText())), 0));
	renderTokens();

	const table = (id: string, path: string, columns: { title: string; width?: string }[], cells: () => Control[], addText: string, onAdd: () => void,
		extra: Control[] = []) => {
		const t = new Table(id, {
			items: { path: `d>${path}`, template: new ColumnListItem({ cells: [...cells(), new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: "Zeile entfernen",
				press: (ev) => {
					const ctx = (ev.getSource() as Control).getBindingContext("d");
					const index = Number(ctx?.getPath().split("/").pop());
					const rows = [...(model.getProperty(path) as unknown[])];
					rows.splice(index, 1);
					model.setProperty(path, rows);
				} })] }), templateShareable: false },
			columns: [...columns.map((c) => new Column({ header: new Text({ text: c.title }), width: c.width, minScreenWidth: c.width ? "Tablet" : undefined, demandPopin: !!c.width })),
				new Column({ width: "3rem" })],
			noDataText: "Noch keine Zeile",
			headerToolbar: new OverflowToolbar({ style: "Clear", content: [new ToolbarSpacer(), ...extra, new Button({ text: addText, icon: "sap-icon://add", press: onAdd })] }),
		}).addStyleClass("eoDenseTable");
		form.addContent(t);
		return t;
	};

	for (const group of layout) {
		form.addContent(new CoreTitle({ text: group.label }));
		for (const field of group.fields) {
			if (field.type !== "section") {
				addCustom(field);
				continue;
			}
			switch (field.key) {
				case "weather": {
					// Wetter hat geringe Priorität: kompakt in einem eingeklappten Bereich, aufgeklappt nur bei vorhandenen Angaben.
					const weather = new SegmentedButton("diaryDlgWeather", { selectedKey: "{d>/weather}", width: "100%",
						items: [new SegmentedButtonItem({ key: "", text: "keine Angabe" }), ...Object.entries(weatherNames).map(([key, text]) => new SegmentedButtonItem({ key, text }))] });
					const row = (text: string, control: Control) => new VBox({ renderType: "Bare", items: [new Label({ text, labelFor: control }), control] })
						.addStyleClass("sapUiTinyMarginBottom");
					const filled = !!(data.weather || data.temperatureCelsius != null || data.temperatureNoonCelsius != null || data.precipitation || data.wind);
					add(field.label, new Panel("diaryDlgWeatherPanel", { expandable: true, expanded: filled, width: "100%",
						headerText: { parts: ["d>/weather", "d>/temperatureCelsius"], formatter: (w: string, t: number | null) =>
							weatherLine({ weather: w || null, temperatureCelsius: t ?? null, workersPresent: null }) || "Keine Angabe, zum Erfassen aufklappen" } as unknown as string,
						content: [
							row("Wetterlage", weather),
							row("Temperatur morgens und mittags", new HBox({ renderType: "Bare", items: [
								numberInput("diaryDlgTempMorning", "d>/temperatureCelsius", { width: "12rem", description: "°C morgens", fieldWidth: "45%" }),
								numberInput("diaryDlgTempNoon", "d>/temperatureNoonCelsius", { width: "12rem", description: "°C mittags", fieldWidth: "45%" }).addStyleClass("sapUiSmallMarginBegin"),
							] })),
							row("Niederschlag", new SegmentedButton("diaryDlgPrecipitation", { selectedKey: "{d>/precipitation}",
								items: [new SegmentedButtonItem({ key: "", text: "keine Angabe" }), ...Object.entries(precipitationNames).map(([key, text]) => new SegmentedButtonItem({ key, text }))] })),
							row("Wind", new SegmentedButton("diaryDlgWind", { selectedKey: "{d>/wind}",
								items: [new SegmentedButtonItem({ key: "", text: "keine Angabe" }), ...Object.entries(windNames).map(([key, text]) => new SegmentedButtonItem({ key, text }))] })),
						] }).addStyleClass("sapUiNoContentPadding"));
					help(field.help && field.help !== "Wetterlage, Temperatur morgens und mittags, Niederschlag, Wind" ? field.help : null);
					break;
				}
				case "worktime":
					add("Arbeitszeit", new HBox({ renderType: "Bare", items: [
						new TimePicker("diaryDlgStart", { value: "{d>/startTime}", valueFormat: "HH:mm:ss", displayFormat: "HH:mm", width: "8rem", placeholder: "Beginn" }),
						new TimePicker("diaryDlgEnd", { value: "{d>/endTime}", valueFormat: "HH:mm:ss", displayFormat: "HH:mm", width: "8rem", placeholder: "Ende" }).addStyleClass("sapUiSmallMarginBegin"),
					] }));
					add("Kolonne", new ComboBox("diaryDlgCrew", { value: "{d>/crew}", width: "100%", placeholder: "z. B. Kolonne Nord",
						items: o.crews.map((c) => new Item({ key: c, text: c })) }));
					if (!sections.has("staff")) add("Anwesende", numberInput(undefined, "d>/workersPresent", { width: "10rem", description: "Pers.", integer: true }));
					break;
				case "staff":
					form.addContent(new Title({ text: field.label, level: "H5" }));
					help(field.help);
					table("diaryDlgStaff", "/staff", [{ title: "Name" }, { title: "Funktion", width: "11rem" }, { title: "Stunden", width: "9rem" }], () => [
						new Input({ value: "{d>name}", width: "100%", showSuggestion: true, suggestionItems: o.people.map((p) => new Item({ key: p.id, text: p.name })),
							placeholder: "Name" }),
						new Input({ value: "{d>role}", width: "100%", placeholder: "z. B. Vorarbeiter" }),
						numberInput(undefined, "d>hours", { width: "100%" }),
					], "Person", () => model.setProperty("/staff", [...m().staff, { name: "", hours: workHours(m().startTime, m().endTime), role: null }]), [
						new Button({ text: "Stunden aus Arbeitszeit", icon: "sap-icon://time-entry-request", tooltip: "Stunden aller Personen aus Beginn und Ende (abzüglich Pause)",
							press: () => {
								const hours = workHours(m().startTime, m().endTime);
								if (hours !== null) model.setProperty("/staff", m().staff.map((s) => ({ ...s, hours })));
							} }),
					]);
					break;
				case "equipment":
					add(field.label, equipment);
					help(field.help);
					break;
				case "work": {
					form.addContent(new Title({ text: field.label, level: "H5" }));
					help(field.help);
					const roomPicker = new Select({ forceSelection: false, width: "16rem", items: [new Item({ key: "", text: "Raum der Bauakte übernehmen …" }),
						...o.rooms.map((r) => new Item({ key: r.id, text: [r.name, r.floor].filter(Boolean).join(" ") + (r.areaSquareMeters ? ` (${r.areaSquareMeters.toLocaleString("de-DE")} m²)` : "") }))],
						change: () => {
							const room = o.rooms.find((r) => r.id === roomPicker.getSelectedKey());
							if (room) model.setProperty("/work", [...m().work, workFromRoom(room)]);
							roomPicker.setSelectedKey("");
						} });
					table("diaryDlgWork", "/work", [{ title: "Raum oder Fläche" }, { title: "Estrich", width: "10rem" }, { title: "Dicke mm", width: "7rem" },
						{ title: "Fläche m²", width: "8rem" }, { title: "Bemerkung", width: "12rem" }], () => [
						new Input({ value: "{d>room}", width: "100%", placeholder: "z. B. Wohnen EG" }),
						new Input({ value: "{d>screedType}", width: "100%" }),
						numberInput(undefined, "d>thicknessMm", { width: "100%", integer: true }),
						numberInput(undefined, "d>areaSquareMeters", { width: "100%" }),
						new Input({ value: "{d>note}", width: "100%" }),
					], "Fläche", () => model.setProperty("/work", [...m().work, { room: "", areaSquareMeters: null }]), o.rooms.length ? [roomPicker] : []);
					break;
				}
				case "deliveries": {
					// Materialeingang hat geringe Priorität: kompakt in einem eingeklappten Bereich, aufgeklappt nur bei vorhandenen Lieferungen.
					const deliveries = table("diaryDlgDeliveries", "/deliveries", [{ title: "Material" }, { title: "Menge", width: "7rem" }, { title: "Einheit", width: "6rem" },
						{ title: "Lieferant", width: "10rem" }, { title: "Lieferschein", width: "8rem" }], () => [
						new Input({ value: "{d>material}", width: "100%", placeholder: "z. B. Zement CEM II", valueLiveUpdate: true }),
						numberInput(undefined, "d>quantity", { width: "100%" }),
						new ComboBox({ value: "{d>unit}", width: "100%", items: UNITS.map((u) => new Item({ key: u, text: u })) }),
						new Input({ value: "{d>supplier}", width: "100%" }),
						new Input({ value: "{d>deliveryNote}", width: "100%", placeholder: "Nr." }),
					], "Lieferung", () => model.setProperty("/deliveries", [...m().deliveries, { material: "", unit: "t" }]));
					form.removeContent(deliveries);
					// Kopfzeile von Hand nachführen: die Bindung an das Feld der Lieferungen merkt Änderungen einzelner Zeilen nicht.
					const deliveriesPanel = new Panel("diaryDlgDeliveriesPanel", { expandable: true, expanded: data.deliveries.length > 0, width: "100%",
						content: [deliveries] }).addStyleClass("sapUiNoContentPadding");
					const deliveriesHeader = () => {
						const named = m().deliveries.map((r) => r.material?.trim()).filter(Boolean);
						deliveriesPanel.setHeaderText(named.length ? `${named.length === 1 ? "1 Lieferung" : `${named.length} Lieferungen`}: ${named.join(", ")}`
							: "Keine Angabe, zum Erfassen aufklappen");
					};
					deliveriesHeader();
					model.attachPropertyChange(deliveriesHeader);
					deliveries.attachUpdateFinished(deliveriesHeader);
					add(field.label, deliveriesPanel);
					help(field.help);
					break;
				}
				case "text":
					add(field.label, new TextArea("diaryDlgText", { value: "{d>/text}", rows: 5, width: "100%", maxLength: 10000, growing: true, growingMaxLines: 14,
						placeholder: "Arbeiten, Besonderheiten, Absprachen" }));
					help(field.help && !field.help.startsWith("Was wurde gemacht") ? field.help : null);
					break;
				case "hindrances":
					add("Behinderungen", new TextArea("diaryDlgHindrances", { value: "{d>/hindrances}", rows: 3, width: "100%", maxLength: 4000, growing: true,
						placeholder: "z. B. Fenster im OG noch offen, Vorgewerk nicht fertig, Zufahrt gesperrt" }));
					add("", new CheckBox("diaryDlgNotice", { selected: "{d>/hindranceNotice}", text: "Behinderungsanzeige nach § 6 Abs. 1 VOB/B erforderlich bzw. erstattet" }));
					add("Bedenken", new TextArea("diaryDlgConcerns", { value: "{d>/concerns}", rows: 2, width: "100%", maxLength: 4000, growing: true,
						placeholder: "Bedenken nach § 4 Abs. 3 VOB/B, z. B. Untergrund, Vorleistungen anderer" }));
					break;
				case "incidents":
					add(field.label, new TextArea({ value: "{d>/incidents}", rows: 2, width: "100%", maxLength: 4000, growing: true, placeholder: "z. B. Unfall, Diebstahl, Schaden" }));
					break;
				case "instructions":
					add(field.label, new TextArea({ value: "{d>/instructions}", rows: 2, width: "100%", maxLength: 4000, growing: true, placeholder: "Wer hat was angeordnet?" }));
					break;
				case "visitors":
					add(field.label, new TextArea({ value: "{d>/visitors}", rows: 2, width: "100%", maxLength: 4000, growing: true, placeholder: "z. B. Architekt, Bauherr, Gutachter mit Uhrzeit" }));
					break;
				case "media":
					mediaField = new MultiComboBox("diaryDlgMedia", { selectedKeys: "{d>/media}", width: "100%", placeholder: "Fotos und Videos der Bauakte verknüpfen",
						items: o.media.map((x) => new ListItem({ key: x.key, text: x.text, additionalText: x.additionalText })) });
					add(field.label, mediaField);
					help("Neue Aufnahmen über „Foto oder Video hinzufügen“ hochladen. Sprachnotizen diktieren Sie in den Apps direkt in die Textfelder.");
					break;
				case "signature": {
					pad = new SignaturePad("diaryDlgSignature");
					pad.setProperty("label", "Unterschrift Bauleiter");
					pad.setProperty("height", "8rem");
					const current = new Text({ text: e?.hasSignature ? `Unterschrieben von ${e.signedByName ?? "?"} am ${dateTime(e.signedAt ?? null)}` : "" });
					add(field.label, new VBox({ renderType: "Bare", width: "100%", items: [
						...(e?.hasSignature ? [new HBox({ alignItems: "Center", renderType: "Bare", items: [current,
							new Button({ text: "Entfernen", type: "Transparent", press: () => { model.setProperty("/removeSignature", true); current.setText("Unterschrift wird beim Speichern entfernt."); } })] })] : []),
						pad,
						new HBox({ alignItems: "Center", renderType: "Bare", items: [
							new Input({ value: "{d>/signatureName}", width: "16rem", placeholder: "Name des Bauleiters" }),
							new Button({ text: "Neu", type: "Transparent", press: () => pad?.clear() }),
						] }),
					] }));
					help(field.help);
					break;
				}
				default:
					break;
			}
		}
	}

	/**
	 * Zahlenfeld, das leer bleibt, solange kein Wert erfasst ist (keine vorbelegte „0“ wie beim StepInput). Deutsche Schreibweise
	 * („12,5“), leer speichert null, ungültige Eingaben werden markiert und nicht übernommen.
	 */
	function numberInput(id: string | undefined, path: string, opts: { width: string; description?: string; integer?: boolean; fieldWidth?: string }): Input {
		return new Input(id, {
			value: { path, formatter: (v: unknown) => (typeof v === "number" ? v.toLocaleString("de-DE", { maximumFractionDigits: 2, useGrouping: false }) : "") } as unknown as string,
			width: opts.width, description: opts.description ?? "", fieldWidth: opts.fieldWidth ?? (opts.description ? "60%" : "100%"), textAlign: "End",
			change: (ev) => {
				const source = ev.getSource() as Input;
				const n = parseNumber(source.getValue());
				const valid = n === null || (Number.isFinite(n) && (!opts.integer || Number.isInteger(n)));
				source.setValueState(valid ? "None" : "Error");
				source.setValueStateText(valid ? "" : opts.integer ? "Bitte eine ganze Zahl eingeben" : "Bitte eine Zahl eingeben, z. B. 12,5");
				if (!valid) return;
				const binding = source.getBinding("value") as unknown as { getPath(): string; getContext(): unknown } | undefined;
				if (binding) model.setProperty(binding.getPath(), n, binding.getContext() as never);
			},
		});
	}

	/** Eigenes Feld nach Typ (Baustellenwerte). */
	function addCustom(f: SchemaField): void {
		const path = `{d>/values/${f.key}}`;
		const label = `${f.label}${f.required ? " *" : ""}`;
		let control: Control;
		switch (f.type) {
			case "number":
			case "integer":
				control = numberInput(undefined, `d>/values/${f.key}`, { width: "15rem", description: f.unit ?? "", integer: f.type === "integer" });
				break;
			case "boolean":
				control = new SegmentedButton({ selectedKey: { path: `d>/values/${f.key}`, formatter: (v: unknown) => (v === true ? "ja" : v === false ? "nein" : "") },
					items: [new SegmentedButtonItem({ key: "ja", text: "Ja" }), new SegmentedButtonItem({ key: "nein", text: "Nein" }), new SegmentedButtonItem({ key: "", text: "keine Angabe" })],
					selectionChange: (ev) => {
						const key = (ev.getParameter("item") as SegmentedButtonItem).getKey();
						model.setProperty(`/values/${f.key}`, key === "ja" ? true : key === "nein" ? false : null);
					} });
				break;
			case "select":
				control = new Select({ selectedKey: path, forceSelection: false, width: "100%",
					items: [new Item({ key: "", text: "" }), ...(o.schema?.lists?.[f.list ?? ""] ?? []).map((x) => new Item({ key: x.key, text: x.label }))] });
				break;
			case "date":
				control = new DatePicker({ value: path, valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", width: "12rem" });
				break;
			case "time":
				control = new TimePicker({ value: path, valueFormat: "HH:mm", displayFormat: "HH:mm", width: "9rem" });
				break;
			case "photo":
				control = new MultiComboBox({ selectedKeys: path as unknown as string[], width: "100%", placeholder: "Foto der Bauakte wählen",
					items: o.photos.map((x) => new ListItem({ key: x.key, text: x.text, additionalText: x.additionalText })) });
				break;
			case "textarea":
				control = new TextArea({ value: path, rows: 3, width: "100%", growing: true, maxLength: 2000 });
				break;
			default:
				control = new Input({ value: path, width: "100%", maxLength: 500, description: f.unit ?? "" });
		}
		control.addStyleClass(`eoDiaryValue-${f.key}`);
		add(label, control);
		help(f.help);
	}

	return new Promise((resolve) => {
		let saved = false;
		const dialog = new Dialog("diaryDialog", {
			title: e ? "Tagesbericht bearbeiten" : "Tagesbericht erfassen", ...largeDialogSize(Math.min(window.innerWidth, 1180)), resizable: true, draggable: true,
			content: [strip, form],
			afterClose: () => {
				dialog.destroy();
				resolve(saved);
			},
		});
		dialog.setModel(model, "d");
		dialog.addStyleClass("sapUiContentPadding eoDiaryDialog");
		if (mediaField) for (const c of o.upload(dialog, mediaField)) dialog.addContent(c);
		const submit = new Button("diaryDlgSave", { text: "Speichern", type: "Emphasized", press: async () => {
			const d = m();
			const cleanStaff = d.staff.filter((s) => s.name?.trim()).map((s) => ({ ...s, name: s.name.trim(), hours: s.hours ?? null, role: s.role || null,
				userId: s.userId ?? o.people.find((p) => p.name === s.name.trim())?.id ?? null }));
			const cleanWork = d.work.filter((w) => w.room?.trim());
			const cleanDeliveries = d.deliveries.filter((x) => x.material?.trim());
			const values = Object.fromEntries(Object.entries(d.values).filter(([, v]) => v !== null && v !== undefined && v !== "" && !(Array.isArray(v) && !v.length)));
			const signaturePng = pad?.toPng() ?? null;
			const check = { ...d, staff: cleanStaff, work: cleanWork, deliveries: cleanDeliveries, values, hasSignature: (d.hasSignature && !d.removeSignature) || !!signaturePng };
			const missing = missingRequired(layout, check as Parameters<typeof missingRequired>[1]);
			const hasContent = d.text.trim() || cleanStaff.length || cleanWork.length || cleanDeliveries.length || d.equipment.length || Object.keys(values).length
				|| d.hindrances.trim() || d.concerns.trim() || d.incidents.trim() || d.instructions.trim() || d.visitors.trim();
			if (missing.length || !hasContent) {
				strip.setText(missing.length ? `Bitte ausfüllen: ${missing.join(", ")}.` : "Bitte mindestens einen Eintrag machen (Tagesbericht, Personal, Leistung oder eine andere Angabe).");
				strip.setVisible(true);
				return;
			}
			if (signaturePng && !d.signatureName.trim()) {
				strip.setText("Bitte den Namen zur Unterschrift angeben.");
				strip.setVisible(true);
				return;
			}
			const media = d.media;
			const payload: Record<string, unknown> = {
				text: d.text.trim(), weather: d.weather || null, temperatureCelsius: d.temperatureCelsius ?? null, temperatureNoonCelsius: d.temperatureNoonCelsius ?? null,
				precipitation: d.precipitation || null, wind: d.wind || null, startTime: d.startTime || null, endTime: d.endTime || null, crew: d.crew || null,
				workersPresent: cleanStaff.length ? cleanStaff.length : d.workersPresent ?? null,
				staff: cleanStaff, equipment: d.equipment, work: cleanWork, deliveries: cleanDeliveries,
				hindrances: d.hindrances.trim() || null, hindranceNotice: d.hindranceNotice, concerns: d.concerns.trim() || null, incidents: d.incidents.trim() || null,
				instructions: d.instructions.trim() || null, visitors: d.visitors.trim() || null, values,
				photoFileIds: media.filter((id) => !o.isVideo(id)), videoFileIds: media.filter((id) => o.isVideo(id)),
			};
			if (signaturePng) payload.signature = { png: signaturePng.replace(/^data:image\/png;base64,/, ""), name: d.signatureName.trim() };
			else if (d.removeSignature) payload.signature = null;
			dialog.setBusy(true);
			try {
				await o.save(payload, d.day);
				saved = true;
				dialog.close();
			} catch (error) {
				strip.setText(problemMessage(error));
				strip.setVisible(true);
			} finally {
				dialog.setBusy(false);
			}
		} });
		dialog.addButton(submit);
		dialog.addButton(new Button({ text: "Abbrechen", press: () => dialog.close() }));
		dialog.open();
	});
}
