/**
 * Übernahme der bisherigen Excel-Tankliste: Datei wählen, Vorschau mit Fehlerliste, Namen der Liste auf Benutzer (und optional
 * ihr Fahrzeug) zuordnen, Abgleich mit „Einzeln berechnet“, dann übernehmen. Bereits übernommene Zeilen überspringt der Server.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Text from "sap/m/Text";
import Label from "sap/m/Label";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import FlexBox from "sap/m/FlexBox";
import Select from "sap/m/Select";
import CheckBox from "sap/m/CheckBox";
import MessageStrip from "sap/m/MessageStrip";
import MessageBox from "sap/m/MessageBox";
import ObjectStatus from "sap/m/ObjectStatus";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import IconTabBar from "sap/m/IconTabBar";
import IconTabFilter from "sap/m/IconTabFilter";
import Item from "sap/ui/core/Item";
import type Control from "sap/ui/core/Control";
import { api, get, post, problemMessage } from "./api";
import { date, money } from "./format";
import { itemKinds, km, liters, monthText, paymentMethods, type FuelItemKind, type FuelItemUse } from "./fuel";
import type { FuelOptions } from "./fuelDialogs";
import { showToast } from "./toast";

export interface FuelImportItem {
	kind: FuelItemKind;
	use: FuelItemUse;
	liters: number | null;
	amount: number | null;
	statedPricePerLiter: number | null;
}

export interface FuelImportRow {
	row: number;
	importKey: string;
	date: string | null;
	time: string | null;
	name: string;
	station: string | null;
	odometerKm: number | null;
	vehicleHint: string | null;
	vehicleId: string | null;
	items: FuelImportItem[];
	total: number;
	sheetTotal: number | null;
	errors: string[];
	warnings: string[];
	alreadyImported: boolean;
}

export interface FuelImportPreview {
	title: string | null;
	sheetName: string;
	headerRow: number;
	columns: string[];
	rows: FuelImportRow[];
	names: { name: string; rows: number; suggestedUserId: string | null; suggestedUserName: string | null }[];
	valid: number;
	withErrors: number;
	alreadyImported: number;
	checks: { name: string; month: string; sheetAmount: number; rowsAmount: number }[];
}

export interface FuelImportResult {
	created: number;
	skipped: number;
	alreadyImported: number;
	failed: { row: number; message: string }[];
}

/** Kurztext der Positionen einer gelesenen Zeile. */
export function importItemsText(items: FuelImportItem[]): string {
	return items.map((i) => {
		if (i.kind === "carWash") return `Wäsche ${i.amount !== null ? money(i.amount) : ""}`.trim();
		const amount = i.amount !== null ? money(i.amount) : "Preis fehlt";
		return `${i.liters !== null ? `${liters(i.liters)} ` : ""}${itemKinds[i.kind]}${i.use === "canister" ? " (Kanister)" : ""} ${amount}`;
	}).join("\n");
}

/**
 * Zu übernehmende Zeilen: ohne Fehler, noch nicht übernommen, mit zugeordnetem Benutzer. Die Fahrzeugangabe aus der Liste
 * geht als Notiz mit, wenn sie keinem Fahrzeug zugeordnet werden konnte.
 */
export function commitRows(preview: FuelImportPreview, mapped: (name: string) => boolean) {
	return preview.rows.filter((r) => r.errors.length === 0 && !r.alreadyImported && r.date && mapped(r.name)).map((r) => ({
		row: r.row, importKey: r.importKey, date: r.date, time: r.time, name: r.name, station: r.station, odometerKm: r.odometerKm, vehicleId: r.vehicleId,
		notes: r.vehicleId === null && r.vehicleHint ? `Fahrzeugangabe in der Liste: ${r.vehicleHint}` : null,
		items: r.items.map((i) => ({ kind: i.kind, use: i.use, liters: i.liters, amount: i.amount, statedPricePerLiter: i.statedPricePerLiter })),
	}));
}

function column(text: string, options: { width?: string; hAlign?: "Begin" | "End"; minScreenWidth?: string } = {}): Column {
	return new Column({ header: new Text({ text }), width: options.width, hAlign: options.hAlign ?? "Begin",
		minScreenWidth: options.minScreenWidth, demandPopin: !!options.minScreenWidth });
}

/** Dialog „Excel-Tankliste übernehmen“. Liefert true, wenn Belege übernommen wurden. */
export async function importFuelList(): Promise<boolean> {
	const [users, options] = await Promise.all([
		get<{ id: string; displayName: string; isActive: boolean }[]>("directory/users").catch(() => []),
		get<FuelOptions>("fuel-receipts/options").catch(() => null),
	]);
	const activeUsers = users.filter((u) => u.isActive);
	const vehicles = options?.vehicles ?? [];
	let file: File | null = null;
	let preview: FuelImportPreview | null = null;
	const userSelects = new Map<string, Select>();
	const vehicleSelects = new Map<string, Select>();

	const fileText = new Text({ text: "Noch keine Datei gewählt." });
	const chooseButton = new Button({ text: "Datei wählen", icon: "sap-icon://excel-attachment", press: () => {
		const input = document.createElement("input");
		input.type = "file";
		input.accept = ".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
		input.addEventListener("change", () => {
			file = input.files?.[0] ?? null;
			if (file) {
				fileText.setText(file.name);
				void load();
			}
		});
		input.click();
	} });
	const secondUse = new Select({ selectedKey: "canister", change: () => void load(), items: [
		new Item({ key: "canister", text: "Kanister bzw. Maschine" }), new Item({ key: "vehicle", text: "Weiteres Fahrzeug" })] });
	const kind = new Select({ selectedKey: "diesel", change: () => void load(), items: [new Item({ key: "diesel", text: "Diesel" }), new Item({ key: "petrol", text: "Benzin" })] });
	const payment = new Select({ selectedKey: "fuelCard", items: Object.entries(paymentMethods).map(([key, text]) => new Item({ key, text })) });
	const checked = new CheckBox({ text: "Als geprüft übernehmen (bereits abgerechnete Altdaten)", selected: true });
	const field = (label: string, control: Control) => new VBox({ items: [new Label({ text: label, labelFor: control }), control] }).addStyleClass("sapUiSmallMarginEnd");
	const settings = new FlexBox({ wrap: "Wrap", alignItems: "End", items: [
		field("Excel-Datei (.xlsx)", new HBox({ alignItems: "Center", items: [chooseButton, fileText.addStyleClass("sapUiSmallMarginBegin")] })),
		field("Zweite Spalte Menge/Preis", secondUse), field("Kraftstoff", kind), field("Bezahlt mit", payment), checked,
	] }).addStyleClass("sapUiSmallMarginBottom");
	const summary = new MessageStrip({ visible: false, showIcon: true }).addStyleClass("sapUiSmallMarginBottom");
	const tabs = new IconTabBar({ visible: false, expandable: false, applyContentPadding: false, headerBackgroundDesign: "Transparent" });
	const intro = new Text({ text: "Laden Sie Ihre bisherige Tankliste hoch (Spalten Datum, Name, Menge, Preis, Menge, Preis, Ort, Zeit u. Preis /L, Summe, "
		+ "Kilometerstand). Sie sehen vor der Übernahme alle Zeilen, Fehler und Hinweise. Ordnen Sie jedem Namen einen Benutzer zu. "
		+ "Zeilen mit Fehlern werden nicht übernommen: Korrigieren Sie sie in Excel und laden Sie die Datei erneut hoch, bereits übernommene Zeilen "
		+ "werden dabei übersprungen." }).addStyleClass("sapUiSmallMarginBottom");

	const mappingTable = () => new Table({
		noDataText: "Keine Namen gefunden.",
		columns: [column("Name in der Liste"), column("Zeilen", { width: "6rem", hAlign: "End" }), column("Benutzer", { width: "16rem" }),
			column("Fahrzeug (optional)", { width: "16rem", minScreenWidth: "40rem" })],
		items: preview!.names.map((n) => {
			const user = userSelects.get(n.name) ?? new Select({ width: "100%", selectedKey: n.suggestedUserId ?? "", change: refreshCount,
				items: [new Item({ key: "", text: "Nicht übernehmen" }), ...activeUsers.map((u) => new Item({ key: u.id, text: u.displayName }))] });
			const vehicle = vehicleSelects.get(n.name) ?? new Select({ width: "100%", selectedKey: "", enabled: vehicles.length > 0,
				items: [new Item({ key: "", text: "Ohne Fahrzeug" }), ...vehicles.map((v) => new Item({ key: v.id, text: v.identifier ? `${v.name} (${v.identifier})` : v.name }))] });
			userSelects.set(n.name, user);
			vehicleSelects.set(n.name, vehicle);
			return new ColumnListItem({ cells: [new Text({ text: n.name }), new Text({ text: String(n.rows) }), user, vehicle] });
		}),
	});
	const status = (r: FuelImportRow) => r.alreadyImported ? new ObjectStatus({ text: "Bereits übernommen", state: "None" })
		: r.errors.length ? new ObjectStatus({ text: r.errors.join(" "), state: "Error", icon: "sap-icon://error" })
		: r.warnings.length ? new ObjectStatus({ text: r.warnings.join(" "), state: "Warning", icon: "sap-icon://alert" })
		: new ObjectStatus({ text: "Bereit", state: "Success" });
	const rowsTable = (rows: FuelImportRow[], noData: string) => new Table({
		noDataText: noData, contextualWidth: "Auto", popinLayout: "GridSmall", sticky: ["ColumnHeaders"],
		columns: [column("Zeile", { width: "4.5rem", hAlign: "End" }), column("Datum", { width: "7.5rem" }), column("Name", { width: "7rem" }),
			column("Positionen", { width: "15rem", minScreenWidth: "40rem" }), column("Ort", { width: "8rem", minScreenWidth: "56rem" }),
			column("Kilometerstand", { hAlign: "End", width: "7rem", minScreenWidth: "56rem" }),
			column("Summe", { hAlign: "End", width: "6.5rem" }), column("Prüfung")],
		items: rows.map((r) => new ColumnListItem({
			highlight: r.alreadyImported ? "None" : r.errors.length ? "Error" : r.warnings.length ? "Warning" : "Success",
			cells: [new Text({ text: String(r.row) }), new Text({ text: r.date ? `${date(r.date)}${r.time ? `, ${r.time.slice(0, 5)}` : ""}` : "" }),
				new Text({ text: r.name }), new Text({ text: importItemsText(r.items) }), new Text({ text: r.station ?? "" }),
				new Text({ text: r.odometerKm !== null ? km(r.odometerKm) : r.vehicleHint ?? "" }), new Text({ text: money(r.total) }), status(r)],
		})),
	});
	const checksTable = () => new Table({
		columns: [column("Name"), column("Monat"), column("Einzeln berechnet", { hAlign: "End" }), column("Summe der Zeilen", { hAlign: "End" }),
			column("Abweichung", { hAlign: "End" })],
		items: preview!.checks.map((c) => new ColumnListItem({ cells: [new Text({ text: c.name }), new Text({ text: monthText(c.month) }),
			new Text({ text: money(c.sheetAmount) }), new Text({ text: money(c.rowsAmount) }),
			new ObjectStatus({ text: money(c.rowsAmount - c.sheetAmount), state: "Warning" })] })),
	});

	const mapped = (name: string) => !!userSelects.get(name)?.getSelectedKey();
	const importButton = new Button({ text: "Übernehmen", type: "Emphasized", enabled: false, press: () => void commit() });
	function refreshCount(): void {
		if (!preview) return;
		const count = commitRows(preview, mapped).length;
		importButton.setText(count === 1 ? "1 Beleg übernehmen" : `${count} Belege übernehmen`).setEnabled(count > 0);
	}

	async function load(): Promise<void> {
		if (!file) return;
		dialog.setBusy(true);
		try {
			preview = await api<FuelImportPreview>("fuel-receipts/import/preview", {
				method: "POST", raw: file, query: { secondUse: secondUse.getSelectedKey(), kind: kind.getSelectedKey() },
				headers: { "Content-Type": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" },
			});
			const p = preview;
			summary.setType(p.withErrors ? "Warning" : "Information").setVisible(true).setText(
				`${p.title ? `${p.title}: ` : ""}${p.rows.length} Belege gelesen, ${p.valid} übernehmbar`
				+ `${p.withErrors ? `, ${p.withErrors} mit Fehlern` : ""}${p.alreadyImported ? `, ${p.alreadyImported} bereits übernommen` : ""}.`
				+ (p.checks.length ? ` In „Einzeln berechnet“ weichen ${p.checks.length} Summen von den Zeilen ab.` : ""));
			tabs.destroyItems();
			const problems = p.rows.filter((r) => !r.alreadyImported && (r.errors.length || r.warnings.length));
			tabs.addItem(new IconTabFilter({ key: "namen", text: "Namen zuordnen", count: String(p.names.length), content: [mappingTable()] }));
			tabs.addItem(new IconTabFilter({ key: "vorschau", text: "Vorschau", count: String(p.rows.length), content: [rowsTable(p.rows, "Keine Zeilen gefunden.")] }));
			tabs.addItem(new IconTabFilter({ key: "fehler", text: "Fehler und Hinweise", count: String(problems.length),
				content: [rowsTable(problems, "Keine Fehler und Hinweise.")] }));
			if (p.checks.length) {
				tabs.addItem(new IconTabFilter({ key: "abgleich", text: "Abgleich „Einzeln berechnet“", count: String(p.checks.length), content: [
					new MessageStrip({ type: "Information", showIcon: true, text: "Die Summen rechts in Ihrer Liste werden mit den Zeilen verglichen. "
						+ "Abweichungen entstehen meist durch vergessene oder doppelte Zeilen in den Formeln. EstrichONE rechnet immer aus den Zeilen." })
						.addStyleClass("sapUiSmallMargin"), checksTable()] }));
			}
			tabs.setSelectedKey(p.withErrors ? "fehler" : "namen").setVisible(true);
			refreshCount();
		} catch (error) {
			preview = null;
			tabs.setVisible(false);
			importButton.setEnabled(false);
			summary.setType("Error").setText(problemMessage(error)).setVisible(true);
		} finally {
			dialog.setBusy(false);
		}
	}

	let changed = false;
	async function commit(): Promise<void> {
		if (!preview) return;
		dialog.setBusy(true);
		try {
			const result = await post<FuelImportResult>("fuel-receipts/import", {
				rows: commitRows(preview, mapped),
				mappings: preview.names.map((n) => ({ name: n.name, userId: userSelects.get(n.name)?.getSelectedKey() || null,
					vehicleId: vehicleSelects.get(n.name)?.getSelectedKey() || null })),
				paymentMethod: payment.getSelectedKey(), markChecked: checked.getSelected(),
			});
			changed = result.created > 0;
			const lines = [`${result.created} Belege übernommen.`,
				...(result.alreadyImported ? [`${result.alreadyImported} Zeilen waren bereits übernommen.`] : []),
				...(result.skipped ? [`${result.skipped} Zeilen ohne zugeordneten Benutzer übersprungen.`] : []),
				...result.failed.map((f) => `Zeile ${f.row}: ${f.message}`)];
			if (result.failed.length) {
				MessageBox.warning(lines.join("\n"), { title: "Excel-Tankliste übernehmen" });
			} else {
				showToast(lines.join(" "));
			}
			dialog.close();
		} catch (error) {
			summary.setType("Error").setText(problemMessage(error)).setVisible(true);
		} finally {
			dialog.setBusy(false);
		}
	}

	const dialog = new Dialog({
		title: "Excel-Tankliste übernehmen", contentWidth: "72rem", contentHeight: "80%", resizable: true, draggable: true,
		content: [intro, settings, summary, tabs],
		beginButton: importButton,
		endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
	});
	dialog.addStyleClass("sapUiContentPadding");
	return new Promise((resolve) => {
		dialog.attachAfterClose(() => { dialog.destroy(); resolve(changed); });
		dialog.open();
	});
}
