import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import Menu from "sap/m/Menu";
import MenuItem from "sap/m/MenuItem";
import JSONModel from "sap/ui/model/json/JSONModel";
import Theming from "sap/ui/core/Theming";
import { session } from "../../util/session";
import { portalProfile, resetPortal } from "../../util/portal";
import { setCompanyContact } from "../../util/companyContact";
import { setTiles } from "../../util/systemSettings";
import { resolve, storeChoice, storedChoice, SYSTEM } from "../../util/theme";

/**
 * Rahmen des Subunternehmerportals: ShellBar mit Firmenlogo und Name des Betriebs, Konto-Menü (Passwort, Darstellung, Abmelden),
 * Profil einmal je Sitzung.
 * @namespace estrichone.controller.portal
 */
export default abstract class PortalBase extends BaseController {
	protected portalModel(): JSONModel {
		let model = this.v().getModel("portal") as JSONModel | undefined;
		if (!model) {
			model = new JSONModel({ profile: null, initials: "", logo: "/logo.svg", company: session.data.server?.serverName ?? "EstrichONE" });
			this.v().setModel(model, "portal");
		}
		return model;
	}

	protected async loadProfile(): Promise<void> {
		const profile = await portalProfile();
		// Kartenkacheln der Installation (die Einstellungen selbst sind für Portalkonten gesperrt).
		setTiles(profile.map);
		setCompanyContact(this.v(), profile.contact);
		this.portalModel().setData({
			profile, company: profile.companyName, logo: profile.hasLogo ? "/api/v1/company/logo" : "/logo.svg",
			initials: profile.displayName.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join(""),
		});
	}

	onHome(): void {
		this.nav("/portal");
	}

	onAccount(event: Event): void {
		const dark = Theming.getTheme().includes("dark");
		// Hell und dunkel in der Familie des aktuellen Themes (Standard Quartz).
		const quartz = !Theming.getTheme().startsWith("sap_horizon");
		const profile = this.portalModel().getProperty("/profile") as { subcontractorName?: string } | null;
		const menu = new Menu({
			items: [
				new MenuItem({ text: [session.data.user?.displayName, profile?.subcontractorName].filter(Boolean).join(", ") || "Konto",
					icon: "sap-icon://person-placeholder", enabled: false }),
				new MenuItem({ text: "Passwort ändern", icon: "sap-icon://key", startsSection: true, press: () => this.nav("/portal/passwort") }),
				new MenuItem({ text: dark ? "Helle Darstellung" : "Dunkle Darstellung", icon: dark ? "sap-icon://light-mode" : "sap-icon://dark-mode",
					press: () => this.setTheme(quartz ? (dark ? "sap_fiori_3" : "sap_fiori_3_dark") : (dark ? "sap_horizon" : "sap_horizon_dark")) }),
				new MenuItem({ text: "Darstellung wie Gerät", icon: "sap-icon://laptop", visible: storedChoice() !== SYSTEM, press: () => this.setTheme(SYSTEM) }),
				new MenuItem({ text: "Abmelden", icon: "sap-icon://log", startsSection: true, press: () => void this.signOut() }),
			],
			closed: () => setTimeout(() => menu.destroy(), 500),
		});
		this.v().addDependent(menu);
		menu.openBy((event.getParameter("avatar" as never) as Control | undefined) ?? (event.getSource() as Control), false);
	}

	private setTheme(choice: string): void {
		storeChoice(choice);
		Theming.setTheme(resolve(choice));
	}

	private async signOut(): Promise<void> {
		await session.signOut().catch(() => undefined);
		resetPortal();
		// Neu laden: keine Seiten und Daten des Portals im Speicher.
		window.location.assign("/portal/anmelden");
	}
}
