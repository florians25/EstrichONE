/**
 * Statusauswahl der Bauakte: alle Phasen in Gruppen (Vor dem Auftrag, Ausführung, Abschluss, Sonderstatus), jeweils mit
 * kurzer Erklärung, dazu ein Hinweis auf die automatischen Statuswechsel. Liefert die gewählte Phase oder null.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import MessageStrip from "sap/m/MessageStrip";
import Link from "sap/m/Link";
import VBox from "sap/m/VBox";
import { bauaktePhase, phaseGroups, visiblePhases } from "./labels";
import type { BauaktePhase } from "./models";
import { session } from "./session";

export function openPhaseDialog(current: BauaktePhase, onSettings?: () => void): Promise<BauaktePhase | null> {
	return new Promise((resolve) => {
		let chosen: BauaktePhase | null = null;
		const list = new List("phaseList", { mode: "SingleSelectMaster", includeItemInSelection: true, ariaLabelledBy: [] });
		for (const group of phaseGroups) {
			list.addItem(new GroupHeaderListItem({ title: `${group.text}: ${group.description}` }));
			for (const key of visiblePhases(current).filter((p) => bauaktePhase[p].group === group.key)) {
				const info = bauaktePhase[key];
				const item = new StandardListItem({
					title: key === current ? `${info.text} (aktuell)` : info.text, description: info.description, icon: info.icon,
					wrapping: true, selected: key === current, info: key === "cancelled" ? "mit Grund" : key === "completed" ? "Abschlussdialog" : "",
				});
				item.data("phase", key);
				list.addItem(item);
			}
		}
		const strip = new MessageStrip({
			type: "Information", showIcon: true,
			text: "Viele Wechsel macht EstrichONE automatisch, z. B. „Beauftragt“ nach angenommenem Angebot, „Geplant“ mit dem ersten Einsatz oder "
				+ "„Abgenommen“ nach der Unterschrift. Von Hand können Sie jederzeit jeden Status wählen; die Automatik schaltet nie zurück.",
		});
		if (onSettings && session.has("settings.manage")) {
			strip.setLink(new Link({ text: "Regeln einstellen", press: () => { dialog.close(); onSettings(); } }));
		}
		strip.addStyleClass("sapUiSmallMarginBottom");
		const box = new VBox({ items: [strip, list] });
		box.addStyleClass("sapUiSmallMargin");
		const apply = new Button("phaseApply", {
			text: "Übernehmen", type: "Emphasized", press: () => {
				const selected = list.getSelectedItem();
				chosen = (selected?.data("phase") as BauaktePhase | undefined) ?? null;
				dialog.close();
			},
		});
		const dialog = new Dialog("phaseDialog", {
			title: "Status der Bauakte", contentWidth: "36rem", contentHeight: "70vh", verticalScrolling: true, content: [box], initialFocus: list,
			beginButton: apply, endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => { dialog.destroy(); resolve(chosen === current ? null : chosen); },
		});
		dialog.open();
	});
}
