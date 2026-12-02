import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../../util/api";
import { editSubcontractor } from "../../util/subcontractorDialogs";
import type { SubcontractorListItem } from "../../util/subcontractors";

/** Verwaltung › Subunternehmer (List Report). @namespace estrichone.controller.admin */
export default class Subcontractors extends BaseController {
	private all: SubcontractorListItem[] = [];

	onInit(): void {
		this.local({ items: [], busy: false });
	}

	onRouteMatched(): void {
		void this.load();
	}

	private async load(): Promise<void> {
		this.model().setProperty("/busy", true);
		try {
			this.all = (await this.run(() => get<SubcontractorListItem[]>("subcontractors"))) ?? [];
			this.model().setProperty("/items", this.all);
		} finally {
			this.model().setProperty("/busy", false);
		}
	}

	onSearch(event: Event): void {
		const query = String((event.getParameters() as { newValue?: string; query?: string }).newValue
			?? (event.getParameters() as { query?: string }).query ?? "").trim().toLowerCase();
		this.model().setProperty("/items", query ? this.all.filter((s) => `${s.name} ${s.trade ?? ""} ${s.email ?? ""}`.toLowerCase().includes(query)) : this.all);
	}

	async onNew(): Promise<void> {
		const saved = await editSubcontractor(null);
		if (saved) this.nav(`/verwaltung/subunternehmer/${saved.id}`);
	}

	onOpen(event: Event): void {
		const item = (event.getSource() as Control).getBindingContext("view")?.getObject() as SubcontractorListItem;
		this.nav(`/verwaltung/subunternehmer/${item.id}`);
	}
}
