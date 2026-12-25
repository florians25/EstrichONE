import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import Button from "sap/m/Button";
import Dialog from "sap/m/Dialog";
import Label from "sap/m/Label";
import type Table from "sap/m/Table";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import { get, post } from "../../util/api";
import { openForm } from "../../util/forms";
import type { MailLogAction, MailLogPage } from "../../util/infraModels";
import { allowed, details, statusFilters, toView, type MailLogView } from "../../util/mailLog";

const count = (n: number) => (n === 1 ? "1 E-Mail" : `${n} E-Mails`);

/** Verwaltung, Versandprotokoll: E-Mails suchen, erneut senden, abbrechen, löschen und aufräumen. @namespace estrichone.controller.admin */
export default class MailLog extends BaseController {
	onInit(): void {
		this.local({
			items: [], total: 0, busy: false, search: "", kind: "", from: null, to: null, statusKey: "", filters: statusFilters.map((f) => ({ ...f, label: f.text })),
			can: allowed([]),
		});
	}

	onRouteMatched(): void { void this.load(false); }
	onRefresh(): void { void this.load(false); }
	onFilter(): void { void this.load(false); }
	onMore(): void { void this.load(true); }
	onSettings(): void { this.nav("/system/e-mail"); }

	private async load(more: boolean): Promise<void> {
		const m = this.model();
		const from = m.getProperty("/from") as Date | null;
		const to = m.getProperty("/to") as Date | null;
		const end = to ? new Date(to.getFullYear(), to.getMonth(), to.getDate() + 1) : null;
		const known = more ? (m.getProperty("/items") as MailLogView[]) : [];
		m.setProperty("/busy", true);
		const page = await this.run(() => get<MailLogPage>("mail/log/search", {
			search: m.getProperty("/search") || undefined, status: m.getProperty("/statusKey") || undefined, kind: m.getProperty("/kind") || undefined,
			from: from?.toISOString(), to: end?.toISOString(), skip: known.length, take: 50,
		}));
		m.setProperty("/busy", false);
		if (!page) return;
		// Neue E-Mails verschieben die Seiten; schon gezeigte nicht doppelt aufnehmen.
		const seen = new Set(known.map((r) => r.id));
		m.setProperty("/items", [...known, ...page.items.filter((r) => !seen.has(r.id)).map(toView)]);
		m.setProperty("/total", page.total);
		const all = Object.values(page.counts).reduce((a, b) => a + b, 0);
		m.setProperty("/filters", statusFilters.map((f) => ({ ...f, label: `${f.text} (${f.key ? page.counts[f.key] : all})` })));
		if (!more) (this.byId("mailLogTable") as Table).removeSelections(true);
		this.onSelect();
		const failed = page.counts.failed;
		if (failed === 0) m.setProperty("/status", null);
		else this.statusLine([{ text: `${count(failed)} fehlgeschlagen. Öffnen Sie die Zeile, um den Grund zu sehen.`, level: "warning" }], "");
	}

	private selected(): MailLogView[] {
		return (this.byId("mailLogTable") as Table).getSelectedItems().map((i) => i.getBindingContext("view")?.getObject() as MailLogView);
	}

	onSelect(): void { this.model().setProperty("/can", allowed(this.selected())); }

	onAction(action: MailLogAction): void { void this.act(action, this.selected()); }

	private async act(action: MailLogAction, rows: MailLogView[]): Promise<boolean> {
		if (rows.length === 0) return false;
		const n = count(rows.length);
		const ask = action === "delete" ? { text: `${n} aus dem Protokoll löschen? Damit entfällt der Nachweis über den Versand.`, button: "Löschen" }
			: action === "cancel" ? { text: `${n} nicht mehr senden? Der Inhalt wird entfernt.`, button: "Versand abbrechen" } : null;
		if (ask && !(await this.confirm(ask.text, { title: ask.button, action: ask.button, danger: true }))) return false;
		const result = await this.run(() => post<{ done: number; ignored: number }>("mail/log/actions", { action, ids: rows.map((r) => r.id) }));
		if (!result) return false;
		const done = { retry: "wird erneut gesendet", cancel: "abgebrochen", delete: "gelöscht" }[action];
		this.toast(result.ignored > 0 ? `${count(result.done)}: ${done}. ${result.ignored} nicht möglich, der Stand hat sich geändert.` : `${count(result.done)}: ${done}`);
		await this.load(false);
		if (action === "retry") setTimeout(() => void this.load(false), 3000);
		return true;
	}

	onOpen(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as MailLogView;
		const can = allowed([row]);
		const act = (text: string, action: MailLogAction) => new Button({ text, press: () => { void this.act(action, [row]).then((ok) => { if (ok) dialog.close(); }); } });
		const dialog: Dialog = new Dialog({
			title: "E-Mail im Versandprotokoll", contentWidth: "36rem", resizable: true, draggable: true, state: row.status === "failed" ? "Error" : "None",
			content: [new VBox({
				renderType: "Bare",
				items: details(row).map(([label, value]) => new VBox({ renderType: "Bare", items: [new Label({ text: label }), new Text({ renderWhitespace: true }).setText(value)] }).addStyleClass("sapUiSmallMarginBottom")),
			})],
			buttons: [
				...(can.retry ? [act(row.status === "queued" ? "Jetzt senden" : "Erneut senden", "retry")] : []), ...(can.cancel ? [act("Versand abbrechen", "cancel")] : []),
				...(row.bauakteId ? [new Button({ text: "Bauakte öffnen", press: () => { dialog.close(); this.nav(`/bauakten/${row.bauakteId}`); } })] : []),
				...(can.delete ? [act("Löschen", "delete")] : []), new Button({ text: "Schließen", press: () => { dialog.close(); } }),
			],
			afterClose: () => { dialog.destroy(); },
		});
		dialog.addStyleClass("sapUiContentPadding");
		dialog.open();
	}

	async onCleanup(): Promise<void> {
		const deleted = await openForm<number>({
			title: "Versandprotokoll aufräumen", submitText: "Löschen", danger: true,
			intro: "Löscht abgeschlossene Einträge. Wartende E-Mails bleiben erhalten.",
			fields: [{ key: "days", label: "Einträge löschen, die älter sind als", type: "select", required: true, options: [
				{ key: "90", text: "3 Monate" }, { key: "180", text: "6 Monate" }, { key: "365", text: "1 Jahr" }, { key: "730", text: "2 Jahre" }] }],
			initial: { days: "365" },
			submit: async (v) => (await post<{ done: number }>("mail/log/cleanup", { olderThanDays: Number(v.days) })).done,
		});
		if (deleted === null) return;
		this.toast(`${count(deleted)} gelöscht`);
		await this.load(false);
	}
}
