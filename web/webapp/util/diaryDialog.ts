/**
 * Tagesbericht im Web, schnell auszufüllen wie in den Apps: auf einer Seite „Was wurde gemacht?“ (Pflicht) mit Fotos und Videos,
 * „Was ist noch zu tun?“ für den nächsten Tag oder Einsatz, „Sonstige Anmerkungen“ und darunter höchstens drei Kurzfragen aus den
 * Stammdaten (Formular „Bautagebuch“). Angaben früherer ausführlicher Einträge (Personal, Leistungen, Wetter …) bleiben beim
 * Bearbeiten unverändert erhalten. Gespeichert wird wie in den Apps über den Sync.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Input from "sap/m/Input";
import TextArea from "sap/m/TextArea";
import DatePicker from "sap/m/DatePicker";
import Select from "sap/m/Select";
import MultiComboBox from "sap/m/MultiComboBox";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import MessageStrip from "sap/m/MessageStrip";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import GridData from "sap/ui/layout/GridData";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import CoreTitle from "sap/ui/core/Title";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Control from "sap/ui/core/Control";
import { largeDialogSize } from "./dialogSize";
import { parseNumber } from "./format";
import type { FormSchema, SchemaField } from "./formSchema";
import type { Option } from "./forms";
import type { DiaryEntry } from "./models";
import { problemMessage } from "./api";
import { dailyReportOf, hasLegacyDetails, quickQuestions, reportField, type DailyReportConfig, type DiaryStaff } from "./diary";
import { weatherNames } from "./format";
import Panel from "sap/m/Panel";
import HBox from "sap/m/HBox";
import { numberInput as numberCell, rowTable } from "./diaryOfficeDialog";

export interface DiaryDialogOptions {
	entry: DiaryEntry | null;
	schema: FormSchema | null;
	/** Objektart der Bauakte (für Kurzfragen „nur für Objektarten“). */
	objectType: string | null;
	day: string;
	/** Fotos und Videos der Bauakte zur Auswahl. */
	media: Option[];
	/** Video der Bauakte? (auch eben im Dialog hochgeladene Dateien) */
	isVideo: (id: string) => boolean;
	/** Schaltfläche „Foto oder Video hinzufügen“ (lädt hoch und wählt im Feld aus). */
	upload: (dialog: Dialog, field: MultiComboBox) => Control[];
	save: (payload: Record<string, unknown>, day: string) => Promise<void>;
	/** Tagesbericht-Einstellungen (Stammdaten › Tagesbericht); fehlt: Vorgabe. */
	report?: DailyReportConfig | null;
}

interface Model {
	day: string; text: string; openTasks: string; remarks: string; media: string[]; values: Record<string, unknown>;
	staff: DiaryStaff[]; hindrances: string; weather: string; temperatureCelsius: number | null;
}

const isEmpty = (v: unknown) => v === null || v === undefined || v === "" || (Array.isArray(v) && v.length === 0);

/** Öffnet den Tagesbericht; liefert true nach dem Speichern. */
export function openDiaryDialog(o: DiaryDialogOptions): Promise<boolean> {
	const e = o.entry;
	const questions = quickQuestions(o.schema, o.objectType);
	const report = dailyReportOf(o.report ?? o.schema?.dailyReport);
	const cfg = (key: Parameters<typeof reportField>[1]) => reportField(report, key);
	const data: Model = {
		day: e?.day ?? o.day, text: e?.text ?? "", openTasks: e?.openTasks ?? "", remarks: e?.remarks ?? "",
		media: [...(e?.photoFileIds ?? []), ...(e?.videoFileIds ?? [])], values: { ...(e?.values ?? {}) },
		staff: (e?.staff ?? []).map((s) => ({ ...s })), hindrances: e?.hindrances ?? "", weather: e?.weather ?? "", temperatureCelsius: e?.temperatureCelsius ?? null,
	};
	const model = new JSONModel(data);
	model.setSizeLimit(500);
	const m = () => model.getData() as Model;
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");
	const form = new SimpleForm("diaryDlgForm", {
		editable: true, layout: "ResponsiveGridLayout", labelSpanXL: 12, labelSpanL: 12, labelSpanM: 12, labelSpanS: 12, columnsXL: 1, columnsL: 1, columnsM: 1,
		singleContainerFullSize: true,
	});
	const dialog = new Dialog("diaryDialog", {
		title: e ? "Tagesbericht bearbeiten" : "Tagesbericht erfassen", ...largeDialogSize(Math.min(window.innerWidth, 900)), resizable: true, draggable: true,
		content: [strip, form],
	});
	dialog.setModel(model, "d");
	dialog.addStyleClass("sapUiContentPadding eoDiaryDialog");
	const add = (label: string, ...controls: Control[]) => {
		const l = new Label({ text: label, wrapping: true, labelFor: controls[0] });
		if (label.endsWith("?")) l.addStyleClass("eoNoColon");
		form.addContent(l);
		for (const c of controls) form.addContent(c);
	};

	add("Tag", new DatePicker("diaryDlgDay", { value: "{d>/day}", valueFormat: "yyyy-MM-dd", displayFormat: "EEEE, dd.MM.yyyy", editable: !e, required: true,
		width: "16rem" }));

	// 1. Was wurde gemacht? Mit Textbausteinen und Fotos und Videos direkt darunter (Bezeichnungen aus den Stammdaten).
	const text = new TextArea("diaryDlgText", { value: "{d>/text}", rows: 4, width: "100%", maxLength: 10000, growing: true, growingMaxLines: 12, required: true,
		placeholder: cfg("text").placeholder ?? "", valueLiveUpdate: true,
		liveChange: () => { if (text.getValueState() === "Error" && text.getValue().trim()) { text.setValueState("None"); strip.setVisible(false); } } });
	const full = () => new GridData({ span: "XL12 L12 M12 S12" });
	text.setLayoutData(full());
	const phrases = report.phrases.length ? [new HBox("diaryDlgPhrases", { wrap: "Wrap", renderType: "Bare", layoutData: full(),
		items: report.phrases.map((p) => new Button({ text: p, icon: "sap-icon://add", type: "Transparent", press: () => {
			const current = String(model.getProperty("/text") ?? "").trim();
			model.setProperty("/text", current ? `${current}${/[.!?]$/.test(current) ? "" : ","} ${p}` : p);
		} }).addStyleClass("sapUiTinyMarginEnd")) }).addStyleClass("eoDiaryPhrases")] : [];
	const mediaField = new MultiComboBox("diaryDlgMedia", { selectedKeys: "{d>/media}", width: "100%", placeholder: cfg("media").placeholder || "Fotos und Videos der Bauakte verknüpfen",
		items: o.media.map((x) => new ListItem({ key: x.key, text: x.text, additionalText: x.additionalText })) });
	const mediaBox = cfg("media").visible
		? [new VBox({ renderType: "Bare", width: "100%", items: [mediaField, ...o.upload(dialog, mediaField)], layoutData: full() }).addStyleClass("sapUiTinyMarginTop")]
		: [];
	add(cfg("text").label, text, ...phrases, ...mediaBox);

	// 2. Was ist noch zu tun? Die nächste Kolonne sieht den Text in der Bauakte und in der App.
	if (cfg("openTasks").visible) {
		add(`${cfg("openTasks").label}${cfg("openTasks").required ? " *" : ""}`, new TextArea("diaryDlgOpenTasks", { value: "{d>/openTasks}", rows: 3, width: "100%", maxLength: 4000,
			growing: true, growingMaxLines: 8, placeholder: cfg("openTasks").placeholder ?? "" }));
	}

	// 3. Sonstige Anmerkungen.
	if (cfg("remarks").visible) {
		add(`${cfg("remarks").label}${cfg("remarks").required ? " *" : ""}`, new TextArea("diaryDlgRemarks", { value: "{d>/remarks}", rows: 2, width: "100%", maxLength: 4000,
			growing: true, growingMaxLines: 8, placeholder: cfg("remarks").placeholder === "Optional" ? "" : cfg("remarks").placeholder ?? "" }));
	}

	// Optional laut Stammdaten: Personal mit Stunden, Behinderungen, Wetter (ab Werk aus).
	if (cfg("staff").visible) {
		const staff = rowTable("diaryDlgStaff", model, "/staff", [{ title: "Name" }, { title: "Stunden", width: "7rem", hAlign: "End" }],
			() => [new Input({ value: "{d>name}", width: "100%", maxLength: 120 }), numberCell(model, "hours")], () => ({ name: "", hours: null, role: null }), "Person hinzufügen");
		staff.setLayoutData(full());
		add(`${cfg("staff").label}${cfg("staff").required ? " *" : ""}`, staff);
	}
	if (cfg("hindrances").visible) {
		add(`${cfg("hindrances").label}${cfg("hindrances").required ? " *" : ""}`, new TextArea("diaryDlgHindrances", { value: "{d>/hindrances}", rows: 2, width: "100%",
			maxLength: 4000, growing: true, growingMaxLines: 8, placeholder: cfg("hindrances").placeholder ?? "" }));
	}
	if (cfg("weather").visible) {
		const weather = new Panel("diaryDlgWeatherPanel", { expandable: false, backgroundDesign: "Transparent", width: "100%", layoutData: full(), content: [
			new HBox({ wrap: "Wrap", alignItems: "Center", renderType: "Bare", items: [
				new Select("diaryDlgWeather", { selectedKey: "{d>/weather}", forceSelection: false, width: "12rem",
					items: [new Item({ key: "", text: "" }), ...Object.entries(weatherNames).map(([key, t]) => new Item({ key, text: t }))] }).addStyleClass("sapUiSmallMarginEnd"),
				new Label({ text: "Temperatur °C" }).addStyleClass("sapUiTinyMarginEnd"), numberCell(model, "/temperatureCelsius", "6rem", true),
			] }),
		] });
		add(`${cfg("weather").label}${cfg("weather").required ? " *" : ""}`, weather);
	}

	// 4. Höchstens drei Kurzfragen aus den Stammdaten.
	const followUps = new Map<string, Control[]>();
	if (questions.length) {
		form.addContent(new CoreTitle({ text: "Kurzfragen" }));
		for (const q of questions) {
			addQuestion(q.field);
			for (const f of q.followUps) addQuestion(f, q.field.key);
		}
	}

	if (e && hasLegacyDetails(e)) {
		form.addContent(new Label({ text: "" }));
		form.addContent(new MessageStrip("diaryDlgLegacy", { type: "Information", showIcon: true,
			text: "Dieser Eintrag enthält weitere Angaben aus der früheren Erfassung (z. B. Personal, Leistungen oder Wetter). Sie bleiben unverändert erhalten und stehen im Bericht." }));
	}

	/** Zahlenfeld in deutscher Schreibweise; leer speichert nichts. */
	function numberInput(path: string, f: SchemaField): Input {
		const integer = f.type === "integer";
		return new Input({
			value: { path, formatter: (v: unknown) => (typeof v === "number" ? v.toLocaleString("de-DE", { maximumFractionDigits: 2, useGrouping: false }) : "") } as unknown as string,
			width: "12rem", description: f.unit ?? "", fieldWidth: f.unit ? "65%" : "100%", textAlign: "End",
			change: (ev) => {
				const source = ev.getSource() as Input;
				const n = parseNumber(source.getValue());
				const valid = n === null || (Number.isFinite(n) && (!integer || Number.isInteger(n)));
				source.setValueState(valid ? "None" : "Error");
				source.setValueStateText(valid ? "" : integer ? "Bitte eine ganze Zahl eingeben" : "Bitte eine Zahl eingeben, z. B. 12,5");
				if (valid) model.setProperty(path.replace(/^d>/, ""), n);
			},
		});
	}

	/** Kurzfrage nach Typ: Ja/Nein als große Schaltflächen, Zahl, Auswahl oder kurzer Text. Nachfragen nur bei „Ja“. */
	function addQuestion(f: SchemaField, parent?: string): void {
		const path = `d>/values/${f.key}`;
		let control: Control;
		switch (f.type) {
			case "number":
			case "integer":
				control = numberInput(path, f);
				break;
			case "boolean": {
				// Ohne Antwort „Keine Angabe“ (eigener Schlüssel, sonst wählt die Schaltfläche von selbst „Ja“).
				const current = model.getProperty(`/values/${f.key}`) as unknown;
				control = new SegmentedButton({ selectedKey: current === true ? "ja" : current === false ? "nein" : "offen",
					items: [new SegmentedButtonItem({ key: "ja", text: "Ja", width: "6rem" }), new SegmentedButtonItem({ key: "nein", text: "Nein", width: "6rem" }),
						new SegmentedButtonItem({ key: "offen", text: "Keine Angabe" })],
					selectionChange: (ev) => {
						const key = (ev.getParameter("item") as SegmentedButtonItem).getKey();
						model.setProperty(`/values/${f.key}`, key === "ja" ? true : key === "nein" ? false : null);
						refreshFollowUps(f.key);
					} });
				break;
			}
			case "select":
				control = new Select({ selectedKey: `{${path}}`, forceSelection: false, width: "100%",
					items: [new Item({ key: "", text: "" }), ...(o.schema?.lists?.[f.list ?? ""] ?? []).map((x) => new Item({ key: x.key, text: x.label }))] });
				break;
			case "textarea":
				control = new TextArea({ value: `{${path}}`, rows: 2, width: "100%", growing: true, maxLength: 2000 });
				break;
			default:
				control = new Input({ value: `{${path}}`, width: "100%", maxLength: 500, description: f.unit ?? "", placeholder: f.help ?? "" });
		}
		control.addStyleClass(`eoDiaryValue-${f.key}`);
		// Fragen („Behinderungen?“) ohne zusätzlichen Doppelpunkt.
		const label = new Label({ text: `${f.label}${f.required ? " *" : ""}`, wrapping: true, labelFor: control });
		if (f.label.trim().endsWith("?")) label.addStyleClass("eoNoColon");
		const parts: Control[] = [label, control];
		form.addContent(label);
		form.addContent(control);
		if (f.help && f.type !== "text") {
			const help = new Text({ text: f.help }).addStyleClass("eoMuted");
			parts.push(help);
			form.addContent(help);
		}
		if (parent) {
			followUps.set(parent, [...(followUps.get(parent) ?? []), ...parts]);
			refreshFollowUps(parent);
		}
	}

	/** Nachfragen nur bei „Ja“ auf ihre Frage. */
	function refreshFollowUps(parent: string): void {
		const show = model.getProperty(`/values/${parent}`) === true;
		for (const c of followUps.get(parent) ?? []) c.setVisible(show);
	}

	return new Promise((resolve) => {
		let saved = false;
		dialog.attachAfterClose(() => {
			dialog.destroy();
			resolve(saved);
		});
		const submit = new Button("diaryDlgSave", { text: "Speichern", type: "Emphasized", press: async () => {
			const d = m();
			// Kurzfragen: unbeantwortete Nachfragen entfallen, wenn die Frage nicht mit „Ja“ beantwortet ist.
			const values = { ...d.values };
			for (const q of questions) {
				if (values[q.field.key] !== true) for (const f of q.followUps) delete values[f.key];
			}
			const cleaned = Object.fromEntries(Object.entries(values).filter(([, v]) => !isEmpty(v)));
			const missing = [
				...(d.text.trim() ? [] : [cfg("text").label]),
				...(cfg("openTasks").visible && cfg("openTasks").required && !d.openTasks.trim() ? [cfg("openTasks").label] : []),
				...(cfg("remarks").visible && cfg("remarks").required && !d.remarks.trim() ? [cfg("remarks").label] : []),
				...(cfg("media").visible && cfg("media").required && !d.media.length ? [cfg("media").label] : []),
				...(cfg("staff").visible && cfg("staff").required && !d.staff.some((s) => s.name?.trim()) ? [cfg("staff").label] : []),
				...(cfg("hindrances").visible && cfg("hindrances").required && !d.hindrances.trim() ? [cfg("hindrances").label] : []),
				...(cfg("weather").visible && cfg("weather").required && !d.weather ? [cfg("weather").label] : []),
				...questions.flatMap((q) => [q.field, ...(cleaned[q.field.key] === true ? q.followUps : [])])
					.filter((f) => f.required && isEmpty(cleaned[f.key])).map((f) => f.label),
			];
			if (missing.length) {
				const list = missing.join(", ");
				strip.setText(`Bitte ausfüllen: ${list}${list.endsWith("?") ? "" : "."}`);
				strip.setVisible(true);
				text.setValueState(d.text.trim() ? "None" : "Error");
				return;
			}
			const payload: Record<string, unknown> = {
				text: d.text.trim(), openTasks: d.openTasks.trim() || null, remarks: d.remarks.trim() || null, values: cleaned,
				photoFileIds: d.media.filter((id) => !o.isVideo(id)), videoFileIds: d.media.filter((id) => o.isVideo(id)),
			};
			// Optionale Felder nur senden, wenn sie in der Erfassung stehen (sonst bleiben vorhandene Angaben unverändert).
			if (cfg("staff").visible) payload.staff = d.staff.filter((s) => s.name?.trim()).map((s) => ({ ...s, name: s.name.trim() }));
			if (cfg("hindrances").visible) payload.hindrances = d.hindrances.trim() || null;
			if (cfg("weather").visible) Object.assign(payload, { weather: d.weather || null, temperatureCelsius: d.temperatureCelsius });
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
		if (!e) dialog.setInitialFocus(text);
		dialog.open();
	});
}
