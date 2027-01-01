/**
 * Material anfordern im eigenen Fenster (Bauakte: Knopf im Kopf und im Abschnitt Material). Oben die Gruppe (Sand, Zement, Dämmung,
 * Sonstiges) und ein freies Textfeld: „5 t 0/8“ unter Sand, „10 Rollen Randdämmstreifen, 5 Sack Zement“ unter Sonstiges. Enter setzt die
 * Positionen auf die Liste darunter, dort stehen Menge, Einheit, Bemerkung und Foto; das Büro hakt „Bestellt“ an und trägt den Händler ein.
 * Jede Position wird mit fester ID gespeichert, ein erneuter Versuch nach einem Fehler legt nichts doppelt an.
 */
import CheckBox from "sap/m/CheckBox";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Input from "sap/m/Input";
import ComboBox from "sap/m/ComboBox";
import DatePicker from "sap/m/DatePicker";
import HBox from "sap/m/HBox";
import Label from "sap/m/Label";
import MessageStrip from "sap/m/MessageStrip";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import Select from "sap/m/Select";
import StepInput from "sap/m/StepInput";
import type ListItemBase from "sap/m/ListItemBase";
import SelectDialog from "sap/m/SelectDialog";
import StandardListItem from "sap/m/StandardListItem";
import Table from "sap/m/Table";
import FlexItemData from "sap/m/FlexItemData";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import InvisibleText from "sap/ui/core/InvisibleText";
import Item from "sap/ui/core/Item";
import type Control from "sap/ui/core/Control";
import type Event from "sap/ui/base/Event";
import Filter from "sap/ui/model/Filter";
import JSONModel from "sap/ui/model/json/JSONModel";
import { put, problemMessage } from "./api";
import { largeDialogSize } from "./dialogSize";
import { uuidv7 } from "./ids";
import { units } from "./labels";
import { defaultGroups, groupEntries, groupPlaceholder, isFreeGroup, type MaterialGroup } from "./materialEntry";
import { merchants, rememberMerchant } from "./merchants";
import { deliveryModes, matchArticles, requestLines, type RequestDraft } from "./materialLines";
import type { MaterialRequestLine, OrderArticle } from "./models";
import { loadOrderCatalog } from "./orderDialogs";
import { requestsChanged } from "./requestDialogs";
import { session } from "./session";
import { showToast } from "./toast";
import { uploadFile } from "./upload";
import { itemsOf, valueLists } from "./valueLists";
import { guardDiscard } from "./discard";
import { snapshotOf } from "./snapshot";

interface Row extends RequestDraft {
	photo: File | null;
	photoName: string;
	ordered: boolean;
	orderedFrom: string;
}

const emptyRow = (): Row => ({ id: uuidv7(), text: "", article: null, quantity: 1, unit: "Stk", notes: "", photo: null, photoName: "", photoFileId: null,
	ordered: false, orderedFrom: "" });

/** Öffnet das Fenster; liefert die Zahl der angeforderten Positionen (0 bei Abbruch). */
export function openMaterialRequest(options: { bauakteId: string; title: string }): Promise<number> {
	const manages = session.has("materials.manage");
	const model = new JSONModel({ rows: [], text: "", group: "other", groups: defaultGroups, neededBy: "", deliveryMode: "site", units, deliveryModes, merchants: [] });
	model.setSizeLimit(1000);
	const rows = () => model.getProperty("/rows") as Row[];
	const groups = () => model.getProperty("/groups") as MaterialGroup[];
	const group = () => groups().find((g) => g.key === model.getProperty("/group")) ?? null;
	const rowOf = (event: Event) => (event.getSource() as Control).getBindingContext("mr")!.getObject() as Row;
	let articles: OrderArticle[] = [];
	void loadOrderCatalog().then((c) => { articles = c.articles; }).catch(() => undefined);
	void merchants().then((list) => model.setProperty("/merchants", list));

	const strip = new MessageStrip("matReqError", { type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");

	/** Text aus dem Eingabefeld auf die Liste setzen; gleiches Material mit gleicher Einheit erhöht die Menge. */
	const addText = (): void => {
		strip.setVisible(false);
		const text = entry.getValue();
		if (!text.trim() && isFreeGroup(group())) return;
		const list = [...rows()];
		for (const e of groupEntries(text, group(), groups())) {
			const unit = e.unit ?? "Stk";
			const same = list.find((r) => !r.article && !r.ordered && r.unit === unit && r.text.trim().toLowerCase() === e.name.toLowerCase());
			if (same) same.quantity = Math.round((Number(same.quantity) + e.quantity) * 1000) / 1000;
			else list.push({ ...emptyRow(), text: e.name, quantity: e.quantity, unit });
		}
		model.setProperty("/rows", list);
		model.setProperty("/text", "");
		model.refresh(true);
		entry.focus();
	};

	/** Auswahl aus Materialstamm bzw. Lexware Office (nachrangig, über den Knopf unter dem Textfeld). */
	const pickArticle = () => {
		const list = new JSONModel({ items: articles.map((a) => ({
			...a, info: [a.articleNumber ? `Art.-Nr. ${a.articleNumber}` : null, `je ${a.unit}`, a.supplierName].filter(Boolean).join(", "),
		})) });
		list.setSizeLimit(5000);
		const search = (event: { getParameter(name: "value"): string | undefined }) => {
			const text = (event.getParameter("value") ?? "").trim();
			const found = new Set(matchArticles(articles, text, articles.length).map((a) => a.id));
			(picker.getBinding("items") as unknown as { filter: (f: Filter[]) => void })
				.filter(text ? [new Filter({ path: "id", test: (id: string) => found.has(id) })] : []);
		};
		const idOf = (item?: ListItemBase | null) => (item?.getBindingContext()?.getObject() as OrderArticle | undefined)?.id;
		// Sofort merken: Die Suche filtert verzögert nach und kann die Auswahl vor dem Schließen aufheben.
		let chosen: string | undefined;
		const picker = new SelectDialog({
			selectionChange: (event) => { chosen = idOf(event.getParameter("listItem")); },
			title: "Artikel wählen", noDataText: "Kein Artikel gefunden.", contentWidth: "40rem", growing: true, growingThreshold: 100,
			rememberSelections: false, search, liveChange: search,
			confirm: (event) => {
				const article = articles.find((a) => a.id === (chosen ?? idOf(event.getParameter("selectedItem"))));
				if (article) model.setProperty("/rows", [...rows(), { ...emptyRow(), article, text: article.name, unit: article.unit }]);
				picker.destroy();
			},
			cancel: () => picker.destroy(),
		});
		picker.setModel(list);
		picker.bindAggregation("items", { path: "/items", template: new StandardListItem({ title: "{name}", description: "{info}" }) });
		picker.open("");
	};

	const narrow = window.innerWidth < 760;
	const choiceLabel = new InvisibleText({ text: "Materialgruppe" });
	const entryLabel = new InvisibleText({ text: "Material" });
	const choice = new SegmentedButton("matReqGroup", { width: narrow ? "100%" : "auto", selectedKey: "{mr>/group}", ariaLabelledBy: [choiceLabel],
		items: { path: "mr>/groups", templateShareable: false, template: new SegmentedButtonItem({ key: "{mr>key}", text: "{mr>label}", width: narrow ? "25%" : "8rem" }) } });
	if (!narrow) choice.addStyleClass("eoEqualTabs");
	const entryHint = () => entry.setPlaceholder(groupPlaceholder(group()));
	choice.attachSelectionChange(() => {
		entryHint();
		entry.focus();
	});
	const entry = new Input("matReqEntry", { value: "{mr>/text}", width: "100%", maxLength: 1000, autocomplete: false, placeholder: groupPlaceholder(null),
		ariaLabelledBy: [entryLabel], submit: addText, layoutData: new FlexItemData({ growFactor: 1, minWidth: "0" }) });
	const addButton = new Button("matReqAdd", { text: "Auf die Liste", icon: "sap-icon://add", press: addText }).addStyleClass("sapUiTinyMarginBegin");

	// Gruppen aus den Stammdaten; ohne sie bleiben die vier üblichen.
	void valueLists().then((all) => {
		const items = itemsOf(all, "materialGroup").map((i) => ({ key: i.key, label: i.label }));
		if (items.length) model.setProperty("/groups", items);
		if (!group()) model.setProperty("/group", items[0]?.key);
		entryHint();
	});

	const pickPhoto = (row: Row) => {
		const input = document.createElement("input");
		input.type = "file";
		input.accept = "image/*";
		input.style.display = "none";
		document.body.appendChild(input);
		input.addEventListener("change", () => {
			const file = input.files?.[0];
			input.remove();
			if (!file) return;
			Object.assign(row, { photo: file, photoName: file.name, photoFileId: null });
			model.refresh(true);
		});
		input.addEventListener("cancel", () => input.remove());
		input.click();
	};

	const suggest = () => ({ path: "mr>/merchants", templateShareable: false, template: new Item({ text: "{mr>}" }) });
	const table = new Table("matReqTable", {
		width: "100%", contextualWidth: "Auto", popinLayout: "GridSmall", noDataText: "Noch nichts auf der Liste.", columns: [
			new Column({ header: new Text({ text: "Material", wrapping: false }) }),
			new Column({ header: new Text({ text: "Menge", wrapping: false }), width: "9rem" }),
			new Column({ header: new Text({ text: "Einheit", wrapping: false }), width: "7.5rem" }),
			new Column({ header: new Text({ text: "Bestellung", wrapping: false }), width: "15rem", minScreenWidth: "Tablet", demandPopin: true, visible: manages }),
			new Column({ width: "3rem" }),
		],
	}).addStyleClass("eoShopList");
	table.bindItems({ path: "mr>/rows", templateShareable: false, template: new ColumnListItem({ vAlign: "Top", cells: [
		new VBox({ items: [
			new Input({ value: "{mr>text}", width: "100%", maxLength: 300, autocomplete: false }),
			new HBox({ alignItems: "Center", items: [
				new Input({ value: "{mr>notes}", width: "100%", maxLength: 500, placeholder: "Bemerkung (optional)", layoutData: new FlexItemData({ growFactor: 1, minWidth: "0" }) }),
				new Button({ icon: "sap-icon://add-photo", type: "Transparent", tooltip: "Foto hinzufügen",
					visible: session.has("files.upload") ? "{= !${mr>photoName} }" : false, press: (e) => pickPhoto(rowOf(e)) }),
				new Text({ text: "{mr>photoName}", tooltip: "{mr>photoName}", wrapping: false, visible: "{= !!${mr>photoName} }" }).addStyleClass("eoShopPhotoName sapUiTinyMarginBegin"),
				new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: "Foto entfernen", visible: "{= !!${mr>photoName} }", press: (e) => {
					Object.assign(rowOf(e), { photo: null, photoName: "", photoFileId: null });
					model.refresh(true);
				} }),
			] }).addStyleClass("sapUiTinyMarginTop"),
		] }),
		new StepInput({ value: "{mr>quantity}", min: 0, max: 1000000, step: 1, width: "100%",
			// Lose Ware mit Nachkommastellen (2,5 m³), Gebinde und Stück ganzzahlig.
			displayValuePrecision: "{= ['t', 'm³', 'm²', 'lfm', 'kg', 'l'].indexOf(${mr>unit}) >= 0 ? 2 : 0 }" }),
		new ComboBox({ value: "{mr>unit}", width: "100%",
			items: { path: "mr>/units", templateShareable: false, template: new Item({ key: "{mr>}", text: "{mr>}" }) } }),
		new VBox({ items: [
			new CheckBox({ text: "Bestellt", selected: "{mr>ordered}" }),
			new Input({ value: "{mr>orderedFrom}", width: "100%", maxLength: 200, placeholder: "Bestellt bei (optional)", visible: "{= !!${mr>ordered} }",
				showSuggestion: true, startSuggestion: 0, suggestionItems: suggest(),
				change: (event) => { void rememberMerchant(event.getParameter("value") ?? "").then((list) => model.setProperty("/merchants", list)); } }),
		] }),
		new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: "Position entfernen", press: (e) => {
			model.setProperty("/rows", rows().filter((r) => r !== rowOf(e)));
		} }),
	] }) });

	const needed = new DatePicker("matReqNeeded", { value: "{mr>/neededBy}", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", placeholder: "ohne Termin", width: "12rem" });
	const mode = new Select("matReqDelivery", { selectedKey: "{mr>/deliveryMode}", width: "17rem",
		items: { path: "mr>/deliveryModes", templateShareable: false, template: new Item({ key: "{mr>key}", text: "{mr>text}" }) } });

	return new Promise((resolve) => {
		let count = 0;
		const fail = (text: string) => {
			strip.setText(text);
			strip.setVisible(true);
		};
		const submit = async () => {
			strip.setVisible(false);
			// Was noch im Textfeld steht, gehört dazu; die Gruppe allein nicht.
			if (entry.getValue().trim()) addText();
			const filled = rows().filter((r) => r.text.trim());
			if (!filled.length) return fail("Bitte mindestens eine Position eintragen.");
			if (filled.some((r) => !(Number(r.quantity) > 0))) return fail("Bitte bei jeder Position eine Menge größer als 0 angeben.");
			if (!needed.isValidValue()) return fail("Bitte ein gültiges Datum unter „Benötigt bis“ angeben.");
			dialog.setBusy(true);
			try {
				for (const r of filled) {
					if (r.photo && !r.photoFileId) {
						r.photoFileId = (await uploadFile(r.photo, { bauakteId: options.bauakteId, caption: `Material: ${r.text.trim()}` })).id;
					}
				}
				for (const { id, ...line } of requestLines(filled, model.getProperty("/neededBy") as string, model.getProperty("/deliveryMode") as "site" | "pickup")) {
					await put<MaterialRequestLine>(`material-requests/lines/${id}`, { bauakteId: options.bauakteId, ...line });
				}
				count = filled.length;
				showToast(`${count} ${count === 1 ? "Position" : "Positionen"} angefordert`);
				dialog.close();
			} catch (error) {
				fail(problemMessage(error));
			} finally {
				dialog.setBusy(false);
				// Auch nach einem Fehler: bereits gespeicherte Positionen erscheinen in der Liste.
				requestsChanged();
			}
		};
		const dialog = new Dialog("matReqDialog", {
			title: `Material anfordern: ${options.title}`, contentWidth: `${Math.min(1100, parseInt(largeDialogSize(window.innerWidth).contentWidth, 10))}px`,
			resizable: true, draggable: true, stretch: narrow,
			content: [new VBox({ items: [
				strip, choiceLabel, entryLabel,
				choice,
				new HBox({ alignItems: "Center", items: [entry, addButton] }).addStyleClass("sapUiTinyMarginTop"),
				new Button("matReqArticles", { text: "Aus Artikeln wählen", icon: "sap-icon://search", type: "Transparent", press: pickArticle }),
				table,
				new HBox({ wrap: "Wrap", items: [
					new VBox({ items: [new Label({ text: "Benötigt bis", labelFor: needed }), needed] }).addStyleClass("sapUiMediumMarginEnd sapUiSmallMarginBottom"),
					new VBox({ items: [new Label({ text: "Lieferart", labelFor: mode }), mode] }).addStyleClass("sapUiSmallMarginBottom"),
				] }).addStyleClass("sapUiSmallMarginTop"),
			] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button("matReqSubmit", { text: "Anfordern", type: "Emphasized", press: () => void submit() }),
			endButton: new Button({ text: "Abbrechen", press: () => guard.cancel() }),
			afterOpen: () => entry.focus(),
			afterClose: () => {
				dialog.destroy();
				resolve(count);
			},
		});
		dialog.setModel(model, "mr");
		// Nur gefragt wird, wenn schon Material eingetragen ist.
		const guard = guardDiscard(dialog, () => snapshotOf([entry.getValue().trim(), ...rows().map((r) => [r.text, r.quantity, r.unit, r.notes, r.photoName, r.ordered, r.orderedFrom])]));
		dialog.open();
	});
}
