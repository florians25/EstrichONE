import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../../util/api";
import type { RouteMatch } from "../../util/router";
import { editShare, editSubcontractor, openSharePreview } from "../../util/subcontractorDialogs";
import { expiryInfo, messageTime, periodText, type SubcontractorListItem, type SubcontractorShare } from "../../util/subcontractors";

interface ShareRow extends SubcontractorShare { periodText: string; expiryText: string; expiryState: string; expiryIcon: string; visitText: string }

/** Verwaltung › Subunternehmer (List Report) mit Übersicht aller laufenden Freigaben. @namespace estrichone.controller.admin */
export default class Subcontractors extends BaseController {
	private all: SubcontractorListItem[] = [];
	private shares: ShareRow[] = [];

	onInit(): void {
		this.local({ items: [], all: [], shares: [], expiring: 0, tab: "firms", busy: false });
	}

	onRouteMatched(match: RouteMatch): void {
		if (match.query.get("reiter") === "freigaben") this.model().setProperty("/tab", "shares");
		void this.load();
	}

	private async load(): Promise<void> {
		this.model().setProperty("/busy", true);
		try {
			const [firms, shares] = await Promise.all([
				this.run(() => get<SubcontractorListItem[]>("subcontractors")),
				get<SubcontractorShare[]>("subcontractors/shares/active").catch(() => [] as SubcontractorShare[]),
			]);
			this.all = firms ?? [];
			this.shares = shares.map((s) => ({ ...s, periodText: periodText(s.validFrom, s.validUntil), ...expiryInfo(s),
				visitText: s.lastVisitAt ? messageTime(s.lastVisitAt) : "noch nicht besucht" }));
			const m = this.model();
			m.setProperty("/all", this.all);
			m.setProperty("/items", this.all);
			m.setProperty("/shares", this.shares);
			m.setProperty("/expiring", this.shares.filter((s) => s.endsInDays != null).length);
		} finally {
			this.model().setProperty("/busy", false);
		}
	}

	onSearch(event: Event): void {
		const query = this.query(event);
		this.model().setProperty("/items", query ? this.all.filter((s) => `${s.name} ${s.trade ?? ""} ${s.email ?? ""}`.toLowerCase().includes(query)) : this.all);
	}

	onShareSearch(event: Event): void {
		const query = this.query(event);
		this.model().setProperty("/shares", query
			? this.shares.filter((s) => `${s.subcontractorName} ${s.bauakteNumber ?? ""} ${s.bauakteTitle}`.toLowerCase().includes(query)) : this.shares);
	}

	private query(event: Event): string {
		const p = event.getParameters() as { newValue?: string; query?: string };
		return String(p.newValue ?? p.query ?? "").trim().toLowerCase();
	}

	async onNew(): Promise<void> {
		const saved = await editSubcontractor(null);
		if (saved) this.nav(`/verwaltung/subunternehmer/${saved.id}`);
	}

	onOpen(event: Event): void {
		const item = (event.getSource() as Control).getBindingContext("view")?.getObject() as SubcontractorListItem;
		this.nav(`/verwaltung/subunternehmer/${item.id}`);
	}

	private share(event: Event): ShareRow {
		return (event.getSource() as Control).getBindingContext("view")?.getObject() as ShareRow;
	}

	onOpenShare(event: Event): void {
		this.nav(`/bauakten/${this.share(event).bauakteId}`);
	}

	onPreview(event: Event): void {
		void this.run(() => openSharePreview(this.share(event)));
	}

	async onEditShare(event: Event): Promise<void> {
		if (await editShare({ share: this.share(event) })) {
			this.toast("Freigabe gespeichert.");
			await this.load();
		}
	}
}
