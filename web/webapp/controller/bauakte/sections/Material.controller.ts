import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import EventBus from "sap/ui/core/EventBus";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Table from "sap/m/Table";
import { akte } from "../../../util/akteStore";
import { get } from "../../../util/api";
import { isoDay } from "../../../util/days";
import { quantity } from "../../../util/format";
import { requirements, type Need } from "../../../util/needs";
import type { MaterialRequest, OrderResponse, RoomOverview } from "../../../util/models";
import { day } from "../../../util/orders";
import { openOrder } from "../../../util/orderDialogs";
import { openMaterialList, openRequestEditor } from "../../../util/requestDialogs";
import { session } from "../../../util/session";

/**
 * Material der Baustelle: Bedarf aus den Räumen (mit Reserve) anfordern, Materialanforderungen mit Stand je Position (Lager oder
 * Bestellung entscheidet das Büro), Materialliste als PDF, Bestellungen der Bauakte. @namespace estrichone.controller.bauakte.sections
 */
export default class Material extends SectionBase {
	protected watches = ["rooms", "orders"];
	private rooms: RoomOverview | null = null;
	private requests: MaterialRequest[] = [];

	protected init(): void {
		this.v().setModel(new JSONModel({ needs: [], orders: [], requests: [], reserve: 5, selectedNeeds: 0, canOrder: false }), "mt");
		const refresh = () => { if (this.bauakteId) akte.invalidate(this.bauakteId, "orders"); };
		EventBus.getInstance().subscribe("estrichone", "ordersChanged", refresh);
		EventBus.getInstance().subscribe("estrichone", "requestsChanged", refresh);
	}

	private mt(): JSONModel {
		return this.v().getModel("mt") as JSONModel;
	}

	protected async load(): Promise<void> {
		const ordersOn = session.moduleOn("orders");
		const [rooms, orders, requests] = await Promise.all([akte.rooms(this.bauakteId),
			ordersOn && session.has("materials.read") ? akte.orders(this.bauakteId) : Promise.resolve([] as OrderResponse[]),
			ordersOn ? get<MaterialRequest[]>("material-requests", { bauakteId: this.bauakteId }).catch(() => [] as MaterialRequest[]) : Promise.resolve([])]);
		this.rooms = rooms;
		this.requests = requests;
		this.computeNeeds();
		const today = isoDay(new Date());
		this.mt().setProperty("/canOrder", (session.has("materials.manage") || session.has("materials.request")) && this.bauakte().status !== "cancelled");
		this.mt().setProperty("/requests", requests.flatMap((r) => r.lines.map((l) => ({
			...l, requestId: r.id, canEdit: r.canEdit, quantityText: quantity(l.quantity), neededText: r.neededBy ? day(r.neededBy) : "ohne Termin",
			meta: [l.articleNumber ? `Art.-Nr. ${l.articleNumber}` : null, l.notes, r.requestedByName ? `angefordert von ${r.requestedByName}` : null].filter(Boolean).join(", "),
			sourceText: l.orderNumber ? `Bestellung ${l.orderNumber}${l.deliveryDate ? `, Lieferung ${day(l.deliveryDate)}` : ""}` : l.status === "fromStock" ? `Lager${l.decisionNote ? `, ${l.decisionNote}` : ""}` : l.decisionNote ?? "",
		}))));
		this.mt().setProperty("/orders", orders.map((o: OrderResponse) => ({
			...o, deliveryText: `${o.deliveryDate ? day(o.deliveryDate) : "nach Absprache"}${o.deliveryTime ? `, ${o.deliveryTime}` : ""}`,
			linesText: o.lines.map((l) => `${quantity(l.quantity)} ${l.unit} ${l.description}`).join(", "),
			overdue: !!o.deliveryDate && o.deliveryDate < today && ["ordered", "confirmed", "partiallyDelivered"].includes(o.status),
		})));
	}

	private computeNeeds(): void {
		const needs = this.rooms ? requirements(this.rooms, Number(this.mt().getProperty("/reserve") ?? 0)) : [];
		this.mt().setProperty("/needs", needs.map((n) => ({ ...n, selected: true })));
		this.mt().setProperty("/selectedNeeds", needs.length);
	}

	onReserve(): void {
		this.computeNeeds();
	}

	onNeedSelection(): void {
		this.mt().setProperty("/selectedNeeds", (this.v().byId("needsTable") as Table).getSelectedItems().length);
	}

	private label(): { id: string; label: string } {
		const b = this.bauakte();
		return { id: b.id, label: `${b.number ?? "neu"}, ${b.title}` };
	}

	private async changed(saved: unknown): Promise<void> {
		if (!saved) return;
		akte.invalidate(this.bauakteId, "orders", "history");
		await this.reload();
	}

	async onOrderNeeds(): Promise<void> {
		const picked = (this.v().byId("needsTable") as Table).getSelectedItems().map((i) => i.getBindingContext("mt")?.getObject() as Need);
		await this.changed(await openRequestEditor(this.label(), null,
			picked.map((n) => ({ description: n.description, quantity: n.amount.toLocaleString("de-DE", { useGrouping: false }), unit: n.unit }))));
	}

	async onOrder(): Promise<void> {
		await this.changed(await openRequestEditor(this.label()));
	}

	async onEditRequest(event: Event): Promise<void> {
		const line = (event.getSource() as Control).getBindingContext("mt")?.getObject() as { requestId: string };
		const request = this.requests.find((r) => r.id === line.requestId);
		if (request) await this.changed(await openRequestEditor(this.label(), request));
	}

	onMaterialList(): void {
		openMaterialList({ bauakteId: this.bauakteId });
	}

	onOpenOrder(event: Event): void {
		const order = (event.getSource() as Control).getBindingContext("mt")?.getObject() as OrderResponse;
		openOrder(order.id);
	}
}
