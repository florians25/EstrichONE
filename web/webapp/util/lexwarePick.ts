/**
 * Kunden während der Bauaktenanlage direkt aus Lexware Office übernehmen: Kontakte in Lexware Office durchsuchen und einen
 * wählen. Schon verknüpfte Kontakte zeigen ihren Kunden in EstrichONE (wird verwendet), alle anderen werden mit
 * Dublettenprüfung übernommen (POST lexware/contacts/{id}/import, wie unter Kunden › „Aus Lexware übernehmen“).
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import SearchField from "sap/m/SearchField";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import ObjectIdentifier from "sap/m/ObjectIdentifier";
import ObjectStatus from "sap/m/ObjectStatus";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import MessageStrip from "sap/m/MessageStrip";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Control from "sap/ui/core/Control";
import { get, problemMessage } from "./api";
import { largeDialogSize } from "./dialogSize";
import { importLexwareContactAsCustomer } from "./lexwareDialogs";
import { placeText, type LexwareContactList, type LexwareContactSummary } from "./lexware";
import { session } from "./session";

/**
 * Übernahme aus Lexware Office anbieten? Modul an, Lexware Office verbunden und die Rechte „Kunden aus Lexware übernehmen“
 * (lexware.contacts) und „Kontakte bearbeiten“ (wie „Aus Lexware übernehmen“ in der Kundenliste). Sonst ausgeblendet.
 */
export function canPickFromLexware(): boolean {
	const status = session.data.lexware;
	return session.moduleOn("lexware") && !!status?.enabled && !!status.configured && session.has("lexware.contacts") && session.has("contacts.edit");
}

interface Row extends LexwareContactSummary { place: string; action: string; linkedText: string }

/** Kontakt in Lexware Office suchen und als Kunden übernehmen bzw. den verknüpften Kunden verwenden; liefert dessen ID. */
export function pickLexwareCustomer(query = ""): Promise<string | null> {
	return new Promise((resolve) => {
		let chosen: string | null = null;
		let current = query.trim();
		const model = new JSONModel({ rows: [] as Row[], busy: true, total: 0 });
		const strip = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");
		const load = async (): Promise<void> => {
			model.setProperty("/busy", true);
			strip.setVisible(false);
			try {
				const result = await get<LexwareContactList>("lexware/contacts", { q: current || undefined, page: 0, size: 50 });
				model.setProperty("/rows", result.items.map((c): Row => ({
					...c, place: placeText(c), action: c.linkedContactId ? "Verwenden" : "Übernehmen",
					linkedText: c.linkedContactName ? `In EstrichONE: ${c.linkedContactName}` : "",
				})));
				model.setProperty("/total", result.total);
			} catch (error) {
				model.setProperty("/rows", []);
				strip.setText(problemMessage(error));
				strip.setVisible(true);
			} finally {
				model.setProperty("/busy", false);
			}
		};
		const take = async (row: Row): Promise<void> => {
			dialog.setBusy(true);
			try {
				const id = row.linkedContactId ?? await importLexwareContactAsCustomer(row);
				if (id) {
					chosen = id;
					dialog.close();
				}
			} finally {
				dialog.setBusy(false);
			}
		};
		const column = (text: string, extra: Record<string, unknown> = {}) => new Column({ header: new Text({ text }), ...extra });
		const table = new Table("lexwarePickTable", {
			busy: "{/busy}", busyIndicatorDelay: 0, growing: false,
			noDataText: "Kein Kontakt in Lexware Office gefunden. Bitte Suche anpassen.",
			columns: [column("Kontakt in Lexware Office"), column("Anschrift", { minScreenWidth: "Tablet", demandPopin: true }),
				column("E-Mail", { minScreenWidth: "Desktop", demandPopin: true }), column("", { width: "9rem", hAlign: "End" })],
			items: {
				path: "/rows",
				template: new ColumnListItem({
					cells: [
						new VBox({ items: [
							new ObjectIdentifier({ title: "{name}", text: "{= ${customerNumber} ? 'Kundennummer ' + ${customerNumber} : '' }" }),
							new ObjectStatus({ text: "{linkedText}", state: "Information", visible: "{= !!${linkedText} }" }),
						] }),
						new Text({ text: "{place}" }), new Text({ text: "{email}" }),
						new Button({ text: "{action}", type: "Emphasized", press: (e) => {
							const row = (e.getSource() as Control).getBindingContext()?.getObject() as Row | undefined;
							if (row) void take(row);
						} }),
					],
				}),
			},
		});
		table.setModel(model);
		const search = new SearchField("lexwarePickSearch", {
			width: "100%", value: current, placeholder: "Name, Kundennummer, Ort oder E-Mail in Lexware Office",
			search: (e) => { current = String(e.getParameter("query") ?? "").trim(); void load(); },
		});
		const dialog = new Dialog("lexwarePickDialog", {
			title: "Kunden aus Lexware Office übernehmen", ...largeDialogSize(Math.min(window.innerWidth, 1000)), contentHeight: "60vh",
			resizable: true, draggable: true,
			content: [new VBox({ items: [
				new Text({ text: "Vor der Übernahme prüft EstrichONE, ob es den Kunden schon gibt. Der Kunde bleibt mit Lexware Office verknüpft." })
					.addStyleClass("eoMuted sapUiSmallMarginBottom"),
				strip, search, table,
			] }).addStyleClass("sapUiSmallMargin")],
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => { dialog.destroy(); model.destroy(); resolve(chosen); },
		});
		dialog.open();
		void load();
	});
}
