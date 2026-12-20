import Control from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type { MetadataOptions } from "sap/ui/core/Element";
import { startCockpitDrag } from "./Cockpit";
import type { PersonDay } from "../util/cockpitModels";

/**
 * Personen zum Einteilen im Cockpit: Status am gewählten Tag (frei, eingeteilt, abwesend). Ziehen auf Kolonne und Tag teilt die Person
 * dort ein (Tagesbesetzung); Enter öffnet die Auswahl. Kolonnen haben keine festen Personen.
 * @namespace estrichone.control
 */
export default class CockpitPeople extends Control {
	static readonly metadata: MetadataOptions = {
		properties: { items: { type: "object", defaultValue: [] }, canPlan: { type: "boolean", defaultValue: false } },
		events: { choose: { parameters: { id: { type: "string" } } } },
	};

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, control: CockpitPeople): void {
			rm.openStart("div", control);
			rm.class("eoCkPeople");
			rm.attr("role", "list");
			rm.attr("aria-label", "Personen zum Einteilen");
			// Ablageziel: eine eingeteilte Person hierher ziehen nimmt sie an dem Tag wieder heraus (entplanen).
			rm.attr("data-drop", "1");
			rm.attr("data-unplan", "1");
			rm.attr("data-drop-label", "Verfügbar");
			rm.openEnd();
			rm.close("div");
		},
	};

	onAfterRendering(): void {
		const host = this.getDomRef() as HTMLElement | null;
		if (!host) return;
		const scrollTop = host.scrollTop;
		const canPlan = this.getProperty("canPlan") === true;
		const items = (this.getProperty("items") ?? []) as PersonDay[];
		host.replaceChildren(...items.map((p) => {
			const row = document.createElement("div");
			row.className = `eoCkPerson eoCkPerson-${p.state}${canPlan ? " eoCkMovable" : ""}`;
			row.setAttribute("role", "listitem");
			row.tabIndex = 0;
			row.dataset.person = p.id;
			row.setAttribute("aria-label", `${p.name}, ${p.text}${canPlan ? ". Auf Kolonne und Tag ziehen oder Enter zum Einteilen." : ""}`);
			row.title = canPlan ? `${p.name}: ${p.text}. Auf Kolonne und Tag ziehen, um einzuteilen.` : `${p.name}: ${p.text}`;
			const dot = document.createElement("span");
			dot.className = "eoCkPersonDot";
			const name = document.createElement("span");
			name.className = "eoCkPersonName";
			name.textContent = p.name;
			const text = document.createElement("span");
			text.className = "eoCkPersonText";
			text.textContent = p.text;
			row.append(dot, name, text);
			row.addEventListener("dragstart", (e) => e.preventDefault());
			if (canPlan) {
				row.addEventListener("pointerdown", (e) => startCockpitDrag(e, row, { kind: "person", id: p.id, label: p.name }));
				row.addEventListener("keydown", (e) => {
					if (e.key === "Enter" && e.target === row) this.fireEvent("choose", { id: p.id });
				});
			}
			return row;
		}));
		if (!items.length) {
			const empty = document.createElement("div");
			empty.className = "eoCkBlEmpty";
			empty.textContent = "Keine Personen in dieser Auswahl.";
			host.append(empty);
		}
		host.scrollTop = scrollTop;
	}
}
