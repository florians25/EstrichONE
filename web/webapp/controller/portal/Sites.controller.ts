import PortalBase from "./PortalBase";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { calendarUrl, portalSites } from "../../util/portal";
import { session } from "../../util/session";
import { appointmentText, greeting, periodText, siteAddress, siteBadges, type PortalSite } from "../../util/subcontractors";

interface SiteRow extends PortalSite { address: string; period: string; next: string; badges: ReturnType<typeof siteBadges>; search: string }

/** Subunternehmerportal: freigegebene Baustellen als Karten, Suche, Filter und Karte. @namespace estrichone.controller.portal */
export default class Sites extends PortalBase {
	private rows: SiteRow[] = [];

	onInit(): void {
		this.local({ sites: [], visible: [], markers: [], busy: false, filter: "all", query: "", showMap: false, figures: [], upcoming: [], greeting: "", intro: "" });
		this.portalModel();
	}

	async onRouteMatched(): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			await this.loadProfile();
			const profile = this.portalModel().getProperty("/profile") as { displayName: string; subcontractorName: string; companyName: string };
			m.setProperty("/greeting", greeting(profile.displayName || session.data.user?.displayName || ""));
			const sites = await portalSites();
			const files = sites.reduce((n, s) => n + (s.newFiles ?? 0), 0);
			const replies = sites.reduce((n, s) => n + (s.unreadMessages ?? 0), 0);
			const dated = sites.filter((s) => s.nextAppointment).sort((a, b) => a.nextAppointment!.date.localeCompare(b.nextAppointment!.date));
			m.setProperty("/figures", [
				{ value: String(sites.length), label: sites.length === 1 ? "Baustelle" : "Baustellen" },
				{ value: String(dated.length), label: dated.length === 1 ? "Baustelle mit Termin" : "Baustellen mit Termin" },
				{ value: String(files), label: files === 1 ? "Neue Datei" : "Neue Dateien" },
				{ value: String(replies), label: replies === 1 ? "Neue Antwort" : "Neue Antworten" },
			]);
			m.setProperty("/upcoming", dated.slice(0, 5).map((s) => ({ when: appointmentText(s.nextAppointment!), what: s.nextAppointment!.title,
				site: [s.number, s.title].filter(Boolean).join(" "), href: `/portal/baustellen/${s.id}` })));
			const news = sites.reduce((n, s) => n + (s.newFiles ?? 0) + (s.unreadMessages ?? 0), 0);
			m.setProperty("/intro", `${profile.subcontractorName}: ${sites.length === 1 ? "1 freigegebene Baustelle" : `${sites.length} freigegebene Baustellen`} von ${profile.companyName}`
				+ (news > 0 ? ". Neuigkeiten sind gekennzeichnet." : "."));
			this.rows = sites.map((s) => ({
				...s, address: siteAddress(s) || "Adresse folgt", period: periodText(s.validFrom, s.validUntil),
				next: s.nextAppointment ? `${appointmentText(s.nextAppointment)}: ${s.nextAppointment.title}` : "", badges: siteBadges(s),
				search: [s.number, s.title, s.street, s.postalCode, s.city].filter(Boolean).join(" ").toLowerCase(),
			}));
			m.setProperty("/sites", this.rows);
			m.setProperty("/markers", sites.filter((s) => s.latitude != null && s.longitude != null).map((s) => ({
				id: s.id, latitude: s.latitude!, longitude: s.longitude!, label: s.title,
				popup: [{ text: [s.number, s.title].filter(Boolean).join(" "), href: `/portal/baustellen/${s.id}`, strong: true }, { text: siteAddress(s) }],
			})));
			this.apply();
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	private apply(): void {
		const m = this.model();
		const q = String(m.getProperty("/query") ?? "").trim().toLowerCase();
		const filter = String(m.getProperty("/filter"));
		const week = new Date(Date.now() + 7 * 86_400_000).toISOString().slice(0, 10);
		m.setProperty("/visible", this.rows.filter((r) => (!q || r.search.includes(q))
			&& (filter !== "news" || (r.newFiles ?? 0) + (r.unreadMessages ?? 0) > 0)
			&& (filter !== "week" || (!!r.nextAppointment && r.nextAppointment.date <= week))));
	}

	onSearch(event: Event): void {
		const p = event.getParameters() as { newValue?: string; query?: string };
		this.model().setProperty("/query", p.newValue ?? p.query ?? "");
		this.apply();
	}

	onFilter(): void {
		this.apply();
	}

	onOpen(event: Event): void {
		const site = (event.getSource() as Control).getBindingContext("view")?.getObject() as PortalSite;
		this.nav(`/portal/baustellen/${site.id}`);
	}

	onMarker(event: Event): void {
		this.nav(`/portal/baustellen/${String(event.getParameter("id" as never))}`);
	}

	onCalendar(): void {
		window.location.assign(calendarUrl());
	}
}
