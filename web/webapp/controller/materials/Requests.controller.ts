import BaseController from "../BaseController";
import EventBus from "sap/ui/core/EventBus";
import type Table from "sap/m/Table";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../../util/api";
import { dateTime, quantity } from "../../util/format";
import { isoDay } from "../../util/days";
import type { MaterialRequestLineView, MaterialRequestStatus } from "../../util/models";
import { day } from "../../util/orders";
import { decideLines, markLines, openMaterialList, orderLines } from "../../util/requestDialogs";
import { decisionLines, photoUrl } from "../../util/materialLines";

/**
 * Disposition der Materialanforderungen (List Report über alle Bauakten): Positionen je Bauakte gruppiert, filterbar nach Status,
 * Bedarfstermin und Suche. „Bestellt“ erledigt eine Position mit einem Klick, „Aus Lager“ ist die Ausnahme; seltene Schritte
 * (Bestellung beim Lieferanten, ablehnen) unter „Weitere“. Kommissionierliste als PDF.
 * @namespace estrichone.controller.materials
 */
export default class Requests extends BaseController {
	onInit(): void {
		this.local({ items: [], status: "open", search: "", neededTo: "", busy: false, selected: 0, canManage: false });
		EventBus.getInstance().subscribe("estrichone", "requestsChanged", () => void this.load());
		EventBus.getInstance().subscribe("estrichone", "ordersChanged", () => void this.load());
	}

	async onRouteMatched(): Promise<void> {
		this.model().setProperty("/canManage", this.has("materials.manage"));
		await this.load();
	}

	onRefresh(): void { void this.load(); }

	private async load(): Promise<void> {
		const m = this.model();
		const today = isoDay(new Date());
		m.setProperty("/busy", true);
		try {
			const lines = await get<MaterialRequestLineView[]>("material-requests/lines", {
				status: m.getProperty("/status") || undefined, search: m.getProperty("/search") || undefined, neededTo: m.getProperty("/neededTo") || undefined,
			});
			m.setProperty("/items", lines.map((v) => ({
				...v, bauakteText: `${v.bauakteNumber ?? "ohne Nummer"}, ${v.bauakteTitle ?? ""}${v.bauakteAddress ? ` (${v.bauakteAddress})` : ""}`,
				quantityText: quantity(v.line.quantity), neededText: v.neededBy ? day(v.neededBy) : "ohne Termin",
				requestedText: [v.requestedByName, dateTime(v.requestedAt)].filter(Boolean).join(", "),
				meta: [v.line.articleNumber ? `Art.-Nr. ${v.line.articleNumber}` : null, v.line.notes, v.requestNotes].filter(Boolean).join(", "),
				// In einer Bestellung beim Lieferanten: Stand ändert sich nur dort.
				open: v.line.status === "requested", reopens: v.line.status !== "requested" && !v.line.orderId,
				pickup: v.line.deliveryMode === "pickup", photoUrl: photoUrl(v.line), historyText: decisionLines(v.line).join("\n"),
				overdue: !!v.neededBy && v.neededBy < today && v.line.status === "requested",
			})));
			(this.byId("requestTable") as Table | undefined)?.removeSelections(true);
			m.setProperty("/selected", 0);
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	onSelection(): void {
		this.model().setProperty("/selected", this.selection().length);
	}

	private selection(): MaterialRequestLineView[] {
		return (this.byId("requestTable") as Table).getSelectedItems().map((i) => i.getBindingContext("view")?.getObject() as MaterialRequestLineView);
	}

	private async decide(status: MaterialRequestStatus): Promise<void> {
		const lines = this.selection();
		// Neu geladen wird über das Ereignis „requestsChanged“.
		if (lines.length) await decideLines(lines, status);
	}

	/** Position der angetippten Zeile. */
	private lineOf(event: Event): MaterialRequestLineView {
		return (event.getSource() as Control).getBindingContext("view")!.getObject() as MaterialRequestLineView;
	}

	private async mark(lines: MaterialRequestLineView[], status: "ordered" | "requested"): Promise<void> {
		if (!lines.length) return;
		try {
			await markLines(lines, status);
		} catch (error) {
			this.showError(error);
		}
	}

	onRowOrdered(event: Event): Promise<void> { return this.mark([this.lineOf(event)], "ordered"); }
	onRowReopen(event: Event): Promise<void> { return this.mark([this.lineOf(event)], "requested"); }
	async onRowStock(event: Event): Promise<void> { await decideLines([this.lineOf(event)], "fromStock"); }
	onOrdered(): Promise<void> { return this.mark(this.selection(), "ordered"); }
	onStock(): Promise<void> { return this.decide("fromStock"); }
	onReject(): Promise<void> { return this.decide("rejected"); }
	onReset(): Promise<void> { return this.mark(this.selection(), "requested"); }

	async onOrder(): Promise<void> {
		const lines = this.selection();
		if (!lines.length) return;
		const order = await orderLines(lines);
		if (order) this.nav(`/bestellungen/${order.id}`);
	}

	onPickingList(): void {
		const m = this.model();
		void openMaterialList({ status: m.getProperty("/status"), search: m.getProperty("/search"), neededTo: m.getProperty("/neededTo") });
	}
}
