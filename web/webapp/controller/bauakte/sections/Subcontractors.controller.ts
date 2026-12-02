import SectionBase from "./SectionBase";
import JSONModel from "sap/ui/model/json/JSONModel";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { get } from "../../../util/api";
import { akte } from "../../../util/akteStore";
import { editShare, openSharePreview, endShare, openAppointments, openMessages } from "../../../util/subcontractorDialogs";
import { appointmentText, areasText, messageTime, periodText, shareState, type SubcontractorShare } from "../../../util/subcontractors";

/** Bauakte › Subunternehmer: Freigaben im Subunternehmerportal (Modul Subunternehmerportal). @namespace estrichone.controller.bauakte.sections */
export default class Subcontractors extends SectionBase {
	protected watches = ["subcontractors"];

	protected init(): void {
		this.v().setModel(new JSONModel({ items: [] }), "sub");
	}

	protected async load(): Promise<void> {
		const shares = await get<SubcontractorShare[]>("subcontractors/shares", { bauakteId: this.bauakteId });
		const today = new Date().toISOString().slice(0, 10);
		(this.v().getModel("sub") as JSONModel).setProperty("/items", shares.map((share) => {
			const state = shareState(share);
			const next = share.appointments.find((a) => (a.endDate ?? a.date) >= today);
			return {
				...share, periodText: periodText(share.validFrom, share.validUntil), areasText: areasText(share), stateText: state.text, stateState: state.state,
				visitText: share.lastVisitAt ? `Besucht ${messageTime(share.lastVisitAt)}` : share.active ? "Noch nicht besucht" : "",
				nextText: next ? `${appointmentText(next)}: ${next.title}` : share.appointments.length ? "keine anstehenden" : "–",
			};
		}));
	}

	private item(event: Event): SubcontractorShare {
		return (event.getSource() as Control).getBindingContext("sub")?.getObject() as SubcontractorShare;
	}

	private changed(): void {
		akte.invalidate(this.bauakteId);
		void this.reload();
	}

	async onAdd(): Promise<void> {
		const b = this.bauakte();
		if (await this.run(() => editShare({ bauakteId: this.bauakteId, bauakteTitle: b?.title }))) {
			this.toast("Bauakte freigegeben");
			this.changed();
		}
	}

	async onEdit(event: Event): Promise<void> {
		if (await editShare({ share: this.item(event) })) {
			this.toast("Freigabe gespeichert");
			this.changed();
		}
	}

	onAppointments(event: Event): void {
		openAppointments(this.item(event), () => void this.reload());
	}

	async onMessages(event: Event): Promise<void> {
		await this.run(() => openMessages(this.item(event), () => void this.reload()));
	}

	async onEnd(event: Event): Promise<void> {
		if (await this.run(() => endShare(this.item(event)))) {
			this.toast("Freigabe beendet");
			this.changed();
		}
	}

	onPreview(event: Event): void {
		void this.run(() => openSharePreview(this.item(event)));
	}
}
