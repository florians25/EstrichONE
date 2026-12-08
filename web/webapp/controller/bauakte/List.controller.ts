import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Select from "sap/m/Select";
import type HBox from "sap/m/HBox";
import Item from "sap/ui/core/Item";
import { get } from "../../util/api";
import { customerInput } from "../../util/forms";
import { address, dateTime } from "../../util/format";
import { bauaktePhase, closedPhases, phaseOf } from "../../util/labels";
import type { BauakteDetail, BauakteListItem, BauaktePage, BauakteStatus } from "../../util/models";
import type { RouteMatch } from "../../util/router";
import { session } from "../../util/session";
import { openBauakteWizard } from "../../util/bauakteWizard";

/** Bauaktensuche: Volltext, Status, Zuständig, Kunde; seitenweise vom Server. @namespace estrichone.controller.bauakte */
export default class List extends BaseController {
	private customer: ReturnType<typeof customerInput> | null = null;
	private lastQuery = "";
	private openQuery = new URLSearchParams();

	onInit(): void {
		this.local({ items: [] as BauakteListItem[], cursor: null as string | null, busy: false, search: "", status: "", statusKey: "all",
			responsible: "", customer: "", countText: "", scope: "all", openId: "", openHint: "", openHintAction: "", openHintStatus: "" });
	}

	async show(match: RouteMatch): Promise<void> {
		const q = match.query;
		const m = this.model();
		m.setProperty("/search", q.get("search") ?? "");
		m.setProperty("/status", q.get("status") ?? "");
		m.setProperty("/statusKey", q.get("status") || "all");
		m.setProperty("/responsible", q.get("zustaendig") ?? "");
		m.setProperty("/customer", q.get("kunde") ?? "");
		m.setProperty("/scope", q.get("meine") === "1" ? "mine" : "all");
		void this.fillPeople();
		this.ensureCustomer(q.get("kunde"));
		const neu = q.get("neu");
		if (neu === "bauakte" || neu === "anfrage") {
			this.setQuery({ neu: null });
			void this.create(neu === "anfrage" ? "inquiry" : "planned");
		}
		const key = ["search", "status", "zustaendig", "kunde", "meine"].map((k) => q.get(k) ?? "").join("|");
		m.setProperty("/openId", match.params.id ?? "");
		this.openQuery = new URLSearchParams(q);
		if (key !== this.lastQuery || match.route.name === "bauakten" || m.getProperty("/items").length === 0) {
			this.lastQuery = key;
			await this.load(false);
		}
		await this.explainOpen();
	}

	/**
	 * Steht die geöffnete Bauakte (Liste neben der Akte) nicht in der Auswahl, etwa weil sie abgeschlossen ist und
	 * „Laufend“ gewählt ist: Hinweis mit passendem Filter, damit Liste und Akte sich nicht widersprechen.
	 */
	private async explainOpen(): Promise<void> {
		const m = this.model();
		const id = m.getProperty("/openId") as string;
		const items = m.getProperty("/items") as BauakteListItem[];
		if (!id || items.some((b) => b.id === id)) {
			m.setProperty("/openHint", "");
			return;
		}
		const b = await get<BauakteDetail>(`bauakten/${id}`).catch(() => null);
		if (!b || m.getProperty("/openId") !== id) return;
		const phase = phaseOf(b);
		const name = b.number ?? b.title;
		const status = String(m.getProperty("/status") || "");
		const closed = closedPhases.includes(phase);
		if (closed && status !== "old") {
			m.setProperty("/openHint", `Die geöffnete Bauakte ${name} hat den Status „${bauaktePhase[phase].text}“ und steht deshalb unter „Altakten“.`);
			m.setProperty("/openHintAction", "Altakten anzeigen");
			m.setProperty("/openHintStatus", "old");
		} else if (m.getProperty("/cursor")) {
			// Weitere Seiten nicht geladen: Die Akte kann dort stehen.
			m.setProperty("/openHint", "");
		} else {
			m.setProperty("/openHint", `Die geöffnete Bauakte ${name} passt nicht zu den gewählten Filtern.`);
			m.setProperty("/openHintAction", "Filter zurücksetzen");
			m.setProperty("/openHintStatus", closed ? "old" : "");
		}
	}

	/** Filter passend zur geöffneten Bauakte setzen; die Akte bleibt daneben offen. */
	onOpenHint(): void {
		const m = this.model();
		const query = new URLSearchParams();
		query.set("liste", "1");
		const section = this.openQuery.get("abschnitt");
		if (section) query.set("abschnitt", section);
		const status = m.getProperty("/openHintStatus") as string;
		if (status) query.set("status", status);
		this.customer?.write(null);
		this.nav(`/bauakten/${m.getProperty("/openId")}?${query.toString()}`, true);
	}

	private async fillPeople(): Promise<void> {
		const people = await session.people();
		const select = this.v().byId("listResponsible") as Select;
		if (select.getItems().length) return;
		select.addItem(new Item({ key: "", text: "Alle" }));
		for (const p of [...people].sort((a, b) => a.displayName.localeCompare(b.displayName))) {
			select.addItem(new Item({ key: p.id, text: p.displayName }));
		}
		select.setSelectedKey(this.model().getProperty("/responsible"));
	}

	private ensureCustomer(id: string | null): void {
		if (this.customer) return;
		this.customer = customerInput(this.createId("listCustomer") as string, id, undefined, (value) => {
			this.model().setProperty("/customer", value ?? "");
			this.applyFilters();
		});
		this.customer.control.setPlaceholder("Kunde: alle");
		(this.v().byId("listCustomerHost") as HBox).addItem(this.customer.control);
	}

	private async load(more: boolean): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			// Reiter: „Laufend“ (offene Phasen), „Altakten“ oder eine Phase; ältere Links mit status=… bleiben gültig.
			const key = String(m.getProperty("/status") || "");
			const scope = key === "old" ? "old" : key && key !== "all" ? "all" : "active";
			const page = await get<BauaktePage>("bauakten", {
				limit: 50, status: scope, phase: scope === "all" ? key : undefined, search: m.getProperty("/search") || undefined,
				cursor: more ? m.getProperty("/cursor") : undefined, responsibleUserId: m.getProperty("/responsible") || undefined,
				customerId: m.getProperty("/customer") || undefined, assigned: m.getProperty("/scope") === "mine" ? true : undefined,
			});
			const items = more ? [...m.getProperty("/items"), ...page.items] : page.items;
			m.setProperty("/items", items);
			m.setProperty("/cursor", page.nextCursor);
			m.setProperty("/countText", `${items.length}${page.nextCursor ? "+" : ""} ${items.length === 1 && !page.nextCursor ? "Bauakte" : "Bauakten"}`);
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private applyFilters(): void {
		const m = this.model();
		this.nav(`/bauakten?${new URLSearchParams(Object.entries({
			search: m.getProperty("/search"), status: m.getProperty("/status"), zustaendig: m.getProperty("/responsible"), kunde: m.getProperty("/customer"),
			meine: m.getProperty("/scope") === "mine" ? "1" : "",
		}).filter(([, v]) => !!v) as [string, string][]).toString()}`.replace(/\?$/, ""), true);
	}

	onSearch(): void {
		this.applyFilters();
	}

	onFilter(): void {
		this.applyFilters();
	}

	/** Alle Bauakten oder nur die, denen man zugeteilt ist (zuständig, Beteiligter, eingeplant). */
	onScope(): void {
		this.applyFilters();
	}

	onStatus(event: Event): void {
		const key = String((event as unknown as { getParameter(n: string): unknown }).getParameter("key"));
		this.model().setProperty("/status", key === "all" ? "" : key);
		this.applyFilters();
	}

	onReset(): void {
		this.customer?.write(null);
		this.nav("/bauakten", true);
	}

	onRefresh(): void {
		void this.load(false);
	}

	onMore(): void {
		void this.load(true);
	}

	onOpen(event: Event): void {
		const id = (event.getSource() as Control).getBindingContext("view")?.getProperty("id") as string;
		this.nav(`/bauakten/${id}`);
	}

	onMap(): void {
		this.nav("/bauakten/karte");
	}

	onNew(): void {
		void this.create("planned");
	}

	onNewInquiry(): void {
		void this.create("inquiry");
	}

	private async create(status: Extract<BauakteStatus, "planned" | "inquiry">): Promise<void> {
		const created = await openBauakteWizard({ status });
		if (created) this.nav(`/bauakten/${created.id}${created.startInspection ? "?erstbegehung=1" : ""}`);
	}

	/** Geladene Treffer als CSV (Excel, Semikolon, UTF-8 mit BOM). */
	onExport(): void {
		const rows = (this.model().getProperty("/items") as BauakteListItem[]).map((b) => [
			b.number ?? "", b.title, address(b), session.name(b.responsibleUserId), bauaktePhase[phaseOf(b)]?.text ?? b.status, dateTime(b.updatedAt),
		]);
		const csv = [["Nummer", "Bauvorhaben", "Baustelle", "Zuständig", "Status", "Geändert"], ...rows]
			.map((r) => r.map((v) => `"${String(v).replace(/"/g, '""')}"`).join(";")).join("\r\n");
		const url = URL.createObjectURL(new Blob(["﻿" + csv], { type: "text/csv;charset=utf-8" }));
		const a = document.createElement("a");
		a.href = url;
		a.download = `Bauakten-${new Date().toISOString().slice(0, 10)}.csv`;
		a.click();
		setTimeout(() => URL.revokeObjectURL(url), 1000);
	}
}
