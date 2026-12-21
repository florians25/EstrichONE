/**
 * Bestellungen: Erfassen und Bearbeiten (auch Schnellbestellung aus der Bauakte), Artikelauswahl je nach Einstellung
 * (Lexware Office, Materialstamm oder beides), Bestellen mit PDF-Vorschau und E-Mail an den Lieferanten (PDF im Anhang),
 * Wareneingang. Die Ansicht einer Bestellung ist die Objektseite /bestellungen/:id.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Input from "sap/m/Input";
import TextArea from "sap/m/TextArea";
import Label from "sap/m/Label";
import Select from "sap/m/Select";
import ComboBox from "sap/m/ComboBox";
import DatePicker from "sap/m/DatePicker";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Text from "sap/m/Text";
import Title from "sap/m/Title";
import ObjectIdentifier from "sap/m/ObjectIdentifier";
import MessageStrip from "sap/m/MessageStrip";
import OverflowToolbar from "sap/m/OverflowToolbar";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import SelectDialog from "sap/m/SelectDialog";
import StandardListItem from "sap/m/StandardListItem";
import CheckBox from "sap/m/CheckBox";
import FlexBox from "sap/m/FlexBox";
import HBox from "sap/m/HBox";
import VBox from "sap/m/VBox";
import Icon from "sap/ui/core/Icon";
import Item from "sap/ui/core/Item";
import HTML from "sap/ui/core/HTML";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import JSONModel from "sap/ui/model/json/JSONModel";
import Filter from "sap/ui/model/Filter";
import FilterOperator from "sap/ui/model/FilterOperator";
import EventBus from "sap/ui/core/EventBus";
import { formTitle } from "./formLayout";
import { showToast } from "./toast";
import { get, post, problemMessage, put } from "./api";
import { senderField } from "./customerMail";
import { bauakteInput } from "./forms";
import { money, parseNumber, quantity } from "./format";
import { uuidv7 } from "./ids";
import { deliveryWindows, units } from "./labels";
import type {
	CompanyResponse, DeliveryTarget, OrderArticle, OrderCatalogResponse, OrderMailDraft, OrderResponse, SendOrderResponse,
} from "./models";
import { navTo } from "./navigation";
import { escape, sourceText } from "./orders";

export interface LineDraft {
	id: string;
	materialId: string | null;
	catalogItemId: string | null;
	articleNumber: string;
	description: string;
	quantity: string;
	unit: string;
	unitPrice: string;
	/** lexware, material oder free (Anzeige). */
	source: "lexware" | "material" | "free";
}

/** Vorbelegte Bauakte (Schnellbestellung): Nummer, Bezeichnung und Baustellenadresse. */
export interface OrderBauakte {
	id: string;
	label: string;
	address?: string;
}

export type OrderEditing =
	| { order: OrderResponse }
	| { order: null; bauakte?: OrderBauakte; lines?: Omit<LineDraft, "id" | "catalogItemId" | "articleNumber" | "source">[] };

let company: Promise<CompanyResponse | null> | null = null;
export function loadCompany(): Promise<CompanyResponse | null> {
	company ??= get<CompanyResponse>("company").catch(() => null);
	return company;
}
export function resetCompany(): void {
	company = null;
}

let catalog: { at: number; data: Promise<OrderCatalogResponse> } | null = null;
/** Lieferanten und Artikel für Bestellungen (eine Minute zwischengespeichert). */
export function loadOrderCatalog(force = false): Promise<OrderCatalogResponse> {
	if (force || !catalog || Date.now() - catalog.at > 60_000) {
		const data = get<OrderCatalogResponse>("material-orders/catalog");
		catalog = { at: Date.now(), data };
		data.catch(() => { catalog = null; });
	}
	return catalog.data;
}

/** Zugänglicher Name einer Eingabe in einer Tabellenzeile (Bildschirmleser und Tests); gilt nach jedem Rendern. */
function named<T extends Input | ComboBox>(control: T, label: string): T {
	control.addEventDelegate({ onAfterRendering: () => {
		const input = control.getDomRef()?.querySelector("input");
		// Die Spaltenüberschrift (aria-labelledby) hätte Vorrang; je Zeile zählt der genaue Name.
		input?.removeAttribute("aria-labelledby");
		input?.setAttribute("aria-label", label);
	} });
	return control;
}

const fmt = (v: number | null | undefined) => (v === null || v === undefined ? "" : v.toLocaleString("de-DE", { maximumFractionDigits: 3, useGrouping: false }));
export const ordersChanged = () => EventBus.getInstance().publish("estrichone", "ordersChanged");

/** Objektseite einer Bestellung öffnen. */
export function openOrder(id: string): void {
	navTo(`/bestellungen/${id}`);
}


/** Artikel suchen (Name, Artikelnummer, Lieferant) und mehrere auf einmal übernehmen. */
export function pickArticles(articles: OrderArticle[], supplierId: string | null): Promise<OrderArticle[]> {
	const sorted = [...articles].sort((a, b) => Number(b.supplierId === supplierId && !!supplierId) - Number(a.supplierId === supplierId && !!supplierId)
		|| a.name.localeCompare(b.name, "de"));
	const model = new JSONModel({ items: sorted.map((a) => ({
		...a,
		info: a.source === "lexware" ? "Lexware Office" : "Materialstamm",
		description: [a.articleNumber ? `Art.-Nr. ${a.articleNumber}` : null, `je ${a.unit}`, a.supplierName, a.price != null ? `${money(a.price)} netto` : null]
			.filter(Boolean).join(", "),
	})) });
	model.setSizeLimit(5000);
	return new Promise((resolve) => {
		let done = false;
		const dialog = new SelectDialog({
			title: "Artikel suchen", multiSelect: true, rememberSelections: false, growing: true, growingThreshold: 100, contentWidth: "40rem",
			noDataText: "Keine Artikel gefunden. Suchen Sie nach Bezeichnung, Artikelnummer oder Lieferant.",
			search: (event) => {
				const value = String(event.getParameter("value") ?? "").trim();
				const binding = dialog.getBinding("items") as unknown as { filter: (f: Filter[]) => void };
				binding.filter(value ? [new Filter({ filters: [
					new Filter("name", FilterOperator.Contains, value), new Filter("articleNumber", FilterOperator.Contains, value),
					new Filter("supplierName", FilterOperator.Contains, value),
				], and: false })] : []);
			},
			confirm: (event) => {
				done = true;
				const items = (event.getParameter("selectedItems") ?? []) as StandardListItem[];
				resolve(items.map((i) => i.getBindingContext()?.getObject() as OrderArticle));
				dialog.destroy();
			},
			cancel: () => {
				done = true;
				resolve([]);
				dialog.destroy();
			},
		});
		dialog.setModel(model);
		dialog.bindAggregation("items", { path: "/items", template: new StandardListItem({ title: "{name}", description: "{description}", info: "{info}",
			icon: "{= ${source} === 'lexware' ? 'sap-icon://tag' : 'sap-icon://product' }" }) });
		dialog.attachEvent("afterClose", () => { if (!done) resolve([]); });
		dialog.open("");
	});
}

export interface EditorResult {
	order: OrderResponse;
	/** „Weiter zur Vorschau“: danach Bestellen mit PDF-Vorschau. */
	preview: boolean;
}

/** Bestellung erfassen oder bearbeiten. Aus der Bauakte mit Baustelle als Lieferadresse und „Weiter zur Vorschau“. */
export async function openOrderEditor(editing: OrderEditing): Promise<EditorResult | null> {
	const cat = await loadOrderCatalog(true);
	const o = editing.order;
	const preset = editing.order === null ? editing.bauakte : undefined;
	const allowFree = cat.allowFreeLines;
	const blank = (): LineDraft => ({ id: uuidv7(), materialId: null, catalogItemId: null, articleNumber: "", description: "", quantity: "", unit: "Sack", unitPrice: "", source: "free" });
	const model = new JSONModel({
		lines: (o
			? o.lines.map((l) => ({ id: l.id, materialId: l.materialId, catalogItemId: l.catalogItemId ?? null, articleNumber: l.articleNumber ?? "", description: l.description,
				quantity: fmt(l.quantity), unit: l.unit, unitPrice: fmt(l.unitPrice), source: l.source ?? (l.materialId ? "material" : "free") }))
			: (editing.lines ?? []).map((l) => ({ ...l, id: uuidv7(), catalogItemId: null, articleNumber: "", source: l.materialId ? "material" : "free" }))) as LineDraft[],
		total: "",
		target: (o?.deliveryTarget ?? (o ? (o.bauakteId ? "site" : "other") : preset ? "site" : "warehouse")) as DeliveryTarget,
		hasBauakte: !!(o?.bauakteId ?? preset?.id),
		siteAddress: preset?.address ?? (o?.deliveryTarget === "site" ? [o.deliveryStreet, [o.deliveryPostalCode, o.deliveryCity].filter(Boolean).join(" ")].filter(Boolean).join(", ") : ""),
		warehouse: [cat.warehouse.name, cat.warehouse.street, [cat.warehouse.postalCode, cat.warehouse.city].filter(Boolean).join(" "),
			cat.warehouse.hours ? `Warenannahme ${cat.warehouse.hours}` : null].filter(Boolean).join(", "),
	});
	model.setSizeLimit(1000);
	const supplierItems = cat.suppliers.map((s) => new Item({ key: s.id, text: s.name }));
	if (o && !cat.suppliers.some((s) => s.id === o.supplierId)) supplierItems.push(new Item({ key: o.supplierId, text: o.supplierName }));
	const supplier = new Select({ width: "100%", forceSelection: false, items: [new Item({ key: "", text: "Lieferant wählen" }), ...supplierItems],
		selectedKey: o?.supplierId ?? (cat.suppliers.length === 1 ? cat.suppliers[0].id : "") });
	const supplierNotes = new MessageStrip({ type: "Information", showIcon: true, visible: false });
	const showNotes = () => {
		const s = cat.suppliers.find((x) => x.id === supplier.getSelectedKey());
		supplierNotes.setText(s?.orderNotes ? `${s.name}: ${s.orderNotes}` : "");
		supplierNotes.setVisible(!!s?.orderNotes);
	};
	supplier.attachChange(showNotes);
	showNotes();
	const reference = new Input({ value: o?.supplierReference ?? "", width: "100%", maxLength: 100, placeholder: "z. B. Angebotsnummer des Lieferanten" });
	const bauakte = bauakteInput(`orderBauakte${Date.now()}`, o?.bauakteId ?? preset?.id ?? null,
		o?.bauakteId ? `${o.bauakteNumber ?? "neu"}, ${o.bauakteTitle}` : preset?.label, (id) => {
			model.setProperty("/hasBauakte", !!id);
			model.setProperty("/siteAddress", "");
			if (!id && model.getProperty("/target") === "site") model.setProperty("/target", "warehouse");
		});
	const date = new DatePicker({ valueFormat: "yyyy-MM-dd", displayFormat: "EE, dd.MM.yyyy", value: o?.deliveryDate ?? "", placeholder: "nach Absprache", width: "100%" });
	const time = new ComboBox({ value: o?.deliveryTime ?? "", width: "100%", items: deliveryWindows.map((w) => new Item({ key: w, text: w })) });
	const shipping = new ComboBox({ value: o?.shippingMethod ?? "", width: "100%", items: cat.shippingMethods.map((w) => new Item({ key: w, text: w })) });
	const target = new SegmentedButton({ selectedKey: "{o>/target}", width: "100%", items: [
		new SegmentedButtonItem({ key: "site", text: "Baustelle", icon: "sap-icon://building", enabled: "{o>/hasBauakte}" }),
		new SegmentedButtonItem({ key: "warehouse", text: "Lager", icon: "sap-icon://retail-store" }),
		new SegmentedButtonItem({ key: "other", text: "Andere Adresse", icon: "sap-icon://map" }),
	] });
	const fixedAddress = new Text({ text: "{= ${o>/target} === 'site' ? (${o>/siteAddress} || 'Adresse der Baustelle aus der Bauakte') : ${o>/warehouse} }",
		visible: "{= ${o>/target} !== 'other' }" });
	const other = "{= ${o>/target} === 'other' }";
	const street = new Input({ value: o?.deliveryTarget === "other" ? o.deliveryStreet ?? "" : "", width: "100%", visible: other });
	const postal = new Input({ value: o?.deliveryTarget === "other" ? o.deliveryPostalCode ?? "" : "", width: "100%", visible: other });
	const city = new Input({ value: o?.deliveryTarget === "other" ? o.deliveryCity ?? "" : "", width: "100%", visible: other });
	const contact = new Input({ value: o?.siteContact ?? "", placeholder: "leer = Ansprechpartner der Bauakte", width: "100%" });
	const notes = new TextArea({ value: o?.notes ?? "", rows: 3, width: "100%", placeholder: "z. B. Anfahrt nur über Hofeinfahrt, Kran nötig" });

	const recalc = () => {
		const lines = model.getProperty("/lines") as LineDraft[];
		let total = 0;
		let complete = true;
		for (const l of lines) {
			const q = parseNumber(l.quantity);
			const p = parseNumber(l.unitPrice);
			if (q && p !== null && !Number.isNaN(p)) total += q * p;
			else complete = false;
		}
		model.setProperty("/total", total > 0 ? `${complete ? "Summe netto" : "Summe netto der Positionen mit Preis"} ${money(total)}` : "");
	};

	const table = new Table({
		width: "100%",
		noDataText: cat.source === "lexware" ? "Noch keine Positionen. Fügen Sie Artikel aus Lexware Office hinzu." : "Noch keine Positionen. Fügen Sie Artikel hinzu.",
		columns: [
			new Column({ header: new Text({ text: "Artikel", wrapping: false }), width: "13rem" }), new Column({ header: new Text({ text: "Bezeichnung", wrapping: false }) }),
			new Column({ header: new Text({ text: "Menge", wrapping: false }), width: "6.5rem", hAlign: "End" }), new Column({ header: new Text({ text: "Einheit", wrapping: false }), width: "6.5rem" }),
			new Column({ header: new Text({ text: "Einzelpreis (€)", wrapping: false }), width: "8.5rem", hAlign: "End", minScreenWidth: "Tablet", demandPopin: true }),
			new Column({ header: new Text({ text: "Summe", wrapping: false }), width: "6.5rem", hAlign: "End", minScreenWidth: "Tablet", demandPopin: true }),
			new Column({ width: "3rem" }),
		],
	});
	table.setModel(model, "o");
	table.bindItems({
		path: "o>/lines",
		factory: (id: string, context) => {
			const index = Number(context.getPath().split("/").pop()) + 1;
			const field = (path: string, label: string, align: "End" | "Begin" = "Begin") => {
				const input = new Input({ value: `{o>${path}}`, valueLiveUpdate: true, width: "100%", textAlign: align, liveChange: recalc });
				return named(input, `${label} Position ${index}`);
			};
			const unit = named(new ComboBox({ value: "{o>unit}", width: "100%", items: units.map((u) => new Item({ key: u, text: u })) }), `Einheit Position ${index}`);
			const line = context.getObject() as LineDraft;
			const article = line.source === "free"
				? field("articleNumber", "Artikelnummer")
				: new ObjectIdentifier({ title: line.articleNumber || "ohne Nummer", text: line.source === "lexware" ? "Lexware Office" : "Materialstamm" });
			if (line.source === "free") (article as Input).setPlaceholder("Art.-Nr. (frei)");
			return new ColumnListItem(id, {
				cells: [
					article, field("description", "Bezeichnung"), field("quantity", "Menge", "End"), unit, field("unitPrice", "Einzelpreis", "End"),
					new Text({ text: { parts: ["o>quantity", "o>unitPrice"], formatter: (q: string, p: string) => {
						const a = parseNumber(q);
						const b = parseNumber(p);
						return a && b !== null && !Number.isNaN(b) ? money(a * b) : "";
					} } }).addStyleClass("eoTabular"),
					new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: `Position ${index} entfernen`, press: () => {
						model.setProperty("/lines", (model.getProperty("/lines") as LineDraft[]).filter((_, i) => i !== index - 1));
						recalc();
					} }),
				],
			});
		},
	});
	recalc();

	const addArticles = async () => {
		const picked = await pickArticles(cat.articles, supplier.getSelectedKey() || null);
		if (!picked.length) return;
		const lines = (model.getProperty("/lines") as LineDraft[]).filter((l) => l.description.trim() || l.quantity.trim());
		for (const a of picked) {
			lines.push({ id: uuidv7(), materialId: a.source === "material" ? a.id : null, catalogItemId: a.source === "lexware" ? a.id : null,
				articleNumber: a.articleNumber ?? "", description: a.name, quantity: "", unit: a.unit, unitPrice: fmt(a.price), source: a.source });
		}
		model.setProperty("/lines", lines);
		const first = picked.find((a) => a.supplierId);
		if (!supplier.getSelectedKey() && first?.supplierId && cat.suppliers.some((s) => s.id === first.supplierId)) {
			supplier.setSelectedKey(first.supplierId);
			showNotes();
		}
		recalc();
	};

	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const source = new MessageStrip({ type: "Information", showIcon: true, text: sourceText[cat.source], visible: cat.source === "lexware" });
	const quick = !!preset;
	const form = new SimpleForm({
		editable: true, layout: "ResponsiveGridLayout", columnsL: 2, columnsXL: 2, columnsM: 1, labelSpanL: 4, labelSpanXL: 4, labelSpanM: 4,
		content: [
			formTitle(quick ? "Lieferant" : "Lieferant und Bauakte"),
			new Label({ text: "Lieferant", labelFor: supplier, required: true }), supplier,
			new Label({ text: "Ihr Zeichen", labelFor: reference }), reference,
			...(quick ? [new Label({ text: "Bauakte" }), new Text({ text: preset.label })] : [new Label({ text: "Bauakte (optional)", labelFor: bauakte.control }), bauakte.control]),
			formTitle("Lieferadresse"),
			new Label({ text: "Liefern an", labelFor: target }), target,
			new Label({ text: "Adresse", visible: "{= ${o>/target} !== 'other' }" }), fixedAddress,
			new Label({ text: "Lieferadresse: Straße", labelFor: street, visible: other, required: true }), street,
			new Label({ text: "PLZ", labelFor: postal, visible: other }), postal,
			new Label({ text: "Ort", labelFor: city, visible: other }), city,
			new Label({ text: "Ansprechpartner vor Ort", labelFor: contact }), contact,
			formTitle("Liefertermin und Versand"),
			new Label({ text: "Liefertermin", labelFor: date }), date,
			new Label({ text: "Zeitfenster", labelFor: time }), time,
			new Label({ text: "Versandart", labelFor: shipping }), shipping,
		],
	});
	form.setModel(model, "o");
	const totalText = new Text({ text: "{o>/total}" }).addStyleClass("eoTabular");
	totalText.setModel(model, "o");

	return new Promise((resolve) => {
		let result: EditorResult | null = null;
		const save = async (preview: boolean) => {
			if (!supplier.getSelectedKey()) {
				strip.setText("Bitte einen Lieferanten wählen.");
				strip.setVisible(true);
				return;
			}
			const lines = (model.getProperty("/lines") as LineDraft[]).map((l) => ({ ...l, q: parseNumber(l.quantity), p: parseNumber(l.unitPrice) }));
			const bad = lines.find((l) => !l.description.trim() || !l.q || Number.isNaN(l.q) || l.q <= 0 || !l.unit.trim() || Number.isNaN(l.p as number));
			if (bad) {
				strip.setText("Jede Position braucht Bezeichnung, Menge und Einheit (Preis optional).");
				strip.setVisible(true);
				return;
			}
			if (preview && !lines.length) {
				strip.setText("Bitte mindestens eine Position erfassen.");
				strip.setVisible(true);
				return;
			}
			const where = model.getProperty("/target") as DeliveryTarget;
			if (where === "other" && !street.getValue().trim() && !city.getValue().trim()) {
				strip.setText("Bitte die Lieferadresse angeben oder Baustelle bzw. Lager wählen.");
				strip.setVisible(true);
				return;
			}
			dialog.setBusy(true);
			try {
				const id = o?.id ?? uuidv7();
				const saved = await put<OrderResponse>(`material-orders/${id}`, {
					id, supplierId: supplier.getSelectedKey(), bauakteId: quick ? preset.id : bauakte.read(), deliveryDate: date.getValue() || null,
					deliveryTime: time.getValue().trim() || null, deliveryTarget: where,
					deliveryStreet: where === "other" ? street.getValue().trim() || null : null, deliveryPostalCode: where === "other" ? postal.getValue().trim() || null : null,
					deliveryCity: where === "other" ? city.getValue().trim() || null : null, siteContact: contact.getValue().trim() || null, notes: notes.getValue().trim() || null,
					supplierReference: reference.getValue().trim() || null, shippingMethod: shipping.getValue().trim() || null,
					lines: lines.map((l) => ({ id: l.id, materialId: l.materialId || null, catalogItemId: l.catalogItemId || null, articleNumber: l.articleNumber.trim() || null,
						description: l.description.trim(), quantity: l.q, unit: l.unit.trim(), unitPrice: l.p })),
				});
				result = { order: saved, preview };
				if (!preview) showToast(o ? "Bestellung gespeichert" : `Bestellung ${saved.number} als Entwurf gespeichert`);
				ordersChanged();
				dialog.close();
			} catch (error) {
				strip.setText(problemMessage(error));
				strip.setVisible(true);
			} finally {
				dialog.setBusy(false);
			}
		};
		const canPreview = !o || o.status === "draft";
		const dialog = new Dialog({
			title: o ? `Bestellung ${o.number} bearbeiten` : "Material bestellen",
			contentWidth: "64rem", resizable: true, draggable: true,
			content: [new VBox({ items: [strip, source, supplierNotes, form,
				new OverflowToolbar({ content: [new Title({ text: "Positionen", level: "H3" }), new ToolbarSpacer(),
					new Button({ text: "Artikel hinzufügen", icon: "sap-icon://search", type: "Emphasized", press: () => void addArticles() }),
					new Button({ text: "Freie Position", icon: "sap-icon://add", visible: allowFree, press: () => {
						model.setProperty("/lines", [...(model.getProperty("/lines") as LineDraft[]), blank()]);
					} })] }),
				table,
				new HBox({ justifyContent: "End", items: [totalText] }).addStyleClass("sapUiSmallMarginTop"),
				new Label({ text: "Hinweise an den Lieferanten", labelFor: notes }).addStyleClass("sapUiSmallMarginTop"), notes,
			] }).addStyleClass("sapUiSmallMargin")],
			buttons: [
				...(canPreview ? [new Button({ text: "Weiter zur Vorschau", type: "Emphasized", icon: "sap-icon://pdf-attachment", press: () => void save(true) })] : []),
				new Button({ text: canPreview ? "Als Entwurf speichern" : "Speichern", type: canPreview ? "Default" : "Emphasized", press: () => void save(false) }),
				new Button({ text: "Abbrechen", press: () => dialog.close() }),
			],
			afterClose: () => {
				dialog.destroy();
				resolve(result);
			},
		});
		dialog.open();
	});
}

/** PDF-Vorschau der Bestellung (echtes PDF vom Server, ohne Ablage in der Bauakte). */
export function previewUrl(o: Pick<OrderResponse, "id" | "version">): string {
	return `/api/v1/material-orders/${o.id}/pdf?preview=true&v=${o.version}`;
}

/**
 * Bestellen: links das echte Bestell-PDF als Vorschau, rechts die E-Mail an den Lieferanten (Empfänger, Betreff, Text vorbelegt,
 * PDF im Anhang). Ohne E-Mail-Konto oder auf Wunsch nur als bestellt markieren. Bei bestellten Bestellungen: erneut senden.
 */
export async function openSendDialog(order: OrderResponse): Promise<OrderResponse | null> {
	const draft = await get<OrderMailDraft>(`material-orders/${order.id}/mail`);
	const first = order.status === "draft";
	const to = new Input({ value: draft.to ?? "", type: "Email", width: "100%", placeholder: "E-Mail-Adresse des Lieferanten" });
	const subject = new Input({ value: draft.subject, width: "100%", maxLength: 300 });
	const body = new TextArea({ value: draft.body, rows: 14, width: "100%", growing: true }).addStyleClass("eoMailBody");
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const noMail = new MessageStrip({ type: "Warning", showIcon: true, visible: !draft.mailConfigured,
		text: "Für den Versand fehlt das E-Mail-Konto (Einstellungen, E-Mail). Sie können die Bestellung als bestellt markieren und das PDF selbst senden." });
	const pdf = new HTML({ sanitizeContent: false, preferDOM: false,
		content: `<iframe class="eoOrderPdf" title="Vorschau ${escape(draft.fileName)}" src="${escape(previewUrl(order))}"></iframe>` });
	const attachment = new HBox({ alignItems: "Center", items: [new Icon({ src: "sap-icon://pdf-attachment" }).addStyleClass("sapUiTinyMarginEnd"),
		new Text({ text: draft.fileName })] });
	const sender = senderField("ord", draft.senders, null);
	const form = new SimpleForm({
		editable: true, layout: "ResponsiveGridLayout", labelSpanL: 12, labelSpanM: 12, labelSpanXL: 12, columnsL: 1, columnsXL: 1, columnsM: 1,
		content: [
			formTitle("E-Mail an den Lieferanten"),
			...(draft.senders?.length ? [new Label({ text: "Senden als" }), sender.control] : []),
			new Label({ text: "An", labelFor: to, required: true }), to,
			new Label({ text: "Betreff", labelFor: subject }), subject,
			new Label({ text: "Text", labelFor: body }), body,
			new Label({ text: "Anhang" }), attachment,
		],
	});
	form.setVisible(draft.mailConfigured);
	return new Promise((resolve) => {
		let result: OrderResponse | null = null;
		const send = async (email: boolean) => {
			if (email && !to.getValue().trim()) {
				strip.setText("Bitte die E-Mail-Adresse des Lieferanten angeben.");
				strip.setVisible(true);
				return;
			}
			dialog.setBusy(true);
			try {
				const sent = await post<SendOrderResponse>(`material-orders/${order.id}/send`, email
					? { sendEmail: true, to: to.getValue().trim(), subject: subject.getValue().trim(), body: body.getValue(), senderAddress: sender.value() }
					: { sendEmail: false });
				result = sent.order;
				showToast(email ? `Bestellung ${order.number} an ${to.getValue().trim()} gesendet` : `Bestellung ${order.number} als bestellt markiert`);
				ordersChanged();
				dialog.close();
			} catch (error) {
				strip.setText(problemMessage(error));
				strip.setVisible(true);
			} finally {
				dialog.setBusy(false);
			}
		};
		const buttons: Button[] = [];
		if (draft.mailConfigured) {
			buttons.push(new Button({ text: first ? "Bestellen und senden" : "Erneut senden", type: "Emphasized", icon: "sap-icon://paper-plane", press: () => void send(true) }));
		}
		if (first) {
			buttons.push(new Button({ text: draft.mailConfigured ? "Nur als bestellt markieren" : "Als bestellt markieren", type: draft.mailConfigured ? "Default" : "Emphasized",
				press: () => void send(false) }));
		}
		buttons.push(new Button({ text: "Herunterladen", icon: "sap-icon://download", press: () => {
			const a = document.createElement("a");
			a.href = `/api/v1/material-orders/${order.id}/pdf?preview=true`;
			a.download = draft.fileName;
			a.click();
		} }));
		buttons.push(new Button({ text: "Abbrechen", press: () => dialog.close() }));
		const dialog = new Dialog({
			title: first ? `Bestellung ${order.number}: Vorschau und bestellen` : `Bestellung ${order.number} erneut senden`,
			contentWidth: "84rem", contentHeight: "86vh", resizable: true, draggable: true, stretch: window.innerWidth < 760,
			content: [new VBox({ items: [strip, noMail, new FlexBox({ wrap: "Wrap", alignItems: "Stretch", items: [
				new VBox({ items: [pdf], renderType: "Bare" }).addStyleClass("eoOrderPdfPane"),
				new VBox({ items: [form], renderType: "Bare" }).addStyleClass("eoOrderMailPane"),
			] }).addStyleClass("eoOrderSend")] }).addStyleClass("sapUiSmallMargin")],
			buttons,
			afterClose: () => {
				dialog.destroy();
				resolve(result);
			},
		}).addStyleClass("eoMailDialog");
		dialog.open();
	});
}

/** Wareneingang: gelieferte Mengen je Position (vorbelegt mit der offenen Menge), Bemerkung, auf Wunsch vollständig abschließen. */
export function openReceiptDialog(order: OrderResponse): Promise<OrderResponse | null> {
	const model = new JSONModel({ lines: order.lines.map((l) => {
		const open = Math.max(0, l.quantity - (l.receivedQuantity ?? 0));
		return { ...l, ordered: `${quantity(l.quantity)} ${l.unit}`, received: `${quantity(l.receivedQuantity ?? 0)} ${l.unit}`, now: fmt(open) };
	}) });
	const table = new Table({ width: "100%", columns: [
		new Column({ header: new Text({ text: "Position", wrapping: false }) }), new Column({ header: new Text({ text: "Bestellt", wrapping: false }), hAlign: "End", width: "8rem" }),
		new Column({ header: new Text({ text: "Bisher geliefert", wrapping: false }), hAlign: "End", width: "9rem", minScreenWidth: "Tablet", demandPopin: true }),
		new Column({ header: new Text({ text: "Jetzt geliefert", wrapping: false }), hAlign: "End", width: "9rem" }),
	] });
	table.setModel(model, "r");
	table.bindItems({ path: "r>/lines", factory: (id: string, context) => {
		const l = context.getObject() as { position: number; description: string; unit: string };
		const input = named(new Input({ value: "{r>now}", textAlign: "End", width: "100%", description: l.unit, fieldWidth: "60%" }), `Jetzt geliefert Position ${l.position}`);
		return new ColumnListItem(id, { cells: [new Text({ text: `${l.position}. ${l.description}` }), new Text({ text: "{r>ordered}" }), new Text({ text: "{r>received}" }), input] });
	} });
	const complete = new CheckBox({ text: "Bestellung als vollständig geliefert abschließen (auch wenn Mengen fehlen)" });
	const note = new TextArea({ rows: 2, width: "100%", placeholder: "z. B. Rest folgt am Freitag, Palette beschädigt", maxLength: 500 });
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	return new Promise((resolve) => {
		let result: OrderResponse | null = null;
		const book = async () => {
			const lines = (model.getProperty("/lines") as { id: string; now: string }[]).map((l) => ({ lineId: l.id, quantity: parseNumber(l.now) ?? 0 }));
			if (lines.some((l) => Number.isNaN(l.quantity) || l.quantity < 0)) {
				strip.setText("Bitte gültige Mengen angeben.");
				strip.setVisible(true);
				return;
			}
			dialog.setBusy(true);
			try {
				result = await post<OrderResponse>(`material-orders/${order.id}/receipts`, { lines, complete: complete.getSelected(), note: note.getValue().trim() || null });
				showToast(result.status === "delivered" ? "Wareneingang gebucht, Bestellung geliefert" : "Wareneingang gebucht, teilweise geliefert");
				ordersChanged();
				dialog.close();
			} catch (error) {
				strip.setText(problemMessage(error));
				strip.setVisible(true);
			} finally {
				dialog.setBusy(false);
			}
		};
		const dialog = new Dialog({
			title: `Wareneingang zu Bestellung ${order.number}`, contentWidth: "44rem", resizable: true, draggable: true,
			content: [new VBox({ items: [strip, table, complete, new Label({ text: "Bemerkung", labelFor: note }).addStyleClass("sapUiSmallMarginTop"), note] })
				.addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: "Wareneingang buchen", type: "Emphasized", press: () => void book() }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => {
				dialog.destroy();
				resolve(result);
			},
		});
		dialog.open();
	});
}
