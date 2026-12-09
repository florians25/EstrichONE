/**
 * Dialog „Material aus Lexware übernehmen“ (Materialstamm): Vorschau der Waren aus Lexware Office mit Stand (neu, bereits
 * verknüpft, mögliche Dublette), Auswahl mit Kopfzeilen-Häkchen und „Alle übernehmen“ für alle neuen Waren. Mögliche
 * Dubletten bleiben dabei stehen; über sie entscheiden Sie einzeln.
 */
import Dialog from "sap/m/Dialog";
import MessageBox from "sap/m/MessageBox";
import Button from "sap/m/Button";
import Text from "sap/m/Text";
import SearchField from "sap/m/SearchField";
import VBox from "sap/m/VBox";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import OverflowToolbar from "sap/m/OverflowToolbar";
import OverflowToolbarLayoutData from "sap/m/OverflowToolbarLayoutData";
import ToolbarSpacer from "sap/m/ToolbarSpacer";
import MessageStrip from "sap/m/MessageStrip";
import ObjectStatus from "sap/m/ObjectStatus";
import ObjectIdentifier from "sap/m/ObjectIdentifier";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import Select from "sap/m/Select";
import Item from "sap/ui/core/Item";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import JSONModel from "sap/ui/model/json/JSONModel";
import { get, post, problemMessage } from "./api";
import { largeDialogSize } from "./dialogSize";
import { showToast } from "./toast";
import {
	filterMaterialRows, materialImportItems, materialImportText, materialPreviewRows, materialPreviewSummary,
	type LexwareMaterialImportResult, type LexwareMaterialPreview, type MaterialImportRow,
} from "./lexware";

const TITLE = "Material aus Lexware übernehmen";
const BASE = "lexware/materials/import";

type Filter = "open" | "new" | "duplicate" | "linked";

/** Öffnet den Dialog. Liefert true, wenn Materialien angelegt oder verknüpft wurden. */
export function openLexwareMaterialImportDialog(): Promise<boolean> {
	return new Promise((resolve) => {
		let all: MaterialImportRow[] = [];
		let changed = false;
		const model = new JSONModel({
			phase: "loading", rows: [] as MaterialImportRow[], filter: "open" as Filter, query: "", summary: "", loadedAt: "",
			counts: { open: 0, new: 0, duplicate: 0, linked: 0 }, selected: 0, newCount: 0, result: null as LexwareMaterialImportResult | null, resultText: "", error: "",
		});
		const refreshRows = (): void => {
			model.setProperty("/rows", filterMaterialRows(all, model.getProperty("/filter") as Filter, String(model.getProperty("/query") ?? "")));
			model.setProperty("/selected", all.filter((r) => r.selected && r.selectable).length);
			model.setProperty("/newCount", all.filter((r) => r.state === "new").length);
		};
		const load = async (refresh: boolean): Promise<void> => {
			model.setProperty("/phase", "loading");
			model.setProperty("/error", "");
			dialog.setBusy(true);
			try {
				const preview = await get<LexwareMaterialPreview>(`${BASE}/preview`, refresh ? { refresh: true } : undefined);
				all = materialPreviewRows(preview);
				model.setProperty("/summary", materialPreviewSummary(preview));
				model.setProperty("/loadedAt", `Stand der Liste aus Lexware Office: ${new Date(preview.loadedAt).toLocaleTimeString("de-DE", { hour: "2-digit", minute: "2-digit" })} Uhr`);
				model.setProperty("/counts", { open: preview.new + preview.duplicates, new: preview.new, duplicate: preview.duplicates, linked: preview.linked });
				model.setProperty("/phase", "preview");
				refreshRows();
			} catch (error) {
				model.setProperty("/error", problemMessage(error));
				model.setProperty("/phase", "preview");
			} finally {
				dialog.setBusy(false);
			}
		};
		const start = async (everything: boolean): Promise<void> => {
			const items = materialImportItems(all, everything);
			if (items.length === 0) return;
			dialog.setBusy(true);
			try {
				const result = await post<LexwareMaterialImportResult>(BASE, { items });
				changed = changed || result.created + result.linked > 0;
				model.setProperty("/result", result);
				model.setProperty("/resultText", materialImportText(result));
				model.setProperty("/phase", "done");
			} catch (error) {
				MessageBox.error(problemMessage(error), { title: TITLE });
			} finally {
				dialog.setBusy(false);
			}
		};
		const setAll = (selected: boolean): void => {
			const visible = new Set((model.getProperty("/rows") as MaterialImportRow[]).map((r) => r.id));
			for (const row of all) if (row.selectable && visible.has(row.id)) row.selected = selected;
			refreshRows();
		};

		const table = new Table({
			mode: "{= ${/filter} === 'linked' ? 'None' : 'MultiSelect' }", growing: true, growingThreshold: 100, growingScrollToLoad: true,
			sticky: ["HeaderToolbar", "ColumnHeaders"], visible: "{= ${/phase} === 'preview' }", popinLayout: "GridSmall", contextualWidth: "Auto",
			noDataText: "{= ${/filter} === 'linked' ? 'Keine Ware aus Lexware Office ist bereits verknüpft.' : 'Keine Waren zum Übernehmen gefunden.' }",
			selectionChange: (e) => {
				const items = (e.getParameter("listItems") ?? []) as ColumnListItem[];
				// Kopfzeilen-Häkchen: gilt für alle Zeilen des Filters, auch die noch nicht nachgeladenen.
				if (e.getParameter("selectAll") === true) {
					setAll(true);
					return;
				}
				if (e.getParameter("selected") === false && items.length > 1 && items.length === table.getItems().length) {
					setAll(false);
					return;
				}
				for (const item of items) {
					const row = item.getBindingContext()?.getObject() as MaterialImportRow | undefined;
					if (row) row.selected = item.getSelected();
				}
				refreshRows();
			},
			headerToolbar: new OverflowToolbar({ content: [
				new SegmentedButton({ selectedKey: "{/filter}", selectionChange: () => refreshRows(), items: [
					new SegmentedButtonItem({ key: "open", text: "Zu übernehmen ({/counts/open})" }),
					new SegmentedButtonItem({ key: "new", text: "Neu ({/counts/new})" }),
					new SegmentedButtonItem({ key: "duplicate", text: "Mögliche Dubletten ({/counts/duplicate})" }),
					new SegmentedButtonItem({ key: "linked", text: "Bereits verknüpft ({/counts/linked})" }),
				] }),
				new ToolbarSpacer(),
				new SearchField({ width: "16rem", placeholder: "Bezeichnung, Artikelnummer", value: "{/query}", liveChange: () => refreshRows(),
					layoutData: new OverflowToolbarLayoutData({ priority: "NeverOverflow" }) }),
				new Button({ icon: "sap-icon://refresh", tooltip: "Liste neu aus Lexware Office laden", press: () => void load(true) }),
			] }),
			columns: [
				new Column({ header: new Text({ text: "Ware in Lexware Office" }) }),
				new Column({ header: new Text({ text: "Verkaufspreis netto" }), width: "11rem", hAlign: "End", minScreenWidth: "Tablet", demandPopin: true }),
				new Column({ header: new Text({ text: "Stand" }), width: "10rem" }),
				new Column({ header: new Text({ text: "Treffer im Materialstamm" }), minScreenWidth: "Tablet", demandPopin: true }),
				new Column({ header: new Text({ text: "Übernehmen als" }), width: "13rem", minScreenWidth: "Tablet", demandPopin: true }),
			],
			items: {
				path: "/rows",
				template: new ColumnListItem({
					selected: "{selected}",
					cells: [
						new ObjectIdentifier({ title: "{article/title}", text: "{numberText}" }),
						new Text({ text: "{priceText}", wrapping: false }),
						new ObjectStatus({ text: "{stateText}", state: "{stateState}" }),
						new VBox({ renderType: "Bare", items: [
							new Text({ text: "{matchText}", wrapping: false }),
							new Text({ text: "{reasons}", visible: "{= !!${reasons} }", wrapping: false }).addStyleClass("eoMuted"),
						] }),
						new VBox({ renderType: "Bare", items: [
							new Text({ text: "Neues Material", visible: "{= ${state} === 'new' }" }),
							new Text({ text: "Wird übersprungen", visible: "{= ${state} === 'linked' }" }).addStyleClass("eoMuted"),
							new Select({ selectedKey: "{action}", width: "100%", visible: "{= ${state} === 'duplicate' }", items: [
								new Item({ key: "link", text: "Mit Treffer verknüpfen", enabled: "{= !${match/linked} }" }),
								new Item({ key: "createAnyway", text: "Trotzdem neu anlegen" }),
							] }),
						] }),
					],
				}),
			},
		});

		const dialog = new Dialog({
			title: TITLE, ...largeDialogSize(Math.min(window.innerWidth, 1200)), contentHeight: "70vh", resizable: true, draggable: true,
			stretch: window.innerWidth < 600,
			content: [new VBox({ items: [
				new MessageStrip({ type: "Information", showIcon: true, text: "EstrichONE lädt die Waren aus Lexware Office und vergleicht sie mit dem Materialstamm "
					+ "(gleiche Artikelnummer oder Bezeichnung). Neue Waren sind vorausgewählt. Bei möglichen Dubletten entscheiden Sie selbst: mit dem Treffer verknüpfen oder trotzdem neu anlegen. "
					+ "„Alle übernehmen“ legt alle neuen Waren als Material an; mögliche Dubletten bleiben dabei stehen. Die Materialnummer vergibt EstrichONE aus dem Nummernkreis." }).addStyleClass("sapUiSmallMarginBottom"),
				new MessageStrip({ type: "Error", showIcon: true, text: "{/error}", visible: "{= !!${/error} }" }).addStyleClass("sapUiSmallMarginBottom"),
				new Text({ text: "Waren werden aus Lexware Office geladen.", visible: "{= ${/phase} === 'loading' }" }),
				new Text({ text: "{/summary}", visible: "{= ${/phase} === 'preview' && !!${/summary} }" }).addStyleClass("eoStrong sapUiTinyMarginBottom"),
				table,
				new Text({ text: "{/loadedAt}", visible: "{= ${/phase} === 'preview' }" }).addStyleClass("eoMuted sapUiTinyMarginTop"),
				new MessageStrip({ text: "{/resultText}", type: "{= ${/result/skipped} > 0 ? 'Warning' : 'Success' }", showIcon: true, visible: "{= ${/phase} === 'done' }" }),
				new List({ headerText: "Nicht übernommen", visible: "{= ${/phase} === 'done' && ${/result/issues}.length > 0 }", growing: true, growingThreshold: 20,
					items: { path: "/result/issues", template: new StandardListItem({ title: "{name}", description: "{reason}" }) } }).addStyleClass("sapUiSmallMarginTop"),
			] }).addStyleClass("sapUiSmallMargin")],
			buttons: [
				new Button({ text: "Alle übernehmen ({/newCount})", icon: "sap-icon://download", enabled: "{= ${/newCount} > 0 }", visible: "{= ${/phase} === 'preview' }",
					tooltip: "Alle neuen Waren mit einem Klick als Material anlegen. Mögliche Dubletten bleiben stehen; über sie entscheiden Sie einzeln.",
					press: () => void start(true) }),
				new Button({ text: "Ausgewählte übernehmen ({/selected})", type: "Emphasized", icon: "sap-icon://download", enabled: "{= ${/selected} > 0 }",
					visible: "{= ${/phase} === 'preview' }", press: () => void start(false) }),
				new Button({ text: "Vorschau neu laden", visible: "{= ${/phase} === 'done' }", press: () => void load(true) }),
				new Button({ text: "Schließen", press: () => dialog.close() }),
			],
			afterClose: () => {
				dialog.destroy();
				model.destroy();
				if (changed) showToast("Material aus Lexware Office übernommen");
				resolve(changed);
			},
		});
		dialog.setModel(model);
		dialog.addStyleClass("eoLexwareMaterialImport sapUiSizeCompact");
		dialog.setBusyIndicatorDelay(0);
		dialog.open();
		void load(false);
	});
}
