import BaseController from "../BaseController";
import EventBus from "sap/ui/core/EventBus";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../../util/api";
import { callForm, callTime, caller } from "../../util/callForm";
import { date } from "../../util/format";
import { callSources } from "../../util/labels";
import { session } from "../../util/session";
import type { RouteMatch } from "../../util/router";
import type { CallResponse } from "../../util/models";

/** Liste der Anfragen; Bearbeitung auf der Seite der Anfrage. @namespace estrichone.controller.office */
export default class Inquiries extends BaseController {
	onInit(): void {
		this.local({ items: [], all: [], tab: "open", search: "", mine: false, waiting: 0, busy: false });
		EventBus.getInstance().subscribe("estrichone", "callsChanged", () => void this.load());
	}

	onRouteMatched(match: RouteMatch): void {
		this.model().setProperty("/tab", match.query.get("ansicht") === "alle" ? "all" : "open");
		void this.load();
	}

	onTab(): void { this.setQuery({ ansicht: this.model().getProperty("/tab") === "all" ? "alle" : null }); void this.load(); }
	onRefresh(): void { void this.load(); }
	onForms(): void { this.nav("/anfragen/formulare"); }

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const items = await get<CallResponse[]>("calls", { kind: "inquiry", open: m.getProperty("/tab") === "open" || undefined, limit: 500 });
			await session.people();
			m.setProperty("/all", items.map((c) => ({ ...c, who: caller(c), time: callTime(c.calledAt), by: c.handledByUserId ? session.shortName(c.handledByUserId) : "Zentrale", channel: c.formName ? `Webformular ${c.formName}` : callSources[c.source] ?? "",
				wish: c.desiredStart ? `Wunschtermin ${date(c.desiredStart)}` : "" })));
			m.setProperty("/waiting", items.filter((c) => c.awaitingReply).length);
			this.onSearch();
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	/** Suche in der geladenen Liste: Nummer, Name, Firma, Anliegen, Ort, Kontaktdaten. */
	onSearch(): void {
		const m = this.model();
		const q = String(m.getProperty("/search") ?? "").trim().toLowerCase();
		let rows = m.getProperty("/all") as (CallResponse & { who: string })[];
		if (m.getProperty("/mine")) rows = rows.filter((c) => c.handledByUserId === session.data.user?.id);
		if (q) rows = rows.filter((c) => [c.number, c.who, c.company, c.subject, c.siteCity, c.callerEmail, c.callerPhone].some((v) => v?.toLowerCase().includes(q)));
		m.setProperty("/items", rows);
	}

	async onNew(): Promise<void> {
		const saved = await callForm("inquiry", null);
		if (saved) { this.toast("Anfrage gespeichert"); this.nav(`/anfragen/${saved.id}`); }
	}

	onOpen(event: Event): void {
		this.nav(`/anfragen/${((event.getSource() as Control).getBindingContext("view")?.getObject() as CallResponse).id}`);
	}
}
