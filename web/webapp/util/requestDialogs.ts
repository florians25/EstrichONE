/**
 * Materialanforderungen: auf der Baustelle anfordern (ohne Lieferant und Lager), im Büro disponieren (aus dem Lager, erledigt,
 * abgelehnt) und Positionen, auch aus mehreren Bauakten, in eine Bestellung bei einem Lieferanten umwandeln.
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
import VBox from "sap/m/VBox";
import Item from "sap/ui/core/Item";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import JSONModel from "sap/ui/model/json/JSONModel";
import EventBus from "sap/ui/core/EventBus";
import { formTitle } from "./formLayout";
import { showToast } from "./toast";
import { post, problemMessage, put } from "./api";
import { parseNumber } from "./format";
import { uuidv7 } from "./ids";
import { units } from "./labels";
import type { DeliveryTarget, MaterialRequest, MaterialRequestLineView, MaterialRequestStatus, OrderResponse } from "./models";
import { loadOrderCatalog, pickArticles } from "./orderDialogs";
import { sourceText } from "./orders";

interface RequestLineDraft {
	id: string;
	catalogItemId: string | null;
	materialId: string | null;
	articleNumber: string;
	description: string;
	quantity: string;
	unit: string;
	notes: string;
	source: "lexware" | "material" | "free";
}

export const requestsChanged = () => EventBus.getInstance().publish("estrichone", "requestsChanged");

const fmt = (v: number) => v.toLocaleString("de-DE", { maximumFractionDigits: 3, useGrouping: false });

function named<T extends Input | ComboBox>(control: T, label: string): T {
	control.addEventDelegate({ onAfterRendering: () => {
		const input = control.getDomRef()?.querySelector("input");
		input?.removeAttribute("aria-labelledby");
		input?.setAttribute("aria-label", label);
	} });
	return control;
}

/** Vorbelegte Positionen (z. B. Bedarf aus Räumen und Flächen). */
export interface RequestPreset {
	description: string;
	quantity: string;
	unit: string;
}

/**
 * „Material anfordern“: Artikel suchen (Lexware Office bzw. Materialstamm, je nach Einstellung), Mengen, benötigt bis, Bemerkung.
 * Wer anfordert, wählt weder Lieferant noch Lager; das entscheidet das Büro.
 */
export async function openRequestEditor(bauakte: { id: string; label: string }, existing?: MaterialRequest | null,
	preset?: RequestPreset[]): Promise<MaterialRequest | null> {
	const cat = await loadOrderCatalog(true);
	const blank = (): RequestLineDraft => ({ id: uuidv7(), catalogItemId: null, materialId: null, articleNumber: "", description: "", quantity: "", unit: "Stk",
		notes: "", source: "free" });
	const model = new JSONModel({
		lines: (existing
			? existing.lines.map((l) => ({ id: l.id, catalogItemId: l.catalogItemId, materialId: l.materialId, articleNumber: l.articleNumber ?? "", description: l.description,
				quantity: fmt(l.quantity), unit: l.unit, notes: l.notes ?? "", source: l.source }))
			: (preset ?? []).map((p) => ({ ...blank(), ...p }))) as RequestLineDraft[],
	});
	model.setSizeLimit(1000);
	const neededBy = new DatePicker({ valueFormat: "yyyy-MM-dd", displayFormat: "EE, dd.MM.yyyy", value: existing?.neededBy ?? "", placeholder: "kein fester Termin",
		width: "100%" });
	const notes = new TextArea({ value: existing?.notes ?? "", rows: 2, width: "100%", placeholder: "z. B. für den 1. Bauabschnitt, Anlieferung über die Baustraße" });
	const table = new Table({ width: "100%", noDataText: "Noch keine Positionen. Suchen Sie Artikel oder erfassen Sie eine freie Position.", columns: [
		new Column({ header: new Text({ text: "Artikel" }), width: "11rem" }), new Column({ header: new Text({ text: "Bezeichnung" }) }),
		new Column({ header: new Text({ text: "Menge" }), width: "6.5rem", hAlign: "End" }), new Column({ header: new Text({ text: "Einheit" }), width: "6.5rem" }),
		new Column({ header: new Text({ text: "Bemerkung" }), width: "12rem", minScreenWidth: "Tablet", demandPopin: true }), new Column({ width: "3rem" }),
	] });
	table.setModel(model, "r");
	table.bindItems({ path: "r>/lines", factory: (id: string, context) => {
		const index = Number(context.getPath().split("/").pop()) + 1;
		const line = context.getObject() as RequestLineDraft;
		const field = (path: string, label: string, align: "End" | "Begin" = "Begin") =>
			named(new Input({ value: `{r>${path}}`, valueLiveUpdate: true, width: "100%", textAlign: align }), `${label} Position ${index}`);
		return new ColumnListItem(id, { cells: [
			line.source === "free" ? new Text({ text: "freie Position" }).addStyleClass("eoMuted")
				: new ObjectIdentifier({ title: line.articleNumber || "ohne Nummer", text: line.source === "lexware" ? "Lexware Office" : "Materialstamm" }),
			field("description", "Bezeichnung"), field("quantity", "Menge", "End"),
			named(new ComboBox({ value: "{r>unit}", width: "100%", items: units.map((u) => new Item({ key: u, text: u })) }), `Einheit Position ${index}`),
			field("notes", "Bemerkung"),
			new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: `Position ${index} entfernen`, press: () => {
				model.setProperty("/lines", (model.getProperty("/lines") as RequestLineDraft[]).filter((_, i) => i !== index - 1));
			} }),
		] });
	} });
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const form = new SimpleForm({
		editable: true, layout: "ResponsiveGridLayout", columnsL: 2, columnsXL: 2, columnsM: 1, labelSpanL: 4, labelSpanXL: 4, labelSpanM: 4,
		content: [
			formTitle("Anforderung"),
			new Label({ text: "Bauakte" }), new Text({ text: bauakte.label }),
			new Label({ text: "Benötigt bis", labelFor: neededBy }), neededBy,
			new Label({ text: "Bemerkung", labelFor: notes }), notes,
		],
	});
	const addArticles = async () => {
		const picked = await pickArticles(cat.articles, null);
		if (!picked.length) return;
		const lines = (model.getProperty("/lines") as RequestLineDraft[]).filter((l) => l.description.trim() || l.quantity.trim());
		for (const a of picked) {
			if (lines.some((l) => (l.catalogItemId ?? l.materialId) === a.id)) continue;
			lines.push({ ...blank(), catalogItemId: a.source === "lexware" ? a.id : null, materialId: a.source === "material" ? a.id : null,
				articleNumber: a.articleNumber ?? "", description: a.name, unit: a.unit, source: a.source });
		}
		model.setProperty("/lines", lines);
	};
	return new Promise((resolve) => {
		let result: MaterialRequest | null = null;
		const save = async () => {
			const lines = (model.getProperty("/lines") as RequestLineDraft[]).map((l) => ({ ...l, q: parseNumber(l.quantity) }));
			if (!lines.length) {
				strip.setText("Bitte mindestens eine Position erfassen.");
				strip.setVisible(true);
				return;
			}
			if (lines.some((l) => !l.description.trim() || !l.q || Number.isNaN(l.q) || l.q <= 0 || !l.unit.trim())) {
				strip.setText("Jede Position braucht Bezeichnung, Menge und Einheit.");
				strip.setVisible(true);
				return;
			}
			dialog.setBusy(true);
			try {
				const id = existing?.id ?? uuidv7();
				result = await put<MaterialRequest>(`material-requests/${id}`, {
					id, bauakteId: bauakte.id, neededBy: neededBy.getValue() || null, notes: notes.getValue().trim() || null,
					lines: lines.map((l) => ({ id: l.id, catalogItemId: l.catalogItemId, materialId: l.materialId, articleNumber: l.articleNumber.trim() || null,
						description: l.description.trim(), quantity: l.q, unit: l.unit.trim(), notes: l.notes.trim() || null })),
				});
				showToast(existing ? "Anforderung gespeichert" : `Material angefordert (${lines.length} ${lines.length === 1 ? "Position" : "Positionen"})`);
				requestsChanged();
				dialog.close();
			} catch (error) {
				strip.setText(problemMessage(error));
				strip.setVisible(true);
			} finally {
				dialog.setBusy(false);
			}
		};
		const dialog = new Dialog({
			title: existing ? "Materialanforderung bearbeiten" : "Material anfordern", contentWidth: "58rem", resizable: true, draggable: true,
			content: [new VBox({ items: [strip,
				new MessageStrip({ type: "Information", showIcon: true, text: "Ob das Material aus dem Lager kommt oder bestellt wird, entscheidet das Büro. "
					+ (cat.source === "lexware" ? sourceText.lexware : "") }),
				form,
				new OverflowToolbar({ content: [new Title({ text: "Positionen", level: "H3" }), new ToolbarSpacer(),
					new Button({ text: "Artikel hinzufügen", icon: "sap-icon://search", type: "Emphasized", press: () => void addArticles() }),
					new Button({ text: "Freie Position", icon: "sap-icon://add", visible: cat.allowFreeLines, press: () => {
						model.setProperty("/lines", [...(model.getProperty("/lines") as RequestLineDraft[]), blank()]);
					} })] }),
				table,
			] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: existing ? "Speichern" : "Anfordern", type: "Emphasized", press: () => void save() }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => {
				dialog.destroy();
				resolve(result);
			},
		});
		dialog.open();
	});
}

const decisionTexts: Partial<Record<MaterialRequestStatus, { title: string; action: string; placeholder: string; toast: string }>> = {
	fromStock: { title: "Aus dem Lager bereitstellen", action: "Bereitstellen", placeholder: "z. B. Lagerentnahme Regal 4, kommt mit dem Montagefahrzeug",
		toast: "aus dem Lager bereitgestellt" },
	done: { title: "Als erledigt vermerken", action: "Erledigt", placeholder: "z. B. auf der Baustelle vorhanden", toast: "als erledigt vermerkt" },
	rejected: { title: "Ablehnen", action: "Ablehnen", placeholder: "Grund, z. B. bereits geliefert", toast: "abgelehnt" },
	requested: { title: "Zurück auf angefordert", action: "Zurücksetzen", placeholder: "optional", toast: "wieder angefordert" },
};

/** Entscheidung für die gewählten Positionen mit optionalem Vermerk (Lagerentnahme, Grund). */
export function decideLines(lines: MaterialRequestLineView[], decision: MaterialRequestStatus): Promise<boolean> {
	const text = decisionTexts[decision]!;
	const note = new TextArea({ rows: 2, width: "100%", placeholder: text.placeholder, maxLength: 500 });
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	return new Promise((resolve) => {
		let ok = false;
		const dialog = new Dialog({
			title: `${text.title} (${lines.length} ${lines.length === 1 ? "Position" : "Positionen"})`, contentWidth: "34rem",
			content: [new VBox({ items: [strip,
				new Text({ text: lines.map((l) => `${fmt(l.line.quantity)} ${l.line.unit} ${l.line.description}, ${l.bauakteNumber ?? ""} ${l.bauakteTitle ?? ""}`.trim()).join("\n") }),
				new Label({ text: "Vermerk", labelFor: note }).addStyleClass("sapUiSmallMarginTop"), note] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: text.action, type: "Emphasized", press: async () => {
				dialog.setBusy(true);
				try {
					await post(`material-requests/lines/decide`, { lineIds: lines.map((l) => l.line.id), decision, note: note.getValue().trim() || null });
					ok = true;
					showToast(`${lines.length} ${lines.length === 1 ? "Position" : "Positionen"} ${text.toast}`);
					requestsChanged();
					dialog.close();
				} catch (error) {
					strip.setText(problemMessage(error));
					strip.setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => {
				dialog.destroy();
				resolve(ok);
			},
		});
		dialog.open();
	});
}

/** Gewählte Positionen in eine Bestellung (Entwurf) umwandeln: Lieferant, Lieferziel (Baustelle nur bei einer Bauakte), Liefertermin. */
export async function orderLines(lines: MaterialRequestLineView[]): Promise<OrderResponse | null> {
	const cat = await loadOrderCatalog(true);
	const bauakten = [...new Set(lines.map((l) => l.bauakteId))];
	const single = bauakten.length === 1;
	const suggested = cat.articles.find((a) => lines.some((l) => (l.line.catalogItemId ?? l.line.materialId) === a.id) && a.supplierId)?.supplierId ?? "";
	const supplier = new Select({ width: "100%", forceSelection: false, selectedKey: suggested,
		items: [new Item({ key: "", text: "Lieferant wählen" }), ...cat.suppliers.map((s) => new Item({ key: s.id, text: s.name }))] });
	const target = new SegmentedButton({ selectedKey: single ? "site" : "warehouse", width: "100%", items: [
		new SegmentedButtonItem({ key: "site", text: "Baustelle", enabled: single }), new SegmentedButtonItem({ key: "warehouse", text: "Lager" }),
		new SegmentedButtonItem({ key: "other", text: "Andere Adresse" }),
	] });
	const street = new Input({ width: "100%", placeholder: "Straße" });
	const postal = new Input({ width: "100%", placeholder: "PLZ" });
	const city = new Input({ width: "100%", placeholder: "Ort" });
	const showOther = () => [street, postal, city].forEach((c) => c.setVisible(target.getSelectedKey() === "other"));
	target.attachSelectionChange(showOther);
	showOther();
	const earliest = lines.map((l) => l.neededBy).filter((d): d is string => !!d).sort()[0] ?? "";
	const date = new DatePicker({ valueFormat: "yyyy-MM-dd", displayFormat: "EE, dd.MM.yyyy", value: earliest, placeholder: "nach Absprache", width: "100%" });
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const form = new SimpleForm({ editable: true, layout: "ResponsiveGridLayout", labelSpanL: 4, labelSpanM: 4, columnsL: 1, columnsXL: 1, columnsM: 1, content: [
		formTitle("Bestellung"),
		new Label({ text: "Lieferant", labelFor: supplier, required: true }), supplier,
		new Label({ text: "Liefern an", labelFor: target }), target,
		new Label({ text: "Andere Adresse", labelFor: street }), new VBox({ items: [street, postal, city] }),
		new Label({ text: "Liefertermin", labelFor: date }), date,
	] });
	return new Promise((resolve) => {
		let result: OrderResponse | null = null;
		const dialog = new Dialog({
			title: `In Bestellung umwandeln (${lines.length} ${lines.length === 1 ? "Position" : "Positionen"}${single ? "" : `, ${bauakten.length} Bauakten`})`,
			contentWidth: "40rem", resizable: true, draggable: true,
			content: [new VBox({ items: [strip,
				new MessageStrip({ type: "Information", showIcon: true, visible: !single,
					text: "Positionen aus mehreren Bauakten: Lieferung ins Lager oder an eine andere Adresse. Die Bestellung bleibt mit den Anforderungen verknüpft." }),
				form] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: "Bestellung anlegen", type: "Emphasized", press: async () => {
				if (!supplier.getSelectedKey()) {
					strip.setText("Bitte einen Lieferanten wählen.");
					strip.setVisible(true);
					return;
				}
				dialog.setBusy(true);
				try {
					const where = target.getSelectedKey() as DeliveryTarget;
					result = await post<OrderResponse>("material-requests/lines/order", {
						lineIds: lines.map((l) => l.line.id), supplierId: supplier.getSelectedKey(), deliveryTarget: where, deliveryDate: date.getValue() || null,
						deliveryStreet: where === "other" ? street.getValue().trim() || null : null, deliveryPostalCode: where === "other" ? postal.getValue().trim() || null : null,
						deliveryCity: where === "other" ? city.getValue().trim() || null : null,
					});
					showToast(`Bestellung ${result.number} als Entwurf angelegt`);
					requestsChanged();
					EventBus.getInstance().publish("estrichone", "ordersChanged");
					dialog.close();
				} catch (error) {
					strip.setText(problemMessage(error));
					strip.setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => {
				dialog.destroy();
				resolve(result);
			},
		});
		dialog.open();
	});
}

/** Materialliste (Bauakte) bzw. Kommissionierliste (Disposition) als PDF in einem neuen Tab. */
export function openMaterialList(query: Record<string, string | null | undefined>): void {
	const params = new URLSearchParams(Object.entries(query).filter((e): e is [string, string] => !!e[1]));
	window.open(`/api/v1/material-requests/list.pdf?${params.toString()}`, "_blank", "noopener");
}
