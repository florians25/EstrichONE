import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import EventBus from "sap/ui/core/EventBus";
import Sorter from "sap/ui/model/Sorter";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Table from "sap/m/Table";
import type CheckBox from "sap/m/CheckBox";
import type ListBinding from "sap/ui/model/ListBinding";
import { akte } from "../../../util/akteStore";
import { del, get, put } from "../../../util/api";
import { isoDay } from "../../../util/days";
import { quantity } from "../../../util/format";
import { uuidv7 } from "../../../util/ids";
import { units } from "../../../util/labels";
import { requirements, type Need } from "../../../util/needs";
import type { MaterialDeliveryMode, MaterialRequest, MaterialRequestLine, MaterialRequestStatus, OrderResponse, RoomOverview } from "../../../util/models";
import { day } from "../../../util/orders";
import { openOrder } from "../../../util/orderDialogs";
import { openMaterialRequest } from "../../../util/materialRequestDialog";
import { openMaterialList } from "../../../util/requestDialogs";
import { deliveryModes, decisionLines, merchantText, photoUrl } from "../../../util/materialLines";
import { merchants, rememberMerchant } from "../../../util/merchants";
import { uploadFile } from "../../../util/upload";
import { session } from "../../../util/session";
import { showToast } from "../../../util/toast";

/** Zeile der Materialbedarf in der Ansicht. */
interface ShopRow {
	id: string;
	catalogItemId: string | null;
	materialId: string | null;
	articleNumber: string | null;
	description: string;
	quantity: number;
	unit: string;
	notes: string;
	neededBy: string;
	deliveryMode: MaterialDeliveryMode;
	photoFileId: string | null;
	photoUrl: string;
	historyText: string;
	status: MaterialRequestStatus;
	statusText: string;
	statusIcon: string;
	groupKey: string;
	done: boolean;
	editable: boolean;
	canTick: boolean;
	canDelete: boolean;
	lockText: string;
	meta: string;
	highlight: string;
	precision: number;
	ordered: boolean;
	orderedFrom: string;
	merchantText: string;
}

/** Abhaken in der Liste: kurze Bezeichnungen wie auf einer Materialbedarf. */
const tick: Record<MaterialRequestStatus, { text: string; icon: string; order: number }> = {
	requested: { text: "Angefordert", icon: "sap-icon://request", order: 0 },
	ordered: { text: "Bestellt", icon: "sap-icon://cart", order: 1 },
	fromStock: { text: "Aus Lager", icon: "sap-icon://retail-store", order: 2 },
	delivered: { text: "Erhalten", icon: "sap-icon://complete", order: 3 },
	done: { text: "Erledigt", icon: "sap-icon://accept", order: 4 },
	rejected: { text: "Abgelehnt", icon: "sap-icon://decline", order: 5 },
};

/**
 * Material der Baustelle als Materialbedarf: Material im eigenen Fenster anfordern, Mengen und
 * Bemerkungen direkt in der Liste ändern, im Büro „Bestellt“ anhaken und den Händler eintragen oder „Aus Lager“ bereitstellen, entfernen; Anzeige nach Stand gruppiert.
 * Zeilen in einer Bestellung ändert nur das Büro. Dazu Bedarf aus Räumen und Flächen, Materialliste als PDF, Bestellungen der Bauakte.
 * @namespace estrichone.controller.bauakte.sections
 */
export default class Material extends SectionBase {
	protected watches = ["rooms", "orders"];
	private rooms: RoomOverview | null = null;
	/** Laufende Speicherungen der Liste (das PDF wartet darauf). */
	private saving = new Set<Promise<boolean>>();

	protected init(): void {
		this.v().setModel(new JSONModel({ needs: [], orders: [], shop: [], reserve: 5, selectedNeeds: 0, canOrder: false, grouping: "status", units, deliveryModes, merchants: [] }), "mt");
		this.mt().setSizeLimit(1000);
		const refresh = () => { if (this.bauakteId) akte.invalidate(this.bauakteId, "orders"); };
		EventBus.getInstance().subscribe("estrichone", "ordersChanged", refresh);
		EventBus.getInstance().subscribe("estrichone", "requestsChanged", refresh);
	}

	private mt(): JSONModel {
		return this.v().getModel("mt") as JSONModel;
	}

	private canRequest(): boolean {
		return (session.has("materials.manage") || session.has("materials.request")) && this.bauakte().status !== "cancelled";
	}

	protected async load(): Promise<void> {
		const ordersOn = session.moduleOn("orders");
		const [rooms, orders, requests] = await Promise.all([akte.rooms(this.bauakteId),
			ordersOn && session.has("materials.read") ? akte.orders(this.bauakteId) : Promise.resolve([] as OrderResponse[]),
			ordersOn ? get<MaterialRequest[]>("material-requests", { bauakteId: this.bauakteId }).catch(() => [] as MaterialRequest[]) : Promise.resolve([])]);
		this.rooms = rooms;
		this.computeNeeds();
		const today = isoDay(new Date());
		if (ordersOn) void merchants().then((list) => this.mt().setProperty("/merchants", list));
		this.mt().setProperty("/canOrder", this.canRequest());
		this.mt().setProperty("/shop", requests.slice().reverse().flatMap((r) => r.lines.map((l) => this.row(l, r))));
		this.applyGrouping();
		this.mt().setProperty("/orders", orders.map((o: OrderResponse) => ({
			...o, deliveryText: `${o.deliveryDate ? day(o.deliveryDate) : "nach Absprache"}${o.deliveryTime ? `, ${o.deliveryTime}` : ""}`,
			linesText: o.lines.map((l) => `${quantity(l.quantity)} ${l.unit} ${l.description}`).join(", "),
			overdue: !!o.deliveryDate && o.deliveryDate < today && ["ordered", "confirmed", "partiallyDelivered"].includes(o.status),
		})));
	}

	private row(l: MaterialRequestLine, r?: MaterialRequest): ShopRow {
		const manage = session.has("materials.manage");
		const linked = !!l.orderId;
		const editable = this.canRequest() && (manage || (!linked && l.status === "requested"));
		const neededBy = l.neededBy ?? r?.neededBy ?? "";
		const today = isoDay(new Date());
		return {
			id: l.id, catalogItemId: l.catalogItemId, materialId: l.materialId, articleNumber: l.articleNumber, description: l.description, quantity: l.quantity,
			unit: l.unit, notes: l.notes ?? "", neededBy, deliveryMode: l.deliveryMode ?? "site", photoFileId: l.photoFileId ?? null, photoUrl: photoUrl(l),
			historyText: decisionLines(l).join("\n"), status: l.status, statusText: tick[l.status].text, statusIcon: tick[l.status].icon,
			groupKey: `${tick[l.status].order}`, done: ["fromStock", "ordered", "delivered", "done"].includes(l.status), editable,
			canTick: this.canRequest() && manage && !linked, canDelete: this.canRequest() && !linked && (manage || l.status === "requested"),
			lockText: linked ? `In Bestellung ${l.orderNumber ?? ""}${l.deliveryDate ? `, Lieferung ${day(l.deliveryDate)}` : ""}${manage ? "" : ". Änderungen nur durch das Büro."}` : "",
			meta: [l.articleNumber ? `Art.-Nr. ${l.articleNumber}` : null, l.status === "fromStock" && l.decisionNote ? `Lager: ${l.decisionNote}` : l.decisionNote, l.createdByName ?? r?.requestedByName].filter(Boolean).join(", "),
			highlight: !!neededBy && neededBy < today && l.status === "requested" ? "Error" : "None",
			precision: l.quantity % 1 === 0 ? 0 : 2, ordered: ["ordered", "delivered", "done"].includes(l.status), orderedFrom: l.orderedFrom ?? "", merchantText: merchantText(l),
		};
	}

	onGrouping(): void {
		this.applyGrouping();
	}

	private applyGrouping(): void {
		const binding = (this.v().byId("shoppingList") as Table | undefined)?.getBinding("items") as (ListBinding & { sort: (s: Sorter[]) => void }) | undefined;
		if (!binding) return;
		const grouped = this.mt().getProperty("/grouping") === "status";
		binding.sort(grouped ? [new Sorter("groupKey", false, (context: { getObject: () => unknown } | undefined) => {
			const key = (context?.getObject() as ShopRow).groupKey;
			return { key, text: Object.values(tick).find((t) => `${t.order}` === key)?.text ?? "" };
		})] : []);
	}

	/** Material anfordern im eigenen Fenster (util/materialRequestDialog.ts); die Liste lädt danach über „requestsChanged“ neu. */
	onRequest(): void {
		const b = this.bauakte();
		void openMaterialRequest({ bauakteId: this.bauakteId, title: [b.number, b.title].filter(Boolean).join(" ") });
	}

	private saveLine(id: string, line: Record<string, unknown>): Promise<boolean> {
		const running = this.storeLine(id, line);
		this.saving.add(running);
		void running.finally(() => this.saving.delete(running));
		return running;
	}

	private async storeLine(id: string, line: Record<string, unknown>): Promise<boolean> {
		try {
			const saved = await put<MaterialRequestLine>(`material-requests/lines/${id}`, { bauakteId: this.bauakteId, ...line });
			const rows = this.mt().getProperty("/shop") as ShopRow[];
			const index = rows.findIndex((r) => r.id === id);
			const row = this.row(saved);
			// Die Zeile bleibt stehen, wo sie ist; neu gruppiert wird beim nächsten Laden.
			if (index >= 0) rows[index] = { ...row, groupKey: rows[index]!.groupKey };
			else rows.push(row);
			this.mt().setProperty("/shop", [...rows]);
			this.applyGrouping();
			akte.invalidate(this.bauakteId, "history");
			return true;
		} catch (error) {
			this.showError(error);
			await this.reload();
			return false;
		}
	}

	private rowOf(event: Event): ShopRow {
		return (event.getSource() as Control).getBindingContext("mt")?.getObject() as ShopRow;
	}

	private payload(r: ShopRow, status?: MaterialRequestStatus): Record<string, unknown> {
		return { catalogItemId: r.catalogItemId, materialId: r.materialId, articleNumber: r.articleNumber, description: r.description.trim() || "Material",
			quantity: Number(r.quantity) > 0 ? Number(r.quantity) : 1, unit: r.unit.trim() || "Stk", notes: r.notes.trim() || null, neededBy: r.neededBy || null,
			deliveryMode: r.deliveryMode || "site", status: status ?? null, orderedFrom: r.canTick ? r.orderedFrom.trim() : null };
	}

	async onLineChange(event: Event): Promise<void> {
		const r = this.rowOf(event);
		if (r?.editable) await this.saveLine(r.id, this.payload(r));
	}

	private async setStatus(r: ShopRow, status: MaterialRequestStatus): Promise<void> {
		if (r.status !== status && await this.saveLine(r.id, this.payload(r, status))) showToast(`${r.description}: ${tick[status].text}`);
	}

	/** Kästchen „Bestellt“: setzen erledigt die Position, entfernen öffnet sie wieder. */
	async onTick(event: Event): Promise<void> {
		await this.setStatus(this.rowOf(event), (event.getSource() as CheckBox).getSelected() ? "ordered" : "requested");
	}

	async onStock(event: Event): Promise<void> { await this.setStatus(this.rowOf(event), "fromStock"); }
	async onReopen(event: Event): Promise<void> { await this.setStatus(this.rowOf(event), "requested"); }

	async onMerchant(event: Event): Promise<void> {
		const r = this.rowOf(event);
		if (!r?.canTick || !await this.saveLine(r.id, this.payload(r))) return;
		this.mt().setProperty("/merchants", await rememberMerchant(r.orderedFrom));
	}

	/** Foto zur Position: aus Datei oder Kamera (Mobilgerät) in die Bauakte hochladen und verknüpfen. */
	onPhoto(event: Event): void {
		const r = this.rowOf(event);
		if (!r?.editable) return;
		const input = document.createElement("input");
		input.type = "file";
		input.accept = "image/*";
		input.style.display = "none";
		document.body.appendChild(input);
		input.addEventListener("change", () => {
			const file = input.files?.[0];
			input.remove();
			if (!file) return;
			void (async () => {
				try {
					const stored = await uploadFile(file, { bauakteId: this.bauakteId, caption: `Material: ${r.description}` });
					if (await this.saveLine(r.id, { ...this.payload(r), photoFileId: stored.id })) showToast("Foto zur Position gespeichert");
				} catch (error) {
					this.showError(error);
				}
			})();
		});
		input.click();
	}

	async onRemovePhoto(event: Event): Promise<void> {
		const r = this.rowOf(event);
		if (r?.editable && await this.saveLine(r.id, { ...this.payload(r), photoFileId: "00000000-0000-0000-0000-000000000000" })) showToast("Foto entfernt");
	}

	async onRemove(event: Event): Promise<void> {
		const r = this.rowOf(event);
		try {
			await del(`material-requests/lines/${r.id}`);
			this.mt().setProperty("/shop", (this.mt().getProperty("/shop") as ShopRow[]).filter((x) => x.id !== r.id));
			showToast(`${r.description} von der Liste entfernt`);
		} catch (error) {
			this.showError(error);
		}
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

	/** Bedarf aus Räumen und Flächen auf die Materialbedarf setzen. */
	async onOrderNeeds(): Promise<void> {
		const picked = (this.v().byId("needsTable") as Table).getSelectedItems().map((i) => i.getBindingContext("mt")?.getObject() as Need);
		let count = 0;
		for (const n of picked) {
			if (await this.saveLine(uuidv7(), { description: n.description, quantity: Math.round(n.amount * 1000) / 1000, unit: n.unit, notes: "aus dem Bedarf" })) count++;
		}
		if (count) showToast(`${count} ${count === 1 ? "Position" : "Positionen"} in den Materialbedarf übernommen`);
	}

	async onMaterialList(): Promise<void> {
		// Eine gerade geänderte Zeile (Menge, Bemerkung, Stand) wird erst gespeichert, dann erscheint sie im PDF.
		await openMaterialList({ bauakteId: this.bauakteId }, Promise.all([...this.saving]));
	}

	onOpenOrder(event: Event): void {
		const order = (event.getSource() as Control).getBindingContext("mt")?.getObject() as OrderResponse;
		openOrder(order.id);
	}
}
