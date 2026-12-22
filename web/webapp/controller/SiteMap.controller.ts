import BaseController from "./BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../util/api";
import { allPhases, bauaktePhase, closedPhases, phaseOf, visiblePhases } from "../util/labels";
import type { BauakteMapPoint, BauaktePhase } from "../util/models";
import { session } from "../util/session";
import type { MapMarker } from "../control/LeafletMap";
import type { WarehouseLocation } from "../util/systemSettings";
import { loadWarehouse, warehouseMarker } from "../util/warehouse";

const active: BauaktePhase[] = allPhases.filter((p) => !closedPhases.includes(p));

/** Baustellenkarte (FixFlex: Filter oben fest, Karte füllt den Rest), Liste daneben. @namespace estrichone.controller */
export default class SiteMap extends BaseController {
	private points: BauakteMapPoint[] = [];
	private warehouse: WarehouseLocation | null = null;

	onInit(): void {
		this.local({ all: false, search: "", markers: [], shown: [], subtitle: "", statusOptions: this.options(false) });
	}

	private options(all: boolean) {
		return visiblePhases(null, all ? allPhases : active).map((s) => ({ key: s, text: bauaktePhase[s].text, selected: s !== "cancelled" && s !== "declined" }));
	}

	async onRouteMatched(): Promise<void> {
		await this.load();
	}

	private async load(): Promise<void> {
		await session.people();
		const [points, warehouse] = await Promise.all([
			this.run(() => get<BauakteMapPoint[]>("bauakten/map", { all: this.model().getProperty("/all") })),
			loadWarehouse(),
		]);
		this.points = points ?? [];
		this.warehouse = warehouse;
		this.refresh();
	}

	onAll(): void {
		this.model().setProperty("/statusOptions", this.options(this.model().getProperty("/all")));
		void this.load();
	}

	refresh(): void {
		const m = this.model();
		const statuses = (m.getProperty("/statusOptions") as { key: BauaktePhase; selected: boolean }[]).filter((o) => o.selected).map((o) => o.key);
		const q = String(m.getProperty("/search") ?? "").trim().toLowerCase();
		const shown = this.points.filter((p) => statuses.includes(phaseOf(p)) && (!q || [p.number, p.title, p.street, p.city].some((v) => v?.toLowerCase().includes(q))));
		m.setProperty("/shown", shown);
		m.setProperty("/subtitle", `${shown.length} von ${this.points.length} Baustellen mit Standort`);
		m.setProperty("/markers", [...warehouseMarker(this.warehouse), ...shown.map((p): MapMarker => ({
			id: p.id, latitude: p.latitude, longitude: p.longitude, color: bauaktePhase[phaseOf(p)].color, label: `${p.number ?? "neu"}, ${p.title}`,
			popup: [
				{ text: p.number ?? "noch ohne Nummer" }, { text: p.title, href: `/bauakten/${p.id}`, strong: true },
				{ text: [p.street, p.city].filter(Boolean).join(", ") || "–" }, { text: bauaktePhase[phaseOf(p)].text },
				...(p.responsibleUserId ? [{ text: `Zuständig: ${session.shortName(p.responsibleUserId)}` }] : []),
			],
		}))]);
	}

	onOpen(event: Event): void {
		const p = (event.getSource() as Control).getBindingContext("view")?.getObject() as BauakteMapPoint;
		this.nav(`/bauakten/${p.id}`);
	}

	onMarker(): void {
		// Popup mit Link öffnet Leaflet selbst.
	}

	onList(): void {
		this.nav("/bauakten");
	}
}
