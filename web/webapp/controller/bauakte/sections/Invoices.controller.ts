import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { del, get } from "../../../util/api";
import { date, dateTime } from "../../../util/format";
import Menu from "sap/m/Menu";
import MenuItem from "sap/m/MenuItem";
import {
	bauakteLexwareBlock, euro, pdfAvailable, PDF_DRAFT_HINT, purchasePdfPath, voucherNumber, voucherPdfPath, voucherStatus, voucherSummary, voucherTitle, voucherTypeText, type BauakteLexware,
	type LexwareVoucher,
} from "../../../util/lexware";
import { session } from "../../../util/session";
import { startPlanVoucher, startVoucher } from "../../../util/salesStart";
import { planProgress, planRows, statusText, type PlanRow, type SalesPlan, type SalesListItem } from "../../../util/sales";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import RadioButton from "sap/m/RadioButton";
import StepInput from "sap/m/StepInput";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import { documentState, purchaseStatus, type BauakteCosts } from "../../../util/purchases";
import { attachDrop, uploadPurchases, uploadText } from "../../../util/purchaseUpload";
import { date as day, money } from "../../../util/format";
import { downloadVoucherPdf, openAssignVoucherDialog, openExternal, openVoucherPdf, type VoucherPdf } from "../../../util/lexwareDialogs";

/**
 * Reiter „Lexware Office“ der Bauakte: Kontakt des Kunden in Lexware Office, Rechnungsplan, Belege der Bauakte aus Lexware Office
 * (Art, Nummer, Datum, Betrag und Status, der Beleg als PDF, „In Lexware öffnen“, Zuordnen und Lösen) sowie Eingangsbelege und Kosten.
 * Erstellt und bearbeitet werden Belege in Lexware Office (bzw. mit Modul Verkauf im Belegeditor).
 * @namespace estrichone.controller.bauakte.sections
 */
export default class Invoices extends SectionBase {
	protected init(): void {
		this.v().setModel(new JSONModel({
			loaded: false, configured: false, canAssign: false, canOpen: false, vouchers: [], summary: "", syncError: "", suggestions: 0, drafts: [], canQuote: false, canInvoice: false, plan: null,
			costs: null, costRows: [], canUpload: false,
			planBar: { billed: 0, label: "" }, planDetail: "", planOverview: false, planFields: {}, planRows: [],
			lx: bauakteLexwareBlock(null, dateTime),
		}), "inv");
	}

	private inv(): JSONModel {
		return this.v().getModel("inv") as JSONModel;
	}

	protected async load(): Promise<void> {
		this.apply(await get<BauakteLexware>(`bauakten/${this.bauakteId}/lexware`));
		await Promise.all([this.loadPlan(), this.loadCosts(), this.loadSuggestions()]);
	}

	/** Hinweis auf unsichere Belege des Kunden (Recht „Belegvorschläge prüfen“). */
	private async loadSuggestions(): Promise<void> {
		const list = this.has("lexware.suggestions") ? await get<unknown[]>("lexware/suggestions", { bauakteId: this.bauakteId }).catch(() => []) : [];
		this.inv().setProperty("/suggestions", list.length);
	}

	onSuggestions(): void {
		const b = this.bauakte();
		this.nav(`/belegvorschlaege?suche=${encodeURIComponent(b.number ?? b.title)}`);
	}

	/** Ablagefläche der Eingangsbelege; der Reiter kann neu zeichnen, dann neu anmelden. */
	private dropTarget: HTMLElement | null = null;

	onToLexwareCustomer(): void {
		const customerId = this.inv().getProperty("/lx/customerId") as string;
		if (customerId) this.nav(`/kunden/${customerId}?abschnitt=lexware`);
	}

	onAfterRendering(): void {
		const dom = this.v().byId("purchaseCostsTable")?.getDomRef() as HTMLElement | null;
		if (!dom || this.dropTarget === dom) return;
		this.dropTarget = dom;
		attachDrop(dom, () => this.inv().getProperty("/canUpload") === true, (files) => void this.uploadPurchases(files));
	}

	/** Eingangsbelege und Kosten der Bauakte (Modul Eingangsbelege). */
	private async loadCosts(): Promise<void> {
		const m = this.inv();
		const on = session.moduleOn("lexware") && session.moduleOn("purchases") && (this.has("purchases.read") || this.has("purchases.edit"));
		const costs = on ? await get<BauakteCosts>(`purchases/bauakten/${this.bauakteId}/costs`).catch(() => null) : null;
		m.setProperty("/costs", costs);
		// Hochladen nur mit dem Untermodul „Eingangsbelege: Hochladen“ (aus, solange Belege in Lexware Office entstehen).
		m.setProperty("/canUpload", !!costs?.canEdit && session.moduleOn("purchasesUpload"));
		if (!costs) { m.setProperty("/costRows", []); return; }
		m.setProperty("/costRows", [
			...costs.vouchers.map((v) => {
				const state = purchaseStatus(v.status);
				return { key: v.lexwareId, type: v.type, url: v.lexwareUrl, kind: v.typeName, supplier: v.contactName ?? "", number: v.number ?? "ohne Nummer",
					dateText: v.voucherDate ? day(v.voucherDate) : "", grossText: money(v.type === "purchasecreditnote" ? -(v.gross ?? 0) : v.gross), stateText: state.text,
					stateState: state.state };
			}),
			...costs.documents.filter((d) => d.state !== "sent").map((d) => {
				const state = documentState(d);
				return { key: d.id, document: d.id, kind: "Hochgeladen", supplier: d.supplierName ?? d.fileName, number: d.invoiceNumber ?? "",
					dateText: d.invoiceDate ? day(d.invoiceDate) : "", grossText: d.grossAmount === null ? "" : money(d.grossAmount), stateText: state.text, stateState: state.state };
			}),
		]);
	}

	onPurchases(): void {
		this.nav(`/eingangsbelege?bauakte=${this.bauakteId}`);
	}

	/** Hochgeladener Beleg: Detailseite; Beleg aus Lexware Office: PDF in EstrichONE (auch ohne Verkauf und ohne Hochladen). */
	onPurchaseRow(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("inv")?.getObject() as
			{ document?: string; url?: string | null; key: string; type?: string; kind: string; number: string };
		if (row.document) this.nav(`/eingangsbelege/${row.document}`);
		else void openVoucherPdf({ path: purchasePdfPath(row.key, row.type ?? "purchaseinvoice"), title: `${row.kind} ${row.number}`, lexwareUrl: row.url ?? "" });
	}

	onPurchaseUpload(): void {
		const input = document.createElement("input");
		input.type = "file";
		input.multiple = true;
		input.accept = ".pdf,.jpg,.jpeg,.png,.xml,application/pdf,image/jpeg,image/png,application/xml,text/xml";
		input.addEventListener("change", () => void this.uploadPurchases([...(input.files ?? [])]));
		input.click();
	}

	private async uploadPurchases(files: File[]): Promise<void> {
		if (!files.length) return;
		const result = await uploadPurchases(files, this.bauakteId);
		const text = uploadText(result);
		if (result.problems.length) this.showError(new Error([text, ...result.problems].filter(Boolean).join("\n")), "Beleg hochladen");
		else if (text) this.toast(text);
		await this.loadCosts();
	}

	private salesOn(): boolean {
		return session.moduleOn("lexware") && session.moduleOn("sales");
	}

	/**
	 * Rechnungsplan: mit Modul Verkauf und seinen Rechten wie bisher (mit Erstellen und Belegen in Vorbereitung), sonst mit
	 * dem Recht „Belege sehen“ als Übersicht der zugeordneten Belege aus Lexware Office.
	 */
	private async loadPlan(): Promise<void> {
		const m = this.inv();
		const canQuote = this.salesOn() && session.moduleOn("quotations") && this.has("quotations.prepare");
		const canInvoice = this.salesOn() && session.moduleOn("salesInvoices") && this.has("salesinvoices.edit");
		m.setProperty("/canQuote", canQuote);
		m.setProperty("/canInvoice", canInvoice);
		const salesRead = this.salesOn() && ["quotations.read", "quotations.prepare", "orderconfirmations.read", "salesinvoices.read", "creditnotes.read"].some((p) => this.has(p));
		const overview = !salesRead && session.moduleOn("lexware") && this.has("invoices.read");
		if (!salesRead && !overview) { m.setProperty("/plan", null); m.setProperty("/drafts", []); return; }
		const plan = await get<SalesPlan>(salesRead ? `sales/bauakten/${this.bauakteId}/plan` : `bauakten/${this.bauakteId}/lexware/plan`).catch(() => null);
		m.setProperty("/plan", plan);
		m.setProperty("/planOverview", !!plan && (overview || plan.voucherCreation === false));
		if (!plan) { m.setProperty("/drafts", []); return; }
		const bar = planProgress(plan);
		m.setProperty("/planBar", { billed: bar.billed, label: `${bar.billed} % der Auftragssumme berechnet` });
		m.setProperty("/planDetail", plan.voucherCreation !== false && plan.progressPercent !== null
			? `Leistungsstand laut Räume und Flächen: ${plan.progressPercent.toLocaleString("de-DE")} % der Fläche eingebracht.` : "");
		const finalNet = plan.finalInvoiceNet ?? null;
		m.setProperty("/planFields", {
			order: plan.orderNet !== null ? euro(plan.orderNet) : "noch offen",
			orderSource: plan.orderSource ?? "",
			down: plan.downPaymentCount > 0 ? `${euro(plan.downPaymentsNet)} (${plan.downPaymentCount} ${plan.downPaymentCount === 1 ? "Rechnung" : "Rechnungen"})` : "keine",
			final: finalNet !== null ? euro(finalNet) : "noch nicht gestellt",
			paid: euro(plan.paidGross),
			open: euro(plan.openGross),
			openState: plan.openGross > 0 ? "Information" : "None",
			notBilled: plan.notBilledNet !== null && plan.notBilledNet > 0 ? euro(plan.notBilledNet) : "",
		});
		m.setProperty("/planRows", planRows(plan, date).map((r: PlanRow) => {
			const state = statusText(r.status, r.type);
			return { ...r, netText: euro(r.net), grossText: euro(r.gross), statusText: state.text, statusState: state.state };
		}));
		m.setProperty("/drafts", plan.vouchers.filter((v) => !v.lexwareId).map((v: SalesListItem) => {
			const state = statusText(v.status, v.type);
			return { ...v, stateText: state.text, stateState: state.state, netText: euro(v.net), grossText: euro(v.gross) };
		}));
	}

	onOpenPlanRow(e: Event): void {
		const row = (e.getSource() as Control).getBindingContext("inv")?.getObject() as PlanRow;
		if (row.lexwareUrl) openExternal(row.lexwareUrl);
	}

	async onCreateQuotation(): Promise<void> {
		const id = await startVoucher("quotation", { bauakteId: this.bauakteId }, (contactId) => this.nav(`/kunden/${contactId}`));
		if (id) this.nav(`/verkauf/${id}`);
	}

	onOpenDraft(e: Event): void {
		const v = (e.getSource() as Control).getBindingContext("inv")?.getObject() as SalesListItem;
		if (v.id) this.nav(`/verkauf/${v.id}`);
	}

	/** Abschlag: Vorschlag aus dem Leistungsstand oder Prozent der Auftragssumme bzw. fester Betrag. */
	onDownPayment(): void {
		const plan = this.inv().getProperty("/plan") as SalesPlan;
		const byPercent = new RadioButton({ text: "Prozent der Auftragssumme", selected: !!plan.orderNet, enabled: !!plan.orderNet, groupName: "dp" });
		const byAmount = new RadioButton({ text: "Fester Betrag netto", selected: !plan.orderNet, groupName: "dp" });
		const percent = new StepInput({ value: plan.suggestedPercent && plan.suggestedPercent > 0 ? plan.suggestedPercent : 30, min: 1, max: 100, step: 5, displayValuePrecision: 0,
			description: "%", width: "10rem" });
		const amount = new StepInput({ value: 1000, min: 1, max: 100000000, step: 100, displayValuePrecision: 2, description: "€", width: "12rem" });
		const dialog: Dialog = new Dialog({
			title: "Abschlag erstellen", contentWidth: "32rem",
			content: [new VBox({ items: [
				new Text({ text: plan.orderNet
					? `Auftragssumme ${euro(plan.orderNet)} netto (${plan.orderSource}). Bisher ${plan.downPaymentCount} ${plan.downPaymentCount === 1 ? "Abschlag" : "Abschläge"} über ${euro(plan.downPaymentsNet)}.${plan.suggestedPercent !== null ? ` Vorschlag nach Leistungsstand: ${plan.suggestedPercent} %.` : ""}`
					: "Für diese Bauakte gibt es noch keine Auftragssumme. Geben Sie den Betrag des Abschlags an." }),
				byPercent, percent, byAmount, amount,
				new Text({ text: "EstrichONE legt die Abschlagsrechnung als Beleg an. Sie prüfen sie im Belegeditor und senden sie dann an Lexware Office." }).addStyleClass("eoHelpText"),
			] }).addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: "Abschlag anlegen", type: "Emphasized", press: async () => {
				dialog.close();
				const id = await startPlanVoucher("down-payment", this.bauakteId, byPercent.getSelected() ? { percent: percent.getValue() } : { amount: amount.getValue() },
					(contactId) => this.nav(`/kunden/${contactId}`));
				if (id) this.nav(`/verkauf/${id}`);
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => dialog.destroy(),
		});
		this.v().addDependent(dialog);
		dialog.open();
	}

	async onFinalInvoice(): Promise<void> {
		const plan = this.inv().getProperty("/plan") as SalesPlan;
		if (plan.finalInvoiceExists && !await this.confirm("Für diese Bauakte gibt es bereits eine Schlussrechnung. Trotzdem eine weitere anlegen?", { action: "Anlegen" })) return;
		const id = await startPlanVoucher("final-invoice", this.bauakteId, {}, (contactId) => this.nav(`/kunden/${contactId}`));
		if (id) this.nav(`/verkauf/${id}`);
	}

	private apply(data: BauakteLexware): void {
		const m = this.inv();
		m.setProperty("/loaded", true);
		m.setProperty("/configured", data.configured);
		m.setProperty("/canAssign", data.canAssign);
		m.setProperty("/canOpen", data.canOpen !== false);
		m.setProperty("/syncError", data.syncError ?? "");
		m.setProperty("/summary", voucherSummary(data.vouchers));
		m.setProperty("/lx", bauakteLexwareBlock(data, dateTime));
		m.setProperty("/vouchers", data.vouchers.map((v: LexwareVoucher) => {
			const status = voucherStatus(v.status, v.type);
			return {
				...v, typeText: voucherTypeText(v.type), numberText: voucherNumber(v), dateText: date(v.voucherDate), dueText: date(v.dueDate),
				netText: euro(v.netAmount, v.currency), grossText: euro(v.grossAmount, v.currency), statusText: status.text, statusState: status.state, statusIcon: status.icon,
				pdf: pdfAvailable(v), pdfHint: pdfAvailable(v) ? "Beleg als PDF anzeigen" : PDF_DRAFT_HINT,
				titleText: v.title ?? "", autoAssigned: v.autoAssigned ?? "",
			};
		}));
	}

	async onRefresh(): Promise<void> {
		const data = await this.run(() => get<BauakteLexware>(`bauakten/${this.bauakteId}/lexware`, { refresh: true }));
		if (!data) return;
		this.apply(data);
		await this.loadPlan();
		if (!data.syncError) this.toast("Status mit Lexware Office abgeglichen");
	}

	async onAssign(): Promise<void> {
		if (await openAssignVoucherDialog(this.bauakteId)) await this.reload();
	}

	private row(e: Event): LexwareVoucher {
		return (e.getSource() as Control).getBindingContext("inv")?.getObject() as LexwareVoucher;
	}

	private pdf(v: LexwareVoucher): VoucherPdf {
		return { path: voucherPdfPath({ bauakteId: this.bauakteId, linkId: v.id }), title: voucherTitle(v), lexwareUrl: v.url };
	}

	/** PDF-Schaltfläche oder Klick auf die Zeile (nur wenn Lexware Office ein PDF bereitstellt). */
	onPdf(e: Event): void {
		void openVoucherPdf(this.pdf(this.row(e)));
	}

	/** „Weitere Aktionen“ einer Zeile: Herunterladen, In Lexware Office öffnen, Zuordnung lösen (je nach Recht). */
	onRowMenu(e: Event): void {
		const source = e.getSource() as Control;
		const v = this.row(e);
		const m = this.inv();
		const pdf = pdfAvailable(v);
		const menu = new Menu({
			title: `${voucherTypeText(v.type)} ${voucherNumber(v)}`,
			items: [
				...(m.getProperty("/canOpen") === true ? [new MenuItem({ key: "download", text: "PDF herunterladen", icon: "sap-icon://download", enabled: pdf,
					tooltip: pdf ? "" : PDF_DRAFT_HINT })] : []),
				new MenuItem({ key: "open", text: "In Lexware Office öffnen", icon: "sap-icon://action", tooltip: "Öffnet den Beleg in Lexware Office (neues Fenster)" }),
				...(m.getProperty("/canAssign") === true ? [new MenuItem({ key: "unassign", text: "Zuordnung zur Bauakte lösen", icon: "sap-icon://broken-link",
					startsSection: true, tooltip: "Der Beleg bleibt in Lexware Office unverändert" })] : []),
			],
			itemSelected: (selected) => {
				const key = (selected.getParameter("item") as MenuItem | undefined)?.getKey();
				if (key === "download") void downloadVoucherPdf(this.pdf(v));
				else if (key === "open") openExternal(v.url);
				else if (key === "unassign") void this.unassign(v);
			},
			closed: () => setTimeout(() => menu.destroy(), 0),
		});
		this.v().addDependent(menu);
		menu.openBy(source, false);
	}

	private async unassign(v: LexwareVoucher): Promise<void> {
		if (!await this.confirm(`Zuordnung von ${voucherTypeText(v.type)} ${voucherNumber(v)} zu dieser Bauakte lösen? Der Beleg bleibt in Lexware Office unverändert bestehen.`,
			{ action: "Lösen", danger: true })) return;
		if (await this.run(async () => { await del(`bauakten/${this.bauakteId}/lexware/vouchers/${v.id}`); return true; }, "Zuordnung gelöst")) await this.reload();
	}
}
