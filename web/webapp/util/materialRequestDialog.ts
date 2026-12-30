/**
 * Material anfordern im eigenen Fenster (Bauakte: Knopf im Kopf und im Abschnitt Material): Material einfach hinschreiben, „10 Rollen
 * Randdämmstreifen, 5 Sack Zement“ ergibt zwei Positionen mit Menge und Einheit; Enter öffnet die nächste Zeile. Bemerkung und Foto je
 * Position, Termin und Lieferart für die ganze Anforderung. Artikel aus dem Stamm nur auf Wunsch über das Symbol im Feld.
 * Jede Position wird mit fester ID gespeichert, ein erneuter Versuch nach einem Fehler legt nichts doppelt an.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Input from "sap/m/Input";
import ComboBox from "sap/m/ComboBox";
import DatePicker from "sap/m/DatePicker";
import HBox from "sap/m/HBox";
import Label from "sap/m/Label";
import MessageStrip from "sap/m/MessageStrip";
import Select from "sap/m/Select";
import StepInput from "sap/m/StepInput";
import type ListItemBase from "sap/m/ListItemBase";
import SelectDialog from "sap/m/SelectDialog";
import StandardListItem from "sap/m/StandardListItem";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import Item from "sap/ui/core/Item";
import type Control from "sap/ui/core/Control";
import type Event from "sap/ui/base/Event";
import Filter from "sap/ui/model/Filter";
import JSONModel from "sap/ui/model/json/JSONModel";
import { put, problemMessage } from "./api";
import { largeDialogSize } from "./dialogSize";
import { uuidv7 } from "./ids";
import { units } from "./labels";
import { parseEntries } from "./materialEntry";
import { deliveryModes, matchArticles, requestLines, type RequestDraft } from "./materialLines";
import type { MaterialRequestLine, OrderArticle } from "./models";
import { loadOrderCatalog } from "./orderDialogs";
import { requestsChanged } from "./requestDialogs";
import { session } from "./session";
import { showToast } from "./toast";
import { uploadFile } from "./upload";
import { guardDiscard } from "./discard";
import { snapshotOf } from "./snapshot";

interface Row extends RequestDraft {
	photo: File | null;
	photoName: string;
}

const emptyRow = (): Row => ({ id: uuidv7(), text: "", article: null, quantity: 1, unit: "Stk", notes: "", photo: null, photoName: "", photoFileId: null });

/** Öffnet das Fenster; liefert die Zahl der angeforderten Positionen (0 bei Abbruch). */
export function openMaterialRequest(options: { bauakteId: string; title: string }): Promise<number> {
	const model = new JSONModel({ rows: [emptyRow()], neededBy: "", deliveryMode: "site", units, deliveryModes });
	const rows = () => model.getProperty("/rows") as Row[];
	const rowOf = (event: Event) => (event.getSource() as Control).getBindingContext("mr")!.getObject() as Row;
	let articles: OrderArticle[] = [];
	void loadOrderCatalog().then((c) => { articles = c.articles; }).catch(() => undefined);

	const strip = new MessageStrip("matReqError", { type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");

	const focusRow = (index: number) => setTimeout(() => {
		((table.getItems()[index] as ColumnListItem | undefined)?.getCells()[0] as Input | undefined)?.focus();
	}, 100);
	const addRow = () => {
		model.setProperty("/rows", [...rows(), emptyRow()]);
		focusRow(rows().length - 1);
	};

	/** Aufgeteilte Zeile und die letzte daraus entstandene (Enter springt dahinter). */
	const splitEnd = new Map<Row, Row>();

	/** Menge und Einheit aus dem Text übernehmen; mehrere Positionen in einem Satz werden eigene Zeilen. */
	const readText = (row: Row): void => {
		if (row.article?.name === row.text.trim()) return;
		const entries = parseEntries(row.text);
		const [first, ...more] = entries;
		if (!first || (!more.length && first.quantity === 1 && !first.unit)) return;
		Object.assign(row, { text: first.name, article: null, quantity: first.quantity, unit: first.unit ?? row.unit });
		const added = more.map((e) => ({ ...emptyRow(), text: e.name, quantity: e.quantity, unit: e.unit ?? "Stk" }));
		const list = [...rows()];
		list.splice(list.indexOf(row) + 1, 0, ...added);
		model.setProperty("/rows", list);
		model.refresh(true);
		const end = added[added.length - 1];
		if (end) splitEnd.set(row, end);
	};

	/** Auswahl aus Materialstamm bzw. Lexware Office (nachrangig, über das Symbol im Feld). */
	const pickArticle = (row: Row) => {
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
				if (article) Object.assign(row, { article, text: article.name, unit: article.unit });
				model.refresh(true);
				picker.destroy();
			},
			cancel: () => picker.destroy(),
		});
		picker.setModel(list);
		picker.bindAggregation("items", { path: "/items", template: new StandardListItem({ title: "{name}", description: "{info}" }) });
		picker.open("");
	};

	const material = new Input({
		value: "{mr>text}", width: "100%", maxLength: 1000, placeholder: "z. B. 10 Rollen Randdämmstreifen", autocomplete: false,
		showValueHelp: true, valueHelpIconSrc: "sap-icon://search",
		valueHelpRequest: (event) => pickArticle(rowOf(event)),
		liveChange: () => { strip.setVisible(false); },
		change: (event) => { readText(rowOf(event)); },
		submit: (event) => {
			const row = rowOf(event);
			if (!row.text.trim()) return;
			readText(row);
			const index = rows().indexOf(splitEnd.get(row) ?? row);
			splitEnd.delete(row);
			if (index === rows().length - 1) addRow();
			else focusRow(index + 1);
		},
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

	const table = new Table("matReqTable", {
		width: "100%", contextualWidth: "Auto", popinLayout: "GridSmall", columns: [
			new Column({ header: new Text({ text: "Material", wrapping: false }) }),
			new Column({ header: new Text({ text: "Menge", wrapping: false }), width: "9rem" }),
			new Column({ header: new Text({ text: "Einheit", wrapping: false }), width: "7.5rem" }),
			new Column({ header: new Text({ text: "Bemerkung", wrapping: false }), width: "15rem", minScreenWidth: "Desktop", demandPopin: true }),
			new Column({ header: new Text({ text: "Foto", wrapping: false }), width: "11rem", minScreenWidth: "Desktop", demandPopin: true,
				visible: session.has("files.upload") }),
			new Column({ width: "3rem" }),
		],
	});
	table.bindItems({ path: "mr>/rows", templateShareable: false, template: new ColumnListItem({ vAlign: "Middle", cells: [
		material,
		new StepInput({ value: "{mr>quantity}", min: 0, max: 1000000, step: 1, width: "100%",
			// Lose Ware mit Nachkommastellen (2,5 m³), Gebinde und Stück ganzzahlig.
			displayValuePrecision: "{= ['t', 'm³', 'm²', 'lfm', 'kg', 'l'].indexOf(${mr>unit}) >= 0 ? 2 : 0 }" }),
		new ComboBox({ value: "{mr>unit}", width: "100%",
			items: { path: "mr>/units", templateShareable: false, template: new Item({ key: "{mr>}", text: "{mr>}" }) } }),
		new Input({ value: "{mr>notes}", width: "100%", maxLength: 500, placeholder: "optional" }),
		new HBox({ alignItems: "Center", items: [
			new Button({ text: "Foto hinzufügen", icon: "sap-icon://add-photo", type: "Transparent", visible: "{= !${mr>photoName} }", press: (e) => pickPhoto(rowOf(e)) }),
			new Text({ text: "{mr>photoName}", tooltip: "{mr>photoName}", wrapping: false, visible: "{= !!${mr>photoName} }" }),
			new Button({ icon: "sap-icon://decline", type: "Transparent", tooltip: "Foto entfernen", visible: "{= !!${mr>photoName} }", press: (e) => {
				Object.assign(rowOf(e), { photo: null, photoName: "", photoFileId: null });
				model.refresh(true);
			} }),
		] }),
		new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: "Position entfernen", press: (e) => {
			const rest = rows().filter((r) => r !== rowOf(e));
			model.setProperty("/rows", rest.length ? rest : [emptyRow()]);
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
			for (const row of [...rows()]) readText(row);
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
			resizable: true, draggable: true, stretch: window.innerWidth < 760,
			content: [new VBox({ items: [
				strip,
				table,
				new Button("matReqAdd", { text: "Weitere Position", icon: "sap-icon://add", type: "Transparent", press: addRow }).addStyleClass("sapUiTinyMarginTop"),
				new HBox({ wrap: "Wrap", items: [
					new VBox({ items: [new Label({ text: "Benötigt bis", labelFor: needed }), needed] }).addStyleClass("sapUiMediumMarginEnd sapUiSmallMarginBottom"),
					new VBox({ items: [new Label({ text: "Lieferart", labelFor: mode }), mode] }).addStyleClass("sapUiSmallMarginBottom"),
				] }).addStyleClass("sapUiSmallMarginTop"),
			] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button("matReqSubmit", { text: "Anfordern", type: "Emphasized", press: () => void submit() }),
			endButton: new Button({ text: "Abbrechen", press: () => guard.cancel() }),
			afterOpen: () => focusRow(0),
			afterClose: () => {
				dialog.destroy();
				resolve(count);
			},
		});
		dialog.setModel(model, "mr");
		// Nur gefragt wird, wenn schon Material eingetragen ist.
		const guard = guardDiscard(dialog, () => snapshotOf(rows().filter((r) => r.text.trim() || r.photoName).map((r) => [r.text, r.quantity, r.unit, r.notes, r.photoName])));
		dialog.open();
	});
}
