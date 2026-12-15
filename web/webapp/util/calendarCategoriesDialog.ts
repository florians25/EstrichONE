/**
 * Kategorien der Termine pflegen (mit „Kalender verwalten“): Name, Farbe aus der Palette, Reihenfolge, aktiv. Die Farbe einer
 * Terminkachel ist die eigene Terminfarbe, sonst die Kategoriefarbe, sonst die Kalenderfarbe.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Text from "sap/m/Text";
import HBox from "sap/m/HBox";
import VBox from "sap/m/VBox";
import List from "sap/m/List";
import CustomListItem from "sap/m/CustomListItem";
import ObjectStatus from "sap/m/ObjectStatus";
import MessageBox from "sap/m/MessageBox";
import Swatch from "../control/Swatch";
import { del, get, put } from "./api";
import { openForm } from "./forms";
import { uuidv7 } from "./ids";
import { showToast } from "./toast";
import { calendarCategories, calendarChanged } from "./calendarDialog";
import { colorName, palette } from "./calendarColors";
import type { CalendarCategory } from "./planningModels";

/** Kategorie anlegen oder bearbeiten; liefert true, wenn gespeichert oder gelöscht. */
async function editCategory(c: CalendarCategory | null, next: number): Promise<boolean> {
	let deleted = false;
	const result = await openForm<CalendarCategory>({
		title: c ? "Kategorie bearbeiten" : "Neue Kategorie", width: "30rem",
		initial: c ? { ...c } : { name: "", color: palette[(next / 10) % palette.length | 0].key, sortOrder: next, isActive: true },
		fields: [
			{ key: "name", label: "Name", required: true, maxLength: 60, placeholder: "z. B. Messe, Schulung, Werkstatt" },
			{ key: "color", label: "Farbe", type: "color", required: true, options: palette },
			{ key: "sortOrder", label: "Reihenfolge", type: "integer", min: 0, max: 9999 },
			{ key: "isActive", label: "Aktiv", type: "switch", help: "Inaktive Kategorien stehen nicht mehr zur Auswahl; vorhandene Termine behalten sie." },
		],
		leftButton: c ? (dialog) => new Button({
			text: "Löschen", type: "Reject", icon: "sap-icon://delete",
			press: async () => {
				const used = c.usageCount ? ` ${c.usageCount === 1 ? "Ein Termin behält seine Daten und verliert" : `${c.usageCount} Termine behalten ihre Daten und verlieren`} nur die Kategorie.` : "";
				const ok = await new Promise<boolean>((done) => MessageBox.confirm(`Kategorie „${c.name}“ löschen?${used}`, {
					actions: ["Löschen", MessageBox.Action.CANCEL], emphasizedAction: "Löschen", onClose: (a: string) => done(a === "Löschen"),
				}));
				if (!ok) return;
				try {
					await del(`calendar/categories/${c.id}`);
					deleted = true;
					dialog.close();
				} catch {
					showToast("Die Kategorie konnte nicht gelöscht werden.");
				}
			},
		}) : undefined,
		submit: (v) => put<CalendarCategory>(`calendar/categories/${c?.id ?? uuidv7()}`, {
			name: v.name, color: v.color, sortOrder: v.sortOrder ?? next, isActive: v.isActive !== false,
		}),
	});
	return deleted || !!result;
}

/** Liste der Kategorien mit „Neue Kategorie“; liefert true, wenn sich etwas geändert hat. */
export function openCategoriesDialog(): Promise<boolean> {
	return new Promise((resolve) => {
		let changed = false;
		const list = new List({ showSeparators: "Inner", noDataText: "Noch keine Kategorien." }).addStyleClass("eoCategoryList");
		let current: CalendarCategory[] = [];
		const fill = async () => {
			current = await get<CalendarCategory[]>("calendar/categories", { all: true }).catch(() => [] as CalendarCategory[]);
			list.destroyItems();
			for (const c of current) {
				list.addItem(new CustomListItem({
					type: "Active",
					press: async () => { if (await editCategory(c, c.sortOrder)) { changed = true; await fill(); } },
					content: [new HBox({
						alignItems: "Center", justifyContent: "SpaceBetween", width: "100%",
						items: [
							new HBox({ alignItems: "Center", items: [new Swatch({ color: c.color }), new VBox({ items: [
								new Text({ text: c.name }).addStyleClass("eoCategoryName"),
								new Text({ text: `${colorName(c.color)}${c.usageCount ? `, ${c.usageCount} ${c.usageCount === 1 ? "Termin" : "Termine"}` : ""}` }).addStyleClass("eoMuted"),
							] }).addStyleClass("sapUiSmallMarginBegin")] }),
							new ObjectStatus({ text: c.isActive ? "" : "inaktiv", state: "None" }),
						],
					}).addStyleClass("sapUiTinyMarginTopBottom sapUiSmallMarginBeginEnd")],
				}));
			}
		};
		const dialog = new Dialog({
			title: "Kategorien verwalten", contentWidth: "28rem", resizable: true, draggable: true,
			content: [
				new Text({ text: "Gilt für alle. Beim Termin wählt man eine Kategorie; die Farbe der Kachel ist die eigene Terminfarbe, sonst die Farbe der Kategorie, sonst die des Kalenders." })
					.addStyleClass("sapUiSmallMargin eoMuted"),
				list,
			],
			beginButton: new Button({
				text: "Neue Kategorie", icon: "sap-icon://add", type: "Emphasized",
				press: async () => {
					const next = (current.reduce((max, c) => Math.max(max, c.sortOrder), 0) + 10);
					if (await editCategory(null, next)) { changed = true; await fill(); }
				},
			}),
			endButton: new Button({ text: "Schließen", press: () => dialog.close() }),
			afterClose: () => {
				dialog.destroy();
				if (changed) {
					void calendarCategories(true);
					calendarChanged();
				}
				resolve(changed);
			},
		});
		void fill().then(() => dialog.open());
	});
}
