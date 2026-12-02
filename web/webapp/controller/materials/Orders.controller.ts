import BaseController from "../BaseController";
import EventBus from "sap/ui/core/EventBus";
import Sorter from "sap/ui/model/Sorter";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Table from "sap/m/Table";
import type ListBinding from "sap/ui/model/ListBinding";
import { get } from "../../util/api";
import { isoDay } from "../../util/days";
import { quantity } from "../../util/format";
import { deliveryTargets } from "../../util/labels";
import type { OrderResponse, SupplierResponse } from "../../util/models";
import { day, deliveryAddress, orderTotal } from "../../util/orders";
import { openOrderEditor, openSendDialog } from "../../util/orderDialogs";
import type { RouteMatch } from "../../util/router";

const sources: Record<string, string> = { ios: "aus der iOS-App", android: "aus der Android-App" };

/** Bestellungen als List Report: Filterleiste, Gruppierung je Lieferant, Navigation zur Objektseite. @namespace estrichone.controller.materials */
export default class Orders extends BaseController {
	onInit(): void {
		this.local({ items: [], view: "open", supplier: "", suppliers: [], search: "", from: "", group: "supplier", busy: false });
		EventBus.getInstance().subscribe("estrichone", "ordersChanged", () => void this.load());
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const suppliers = await get<SupplierResponse[]>("suppliers", { includeInactive: true }).catch(() => []);
		this.model().setProperty("/suppliers", [{ key: "", text: "Alle Lieferanten" }, ...suppliers.map((s) => ({ key: s.id, text: s.name }))]);
		await this.load();
		const id = match.query.get("bestellung");
		if (id) this.nav(`/bestellungen/${id}`, true);
	}

	onRefresh(): void { void this.load(); }

	onGroup(): void {
		const binding = (this.byId("orderTable") as Table).getBinding("items") as ListBinding & { sort: (s: Sorter[]) => void };
		binding.sort(this.model().getProperty("/group") === "supplier" ? [new Sorter("supplierName", false, true)] : []);
	}

	private async load(): Promise<void> {
		const m = this.model();
		const view = m.getProperty("/view") as string;
		const today = isoDay(new Date());
		m.setProperty("/busy", true);
		try {
			const orders = await get<OrderResponse[]>("material-orders", {
				open: view === "open" || undefined, status: !["open", "all"].includes(view) ? view : undefined,
				supplierId: m.getProperty("/supplier") || undefined, search: m.getProperty("/search") || undefined, from: m.getProperty("/from") || undefined,
				limit: 500,
			});
			m.setProperty("/items", orders.map((o) => ({
				...o, deliveryText: o.deliveryDate ? day(o.deliveryDate) : "nach Absprache", address: deliveryAddress(o) || "wird telefonisch mitgeteilt",
				totalText: orderTotal(o), targetText: deliveryTargets[o.deliveryTarget ?? (o.bauakteId ? "site" : "other")],
				linesText: o.lines.map((l) => `${quantity(l.quantity)} ${l.unit} ${l.description}`).join(", ") || "noch keine Positionen",
				sourceText: sources[o.source ?? ""] ?? "",
				overdue: !!o.deliveryDate && o.deliveryDate < today && ["ordered", "confirmed", "partiallyDelivered"].includes(o.status),
			})));
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	async onNew(): Promise<void> {
		const saved = await openOrderEditor({ order: null });
		if (!saved) return;
		if (saved.preview) await openSendDialog(saved.order);
		this.nav(`/bestellungen/${saved.order.id}`);
	}

	onOpen(event: Event): void {
		const o = (event.getSource() as Control).getBindingContext("view")?.getObject() as OrderResponse;
		this.nav(`/bestellungen/${o.id}`);
	}
}
