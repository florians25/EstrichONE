import Control from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type { MetadataOptions } from "sap/ui/core/Element";
import { startCockpitDrag } from "./Cockpit";

export type Urgency = "overdue" | "soon" | "later" | "none";

/** Eintrag im Vorrat (vom Controller aufbereitet). */
export interface BacklogCard {
	id: string;
	title: string;
	number: string | null;
	meta: string;
	area: string;
	/** Alle Angaben als Kurzinfo. */
	tip: string;
	/** Termin-Hinweis, z. B. „Beginn überfällig (12.10.)“. */
	due: string;
	urgency: Urgency;
	planned: string;
}

const groups: { key: Urgency; text: string }[] = [
	{ key: "overdue", text: "Überfällig" },
	{ key: "soon", text: "Nächste 7 Tage" },
	{ key: "later", text: "Später" },
	{ key: "none", text: "Ohne Termin" },
];

/**
 * Noch nicht geplante Baustellen im Cockpit (bei Sortierung nach Dringlichkeit gruppiert): Anklicken nimmt eine Baustelle auf, der
 * nächste Klick in den Plan legt sie dort ab; Ziehen geht ebenso, Enter öffnet das Fenster mit allen Angaben.
 * @namespace estrichone.control
 */
export default class CockpitBacklog extends Control {
	static readonly metadata: MetadataOptions = {
		properties: {
			items: { type: "object", defaultValue: [] }, canPlan: { type: "boolean", defaultValue: false },
			/** Aufgenommene Baustelle (hervorgehoben, mit weiteren Aktionen). */
			picked: { type: "string", defaultValue: "" },
			grouped: { type: "boolean", defaultValue: false },
		},
		events: {
			plan: { parameters: { id: { type: "string" } } }, open: { parameters: { id: { type: "string" } } },
			pick: { parameters: { id: { type: "string" } } },
		},
	};

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, control: CockpitBacklog): void {
			rm.openStart("div", control);
			rm.class("eoCkBacklogHost");
			rm.openEnd();
			rm.close("div");
		},
	};

	onAfterRendering(): void {
		const host = this.getDomRef() as HTMLElement | null;
		if (!host) return;
		const list = document.createElement("div");
		list.className = "eoCkBacklog";
		list.setAttribute("role", "list");
		list.setAttribute("aria-label", "Baustellen");
		const old = host.querySelector<HTMLElement>(".eoCkBacklog");
		const scrollTop = old?.scrollTop ?? 0;
		host.replaceChildren(list);
		const items = (this.getProperty("items") ?? []) as BacklogCard[];
		const grouped = this.getProperty("grouped") === true;
		let group: Urgency | "" = "";
		for (const b of items) {
			if (grouped && b.urgency !== group) {
				group = b.urgency;
				const g = groups.find((x) => x.key === b.urgency);
				const head = document.createElement("div");
				head.className = "eoCkBlGroup";
				head.setAttribute("role", "presentation");
				const label = document.createElement("span");
				label.textContent = g?.text ?? "";
				const count = document.createElement("span");
				count.textContent = String(items.filter((x) => x.urgency === b.urgency).length);
				head.append(label, count);
				list.append(head);
			}
			list.append(this.row(b));
		}
		if (!items.length) {
			const empty = document.createElement("div");
			empty.className = "eoCkBlEmpty";
			empty.textContent = "Keine Baustellen in dieser Auswahl.";
			list.append(empty);
		}
		list.scrollTop = scrollTop;
	}

	private row(b: BacklogCard): HTMLElement {
		const canPlan = this.getProperty("canPlan") === true;
		const picked = this.getProperty("picked") === b.id;
		const card = document.createElement("div");
		card.className = `eoCkBl eoCkBl-${b.urgency}${canPlan ? " eoCkMovable" : ""}${picked ? " eoCkPicked" : ""}`;
		card.setAttribute("role", "listitem");
		card.tabIndex = 0;
		card.dataset.flipKey = `bl:${b.id}`;
		card.addEventListener("dragstart", (e) => e.preventDefault());
		card.setAttribute("aria-label", `${b.title}, ${b.meta}, ${b.due}${canPlan ? ". Anklicken und dann in den Plan klicken, oder Enter zum Einplanen mit allen Angaben." : ""}`);
		card.title = `${b.tip}${canPlan ? "\n\nAnklicken und dann in den Plan klicken, oder in den Plan ziehen" : ""}`;
		const text = (cls: string, value: string) => {
			const e = document.createElement("div");
			e.className = cls;
			e.textContent = value;
			return e;
		};
		card.append(text("eoCkBlTitle", b.title), text("eoCkBlArea", b.area), text("eoCkBlMeta", b.meta));
		const due = [b.due, b.planned].filter(Boolean).join(", ");
		if (due) card.append(text(`eoCkBlDue eoCkBlDue-${b.urgency}`, due));
		const actions = document.createElement("div");
		actions.className = "eoCkBlActions";
		const action = (label: string, tip: string, event: "plan" | "open") => {
			const button = document.createElement("button");
			button.type = "button";
			button.className = "eoCkBlAction";
			button.dataset.nodrag = "1";
			button.textContent = label;
			button.title = tip;
			button.addEventListener("click", (e) => { e.stopPropagation(); this.fireEvent(event, { id: b.id }); });
			actions.append(button);
		};
		if (canPlan) action("Mit allen Angaben planen", "Kolonne, Personen, Uhrzeit und mehrere Tage im Fenster angeben", "plan");
		action("Bauakte öffnen", b.title, "open");
		if (picked || !canPlan) card.append(actions);
		if (canPlan) {
			card.addEventListener("pointerdown", (e) => startCockpitDrag(e, card, { kind: "bauakte", id: b.id, label: b.title }));
			card.addEventListener("click", () => this.fireEvent("pick", { id: b.id }));
			card.addEventListener("keydown", (e) => {
				if (e.target !== card) return;
				if (e.key === "Enter") this.fireEvent("plan", { id: b.id });
				if (e.key === " ") { e.preventDefault(); this.fireEvent("pick", { id: b.id }); }
			});
		}
		return card;
	}
}
