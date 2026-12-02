import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../../util/api";
import type { ContactResponse } from "../../util/models";
import type { RouteMatch } from "../../util/router";
import {
	createAccount, editShare, editSubcontractor, endShare, openAppointments, openMessages, resetAccount, setAccountActive,
	openSharePreview,
} from "../../util/subcontractorDialogs";
import { areasText, messageTime, periodText, shareState, type SubcontractorAccount, type SubcontractorDetail, type SubcontractorShare } from "../../util/subcontractors";

/** Subunternehmer (Objektseite): Freigaben, Zugänge, Angaben. @namespace estrichone.controller.admin */
export default class Subcontractor extends BaseController {
	private id = "";

	onInit(): void {
		this.local({ s: null, busy: false, activeShares: 0, contactName: "" });
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		this.id = match.params.id;
		await this.load();
	}

	private async load(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const s = await this.run(() => get<SubcontractorDetail>(`subcontractors/${this.id}`));
			if (!s) return;
			this.apply(s);
			m.setProperty("/contactName", s.contactId ? (await get<ContactResponse>(`contacts/${s.contactId}`).catch(() => null))?.name ?? "" : "");
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private apply(s: SubcontractorDetail): void {
		const shares = s.shares.map((share) => {
			const state = shareState(share);
			return { ...share, periodText: periodText(share.validFrom, share.validUntil), areasText: areasText(share), stateText: state.text, stateState: state.state,
				visitText: share.lastVisitAt ? `Besucht ${messageTime(share.lastVisitAt)}` : share.active ? "Noch nicht besucht" : "" };
		});
		const accounts = s.accounts.map((a) => ({ ...a, lastLoginText: a.lastLoginAt
			? new Date(a.lastLoginAt).toLocaleString("de-DE", { dateStyle: "short", timeStyle: "short" }) : "noch nie" }));
		this.model().setProperty("/s", { ...s, shares, accounts });
		this.model().setProperty("/activeShares", s.shares.filter((x) => x.active).length);
	}

	private share(event: Event): SubcontractorShare {
		return (event.getSource() as Control).getBindingContext("view")?.getObject() as SubcontractorShare;
	}

	private detail(): SubcontractorDetail {
		return this.model().getProperty("/s") as SubcontractorDetail;
	}

	async onEdit(): Promise<void> {
		const saved = await editSubcontractor(this.detail());
		if (saved) {
			this.toast("Subunternehmer gespeichert");
			await this.load();
		}
	}

	async onAddShare(): Promise<void> {
		if (await editShare({ firmId: this.id })) {
			this.toast("Bauakte freigegeben");
			await this.load();
		}
	}

	async onEditShare(event: Event): Promise<void> {
		if (await editShare({ share: this.share(event) })) {
			this.toast("Freigabe gespeichert");
			await this.load();
		}
	}

	onAppointments(event: Event): void {
		openAppointments(this.share(event), () => void this.load());
	}

	async onMessages(event: Event): Promise<void> {
		await this.run(() => openMessages(this.share(event), () => void this.load()));
	}

	async onEndShare(event: Event): Promise<void> {
		if (await this.run(() => endShare(this.share(event)))) {
			this.toast("Freigabe beendet");
			await this.load();
		}
	}

	async onAddAccount(): Promise<void> {
		if (await createAccount(this.detail())) await this.load();
	}

	async onResetAccount(event: Event): Promise<void> {
		const account = (event.getSource() as Control).getBindingContext("view")?.getObject() as SubcontractorAccount;
		if (await this.confirm(`Für „${account.displayName}“ ein neues Einmalpasswort vergeben? Alle Anmeldungen des Zugangs enden sofort.`,
			{ action: "Neues Passwort" })) {
			await this.run(() => resetAccount(this.detail(), account.userId));
		}
	}

	async onToggleAccount(event: Event): Promise<void> {
		const account = (event.getSource() as Control).getBindingContext("view")?.getObject() as SubcontractorAccount;
		await this.run(() => setAccountActive(this.detail(), account.userId, !account.isActive), account.isActive ? "Zugang gesperrt" : "Zugang entsperrt");
		await this.load();
	}

	onPreview(event: Event): void {
		void this.run(() => openSharePreview(this.share(event)));
	}
}
