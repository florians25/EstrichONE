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
import DatePicker from "sap/m/DatePicker";
import Text from "sap/m/Text";
import MessageStrip from "sap/m/MessageStrip";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import VBox from "sap/m/VBox";
import HTML from "sap/ui/core/HTML";
import Item from "sap/ui/core/Item";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import EventBus from "sap/ui/core/EventBus";
import { formTitle } from "./formLayout";
import { showToast } from "./toast";
import { post, problemMessage } from "./api";
import type { DeliveryTarget, MaterialRequestLineView, MaterialRequestStatus, OrderResponse } from "./models";
import { merchants, rememberMerchant } from "./merchants";
import { loadOrderCatalog } from "./orderDialogs";
import { escape, materialListUrl } from "./orders";

export const requestsChanged = () => EventBus.getInstance().publish("estrichone", "requestsChanged");

const fmt = (v: number) => v.toLocaleString("de-DE", { maximumFractionDigits: 3, useGrouping: false });

const decisionTexts: Partial<Record<MaterialRequestStatus, { title: string; action: string; placeholder: string; toast: string }>> = {
	ordered: { title: "Als bestellt vermerken", action: "Bestellt", placeholder: "Händler (optional)", toast: "bestellt" },
	fromStock: { title: "Aus dem Lager bereitstellen", action: "Bereitstellen", placeholder: "z. B. Lagerentnahme Regal 4, kommt mit dem Montagefahrzeug",
		toast: "aus dem Lager bereitgestellt" },
	done: { title: "Als erledigt vermerken", action: "Erledigt", placeholder: "z. B. auf der Baustelle vorhanden", toast: "als erledigt vermerkt" },
	rejected: { title: "Ablehnen", action: "Ablehnen", placeholder: "Grund, z. B. bereits geliefert", toast: "abgelehnt" },
	requested: { title: "Zurück auf angefordert", action: "Zurücksetzen", placeholder: "optional", toast: "wieder angefordert" },
};

/** Ohne Rückfrage: Positionen als bestellt vermerken (damit erledigt) bzw. wieder öffnen. */
export async function markLines(lines: MaterialRequestLineView[], status: "ordered" | "requested", orderedFrom: string | null = null,
	merchantOnly = false): Promise<void> {
	await post(`material-requests/lines/decide`, { lineIds: lines.map((l) => l.line.id), decision: status, note: null, orderedFrom });
	const what = lines.length === 1 ? lines[0]!.line.description : `${lines.length} Positionen`;
	showToast(merchantOnly ? "Händler gespeichert" : status === "ordered" ? `${what}: bestellt` : `${what}: wieder offen`);
	requestsChanged();
}

/** Entscheidung für die gewählten Positionen mit optionalem Vermerk (Lagerentnahme, Grund). */
export function decideLines(lines: MaterialRequestLineView[], decision: MaterialRequestStatus): Promise<boolean> {
	const text = decisionTexts[decision]!;
	// Bestellt: statt des Vermerks der Händler für alle gewählten Positionen.
	const ordered = decision === "ordered";
	const merchant = new Input({ width: "100%", placeholder: text.placeholder, maxLength: 200, showSuggestion: true, startSuggestion: 0 });
	if (ordered) void merchants().then((list) => list.forEach((name) => merchant.addSuggestionItem(new Item({ text: name }))));
	const note = new TextArea({ rows: 2, width: "100%", placeholder: text.placeholder, maxLength: 500 });
	const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	return new Promise((resolve) => {
		let ok = false;
		const dialog = new Dialog({
			title: `${text.title} (${lines.length} ${lines.length === 1 ? "Position" : "Positionen"})`, contentWidth: "34rem",
			content: [new VBox({ items: [strip,
				new Text({ text: lines.map((l) => `${fmt(l.line.quantity)} ${l.line.unit} ${l.line.description}, ${l.bauakteNumber ?? ""} ${l.bauakteTitle ?? ""}`.trim()).join("\n") }),
				new Label({ text: ordered ? "Bestellt bei" : "Vermerk", labelFor: ordered ? merchant : note }).addStyleClass("sapUiSmallMarginTop"), ordered ? merchant : note] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: text.action, type: "Emphasized", press: async () => {
				dialog.setBusy(true);
				try {
					await post(`material-requests/lines/decide`, { lineIds: lines.map((l) => l.line.id), decision, note: ordered ? null : note.getValue().trim() || null,
						orderedFrom: ordered ? merchant.getValue().trim() : null });
					if (ordered) await rememberMerchant(merchant.getValue());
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
				(ordered ? note : merchant).destroy();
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

/**
 * Materialliste (Bauakte) bzw. Kommissionierliste (Disposition) als PDF-Vorschau im Dialog, mit Herunterladen und Öffnen im neuen Tab.
 * Vorher werden noch laufende Speicherungen der Liste abgewartet (z. B. eine gerade geänderte Menge), damit das PDF alle Zeilen enthält.
 */
export async function openMaterialList(query: Record<string, string | null | undefined>, pending: Promise<unknown> = Promise.resolve()): Promise<void> {
	await pending.catch(() => undefined);
	const url = materialListUrl(query);
	const title = query.bauakteId ? "Materialliste" : "Kommissionierliste";
	const pdf = new HTML({ sanitizeContent: false, preferDOM: false,
		content: `<iframe class="eoOrderPdf" title="Vorschau ${escape(title)}" src="${escape(url)}"></iframe>` });
	const dialog = new Dialog({
		title, contentWidth: "60rem", contentHeight: "86vh", resizable: true, draggable: true, stretch: window.innerWidth < 600,
		content: [new VBox({ items: [pdf], renderType: "Bare" }).addStyleClass("sapUiSmallMargin")],
		buttons: [
			new Button({ text: "Herunterladen", icon: "sap-icon://download", type: "Emphasized", press: () => {
				const a = document.createElement("a");
				a.href = url;
				a.download = `${title}.pdf`;
				a.click();
			} }),
			new Button({ text: "In neuem Tab öffnen", icon: "sap-icon://action", press: () => window.open(url, "_blank", "noopener") }),
			new Button({ text: "Schließen", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	});
	dialog.addStyleClass("eoMaterialListDialog");
	dialog.open();
}
