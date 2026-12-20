/**
 * Personen auswählen (Cockpit „Person hinzufügen“): Suche, frei, eingeteilt und abwesend auf einen Blick, Mehrfachauswahl. Vor dem
 * Übernehmen erscheinen Konflikte (schon eingeteilt, abwesend) als verständlicher Hinweis; erst ein zweiter Klick plant trotzdem ein.
 * Gleichwertige Alternative zum Ziehen einer Person.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import List from "sap/m/List";
import StandardListItem from "sap/m/StandardListItem";
import SearchField from "sap/m/SearchField";
import SegmentedButton from "sap/m/SegmentedButton";
import SegmentedButtonItem from "sap/m/SegmentedButtonItem";
import MessageStrip from "sap/m/MessageStrip";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import type { PersonDay } from "./cockpitModels";

export interface PickOptions {
	title: string;
	/** Hinweis über der Liste, z. B. Baustelle und Tag. */
	subtitle?: string;
	/** Personen mit Status am Tag (frei, eingeteilt, abwesend). */
	people: PersonDay[];
	/** Bereits dort eingeteilt: nicht wählbar. */
	exclude?: string[];
	confirmText?: string;
}

const rank = { free: 0, busy: 1, absent: 2 } as const;
const state = { free: "Success", busy: "Warning", absent: "Error" } as const;

/** Liefert die gewählten Personen oder null (abgebrochen). */
export function pickPeople(options: PickOptions): Promise<string[] | null> {
	return new Promise((resolve) => {
		let result: string[] | null = null;
		const exclude = new Set(options.exclude ?? []);
		const chosen = new Set<string>();
		let warned = false;
		const people = options.people.filter((p) => !exclude.has(p.id)).sort((a, b) => rank[a.state] - rank[b.state] || a.name.localeCompare(b.name, "de"));
		const list = new List({ mode: "MultiSelect", includeItemInSelection: true, noDataText: "Keine passende Person.", rememberSelections: false });
		list.addStyleClass("eoPickList");
		const search = new SearchField({ placeholder: "Name suchen", width: "100%", liveChange: () => fill() });
		const filter = new SegmentedButton({ selectedKey: "all", width: "100%", items: [
			new SegmentedButtonItem({ key: "free", text: `Nur freie (${people.filter((p) => p.state === "free").length})` }),
			new SegmentedButtonItem({ key: "all", text: `Alle (${people.length})` }),
		], selectionChange: () => fill() });
		const strip = new MessageStrip({ type: "Warning", showIcon: true, visible: false });
		const fill = () => {
			const q = (search.getValue() ?? "").trim().toLowerCase();
			const onlyFree = filter.getSelectedKey() === "free";
			list.destroyItems();
			for (const p of people.filter((x) => (!onlyFree || x.state === "free") && (!q || x.name.toLowerCase().includes(q)))) {
				const item = new StandardListItem({ title: p.name, info: p.text, infoState: state[p.state], selected: chosen.has(p.id),
					icon: p.state === "absent" ? "sap-icon://employee-rejections" : p.state === "busy" ? "sap-icon://employee-lookup" : "sap-icon://employee" });
				item.data("id", p.id);
				list.addItem(item);
			}
		};
		list.attachSelectionChange(() => {
			for (const item of list.getItems()) {
				const id = String(item.data("id"));
				if ((item as StandardListItem).getSelected()) chosen.add(id);
				else chosen.delete(id);
			}
			strip.setVisible(false);
			warned = false;
			confirm.setText(options.confirmText ?? "Hinzufügen");
			confirm.setEnabled(chosen.size > 0);
		});
		const confirm = new Button({ text: options.confirmText ?? "Hinzufügen", type: "Emphasized", enabled: false, press: () => {
			const conflicts = people.filter((p) => chosen.has(p.id) && p.state !== "free");
			if (conflicts.length && !warned) {
				warned = true;
				strip.setText(`Bitte prüfen: ${conflicts.map((p) => `${p.name} ist ${p.state === "absent" ? `abwesend (${p.text})` : p.text.replace(/^eingeteilt:/, "bereits eingeteilt bei")}`).join("; ")}. Trotzdem einplanen?`);
				strip.setVisible(true);
				confirm.setText("Trotzdem einplanen");
				return;
			}
			result = [...chosen];
			dialog.close();
		} });
		const dialog = new Dialog({
			title: options.title, contentWidth: "30rem", contentHeight: "30rem", resizable: true,
			content: [new VBox({ items: [
				...(options.subtitle ? [new Text({ text: options.subtitle }).addStyleClass("eoMuted sapUiSmallMarginBottom")] : []),
				search, filter, strip, list,
			] }).addStyleClass("sapUiSmallMargin eoPickBox")],
			buttons: [confirm, new Button({ text: "Abbrechen", press: () => dialog.close() })],
			afterClose: () => { dialog.destroy(); resolve(result); },
		});
		dialog.addStyleClass("eoPickDialog");
		fill();
		dialog.open();
	});
}
