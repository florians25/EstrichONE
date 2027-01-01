import BaseController from "../BaseController";
import EventBus from "sap/ui/core/EventBus";
import type CheckBox from "sap/m/CheckBox";
import type Input from "sap/m/Input";
import type Table from "sap/m/Table";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../../util/api";
import { dateTime, quantity } from "../../util/format";
import { isoDay } from "../../util/days";
import type { MaterialRequestLineView, MaterialRequestStatus } from "../../util/models";
import { day } from "../../util/orders";
import { decideLines, markLines, openMaterialList, orderLines } from "../../util/requestDialogs";
import { decisionLines, merchantText, photoUrl } from "../../util/materialLines";
import { merchants, rememberMerchant } from "../../util/merchants";

/**
 * Disposition der Materialanforderungen (List Report über alle Bauakten): Positionen je Bauakte gruppiert, filterbar nach Status,
 * Bedarfstermin und Suche. Das Kästchen „Bestellt“ erledigt eine Position, daneben steht der Händler; „Aus Lager“ ist die Ausnahme; seltene Schritte
 * (Bestellung beim Lieferanten, ablehnen) unter „Weitere“. Kommissionierliste als PDF.
 * @namespace estrichone.controller.materials
 */
export default class Requests extends BaseController {
	/** Eigene Änderung in der Zeile: Sie bleibt stehen, damit sich der Händler eintragen lässt. */
	private inRow = false;

	onInit(): void {
		this.local({ items: [], status: "open", search: "", neededTo: "", busy: false, selected: 0, canManage: false, merchants: [] });
		this.model().setSizeLimit(5000);
		EventBus.getInstance().subscribe("estrichone", "requestsChanged", () => { if (!this.inRow) void this.load(); });
		EventBus.getInstance().subscribe("estrichone", "ordersChanged", () => void this.load());
	}

	async onRouteMatched(): Promise<void> {
		this.model().setProperty("/canManage", this.has("materials.manage"));
		void merchants().then((list) => this.model().setProperty("/merchants", list));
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
				...v, ...this.state(v), bauakteText: `${v.bauakteNumber ?? "ohne Nummer"}, ${v.bauakteTitle ?? ""}${v.bauakteAddress ? ` (${v.bauakteAddress})` : ""}`,
				quantityText: quantity(v.line.quantity), neededText: v.neededBy ? day(v.neededBy) : "ohne Termin",
				requestedText: [v.requestedByName, dateTime(v.requestedAt)].filter(Boolean).join(", "),
				meta: [v.line.articleNumber ? `Art.-Nr. ${v.line.articleNumber}` : null, v.line.notes, v.requestNotes].filter(Boolean).join(", "),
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

	/** Stand der Zeile; in einer Bestellung beim Lieferanten ändert er sich nur dort. */
	private state(v: MaterialRequestLineView) {
		const linked = !!v.line.orderId;
		return {
			open: v.line.status === "requested", ordered: !linked && v.line.status === "ordered", reopens: v.line.status !== "requested" && !linked,
			orderedFrom: v.line.orderedFrom ?? "", merchantText: merchantText(v.line),
		};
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

	/** Kästchen bzw. Händler der Zeile speichern, ohne die Liste neu zu laden. */
	private async inPlace(event: Event, status: "ordered" | "requested", orderedFrom: string | null): Promise<void> {
		const context = (event.getSource() as Control).getBindingContext("view")!;
		const view = context.getObject() as MaterialRequestLineView;
		this.inRow = true;
		try {
			await markLines([view], status, orderedFrom, view.line.status === status);
			const line = { ...view.line, status, orderedFrom: status === "ordered" ? orderedFrom ?? view.line.orderedFrom ?? null : null };
			this.model().setProperty(context.getPath(), { ...view, line, ...this.state({ ...view, line }), overdue: false });
		} catch (error) {
			this.showError(error);
			void this.load();
		} finally {
			this.inRow = false;
		}
	}

	onRowOrdered(event: Event): Promise<void> {
		return this.inPlace(event, (event.getSource() as CheckBox).getSelected() ? "ordered" : "requested", null);
	}

	async onRowMerchant(event: Event): Promise<void> {
		const name = (event.getSource() as Input).getValue().trim();
		await this.inPlace(event, "ordered", name);
		this.model().setProperty("/merchants", await rememberMerchant(name));
	}

	onRowReopen(event: Event): Promise<void> { return this.mark([this.lineOf(event)], "requested"); }
	async onRowStock(event: Event): Promise<void> { await decideLines([this.lineOf(event)], "fromStock"); }
	onOrdered(): Promise<void> { return this.decide("ordered"); }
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
