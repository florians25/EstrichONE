import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import MessageBox from "sap/m/MessageBox";
import { del, get, post } from "../../../util/api";
import { akte } from "../../../util/akteStore";
import { chatRows } from "../../../util/customerChat";
import { showCustomerChat } from "../../../util/customerChatView";
import { appointmentText } from "../../../util/subcontractors";
import { newsLine, shareHint, type CustomerShare, type CustomerShareResult } from "../../../util/customerPortal";
import { editCustomerShare } from "../../../util/customerPortalDialogs";
import type { BauakteDetail } from "../../../util/models";

/** Bauakte, Reiter Kundenportal: Freigabe für den Kunden und Nachrichten (Modul Kundenportal mit Anmeldung). @namespace estrichone.controller.bauakte.sections */
export default class CustomerPortal extends SectionBase {
	protected watches = ["customerPortal", "files"];
	private customerId: string | null = null;

	protected init(): void {
		this.v().setModel(new JSONModel({ rows: [] }), "chat");
		this.v().setModel(new JSONModel({ share: null, news: [], hint: "", reply: "", notify: true }), "kp");
	}

	private kp(): JSONModel {
		return this.v().getModel("kp") as JSONModel;
	}

	async show(bauakteId: string): Promise<void> {
		if (bauakteId !== this.bauakteId) {
			this.kp().setData({ share: null, news: [], hint: "", reply: "", notify: true });
			showCustomerChat(this.v(), []);
		}
		await super.show(bauakteId);
	}

	/** Anderer Kunde: andere Freigabe. */
	protected onBauakteUpdated(b: BauakteDetail): void {
		if ((b.customerId ?? null) !== this.customerId) void this.reload();
	}

	protected async load(): Promise<void> {
		this.display(await get<CustomerShare>(`customer-portal/bauakten/${this.bauakteId}`));
		if (this.kp().getProperty("/share/messages").some((m: { fromOffice: boolean; readAt: string | null }) => !m.fromOffice && !m.readAt)) {
			await post(`customer-portal/bauakten/${this.bauakteId}/messages/read`);
		}
	}

	private display(share: CustomerShare): void {
		const m = this.kp();
		const names = new Map(share.files.map((f) => [f.id, f.name]));
		const shared = share.files.filter((f) => f.shared);
		this.customerId = share.customerId;
		m.setProperty("/share", share);
		m.setProperty("/hint", shareHint(share));
		m.setProperty("/customerUrl", share.customerId ? `/kunden/${share.customerId}?abschnitt=kundenportal` : "");
		m.setProperty("/appointmentsText", share.appointments.map((a) => `${appointmentText(a)}: ${a.title}`).join("\n") || "Keine");
		m.setProperty("/filesText", [...shared.slice(0, 6).map((f) => f.name), shared.length > 6 ? `und ${shared.length - 6} weitere` : ""].filter(Boolean).join("\n") || "Keine");
		m.setProperty("/notify", share.mailUpdates);
		m.setProperty("/news", share.news.map((n) => ({ ...n, line: newsLine(n) })));
		showCustomerChat(this.v(), chatRows(share.messages.map((x) => ({ fromOffice: x.fromOffice, author: x.authorName, text: x.text, at: x.createdAt, readAt: x.readAt,
			files: x.fileIds.map((id) => ({ id, name: names.get(id) ?? "Gelöschte Datei" })) }))));
	}

	private saved(result: CustomerShareResult, text: string): void {
		this.display(result.share);
		akte.invalidate(this.bauakteId);
		this.toast(result.mailInfo ?? text);
	}

	async onEdit(): Promise<void> {
		const result = await editCustomerShare(this.kp().getProperty("/share") as CustomerShare);
		if (result) this.saved(result, "Freigabe gespeichert");
	}

	async onReply(): Promise<void> {
		const m = this.kp();
		const text = String(m.getProperty("/reply") ?? "").trim();
		if (!text) {
			this.toast("Bitte eine Antwort eingeben");
			return;
		}
		const result = await this.run(() => post<CustomerShareResult>(`customer-portal/bauakten/${this.bauakteId}/messages`, { text, notifyByMail: m.getProperty("/notify") === true }));
		if (!result) return;
		m.setProperty("/reply", "");
		this.saved(result, "Antwort gesendet");
	}

	onCopy(): void {
		const url = this.kp().getProperty("/share/url") as string;
		void navigator.clipboard.writeText(url).then(() => this.toast("Adresse kopiert"), () => MessageBox.information(url, { title: "Adresse im Kundenportal" }));
	}

	onEnd(): void {
		MessageBox.confirm("Freigabe beenden? Der Kunde sieht die Baustelle danach nicht mehr. Die Nachrichten bleiben für das Büro erhalten.", {
			title: "Freigabe beenden", actions: ["Beenden", MessageBox.Action.CANCEL], emphasizedAction: "Beenden",
			onClose: (action: unknown) => {
				if (action !== "Beenden") return;
				void this.run(() => del(`customer-portal/bauakten/${this.bauakteId}`)).then(() => {
					akte.invalidate(this.bauakteId);
					void this.reload();
				});
			},
		});
	}
}
