/**
 * Formulardialoge aus einer Feldbeschreibung: ein Muster für alle Stammdaten- und Erfassungsdialoge
 * (SimpleForm, Pflichtfelder, deutsche Zahlen und Datumsformate, Fehler im Dialog statt Alert).
 */
import { createCustomerChecked } from "./lexwareCreate";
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
import Switch from "sap/m/Switch";
import CheckBox from "sap/m/CheckBox";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import MessageStrip from "sap/m/MessageStrip";
import Text from "sap/m/Text";
import InvisibleText from "sap/ui/core/InvisibleText";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import FlexItemData from "sap/m/FlexItemData";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import CoreTitle from "sap/ui/core/Title";
import Item from "sap/ui/core/Item";
import ListItem from "sap/ui/core/ListItem";
import CustomData from "sap/ui/core/CustomData";
import SuggestionItem from "sap/m/SuggestionItem";
import ManagedObject from "sap/ui/base/ManagedObject";
import type Control from "sap/ui/core/Control";
import type InputBase from "sap/m/InputBase";
import { ValueState } from "sap/ui/core/library";
import { get, problemMessage } from "./api";
import { largeDialogSize } from "./dialogSize";
import { parseNumber } from "./format";
import { uuidv7 } from "./ids";
import type { BauaktePage, ContactResponse } from "./models";
import ColorDots from "../control/ColorDots";
import { guardDiscard, type DiscardGuard } from "./discard";
import { snapshotOf } from "./snapshot";

export type FieldType =
	| "text" | "textarea" | "email" | "password" | "number" | "integer" | "date" | "time" | "select" | "combo" | "multi" | "switch"
	| "checkbox" | "segmented" | "customer" | "bauakte" | "section" | "info" | "phones" | "emails" | "color" | "checks";

export interface Option {
	key: string;
	text: string;
	additionalText?: string;
}

export interface Field {
	key: string;
	label?: string;
	type?: FieldType;
	required?: boolean;
	placeholder?: string;
	options?: Option[];
	rows?: number;
	maxLength?: number;
	/** Hinweis unter dem Feld (Infozeile). */
	help?: string;
	min?: number;
	max?: number;
	/** Einheit hinter Zahlen, z. B. „m²“. */
	unit?: string;
	/** Anzeigename für Kunde/Bauakte, wenn schon ein Wert gesetzt ist. */
	displayText?: string;
	/** Vorschläge für Freitext (z. B. Einheiten). */
	suggestions?: string[];
	editable?: boolean;
	/** Zusätzliche Prüfung, liefert Fehlermeldung oder null. */
	validate?: (value: unknown, values: Record<string, unknown>) => string | null;
	/** Nur sichtbar, solange der Schalter mit diesem Schlüssel an ist (z. B. „Ort Wasseranschluss“ bei „Wasser vor Ort“). */
	visibleWhen?: string;
	/** Bei Änderung andere Felder anpassen (z. B. Tätigkeit aus Terminart). */
	onChange?: (value: unknown, form: FormHandle) => void;
}

export interface FormHandle {
	get(key: string): unknown;
	set(key: string, value: unknown): void;
	control(key: string): Control | undefined;
}

export interface FormSpec<T> {
	title: string;
	fields: Field[];
	initial?: Record<string, unknown>;
	submitText?: string;
	/** Rote Bestätigung (Löschen, Stornieren). */
	danger?: boolean;
	/** Breite des Dialogs, z. B. „40rem“. */
	width?: string;
	/**
	 * Großes Fenster für umfangreiche Formulare (Kennwerte, Bauakte bearbeiten): fast volle Fensterbreite,
	 * Feldgruppen zweispaltig ab großen Bildschirmen. `width` wird dann ignoriert.
	 */
	large?: boolean;
	intro?: string;
	/** Nur ansehen (ohne Speichern), z. B. ohne Planungsrecht. */
	readOnly?: boolean;
	/** Zusätzliche Inhalte unter dem Formular (Links, Hinweise). */
	extra?: (dialog: Dialog) => Control[];
	/** Zusätzliche Schaltfläche links (z. B. Löschen). */
	leftButton?: (dialog: Dialog) => Button | undefined;
	/**
	 * Speichern; ein geworfener Fehler bleibt im Dialog sichtbar. Liefert `KEEP_OPEN`, bleibt der Dialog offen
	 * (z. B. um Hinweise nach dem Speichern zu zeigen – `context.warn`).
	 */
	submit: (values: Record<string, unknown>, context: { dialog: Dialog; warn: (messages: string[], saved?: boolean) => void }) => Promise<T | typeof KEEP_OPEN>;
}

/** Wert unverändert übergeben: Ein Text mit geschweiften Klammern (z. B. „{Anrede}“) gälte im Konstruktor sonst als Datenbindung. */
const literal = (value: string | null | undefined): string => ManagedObject.escapeSettingsValue(value ?? "") as string;

export const KEEP_OPEN = Symbol("keepOpen");

interface Bound {
	field: Field;
	control: Control;
	read: () => unknown;
	write: (value: unknown) => void;
}

const CUSTOMER_NEW = "__new__";

/** Kunde suchen (Name, Kundennummer, Ort) oder mit dem eingegebenen Namen direkt anlegen. */
export function customerInput(id: string, initialId: string | null, initialText: string | undefined, onChange?: (id: string | null) => void): {
	control: Input; read: () => string | null; write: (v: unknown) => void;
} {
	let selected: string | null = initialId;
	let timer: ReturnType<typeof setTimeout> | undefined;
	const input = new Input(id, {
		value: literal(initialText),
		placeholder: "Name, Kundennummer oder Ort",
		showSuggestion: true,
		filterSuggests: false,
		startSuggestion: 2,
		maxSuggestionWidth: "32rem",
		width: "100%",
	});
	const fill = (list: ContactResponse[], text: string) => {
		input.destroySuggestionItems();
		for (const c of list) {
			input.addSuggestionItem(new SuggestionItem({ key: c.id, text: c.name, description: [c.customerNumber, c.city].filter(Boolean).join(", ") }));
		}
		if (text.trim().length >= 2 && !list.some((c) => c.name.toLowerCase() === text.trim().toLowerCase())) {
			input.addSuggestionItem(new SuggestionItem({ key: CUSTOMER_NEW, text: `„${text.trim()}“ als neuen Kunden anlegen`, icon: "sap-icon://add" }));
		}
	};
	input.attachSuggest((event) => {
		const text = String(event.getParameter("suggestValue") ?? "");
		clearTimeout(timer);
		timer = setTimeout(async () => {
			try {
				fill(await get<ContactResponse[]>("contacts", { search: text.trim(), limit: 10 }), text);
				input.setFilterSuggests(false);
			} catch {
				fill([], text);
			}
		}, 150);
	});
	input.attachSuggestionItemSelected(async (event) => {
		const item = event.getParameter("selectedItem") as SuggestionItem | null;
		if (!item) return;
		if (item.getKey() === CUSTOMER_NEW) {
			const name = item.getText().replace(/^„/, "").replace(/“ als neuen Kunden anlegen$/, "");
			input.setBusy(true);
			try {
				const contact = await createCustomerChecked<ContactResponse>({ id: uuidv7(), kind: "person", name });
				selected = contact.id;
				input.setValue(contact.name);
				input.setValueState(ValueState.Success);
				input.setValueStateText("Neuer Kunde angelegt");
				onChange?.(selected);
			} catch (error) {
				input.setValueState(ValueState.Error);
				input.setValueStateText(problemMessage(error));
			} finally {
				input.setBusy(false);
			}
			return;
		}
		selected = item.getKey();
		input.setValue(item.getText());
		input.setValueState(ValueState.None);
		onChange?.(selected);
	});
	input.attachLiveChange(() => {
		if (selected) {
			selected = null;
			input.setValueState(ValueState.None);
			onChange?.(null);
		}
	});
	return {
		control: input,
		read: () => (input.getValue().trim() ? selected : null),
		write: (v) => {
			selected = (v as string | null) ?? null;
			if (!selected) input.setValue("");
		},
	};
}

/** Bauakte suchen (Nummer, Bauvorhaben, Ort). */
export function bauakteInput(id: string, initialId: string | null, initialText: string | undefined, onChange?: (id: string | null) => void): {
	control: Input; read: () => string | null; write: (v: unknown) => void;
} {
	let selected: string | null = initialId;
	let timer: ReturnType<typeof setTimeout> | undefined;
	const input = new Input(id, {
		value: literal(initialText),
		placeholder: "Nummer oder Bauvorhaben eingeben",
		showSuggestion: true,
		filterSuggests: false,
		startSuggestion: 2,
		maxSuggestionWidth: "32rem",
		width: "100%",
	});
	input.attachSuggest((event) => {
		const text = String(event.getParameter("suggestValue") ?? "");
		clearTimeout(timer);
		timer = setTimeout(async () => {
			const page = await get<BauaktePage>("bauakten", { search: text.trim(), limit: 10 }).catch(() => ({ items: [] }));
			input.destroySuggestionItems();
			for (const b of page.items) {
				input.addSuggestionItem(new SuggestionItem({ key: b.id, text: `${b.number ?? "neu"}, ${b.title}`, description: b.city ?? "" }));
			}
		}, 150);
	});
	input.attachSuggestionItemSelected((event) => {
		const item = event.getParameter("selectedItem") as SuggestionItem | null;
		if (!item) return;
		selected = item.getKey();
		input.setValue(item.getText());
		onChange?.(selected);
	});
	input.attachLiveChange(() => {
		if (selected) {
			selected = null;
			onChange?.(null);
		}
	});
	return { control: input, read: () => (input.getValue().trim() ? selected : null), write: (v) => { selected = (v as string | null) ?? null; } };
}

let counter = 0;

function build(field: Field, initial: unknown, prefix: string, handle: () => FormHandle): Bound {
	const id = `${prefix}-${field.key}`;
	const type = field.type ?? "text";
	const notify = (value: unknown) => field.onChange?.(value, handle());
	switch (type) {
		case "textarea": {
			const c = new TextArea(id, { value: literal(initial as string), rows: field.rows ?? 3, width: "100%", placeholder: field.placeholder,
				maxLength: field.maxLength ?? 0, showExceededText: !!field.maxLength, growing: true, growingMaxLines: Math.max(12, field.rows ?? 3) });
			return { field, control: c, read: () => c.getValue().trim(), write: (v) => c.setValue((v as string) ?? "") };
		}
		case "number":
		case "integer": {
			const format = (v: unknown) => (v === null || v === undefined || v === "" ? "" : Number(v).toLocaleString("de-DE", { maximumFractionDigits: 3, useGrouping: false }));
			const c = new Input(id, { value: literal(format(initial)), placeholder: field.placeholder, description: field.unit, fieldWidth: field.unit ? "75%" : "100%",
				width: "100%", type: "Text", textAlign: "End" });
			c.attachChange(() => notify(parseNumber(c.getValue())));
			return { field, control: c, read: () => parseNumber(c.getValue()), write: (v) => c.setValue(format(v)) };
		}
		case "date": {
			const c = new DatePicker(id, { value: (initial as string) ?? "", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", width: "100%",
				placeholder: field.placeholder ?? "TT.MM.JJJJ" });
			c.attachChange(() => notify(c.getValue()));
			return { field, control: c, read: () => c.getValue() || null, write: (v) => c.setValue((v as string) ?? "") };
		}
		case "time": {
			const c = new TimePicker(id, { value: (initial as string) ?? "", valueFormat: "HH:mm:ss", displayFormat: "HH:mm", minutesStep: 5, width: "100%",
				placeholder: field.placeholder ?? "HH:MM", support2400: false });
			return { field, control: c, read: () => c.getValue() || null, write: (v) => c.setValue((v as string) ?? "") };
		}
		case "select": {
			const c = new Select(id, { selectedKey: (initial as string) ?? "", width: "100%", forceSelection: false });
			if (!field.required) c.addItem(new Item({ key: "", text: field.placeholder ?? "–" }));
			// Farbauswahl (Schlüssel = #RRGGBB): Farbpunkt in jedem Eintrag und im gewählten Wert.
			const colors = (field.options ?? []).length > 0 && (field.options ?? []).every((o) => /^#[0-9a-f]{6}$/i.test(o.key));
			for (const o of field.options ?? []) {
				const item = new ListItem({ key: o.key, text: o.text, additionalText: o.additionalText });
				if (colors) item.addCustomData(new CustomData({ key: "dot", value: o.key, writeToDom: true }));
				c.addItem(item);
			}
			if (colors) {
				colorDots((field.options ?? []).map((o) => o.key));
				c.addStyleClass("eoColorSelect");
				const paint = () => (c.getDomRef() as HTMLElement | null)?.style.setProperty("--eoDot", c.getSelectedKey() || "transparent");
				c.addEventDelegate({ onAfterRendering: paint });
				c.attachChange(paint);
			}
			c.setSelectedKey((initial as string) ?? "");
			c.attachChange(() => notify(c.getSelectedKey() || null));
			return { field, control: c, read: () => c.getSelectedKey() || null, write: (v) => c.setSelectedKey((v as string) ?? "") };
		}
		case "combo": {
			// Mit Optionen: Auswahl liefert den Schlüssel (Person, Rolle …); nur Vorschläge: freier Text.
			const keyed = !!field.options && field.options.some((o) => o.key !== o.text);
			const c = new ComboBox(id, { width: "100%", placeholder: field.placeholder });
			for (const o of field.options ?? (field.suggestions ?? []).map((s): Option => ({ key: s, text: s }))) {
				c.addItem(new ListItem({ key: o.key, text: o.text, additionalText: o.additionalText }));
			}
			const read = () => {
				if (!keyed) return c.getValue().trim();
				return c.getSelectedKey() || field.options?.find((o) => o.text === c.getValue().trim())?.key || "";
			};
			const write = (v: unknown) => (keyed ? c.setSelectedKey((v as string) ?? "") : c.setValue((v as string) ?? ""));
			write(initial);
			c.attachChange(() => notify(read()));
			return { field, control: c, read, write };
		}
		case "color": {
			// Farbpunkte wie im Kalender; ohne Pflicht ein erster Punkt „ohne eigene Farbe“ (Text aus placeholder).
			const c = new ColorDots(id, { selectedKey: (initial as string) ?? "", label: field.label ?? "Farbe",
				noneText: field.required ? "" : field.placeholder ?? "Ohne eigene Farbe",
				colors: field.options?.length ? field.options : undefined });
			c.attachEvent("change", () => notify(c.getSelected() || null));
			return { field, control: c, read: () => c.getSelected() || null, write: (v) => c.setProperty("selectedKey", (v as string) ?? "") };
		}
		case "multi": {
			const c = new MultiComboBox(id, { width: "100%", placeholder: field.placeholder, showSelectAll: false,
				showSecondaryValues: (field.options ?? []).some((o) => !!o.additionalText) });
			for (const o of field.options ?? []) c.addItem(new ListItem({ key: o.key, text: o.text, additionalText: o.additionalText }));
			c.setSelectedKeys((initial as string[]) ?? []);
			c.attachSelectionFinish(() => notify(c.getSelectedKeys()));
			return { field, control: c, read: () => c.getSelectedKeys(), write: (v) => c.setSelectedKeys((v as string[]) ?? []) };
		}
		case "phones":
		case "emails":
			return listField(id, field, initial, notify);
				case "switch": {
			const c = new Switch(id, { state: !!initial, customTextOn: " ", customTextOff: " " });
			c.attachChange(() => notify(c.getState()));
			return { field, control: c, read: () => c.getState(), write: (v) => c.setState(!!v) };
		}
		case "checkbox": {
			const c = new CheckBox(id, { selected: !!initial, text: field.placeholder });
			c.attachSelect(() => notify(c.getSelected()));
			return { field, control: c, read: () => c.getSelected(), write: (v) => c.setSelected(!!v) };
		}
		case "checks": {
			// Mehrere Kästchen nebeneinander (z. B. Wochentage); Wert: Schlüssel der angehakten Kästchen.
			const boxes = (field.options ?? []).map((o) => new CheckBox(`${id}-${o.key}`, { text: o.text, tooltip: o.additionalText,
				selected: ((initial as string[]) ?? []).includes(o.key) }).data("key", o.key));
			const read = () => boxes.filter((b) => b.getSelected()).map((b) => String(b.data("key")));
			for (const b of boxes) b.attachSelect(() => notify(read()));
			const c = new HBox(id, { items: boxes, wrap: "Wrap", renderType: "Bare" }).addStyleClass("eoChecks");
			return { field, control: c, read, write: (v) => { for (const b of boxes) b.setSelected(((v as string[]) ?? []).includes(String(b.data("key")))); } };
		}
		case "segmented": {
			const c = new SegmentedButton(id, { selectedKey: (initial as string) ?? field.options?.[0]?.key, width: "auto" });
			for (const o of field.options ?? []) c.addItem(new SegmentedButtonItem({ key: o.key, text: o.text }));
			c.setSelectedKey((initial as string) ?? field.options?.[0]?.key ?? "");
			c.attachSelectionChange(() => notify(c.getSelectedKey()));
			return { field, control: c, read: () => c.getSelectedKey(), write: (v) => c.setSelectedKey(v as string) };
		}
		case "customer": {
			const b = customerInput(id, (initial as string) ?? null, field.displayText, (v) => notify(v));
			return { field, ...b };
		}
		case "bauakte": {
			const b = bauakteInput(id, (initial as string) ?? null, field.displayText, (v) => notify(v));
			return { field, ...b };
		}
		case "section": {
			// sap.ui.core.Title beginnt in der SimpleForm eine neue Gruppe mit Überschrift über die volle Breite;
			// sap.m.Title würde wie ein Feld neben das vorige Feld gesetzt.
			const c = new CoreTitle(id, { text: field.label });
			return { field, control: c as unknown as Control, read: () => undefined, write: () => undefined };
		}
		case "info": {
			const c = new Text(id).setText(field.help ?? field.label ?? "");
			c.addStyleClass("sapUiTinyMarginBottom");
			return { field, control: c, read: () => undefined, write: () => undefined };
		}
		default: {
			const c = new Input(id, {
				placeholder: field.placeholder, width: "100%", editable: field.editable ?? true,
				type: type === "email" ? "Email" : type === "password" ? "Password" : "Text", maxLength: field.maxLength ?? 0,
				showSuggestion: !!field.suggestions?.length, startSuggestion: 0,
			});
			// Wert per Setter: „{NNNN}“ o. Ä. würde im Konstruktor als Bindung ausgewertet.
			c.setValue((initial as string) ?? "");
			for (const s of field.suggestions ?? []) c.addSuggestionItem(new Item({ key: s, text: s }));
			c.attachChange(() => notify(c.getValue()));
			if (field.editable === false) {
				// Schreibgeschützt (z. B. Nummern aus dem Nummernkreis): ein schreibgeschütztes Input zeigt keinen Platzhalter,
				// daher steht „wird automatisch vergeben“ als Anzeigewert; gelesen wird immer der eigentliche Wert.
				let value = (initial as string | null | undefined) ?? "";
				const show = () => c.setValue(value || field.placeholder || "");
				show();
				return { field, control: c, read: () => value.trim(), write: (v) => { value = (v as string) ?? ""; show(); } };
			}
			return { field, control: c, read: () => c.getValue().trim(), write: (v) => c.setValue((v as string) ?? "") };
		}
	}
}

function check(bound: Bound, values: Record<string, unknown>): string | null {
	const { field } = bound;
	const value = values[field.key];
	const type = field.type ?? "text";
	if (["section", "info", "switch", "checkbox", "segmented"].includes(type)) return null;
	const empty = value === null || value === undefined || value === "" || (Array.isArray(value) && value.length === 0);
	if (field.required && empty) {
		return `Bitte „${field.label}“ angeben.`;
	}
	if ((type === "number" || type === "integer") && typeof value === "number" && Number.isNaN(value)) {
		return "Bitte eine Zahl eingeben (z. B. 42,5).";
	}
	if (type === "integer" && typeof value === "number" && !Number.isInteger(value)) {
		return "Bitte eine ganze Zahl eingeben.";
	}
	if (typeof value === "number" && field.min !== undefined && value < field.min) return `Mindestens ${field.min}.`;
	if (typeof value === "number" && field.max !== undefined && value > field.max) return `Höchstens ${field.max}.`;
	if (type === "email" && typeof value === "string" && value && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value)) {
		return "Bitte eine gültige E-Mail-Adresse angeben.";
	}
	return field.validate?.(value, values) ?? null;
}

/** Öffnet den Dialog; liefert das Ergebnis von `submit` oder `null` bei Abbruch. */
export function openForm<T>(spec: FormSpec<T>): Promise<T | null> {
	const prefix = `form${++counter}`;
	const bound: Bound[] = [];
	const handle: FormHandle = {
		get: (key) => bound.find((b) => b.field.key === key)?.read(),
		set: (key, value) => bound.find((b) => b.field.key === key)?.write(value),
		control: (key) => bound.find((b) => b.field.key === key)?.control,
	};
	const form = new SimpleForm({
		editable: true,
		layout: "ResponsiveGridLayout",
		labelSpanXL: 4, labelSpanL: 4, labelSpanM: 4, labelSpanS: 12,
		columnsXL: spec.large ? 2 : 1, columnsL: spec.large ? 2 : 1, columnsM: 1,
		singleContainerFullSize: !spec.large,
	});
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	strip.addStyleClass("sapUiSmallMarginBottom");
	const warnings = new MessageStrip({ type: "Warning", showIcon: true, visible: false });
	warnings.data("role", "status", true);
	if (spec.intro) {
		form.addContent(new Text().setText(spec.intro).addStyleClass("sapUiSmallMarginBottom"));
	}
	const parts = new Map<string, Control[]>();
	for (const field of spec.fields) {
		const b = build(field, spec.initial?.[field.key], prefix, () => handle);
		bound.push(b);
		if (field.type === "section") {
			form.addContent(b.control);
			continue;
		}
		const own: Control[] = [];
		if (field.label && field.type !== "info") {
			own.push(new Label({ text: field.label, labelFor: b.control, required: !!field.required }));
		}
		if (field.help && field.type !== "info") {
			// Hinweis unter dem Feld statt daneben: das Feld behält die volle Breite.
			own.push(new VBox({ width: "100%", items: [b.control, new Text().setText(field.help).addStyleClass("eoHelpText")] }));
		} else {
			own.push(b.control);
		}
		for (const c of own) form.addContent(c);
		parts.set(field.key, own);
	}
	// Abhängige Felder (visibleWhen) nur zeigen, solange ihr Schalter an ist.
	for (const b of bound.filter((x) => x.field.visibleWhen)) {
		const owner = bound.find((x) => x.field.key === b.field.visibleWhen);
		if (!owner) continue;
		const apply = () => { for (const c of parts.get(b.field.key) ?? []) c.setVisible(owner.read() === true); };
		const control = owner.control as Control & { attachChange?: (f: () => void) => void; attachSelect?: (f: () => void) => void };
		if (owner.control instanceof Switch) owner.control.attachChange(apply);
		else if (owner.control instanceof CheckBox) owner.control.attachSelect(apply);
		else control.attachChange?.(apply);
		apply();
	}

	return new Promise<T | null>((resolve) => {
		let done = false;
		let cancelRef: Button | null = null;
		let guard: DiscardGuard | null = null;
		const submit = new Button({
			text: spec.submitText ?? "Speichern",
			type: spec.danger ? "Reject" : "Emphasized",
			press: async () => {
				const values: Record<string, unknown> = {};
				for (const b of bound) values[b.field.key] = b.read();
				let firstError: string | null = null;
				for (const b of bound) {
					const message = check(b, values);
					const control = b.control as unknown as InputBase;
					if (typeof control.setValueState === "function") {
						control.setValueState(message ? ValueState.Error : ValueState.None);
						control.setValueStateText(message ?? "");
					}
					firstError ??= message;
				}
				if (firstError) {
					strip.setText(firstError);
					strip.setVisible(true);
					return;
				}
				dialog.setBusy(true);
				strip.setVisible(false);
				try {
					const result = await spec.submit(values, {
						dialog,
						warn: (messages, saved = true) => {
							warnings.setText(`Hinweise: ${messages.join(" ")}`);
							warnings.setVisible(messages.length > 0);
							// Bereits gespeichert: „Abbrechen“ würde nichts mehr verwerfen.
							if (messages.length > 0 && saved) {
								cancelRef?.setText("Schließen");
								guard?.saved();
							}
						},
					});
					if (result === KEEP_OPEN) return;
					done = true;
					dialog.close();
					resolve(result as T);
				} catch (error) {
					strip.setText(problemMessage(error));
					strip.setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			},
		});
		const dialog = new Dialog({
			title: spec.title,
			...(spec.large ? largeDialogSize(window.innerWidth) : { contentWidth: spec.width ?? "36rem" }),
			resizable: true,
			draggable: true,
			content: [strip, form, warnings],
			afterClose: () => {
				dialog.destroy();
				if (!done) resolve(null);
			},
		});
		for (const control of spec.extra?.(dialog) ?? []) dialog.addContent(control);
		const left = spec.leftButton?.(dialog);
		if (left) dialog.addButton(left);
		if (!spec.readOnly) dialog.addButton(submit);
		const cancel = new Button({ text: spec.readOnly ? "Schließen" : "Abbrechen", press: () => (guard ? guard.cancel() : dialog.close()) });
		dialog.addButton(cancel);
		cancelRef = cancel;
		// Versehentliches Abbrechen oder Escape kostet keine Eingaben mehr.
		if (!spec.readOnly && !spec.danger) guard = guardDiscard(dialog, () => snapshotOf(bound.map((b) => b.read())));
		dialog.addStyleClass("sapUiContentPadding");
		// Strg+Enter speichert, wie in der Telefon-Schnellerfassung.
		dialog.attachBrowserEvent("keydown", (event: KeyboardEvent) => {
			if (event.ctrlKey && event.key === "Enter") {
				event.preventDefault();
				submit.firePress();
			}
		});
		dialog.open();
	});
}

/** Einfache Abfrage eines Textes (z. B. Stornogrund). */
export function prompt(title: string, label: string, options: { submitText?: string; danger?: boolean; required?: boolean; initial?: string; intro?: string; rows?: number } = {}): Promise<string | null> {
	return openForm<string>({
		title, intro: options.intro, submitText: options.submitText, danger: options.danger,
		fields: [{ key: "value", label, type: options.rows ? "textarea" : "text", rows: options.rows, required: options.required ?? true }],
		initial: { value: options.initial ?? "" },
		submit: async (values) => String(values.value ?? ""),
	});
}

/** Telefonarten für Listenfelder „phones“. */
export const phoneKinds: Option[] = [
	{ key: "mobile", text: "Mobil" }, { key: "landline", text: "Festnetz" }, { key: "office", text: "Büro" },
	{ key: "fax", text: "Fax" }, { key: "private", text: "Privat" },
];

/** Listenfeld für eigene Dialoge (Kundenanlage): Telefonnummern bzw. E-Mail-Adressen mit Art und Bezeichnung. */
export function contactListField(id: string, type: "phones" | "emails", initial: unknown, notify: (v: unknown) => void):
	{ control: Control; read: () => unknown; write: (v: unknown) => void } {
	return listField(id, { key: type, type }, initial, notify);
}

/** Mehrere Telefonnummern (Art, Nummer, Bezeichnung) bzw. E-Mail-Adressen (Adresse, Bezeichnung) mit Hinzufügen/Entfernen. */
function listField(id: string, field: Field, initial: unknown, notify: (v: unknown) => void): Bound {
	const phones = field.type === "phones";
	type Row = { kind?: string; value: string; label: string };
	const box = new VBox(id, { width: "100%" });
	const rows: { row: Row; kind?: Select; value: Input; label: Input; line: HBox }[] = [];
	const read = () => rows.map((r) => ({ kind: r.kind?.getSelectedKey(), value: r.value.getValue().trim(), label: r.label.getValue().trim() }))
		.filter((r) => r.value)
		.map((r) => phones ? { kind: r.kind || "landline", number: r.value, label: r.label || null } : { address: r.value, label: r.label || null });
	const add = (row: Row) => {
		const n = rows.length + 1;
		const kind = phones ? new Select({ selectedKey: row.kind ?? "mobile", width: "7.5rem", tooltip: `Art ${n}` }) : undefined;
		for (const o of phones ? phoneKinds : []) kind!.addItem(new Item({ key: o.key, text: o.text }));
		const value = new Input({ value: literal(row.value), width: "100%", type: phones ? "Tel" : "Email", maxLength: phones ? 50 : 320,
			placeholder: phones ? `Nummer ${n}` : `E-Mail ${n}`, liveChange: () => notify(read()) });
		const name = new InvisibleText({ text: `${phones ? "Telefonnummer" : "E-Mail-Adresse"} ${n}` });
		value.addAriaLabelledBy(name);
		const label = new Input({ value: row.label, width: "9rem", maxLength: 50, placeholder: "Bezeichnung", tooltip: `Bezeichnung ${n} (optional, z. B. Büro)` });
		const line = new HBox({ alignItems: "Center", width: "100%", renderType: "Bare", wrap: "Wrap" }).addStyleClass("eoContactRow");
		const entry = { row, kind, value, label, line };
		const remove = new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: `${phones ? "Nummer" : "Adresse"} entfernen`,
			press: () => { rows.splice(rows.indexOf(entry), 1); box.removeItem(line); line.destroy(); notify(read()); } });
		// Zwei Gruppen je Zeile: [Art · Nummer/Adresse] und [Bezeichnung · Entfernen]. Passt beides nicht nebeneinander
		// (schmale Dialoge), rutscht die zweite Gruppe geschlossen in die nächste Zeile – vorher brach jedes Feld einzeln
		// um und die Bezeichnung stand verloren eingerückt unter der Nummer, das Entfernen-Kreuz allein darunter.
		const main = new HBox({ alignItems: "Center", renderType: "Bare" }).addStyleClass("eoNoWrap")
			.setLayoutData(new FlexItemData({ growFactor: 1, shrinkFactor: 1, baseSize: "14rem" }));
		if (kind) main.addItem(kind.addStyleClass("sapUiTinyMarginEnd").setLayoutData(new FlexItemData({ shrinkFactor: 0 })));
		value.setLayoutData(new FlexItemData({ growFactor: 1, shrinkFactor: 1, baseSize: "0" }));
		main.addItem(name).addItem(value);
		const extra = new HBox({ alignItems: "Center", renderType: "Bare" }).addStyleClass("eoNoWrap")
			.setLayoutData(new FlexItemData({ shrinkFactor: 0 }));
		extra.addItem(label).addItem(remove);
		line.addItem(main).addItem(extra);
		rows.push(entry);
		box.insertItem(line, rows.length - 1);
	};
	box.addItem(new Button({ text: phones ? "Nummer hinzufügen" : "E-Mail hinzufügen", icon: "sap-icon://add", type: "Transparent",
		press: () => add({ value: "", label: "" }) }));
	const write = (v: unknown) => {
		for (const r of rows.splice(0)) { box.removeItem(r.line); r.line.destroy(); }
		const list = (v as { kind?: string; number?: string; address?: string; label?: string | null }[] | null) ?? [];
		for (const x of list) add({ kind: x.kind, value: (phones ? x.number : x.address) ?? "", label: x.label ?? "" });
		if (rows.length === 0) add({ value: "", label: "" });
	};
	write(initial);
	return { field, control: box, read, write };
}

/** CSS-Regeln für Farbpunkte in Auswahllisten (einmal je Farbe). */
const dotted = new Set<string>();
function colorDots(colors: string[]): void {
	const fresh = colors.map((c) => c.toLowerCase()).filter((c) => !dotted.has(c));
	if (fresh.length === 0) return;
	const style = document.createElement("style");
	style.textContent = fresh.map((c) => `li[data-dot="${c}" i]::before { background: ${c}; }`).join("\n");
	document.head.append(style);
	for (const c of fresh) dotted.add(c);
}
