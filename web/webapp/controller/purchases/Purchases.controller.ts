import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import ComboBox from "sap/m/ComboBox";
import Select from "sap/m/Select";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import Title from "sap/m/Title";
import ObjectStatus from "sap/m/ObjectStatus";
import OverflowToolbarLayoutData from "sap/m/OverflowToolbarLayoutData";
import SimpleForm from "sap/ui/layout/form/SimpleForm";
import CoreTitle from "sap/ui/core/Title";
import Item from "sap/ui/core/Item";
import type FileUploader from "sap/ui/unified/FileUploader";
import { get, put } from "../../util/api";
import { date, money } from "../../util/format";
import type { RouteMatch } from "../../util/router";
import {
	documentState, filterDocuments, filterPurchases, purchaseStatus, purchaseSummary, supplierText, type PurchaseDocumentItem, type PurchaseFilter, type PurchaseItem,
	type PurchaseList,
} from "../../util/purchases";
import { attachDrop, uploadPurchases, uploadText } from "../../util/purchaseUpload";
import { session } from "../../util/session";
import { purchasePdfPath } from "../../util/lexware";
import { downloadVoucherPdf, openVoucherPdf, type VoucherPdf } from "../../util/lexwareDialogs";

/**
 * Eingangsbelege (SAP List Report): Reiter „Aus Lexware Office“ (Belegliste der Lieferanten, Zuordnung zur Bauakte und zum
 * Lieferanten im Materialstamm) und „Belegeingang“ (hochgeladene Dateien mit E-Rechnung, Übergabe an Lexware Office).
 * @namespace estrichone.controller.purchases
 */
export default class Purchases extends BaseController {
	private list: PurchaseList | null = null;
	private dropReady = false;

	onInit(): void {
		this.local({
			busy: false, items: [], documents: [], summary: "", lexwareError: null, suppliers: [], bauakten: [], canEdit: false, canUpload: false, lexwareCount: "", inboxCount: "",
			filter: { tab: "lexware", query: "", supplier: "", bauakte: "", status: "all" } as PurchaseFilter,
		});
	}

	onAfterRendering(): void {
		const dom = this.v().byId("purchaseContent")?.getDomRef() as HTMLElement | null;
		if (!dom || this.dropReady) return;
		this.dropReady = true;
		attachDrop(dom, () => this.model().getProperty("/canUpload") === true, (files) => void this.upload(files));
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const m = this.model();
		if (match.query.get("reiter") === "eingang") m.setProperty("/filter/tab", "inbox");
		const bauakte = match.query.get("bauakte");
		if (bauakte) m.setProperty("/filter/bauakte", bauakte);
		await this.load(false);
	}

	private async load(refresh: boolean): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const list = await get<PurchaseList>("purchases/vouchers", refresh ? { refresh: "true" } : undefined);
			this.list = list;
			m.setProperty("/lexwareError", list.lexwareError);
			m.setProperty("/canEdit", list.canEdit);
			// Hochladen nur mit „Eingangsbelege: Hochladen“ (aus, solange Belege in Lexware Office entstehen).
			m.setProperty("/canUpload", list.canEdit && session.moduleOn("purchasesUpload"));
			const unique = <T extends { key: string }>(rows: T[]) => [...new Map(rows.map((r) => [r.key, r])).values()].sort((a, b) =>
				(a as unknown as { text: string }).text.localeCompare((b as unknown as { text: string }).text, "de"));
			m.setProperty("/suppliers", unique(list.items.filter((i) => i.contactName).map((i) => ({ key: i.lexwareContactId ?? i.contactName!, text: i.contactName! }))));
			const bauakten = [...list.items, ...list.documents].filter((i) => i.bauakteId)
				.map((i) => ({ key: i.bauakteId!, text: [i.bauakteNumber, i.bauakteTitle].filter(Boolean).join(" ") }));
			m.setProperty("/bauakten", [{ key: "none", text: "Ohne Bauakte" }, ...unique(bauakten)]);
			this.onFilter();
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	onRefresh(): void {
		void this.load(true);
	}

	onFilter(): void {
		if (!this.list) return;
		const m = this.model();
		const filter = m.getProperty("/filter") as PurchaseFilter;
		const items = filterPurchases(this.list.items, filter);
		m.setProperty("/items", items.map((i) => ({
			...i, supplierText: supplierText(i), bauakteText: [i.bauakteNumber, i.bauakteTitle].filter(Boolean).join(" "), dateText: i.voucherDate ? date(i.voucherDate) : "",
			dueText: i.dueDate ? date(i.dueDate) : "", grossText: i.gross === null ? "" : money(i.type === "purchasecreditnote" ? -i.gross : i.gross),
			openText: i.openAmount === null ? "" : money(i.openAmount), statusText: purchaseStatus(i.status).text, statusState: purchaseStatus(i.status).state,
		})));
		const documents = filterDocuments(this.list.documents, filter);
		m.setProperty("/documents", documents.map((d) => ({
			...d, bauakteText: [d.bauakteNumber, d.bauakteTitle].filter(Boolean).join(" "), dateText: d.invoiceDate ? date(d.invoiceDate) : "",
			grossText: d.grossAmount === null ? "" : money(d.grossAmount), stateText: documentState(d).text, stateState: documentState(d).state,
		})));
		m.setProperty("/lexwareCount", String(this.list.items.length));
		m.setProperty("/inboxCount", String(this.list.documents.filter((d) => d.state !== "sent").length));
		m.setProperty("/summary", purchaseSummary(items));
	}

	async onPick(e: Event): Promise<void> {
		const uploader = e.getSource() as FileUploader;
		const files = [...((e.getParameter("files" as never) as FileList | undefined) ?? [])];
		uploader.clear();
		await this.upload(files);
	}

	private async upload(files: File[]): Promise<void> {
		if (!files.length) return;
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const bauakte = m.getProperty("/filter/bauakte") as string;
			const result = await uploadPurchases(files, bauakte && bauakte !== "none" ? bauakte : null);
			m.setProperty("/filter/tab", "inbox");
			await this.load(false);
			const text = uploadText(result);
			if (result.problems.length) this.showError(new Error([text, ...result.problems].filter(Boolean).join("\n")), "Beleg hochladen");
			else if (text) this.toast(text);
			if (result.uploaded.length === 1 && !result.problems.length) this.nav(`/eingangsbelege/${result.uploaded[0].document.id}`);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	onDocument(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as PurchaseDocumentItem;
		this.nav(`/eingangsbelege/${row.id}`);
	}

	/** Eingangsbeleg aus Lexware Office: Bauakte zuordnen, Lieferant verknüpfen, in Lexware Office öffnen. */
	private pdf(row: PurchaseItem): VoucherPdf {
		return { path: purchasePdfPath(row.lexwareId, row.type), title: `${row.typeName} ${row.number ?? "ohne Nummer"}`, lexwareUrl: row.lexwareUrl ?? "" };
	}

	/**
	 * Eingangsbeleg als Fiori-Dialog: Kopf mit Nummer, Lieferant und Status, Angaben als Formular (Datum, Fällig, Beträge),
	 * Zuordnung zur Bauakte und zum Lieferanten im Materialstamm. „Schließen“ bleibt immer sichtbar (zentral: dialogFooter).
	 */
	async onVoucher(e: Event): Promise<void> {
		const row = (e.getSource() as Control).getBindingContext("view")?.getObject() as PurchaseItem;
		const list = this.list!;
		const canEdit = list.canEdit;
		const bauakte = new ComboBox({ id: this.createId("voucherBauakte"), width: "100%", placeholder: "Bauakte suchen", showClearIcon: true, enabled: canEdit });
		if (row.bauakteId) bauakte.addItem(new Item({ key: row.bauakteId, text: [row.bauakteNumber, row.bauakteTitle].filter(Boolean).join(" ") }));
		bauakte.setSelectedKey(row.bauakteId ?? "");
		const page = await get<{ items: { id: string; number: string | null; title: string }[] }>("bauakten", { limit: 200 }).catch(() => ({ items: [] }));
		page.items.filter((b) => b.id !== row.bauakteId).forEach((b) => bauakte.addItem(new Item({ key: b.id, text: [b.number, b.title].filter(Boolean).join(" ") })));
		const supplier = new Select({ id: this.createId("voucherSupplier"), width: "100%", enabled: canEdit && !!row.lexwareContactId, forceSelection: false,
			items: [new Item({ key: "", text: "Automatisch (gleicher Name)" }), ...list.suppliers.map((s) => new Item({ key: s.id, text: [s.number, s.name].filter(Boolean).join(" ") }))] });
		supplier.setSelectedKey(row.supplierLinkedByHand ? row.supplierId ?? "" : "");
		const status = purchaseStatus(row.status);
		const credit = row.type === "purchasecreditnote";
		const amount = (value: number | null) => (value === null ? "nicht angegeben" : money(credit ? -value : value));
		const pair = (label: string, text: string, id?: string): Control[] =>
			[new Label({ text: label }), new Text({ id: id ? this.createId(id) : undefined, text })];
		const title = `${row.typeName} ${row.number ?? "ohne Nummer"}`;
		// Kopf wie eine Objektseite: Lieferant als Überschrift, Belegart und Nummer darunter, Status rechts.
		const header = new HBox({ renderType: "Bare", alignItems: "Start", justifyContent: "SpaceBetween", wrap: "Wrap", items: [
			new VBox({ renderType: "Bare", items: [
				new Title({ id: this.createId("voucherSupplierName"), text: row.contactName ?? "Lieferant unbekannt", level: "H3", wrapping: true }),
				new Text({ text: `${row.typeName} ${row.number ?? "ohne Nummer"}${row.voucherDate ? ` vom ${date(row.voucherDate)}` : ""}` }).addStyleClass("eoMuted"),
			] }).addStyleClass("sapUiTinyMarginEnd"),
			new ObjectStatus({ id: this.createId("voucherStatus"), text: status.text, state: status.state, inverted: true }),
		] }).addStyleClass("sapUiSmallMarginBeginEnd sapUiSmallMarginTop eoVoucherHead");
		const form = new SimpleForm({
			editable: canEdit, layout: "ColumnLayout", columnsM: 2, columnsL: 2, columnsXL: 2, labelSpanM: 12, labelSpanL: 12, labelSpanXL: 12,
			content: [
				new CoreTitle({ text: "Beleg" }),
				...pair("Belegdatum", row.voucherDate ? date(row.voucherDate) : "nicht angegeben", "voucherDate"),
				...pair("Fällig", row.dueDate ? date(row.dueDate) : "nicht angegeben", "voucherDue"),
				new CoreTitle({ text: "Beträge" }),
				...pair(credit ? "Gutschrift brutto" : "Betrag brutto", amount(row.gross), "voucherGross"),
				...pair("Offen", row.openAmount === null ? "nicht angegeben" : money(row.openAmount), "voucherOpen"),
				new CoreTitle({ text: "Zuordnung" }),
				new Label({ text: "Bauakte (Kosten der Bauakte)", labelFor: bauakte }), bauakte,
				new Label({ text: "Lieferant im Materialstamm", labelFor: supplier }), supplier,
				new Label({ text: "" }),
				new Text({ text: row.supplierName ? `Verknüpft mit ${row.supplierName}.` : "Kein Lieferant mit gleichem Namen im Materialstamm." }).addStyleClass("eoMuted"),
			],
		});
		const dialog: Dialog = new Dialog({
			id: this.createId("voucherDialog"), title, contentWidth: "44rem", resizable: true, draggable: true, content: [header, form],
			buttons: [
				...(canEdit ? [new Button({ id: this.createId("voucherSave"), text: "Speichern", type: "Emphasized", press: async () => {
					const ok = await this.run(async () => {
						if ((bauakte.getSelectedKey() || null) !== row.bauakteId) {
							await put(`purchases/vouchers/${encodeURIComponent(row.lexwareId)}/bauakte`, { bauakteId: bauakte.getSelectedKey() || null });
						}
						const chosen = supplier.getSelectedKey() || null;
						if (row.lexwareContactId && chosen !== (row.supplierLinkedByHand ? row.supplierId : null)) {
							await put(`purchases/suppliers/${encodeURIComponent(row.lexwareContactId)}`, { supplierId: chosen });
						}
						return true;
					}, "Gespeichert.");
					if (!ok) return;
					dialog.close();
					await this.load(false);
				} })] : []),
				new Button({ id: this.createId("voucherPdf"), text: "PDF anzeigen", icon: "sap-icon://pdf-attachment", press: () => void openVoucherPdf(this.pdf(row)) }),
				new Button({ icon: "sap-icon://download", tooltip: "PDF herunterladen", text: "PDF herunterladen", press: () => void downloadVoucherPdf(this.pdf(row)),
					layoutData: new OverflowToolbarLayoutData({ priority: "Low" }) }),
				...(row.lexwareUrl ? [new Button({ id: this.createId("voucherLexware"), text: "In Lexware Office öffnen", icon: "sap-icon://action",
					press: () => window.open(row.lexwareUrl!, "_blank", "noopener") })] : []),
				new Button({ id: this.createId("voucherClose"), text: "Schließen", press: () => dialog.close() }),
			],
			afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}
}
