import PortalBase from "./PortalBase";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { portalSites } from "../../util/portal";
import { appointmentText, periodText, siteAddress, type PortalSite } from "../../util/subcontractors";

/** Subunternehmerportal: freigegebene Baustellen mit Karte. @namespace estrichone.controller.portal */
export default class Sites extends PortalBase {
	onInit(): void {
		this.local({ sites: [], markers: [], busy: false, countText: "" });
		this.portalModel();
	}

	async onRouteMatched(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			await this.loadProfile();
			const sites = await portalSites();
			m.setProperty("/sites", sites.map((s) => ({
				...s, address: siteAddress(s) || "Adresse folgt", period: periodText(s.validFrom, s.validUntil),
				next: s.nextAppointment ? `${appointmentText(s.nextAppointment)}: ${s.nextAppointment.title}` : "",
			})));
			m.setProperty("/countText", sites.length === 1 ? "1 freigegebene Baustelle" : `${sites.length} freigegebene Baustellen`);
			m.setProperty("/markers", sites.filter((s) => s.latitude != null && s.longitude != null).map((s) => ({
				id: s.id, latitude: s.latitude!, longitude: s.longitude!, label: s.title,
				popup: [{ text: [s.number, s.title].filter(Boolean).join(" "), href: `/portal/baustellen/${s.id}`, strong: true }, { text: siteAddress(s) }],
			})));
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	onOpen(event: Event): void {
		const site = (event.getSource() as Control).getBindingContext("view")?.getObject() as PortalSite;
		this.nav(`/portal/baustellen/${site.id}`);
	}

	onMarker(event: Event): void {
		this.nav(`/portal/baustellen/${String(event.getParameter("id" as never))}`);
	}
}
