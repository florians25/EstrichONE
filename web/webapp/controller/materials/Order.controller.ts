import BaseController from "../BaseController";
import EventBus from "sap/ui/core/EventBus";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { del, get, post } from "../../util/api";
import { dateTime, money, quantity } from "../../util/format";
import { deliveryTargets, orderStatus } from "../../util/labels";
import type { OrderResponse, OrderStatus } from "../../util/models";
import { day, deliveryAddress, orderTotal } from "../../util/orders";
import { openOrderEditor, openReceiptDialog, openSendDialog, ordersChanged, previewUrl } from "../../util/orderDialogs";
import type { RouteMatch } from "../../util/router";

const icons: Record<string, string> = {
	created: "sap-icon://add-document", sent: "sap-icon://email", status: "sap-icon://status-in-process", received: "sap-icon://shipping-status",
};
const lineSources: Record<string, string> = { lexware: "Lexware Office", material: "Materialstamm", free: "freie Position" };

/**
 * Objektseite einer Bestellung: Kopf mit Status, Lieferant, Liefertermin, Lieferziel und Bauakte; Abschnitte Positionen (mit
 * Wareneingang), Lieferung, Lieferant und Verlauf. Aktionen je nach Status und Recht: Vorschau und bestellen (PDF-Vorschau,
 * E-Mail mit PDF), Bearbeiten, Bestätigt, Wareneingang, erneut senden, Stornieren, Löschen.
 * @namespace estrichone.controller.materials
 */
export default class Order extends BaseController {
	private id = "";

	onInit(): void {
		this.local({ o: null, lines: [], history: [], busy: false, canManage: false, canWrite: false, canList: false, subtitle: "", deliveryText: "",
			targetText: "", addressText: "", totalText: "", sentText: "" });
		EventBus.getInstance().subscribe("estrichone", "ordersChanged", () => { if (this.id) void this.load(); });
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		this.id = match.params.id;
		this.model().setProperty("/o", null);
		await this.load();
	}

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			this.show(await get<OrderResponse>(`material-orders/${this.id}`));
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private show(o: OrderResponse): void {
		const m = this.model();
		const manage = this.has("materials.manage");
		m.setProperty("/o", o);
		m.setProperty("/canManage", manage);
		m.setProperty("/canWrite", manage);
		m.setProperty("/canList", this.has("materials.read"));
		m.setProperty("/subtitle", [o.supplierName, o.bauakteNumber ? `Bauakte ${o.bauakteNumber} ${o.bauakteTitle ?? ""}`.trim() : null,
			o.createdByName ? `erfasst von ${o.createdByName}` : null].filter(Boolean).join(", "));
		m.setProperty("/deliveryText", `${o.deliveryDate ? day(o.deliveryDate) : "nach Absprache"}${o.deliveryTime ? `, ${o.deliveryTime}` : ""}`);
		m.setProperty("/targetText", deliveryTargets[o.deliveryTarget ?? (o.bauakteId ? "site" : "other")]);
		m.setProperty("/addressText", deliveryAddress(o) || "wird telefonisch mitgeteilt");
		m.setProperty("/totalText", orderTotal(o));
		m.setProperty("/sentText", o.sentAt ? `${dateTime(o.sentAt)} an ${o.sentTo}` : o.orderedAt ? `bestellt am ${dateTime(o.orderedAt)} (ohne E-Mail)` : "noch nicht");
		m.setProperty("/lines", o.lines.map((l) => {
			const received = l.receivedQuantity ?? 0;
			const shown = ["partiallyDelivered", "delivered"].includes(o.status) || received > 0;
			return {
				...l, sourceText: [lineSources[l.source ?? "free"], l.requestBauakte ? `angefordert für ${l.requestBauakte}` : null].filter(Boolean).join(", "), quantityText: quantity(l.quantity), articleNumber: l.articleNumber ?? "",
				receivedText: shown ? `${quantity(received)} ${l.unit}` : "", receivedState: received >= l.quantity ? "Success" : received > 0 ? "Warning" : "None",
				priceText: l.unitPrice != null ? money(l.unitPrice) : "", totalText: l.total != null ? money(l.total) : "",
			};
		}));
		m.setProperty("/history", (o.history ?? []).map((e) => ({ ...e, icon: icons[e.kind] ?? "sap-icon://history",
			meta: [dateTime(e.at), e.userName].filter(Boolean).join(", ") })));
	}

	private order(): OrderResponse {
		return this.model().getProperty("/o") as OrderResponse;
	}

	async onEdit(): Promise<void> {
		const edited = await openOrderEditor({ order: this.order() });
		if (!edited) return;
		this.show(edited.order);
		if (edited.preview) await this.onSend();
	}

	async onSend(): Promise<void> {
		const sent = await openSendDialog(this.order());
		if (sent) this.show(sent);
	}

	onResend(): Promise<void> { return this.onSend(); }

	async onMarkOrdered(): Promise<void> {
		const o = this.order();
		const result = await this.run(() => post<{ order: OrderResponse }>(`material-orders/${o.id}/send`, { sendEmail: false }), "Als bestellt markiert");
		if (result) { this.show(result.order); ordersChanged(); }
	}

	async onConfirm(): Promise<void> { await this.setStatus("confirmed"); }

	async onStatus(event: Event): Promise<void> {
		const status = (event.getSource() as Control).data("status") as OrderStatus;
		if (status === "cancelled" && !await this.confirm(`Bestellung ${this.order().number} stornieren?`, { action: "Stornieren", danger: true })) return;
		await this.setStatus(status);
	}

	private async setStatus(status: OrderStatus): Promise<void> {
		const o = this.order();
		const saved = await this.run(() => post<OrderResponse>(`material-orders/${o.id}/status`, { status }), `Status: ${orderStatus[status].text}`);
		if (saved) { this.show(saved); ordersChanged(); }
	}

	async onReceive(): Promise<void> {
		const saved = await openReceiptDialog(this.order());
		if (saved) this.show(saved);
	}

	onPdf(): void {
		window.open(previewUrl(this.order()), "_blank", "noopener");
	}

	async onDelete(): Promise<void> {
		const o = this.order();
		if (!await this.confirm(`Bestellung ${o.number} löschen?`, { action: "Löschen", danger: true })) return;
		if (!await this.run(async () => { await del(`material-orders/${o.id}`); return true; }, "Bestellung gelöscht")) return;
		ordersChanged();
		this.nav(o.bauakteId && !this.has("materials.read") ? `/bauakten/${o.bauakteId}?abschnitt=material` : "/bestellungen");
	}

	onBauakte(): void {
		const o = this.order();
		if (o.bauakteId) this.nav(`/bauakten/${o.bauakteId}?abschnitt=material`);
	}

	onBack(): void { this.nav("/bestellungen"); }
}
