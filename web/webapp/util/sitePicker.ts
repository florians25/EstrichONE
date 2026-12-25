/**
 * Baustelle wählen (Cockpit: Klick auf einen freien Bereich der Zeitachse oder einer Zelle): Liste mit Suche, noch nicht geplante
 * zuerst. Ein Klick auf die Baustelle plant sie sofort ein; „Mit allen Angaben“ öffnet das ausführliche Fenster.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import List from "sap/m/List";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import StandardListItem from "sap/m/StandardListItem";
import SearchField from "sap/m/SearchField";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";

export interface SiteChoice { id: string; title: string; meta: string; due: string; urgent: boolean; planned: boolean; start: string }
export interface SiteOptions { subtitle: string; sites: SiteChoice[] }

/** Höchstzahl angezeigter Einträge; darüber hilft die Suche. */
const LIMIT = 100;

/** Liefert die gewählte Baustelle, den Wunsch nach allen Angaben oder null (abgebrochen). */
export function pickSite(options: SiteOptions): Promise<{ id?: string; details?: boolean } | null> {
	return new Promise((resolve) => {
		let result: { id?: string; details?: boolean } | null = null;
		const sites = [...options.sites].sort((a, b) => Number(a.planned) - Number(b.planned) || a.start.localeCompare(b.start) || a.title.localeCompare(b.title, "de"));
		const list = new List({ noDataText: "Keine passende Baustelle." }).addStyleClass("eoPickList");
		const search = new SearchField({ placeholder: "Baustelle, Ort, Kunde oder Nummer suchen", width: "100%", liveChange: () => fill() });
		const fill = () => {
			const q = (search.getValue() ?? "").trim().toLowerCase();
			const found = sites.filter((s) => !q || `${s.title} ${s.meta}`.toLowerCase().includes(q));
			list.destroyItems();
			let group = "";
			for (const s of found.slice(0, LIMIT)) {
				const name = s.planned ? "Schon im Plan" : "Noch nicht geplant";
				if (name !== group) list.addItem(new GroupHeaderListItem({ title: name }));
				group = name;
				list.addItem(new StandardListItem({ title: s.title, description: s.meta, info: s.planned ? "" : s.due, infoState: s.urgent && !s.planned ? "Error" : "None", type: "Active",
					press: () => { result = { id: s.id }; dialog.close(); } }));
			}
			if (found.length > LIMIT) list.addItem(new StandardListItem({ title: `${found.length - LIMIT} weitere, bitte suchen` }));
		};
		const dialog = new Dialog({
			title: "Baustelle einplanen", contentWidth: "34rem", contentHeight: "32rem", resizable: true, initialFocus: search,
			content: [new VBox({ items: [new Text({ text: options.subtitle }).addStyleClass("eoStrong sapUiTinyMarginBottom"), search, list] }).addStyleClass("sapUiSmallMargin eoPickBox")],
			buttons: [
				new Button({ text: "Mit allen Angaben", tooltip: "Personen, Tätigkeit, Geräte und mehrere Tage gleich mit angeben", press: () => { result = { details: true }; dialog.close(); } }),
				new Button({ text: "Abbrechen", press: () => dialog.close() }),
			],
			afterClose: () => { dialog.destroy(); resolve(result); },
		});
		dialog.addStyleClass("eoPickDialog");
		fill();
		dialog.open();
	});
}
