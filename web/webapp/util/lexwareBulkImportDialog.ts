/**
 * Dialog „Kunden aus Lexware übernehmen“ (Kundenliste): Vorschau aller Kunden aus Lexware Office mit Stand (neu, bereits
 * verknüpft, mögliche Dublette), Auswahl, Übernahme als Hintergrundauftrag mit Fortschritt und Ergebnis. Einzelne Kunden
 * lassen sich weiterhin über die Suche übernehmen (openLexwareImportDialog).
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
import Title from "sap/m/Title";
import MessageStrip from "sap/m/MessageStrip";
import ObjectStatus from "sap/m/ObjectStatus";
import ObjectIdentifier from "sap/m/ObjectIdentifier";
import ProgressIndicator from "sap/m/ProgressIndicator";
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
	allItems, allText, filterRows, importItems, previewRows, previewSummary, progressPercent, progressText, resultText, startText,
	type ImportFilter, type ImportRow, type LexwareImportJobStatus, type LexwareImportPreview,
} from "./lexwareImport";

const TITLE = "Kunden aus Lexware übernehmen";
const BASE = "lexware/contacts/bulk-import";

/** Öffnet den Dialog. Liefert true, wenn Kunden angelegt oder verknüpft wurden. */
export function openLexwareBulkImportDialog(options: { canLink: boolean }): Promise<boolean> {
	return new Promise((resolve) => {
		let all: ImportRow[] = [];
		let changed = false;
		let timer: number | undefined;
		const model = new JSONModel({
			phase: "loading", rows: [] as ImportRow[], filter: "open" as ImportFilter, query: "", summary: "", loadedAt: "", truncated: false,
			counts: { open: 0, new: 0, duplicate: 0, linked: 0 }, selected: 0, startText: startText(0), allCount: 0, allText: allText([]),
			job: null as LexwareImportJobStatus | null, percent: 0, progress: "", result: "", error: "",
		});
		const refreshRows = (): void => {
			model.setProperty("/rows", filterRows(all, model.getProperty("/filter") as ImportFilter, String(model.getProperty("/query") ?? "")));
			const selected = all.filter((r) => r.selected && r.selectable).length;
			model.setProperty("/selected", selected);
			model.setProperty("/startText", startText(selected));
			model.setProperty("/allCount", allItems(all).length);
			model.setProperty("/allText", allText(all));
		};
		const applyJob = (job: LexwareImportJobStatus): void => {
			model.setProperty("/job", job);
			model.setProperty("/percent", progressPercent(job));
			model.setProperty("/progress", job.running ? `${progressText(job)}. ${job.message ?? ""}`.trim() : progressText(job));
			model.setProperty("/result", resultText(job));
		};
		const poll = async (): Promise<void> => {
			try {
				const job = await get<LexwareImportJobStatus>(BASE);
				applyJob(job);
				if (job.running) {
					timer = window.setTimeout(() => void poll(), 1000);
					return;
				}
				changed = changed || job.created + job.linked > 0;
				model.setProperty("/phase", "done");
			} catch (error) {
				model.setProperty("/error", problemMessage(error));
				model.setProperty("/phase", "done");
			}
		};
		const load = async (refresh: boolean): Promise<void> => {
			model.setProperty("/phase", "loading");
			model.setProperty("/error", "");
			dialog.setBusy(true);
			try {
				const running = await get<LexwareImportJobStatus>(BASE).catch(() => null);
				if (running?.running) {
					applyJob(running);
					model.setProperty("/phase", "running");
					void poll();
					return;
				}
				const preview = await get<LexwareImportPreview>(`${BASE}/preview`, refresh ? { refresh: true } : undefined);
				all = previewRows(preview, options.canLink);
				model.setProperty("/summary", previewSummary(preview));
				model.setProperty("/truncated", preview.truncated);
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
		const start = async (everything = false): Promise<void> => {
			const items = everything ? allItems(all) : importItems(all);
			if (items.length === 0) return;
			try {
				const job = await post<LexwareImportJobStatus>(BASE, { items });
				applyJob(job);
				model.setProperty("/phase", "running");
				void poll();
			} catch (error) {
				MessageBox.error(problemMessage(error), { title: TITLE });
			}
		};
		const setAll = (selected: boolean): void => {
			const visible = new Set((model.getProperty("/rows") as ImportRow[]).map((r) => r.id));
			for (const row of all) if (row.selectable && visible.has(row.id)) row.selected = selected;
			refreshRows();
		};

		const table = new Table({
			mode: "{= ${/filter} === 'linked' ? 'None' : 'MultiSelect' }", growing: true, growingThreshold: 100, growingScrollToLoad: true,
			sticky: ["HeaderToolbar", "ColumnHeaders"], visible: "{= ${/phase} === 'preview' }", popinLayout: "GridSmall", contextualWidth: "Auto",
			noDataText: "{= ${/filter} === 'linked' ? 'Kein Kunde aus Lexware Office ist bereits verknüpft.' : 'Keine Kunden zum Übernehmen gefunden.' }",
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
					const row = item.getBindingContext()?.getObject() as ImportRow | undefined;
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
				new SearchField({ width: "16rem", placeholder: "Name, Nummer, Ort, E-Mail", value: "{/query}", liveChange: () => refreshRows(),
					layoutData: new OverflowToolbarLayoutData({ priority: "NeverOverflow" }) }),
				new Button({ text: "Alle auswählen", press: () => setAll(true), visible: "{= ${/filter} !== 'linked' }" }),
				new Button({ text: "Auswahl aufheben", press: () => setAll(false), visible: "{= ${/filter} !== 'linked' }" }),
				new Button({ icon: "sap-icon://refresh", tooltip: "Liste neu aus Lexware Office laden", press: () => void load(true) }),
			] }),
			columns: [
				new Column({ header: new Text({ text: "Kunde in Lexware Office" }) }),
				new Column({ header: new Text({ text: "Anschrift" }), minScreenWidth: "Tablet", demandPopin: true }),
				new Column({ header: new Text({ text: "E-Mail" }), minScreenWidth: "Desktop", demandPopin: true }),
				new Column({ header: new Text({ text: "Stand" }), width: "10rem" }),
				new Column({ header: new Text({ text: "Treffer in EstrichONE" }), minScreenWidth: "Tablet", demandPopin: true }),
				new Column({ header: new Text({ text: "Übernehmen als" }), width: "13rem", minScreenWidth: "Tablet", demandPopin: true }),
			],
			items: {
				path: "/rows",
				template: new ColumnListItem({
					selected: "{selected}",
					cells: [
						new ObjectIdentifier({ title: "{name}", text: "{= ${number} ? 'Kundennummer ' + ${number} : '' }" }),
						new Text({ text: "{place}", wrapping: false }),
						new Text({ text: "{email}", wrapping: false }),
						new ObjectStatus({ text: "{stateText}", state: "{stateState}" }),
						new VBox({ renderType: "Bare", items: [
							new Text({ text: "{matchName}", wrapping: false }),
							new Text({ text: "{matchReasons}", visible: "{= !!${matchReasons} }", wrapping: false }).addStyleClass("eoMuted"),
						] }),
						new VBox({ renderType: "Bare", items: [
							new Text({ text: "Neuer Kunde", visible: "{= ${state} === 'new' }" }),
							new Text({ text: "Wird übersprungen", visible: "{= ${state} === 'linked' }" }).addStyleClass("eoMuted"),
							new Select({ selectedKey: "{action}", width: "100%", visible: "{= ${state} === 'duplicate' }", change: () => refreshRows(), items: [
								new Item({ key: "link", text: "Mit Treffer verknüpfen", enabled: options.canLink ? "{= !${matchLinked} }" : false }),
								new Item({ key: "createAnyway", text: "Trotzdem neu anlegen" }),
							] }),
						] }),
					],
				}),
			},
		});

		const progress = new VBox({ visible: "{= ${/phase} === 'running' || ${/phase} === 'done' }", items: [
			new Title({ text: "{= ${/phase} === 'running' ? 'Übernahme läuft' : 'Übernahme abgeschlossen' }", level: "H3" }).addStyleClass("sapUiTinyMarginBottom"),
			new ProgressIndicator({ percentValue: "{/percent}", displayValue: "{/progress}", showValue: true, width: "100%",
				state: "{= ${/phase} === 'done' ? (${/job/failed} > 0 ? 'Warning' : 'Success') : 'Information' }" }),
			new Text({ text: "Sie können dieses Fenster schließen. Die Übernahme läuft auf dem Server weiter.", visible: "{= ${/phase} === 'running' }" })
				.addStyleClass("eoMuted sapUiTinyMarginTop"),
			new MessageStrip({ text: "{/result}", type: "{= ${/job/failed} > 0 ? 'Warning' : 'Success' }", showIcon: true, visible: "{= ${/phase} === 'done' && !!${/job} }" })
				.addStyleClass("sapUiSmallMarginTop"),
			new List({ headerText: "Nicht übernommen", visible: "{= ${/phase} === 'done' && ${/job/issues}.length > 0 }", growing: true, growingThreshold: 20,
				items: { path: "/job/issues", template: new StandardListItem({ title: "{name}", description: "{reason}" }) } }).addStyleClass("sapUiSmallMarginTop"),
		] });

		const dialog = new Dialog({
			title: TITLE, ...largeDialogSize(Math.min(window.innerWidth, 1280)), contentHeight: "75vh", resizable: true, draggable: true,
			stretch: window.innerWidth < 600,
			content: [new VBox({ items: [
				new MessageStrip({ type: "Information", showIcon: true, text: "EstrichONE lädt alle Kunden aus Lexware Office und vergleicht sie mit den vorhandenen Kunden. "
					+ "Neue Kunden sind vorausgewählt. Bei möglichen Dubletten entscheiden Sie selbst: mit dem Treffer verknüpfen oder trotzdem neu anlegen. "
					+ "„Alle übernehmen“ legt alle neuen Kunden an; mögliche Dubletten bleiben dabei stehen. Bereits verknüpfte Kunden werden nie doppelt angelegt." }).addStyleClass("sapUiSmallMarginBottom"),
				new MessageStrip({ type: "Error", showIcon: true, text: "{/error}", visible: "{= !!${/error} }" }).addStyleClass("sapUiSmallMarginBottom"),
				new Text({ text: "Kunden werden aus Lexware Office geladen. Bei vielen Kunden kann das einen Moment dauern.", visible: "{= ${/phase} === 'loading' }" }),
				new Text({ text: "{/summary}", visible: "{= ${/phase} === 'preview' && !!${/summary} }" }).addStyleClass("eoStrong sapUiTinyMarginBottom"),
				new MessageStrip({ type: "Warning", showIcon: true, visible: "{/truncated}",
					text: "Es werden nur die ersten 5.000 Kunden angezeigt. Übernehmen Sie diese und laden Sie die Liste danach neu." }).addStyleClass("sapUiTinyMarginBottom"),
				table,
				new Text({ text: "{/loadedAt}", visible: "{= ${/phase} === 'preview' }" }).addStyleClass("eoMuted sapUiTinyMarginTop"),
				progress,
			] }).addStyleClass("sapUiSmallMargin")],
			buttons: [
				new Button({ text: "{/allText}", icon: "sap-icon://download", enabled: "{= ${/allCount} > 0 }", visible: "{= ${/phase} === 'preview' }",
					tooltip: "Alle neuen Kunden mit einem Klick anlegen. Mögliche Dubletten bleiben stehen; über sie entscheiden Sie einzeln.",
					press: () => void start(true) }),
				new Button({ text: "{/startText}", type: "Emphasized", icon: "sap-icon://download", enabled: "{= ${/selected} > 0 }",
					visible: "{= ${/phase} === 'preview' }", press: () => void start() }),
				// Nach der Übernahme hat sich nur EstrichONE geändert (neue Kunden und Verknüpfungen): Die Vorschau vergleicht die
				// zuletzt geladene Kontaktliste neu, ohne sie erneut aus Lexware Office zu holen. So wartet sie nicht hinter einem
				// laufenden Abgleich auf Lexware Office; frisch aus Lexware Office lädt die Schaltfläche in der Kopfzeile.
				new Button({ text: "Vorschau neu laden", visible: "{= ${/phase} === 'done' }", press: () => void load(false) }),
				new Button({ text: "Schließen", press: () => dialog.close() }),
			],
			afterClose: () => {
				window.clearTimeout(timer);
				dialog.destroy();
				model.destroy();
				if (changed) showToast("Kunden aus Lexware Office übernommen");
				resolve(changed);
			},
		});
		dialog.setModel(model);
		dialog.addStyleClass("eoLexwareBulkImport sapUiSizeCompact");
		dialog.setBusyIndicatorDelay(0);
		dialog.open();
		void load(false);
	});
}
