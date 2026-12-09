import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Text from "sap/m/Text";
import Title from "sap/m/Title";
import OverflowToolbar from "sap/m/OverflowToolbar";
import type VBox from "sap/m/VBox";
import type MenuItem from "sap/m/MenuItem";
import { get } from "../../util/api";
import { downloadBlob } from "../../util/timesheetDialogs";
import MessageBox from "sap/m/MessageBox";
import { isoDay } from "../../util/days";
import { date, money } from "../../util/format";
import { fileUrl } from "../../util/looseUpload";
import type { RouteMatch } from "../../util/router";
import {
	allowedDecisions, consumption, defaultRange, fuelQuery, fuelStatus, itemsText, km, liters, monthText, paymentMethods, pricesText,
	statisticRows, summaryTable, timeText, warningSummary, type FuelDecision, type FuelFilter, type FuelReceiptResponse, type FuelSummaryResponse,
	type FuelVehicleStatistics,
} from "../../util/fuel";
import { decideFuel, editFuelReceipt, openFuelReceipt, type FuelOptions } from "../../util/fuelDialogs";
import { importFuelList } from "../../util/fuelImport";

const toDate = (day: string | null) => (day ? new Date(`${day}T00:00:00`) : null);

/**
 * Büro › Tankbelege: Belege aus den Apps prüfen, freigeben, ablehnen, erstatten bzw. buchen; Hinweise zur Plausibilität,
 * Liste wie die Excel-Tankliste (filterbar nach Zeitraum, Mitarbeiter, Fahrzeug, Tankstelle), Summen je Mitarbeiter und Monat,
 * Auswertung je Fahrzeug, Ausgabe als Excel, CSV und PDF sowie Übernahme der bisherigen Excel-Tankliste.
 * Ohne fuel.manage: nur die eigenen Belege.
 * @namespace estrichone.controller.office
 */
export default class FuelReceipts extends BaseController {
	private receipts: FuelReceiptResponse[] = [];

	onInit(): void {
		const range = defaultRange(isoDay(new Date()));
		this.local({
			items: [], busy: false, tab: "belege", manage: false, allowed: [], subtitle: "", stations: [],
			fromDate: toDate(range.from), toDate: toDate(range.to), rangeText: "",
			filter: { vehicleId: "", userId: "", status: "", paymentMethod: "", warningsOnly: false, station: "" },
			vehicleOptions: [{ key: "", text: "Alle Fahrzeuge" }], peopleOptions: [{ key: "", text: "Alle Mitarbeiter" }],
			statVehicles: [], statRows: [],
		});
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const m = this.model();
		const manage = this.has("fuel.manage");
		m.setProperty("/manage", manage);
		m.setProperty("/subtitle", manage
			? "Belege aus den Apps prüfen, freigeben und erstatten bzw. buchen. Mit Hinweisen zur Plausibilität, Summen je Mitarbeiter und Monat und Ausgabe wie die bisherige Tankliste."
			: "Ihre Tankbelege. Erfassen Sie neue Belege in der App oder hier.");
		const vehicle = match.query.get("fahrzeug");
		if (vehicle) m.setProperty("/filter/vehicleId", vehicle);
		const status = match.query.get("status");
		if (status) m.setProperty("/filter/status", status);
		const tab = match.query.get("reiter");
		if ((tab === "auswertung" || tab === "summen") && manage) m.setProperty("/tab", tab);
		const [options, people] = await Promise.all([
			get<FuelOptions>("fuel-receipts/options").catch(() => null),
			manage ? get<{ id: string; displayName: string }[]>("directory/users").catch(() => []) : Promise.resolve([]),
		]);
		m.setProperty("/vehicleOptions", [{ key: "", text: "Alle Fahrzeuge" },
			...(options?.vehicles ?? []).map((v) => ({ key: v.id, text: v.identifier ? `${v.name} (${v.identifier})` : v.name }))]);
		m.setProperty("/peopleOptions", [{ key: "", text: "Alle Mitarbeiter" }, ...people.map((p) => ({ key: p.id, text: p.displayName }))]);
		m.setProperty("/stations", (options?.stations ?? []).map((name) => ({ name })));
		await this.load();
		const open = match.query.get("beleg");
		if (open) {
			this.setQuery({ beleg: null });
			const receipt = this.receipts.find((r) => r.id === open) ?? await get<FuelReceiptResponse>(`fuel-receipts/${open}`).catch(() => null);
			if (receipt) openFuelReceipt(receipt, manage, () => void this.load());
		}
	}

	onRefresh(): void { void this.load(); }

	onTab(): void { void this.load(); }

	private filter(): FuelFilter {
		const m = this.model();
		const f = m.getProperty("/filter") as Omit<FuelFilter, "from" | "to">;
		const from = m.getProperty("/fromDate") as Date | null;
		const to = m.getProperty("/toDate") as Date | null;
		return { ...f, from: from ? isoDay(from) : null, to: to ? isoDay(to) : null };
	}

	private async load(): Promise<void> {
		const m = this.model();
		const manage = m.getProperty("/manage") as boolean;
		const filter = this.filter();
		m.setProperty("/busy", true);
		m.setProperty("/rangeText", `${date(filter.from)} bis ${date(filter.to)}`);
		try {
			const tab = m.getProperty("/tab") as string;
			const query = fuelQuery(filter);
			const [items, stats, summary] = await Promise.all([
				manage ? get<FuelReceiptResponse[]>("fuel-receipts", query) : get<FuelReceiptResponse[]>("fuel-receipts/mine", { limit: 300, withoutVehicle: true }),
				manage && tab === "auswertung"
					? get<FuelVehicleStatistics[]>("fuel-receipts/statistics", { from: filter.from ?? undefined, to: filter.to ?? undefined, vehicleId: filter.vehicleId || undefined })
					: Promise.resolve(null),
				manage && tab === "summen" ? get<FuelSummaryResponse>("fuel-receipts/summary", { ...query, warningsOnly: undefined }) : Promise.resolve(null),
			]);
			const station = (filter.station ?? "").trim().toLowerCase();
			this.receipts = manage ? items : items.filter((r) => (!filter.from || r.date >= filter.from) && (!filter.to || r.date <= filter.to)
				&& (!filter.vehicleId || r.vehicleId === filter.vehicleId) && (!filter.paymentMethod || r.paymentMethod === filter.paymentMethod)
				&& (!station || (r.station ?? "").toLowerCase().includes(station))
				&& (!filter.status || (filter.status === "open" ? r.status === "new" || r.status === "checked" : r.status === filter.status)));
			m.setProperty("/items", this.receipts.map((r) => this.row(r)));
			if (summary) this.showSummary(summary);
			if (stats) {
				m.setProperty("/statVehicles", stats.map((s) => ({
					...s, title: s.identifier ? `${s.vehicleName} (${s.identifier})` : s.vehicleName, litersText: liters(s.liters),
					adBlueText: s.adBlueLiters ? liters(s.adBlueLiters) : "", costText: money(s.cost), distanceText: s.distanceKm ? km(s.distanceKm) : "",
					consumptionText: consumption(s.averageConsumption),
					monthsText: s.months.length ? `${monthText(s.months[0].month)} bis ${monthText(s.months[s.months.length - 1].month)}` : "",
				})));
				m.setProperty("/statRows", statisticRows(stats).map((r) => ({
					...r, litersText: liters(r.liters), costText: money(r.cost), distanceText: r.distanceKm ? km(r.distanceKm) : "",
					consumptionText: consumption(r.averageConsumption),
				})));
			}
			this.onSelection();
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	/** Tabelle „Summen je Mitarbeiter und Monat“: Spalten je Monat im Zeitraum, Summenzeile (wie „Einzeln berechnet“). */
	private showSummary(summary: FuelSummaryResponse): void {
		const box = this.v().byId("summaryBox") as VBox | undefined;
		if (!box) return;
		box.destroyItems();
		const shape = summaryTable(summary);
		const table = new Table({
			contextualWidth: "Auto", popinLayout: "GridSmall", sticky: ["HeaderToolbar", "ColumnHeaders"], noDataText: "Keine Belege im Zeitraum.",
			headerToolbar: new OverflowToolbar({ content: [new Title({ text: `Summen je Mitarbeiter und Monat, ${date(summary.from)} bis ${date(summary.to)}`, level: "H2" })] }),
			columns: [
				new Column({ width: "14rem", header: new Text({ text: "Name" }) }),
				...shape.columns.map((text) => new Column({ hAlign: "End", header: new Text({ text: `Summe ${text}` }) })),
				new Column({ hAlign: "End", width: "9rem", header: new Text({ text: "Gesamt" }) }),
			],
			items: shape.rows.map((row) => new ColumnListItem({ cells: [
				new Text({ text: row.name }).addStyleClass(row.isTotal ? "eoStrong" : ""),
				...row.values.map((v) => new Text({ text: v ? money(v) : "" }).addStyleClass(row.isTotal ? "eoTabular eoStrong" : "eoTabular")),
				new Text({ text: money(row.total) }).addStyleClass("eoTabular eoStrong"),
			] })),
		});
		box.addItem(table);
	}

	private row(r: FuelReceiptResponse) {
		const status = fuelStatus(r.status, r.paymentMethod);
		const warning = warningSummary(r.warnings);
		return {
			...r, dateText: r.time ? `${date(r.date)}, ${timeText(r.time)}` : date(r.date),
			vehicleText: r.vehicleIdentifier ? `${r.vehicleName} (${r.vehicleIdentifier})` : r.vehicleName,
			itemsText: itemsText(r.items), pricesText: pricesText(r.items), kmText: r.odometerKm ? km(r.odometerKm) : "",
			consumptionText: r.consumptionPer100Km ? consumption(r.consumptionPer100Km) : "", amountText: money(r.amountGross),
			paymentText: paymentMethods[r.paymentMethod], statusText: status.text, statusTone: status.tone,
			warningText: warning.text, warningTone: warning.tone, warningTooltip: r.warnings.map((w) => w.text).join("\n"),
			highlight: warning.tone === "Error" ? "Error" : warning.tone === "Warning" && warning.text !== "Ohne Foto" ? "Warning" : "None",
			thumb: r.imageFileId && r.imageStored ? fileUrl(r.imageFileId, "thumb") : "",
		};
	}

	private selected(): FuelReceiptResponse[] {
		const table = this.v().byId("receipts") as Table | undefined;
		const ids = new Set((table?.getSelectedContexts() ?? []).map((c) => (c.getObject() as FuelReceiptResponse).id));
		return this.receipts.filter((r) => ids.has(r.id));
	}

	onSelection(): void {
		this.model().setProperty("/allowed", allowedDecisions(this.selected()));
	}

	async onDecide(e: Event): Promise<void> {
		const action = (e.getSource() as Control).data("action") as FuelDecision;
		const chosen = this.selected();
		if (!chosen.length) return;
		if (await decideFuel(chosen, action)) {
			(this.v().byId("receipts") as Table | undefined)?.removeSelections(true);
			await this.load();
		}
	}

	onOpen(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as FuelReceiptResponse;
		const receipt = this.receipts.find((r) => r.id === row.id);
		if (receipt) openFuelReceipt(receipt, this.model().getProperty("/manage") as boolean, () => void this.load());
	}

	async onNew(): Promise<void> {
		const vehicleId = this.model().getProperty("/filter/vehicleId") as string;
		if (await editFuelReceipt(null, this.model().getProperty("/manage") as boolean, { vehicleId: vehicleId || undefined })) await this.load();
	}

	onStatVehicle(e: Event): void {
		const s = (e.getSource() as Control).getBindingContext("view")?.getObject() as FuelVehicleStatistics;
		this.model().setProperty("/filter/vehicleId", s.vehicleId);
		this.model().setProperty("/tab", "belege");
		void this.load();
	}

	/** Ausgabe der Belege des Filters: Tankliste als Excel, CSV oder PDF bzw. CSV für die Buchhaltung. */
	async onExport(e: Event): Promise<void> {
		const item = (e.getParameters() as { item?: MenuItem }).item;
		const format = (item?.data("format") as string | undefined) ?? "xlsx";
		const path = format === "datev" ? "fuel-receipts/export.csv" : `fuel-receipts/list.${format}`;
		const filter = this.filter();
		const range = [filter.from, filter.to].filter(Boolean).join(" bis ");
		const base = format === "datev" ? "Tankbelege Buchhaltung" : "Tankliste";
		const name = `${base}${range ? ` ${range}` : ""}.${format === "datev" ? "csv" : format}`;
		// Laden über die Sitzung der Seite statt neuem Tab: Ein neuer Tab sendet nur das Cookie, mit abgelaufenem
		// Zugriffstoken kam dort eine Fehlerseite statt der Datei. Fehler erscheinen als Meldung.
		try {
			await downloadBlob(path, fuelQuery({ ...filter, warningsOnly: false }), name);
		} catch (error) {
			MessageBox.error(error instanceof Error ? error.message : "Die Tankliste konnte nicht erstellt werden.");
		}
	}

	async onImport(): Promise<void> {
		if (await importFuelList()) await this.load();
	}
}
