import BaseController from "../BaseController";
import EventBus from "sap/ui/core/EventBus";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get, post } from "../../util/api";
import { filterSuggestions, suggestionRow, voucherPdfPath, type SuggestionRow, type VoucherSuggestion } from "../../util/lexware";
import { openVoucherPdf } from "../../util/lexwareDialogs";
import { session } from "../../util/session";
import type { RouteMatch } from "../../util/router";

/**
 * Belegvorschläge: Belege aus Lexware Office, deren Bauakte nicht sicher ist, bestätigen oder ablehnen.
 * @namespace estrichone.controller.office
 */
export default class VoucherSuggestions extends BaseController {
	onInit(): void {
		this.local({ items: [], all: [], tab: "open", search: "", busy: false, checking: false, saving: false, canDecide: false, canOpen: false });
	}

	onRouteMatched(match: RouteMatch): void {
		const m = this.model();
		m.setProperty("/canDecide", session.has("invoices.assign"));
		m.setProperty("/canOpen", session.has("lexware.open"));
		m.setProperty("/search", match.query.get("suche") ?? "");
		void this.load();
	}

	onTab(): void { void this.load(); }

	onSearch(): void {
		const m = this.model();
		m.setProperty("/items", filterSuggestions(m.getProperty("/all") as SuggestionRow[], String(m.getProperty("/search") ?? "")));
	}

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const list = await get<VoucherSuggestion[]>("lexware/suggestions", { dismissed: m.getProperty("/tab") === "dismissed" || undefined });
			m.setProperty("/all", list.map(suggestionRow));
			this.onSearch();
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	async onCheck(): Promise<void> {
		const m = this.model();
		m.setProperty("/checking", true);
		try {
			const run = await post<{ assigned: number }>("lexware/suggestions/check");
			await this.load();
			this.changed();
			this.toast(run.assigned === 0 ? "Belege geprüft" : run.assigned === 1 ? "Belege geprüft, 1 Beleg sicher zugeordnet" : `Belege geprüft, ${run.assigned} Belege sicher zugeordnet`);
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/checking", false);
		}
	}

	onPdf(event: Event): void {
		const row = this.row(event);
		void openVoucherPdf({ path: voucherPdfPath({ customerId: row.customerId, lexwareId: row.lexwareId }), title: row.titleText, lexwareUrl: row.url });
	}

	async onAccept(event: Event): Promise<void> {
		const row = this.row(event);
		const target = row.bauakten.find((b) => b.id === row.choice);
		if (!target) return;
		await this.decide(() => post(`bauakten/${target.id}/lexware/vouchers/assign`, { type: row.type, lexwareId: row.lexwareId }),
			`${row.titleText} der Bauakte ${target.number ?? target.title} zugeordnet`);
	}

	async onDismiss(event: Event): Promise<void> {
		const row = this.row(event);
		await this.decide(() => post(`lexware/suggestions/${encodeURIComponent(row.lexwareId)}/dismiss`), `${row.titleText} abgelehnt`);
	}

	async onRestore(event: Event): Promise<void> {
		const row = this.row(event);
		await this.decide(() => post(`lexware/suggestions/${encodeURIComponent(row.lexwareId)}/restore`), `${row.titleText} wird wieder vorgeschlagen`);
	}

	private async decide(action: () => Promise<unknown>, done: string): Promise<void> {
		const m = this.model();
		if (m.getProperty("/saving")) return;
		m.setProperty("/saving", true);
		try {
			await action();
			this.toast(done);
			this.changed();
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/saving", false);
		}
		await this.load();
	}

	private row(event: Event): SuggestionRow {
		return (event.getSource() as Control).getBindingContext("view")!.getObject() as SuggestionRow;
	}

	private changed(): void {
		EventBus.getInstance().publish("estrichone", "suggestionsChanged");
	}
}
