import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import Menu from "sap/m/Menu";
import MenuItem from "sap/m/MenuItem";
import JSONModel from "sap/ui/model/json/JSONModel";
import { session } from "../../util/session";
import { portalProfile, resetPortal } from "../../util/portal";
import { setTiles } from "../../util/systemSettings";

/**
 * Rahmen des Subunternehmerportals: ShellBar mit Firma und Konto (Passwort ändern, Abmelden), Profil einmal je Sitzung.
 * @namespace estrichone.controller.portal
 */
export default abstract class PortalBase extends BaseController {
	protected portalModel(): JSONModel {
		let model = this.v().getModel("portal") as JSONModel | undefined;
		if (!model) {
			model = new JSONModel({ profile: null, initials: "" });
			this.v().setModel(model, "portal");
		}
		return model;
	}

	protected async loadProfile(): Promise<void> {
		const profile = await portalProfile();
		// Kartenkacheln der Installation (die Einstellungen selbst sind für Portalkonten gesperrt).
		setTiles(profile.map);
		this.portalModel().setData({
			profile, initials: profile.displayName.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join(""),
		});
	}

	onHome(): void {
		this.nav("/portal");
	}

	onAccount(event: Event): void {
		const menu = new Menu({
			items: [
				new MenuItem({ text: session.data.user?.displayName ?? "Konto", icon: "sap-icon://person-placeholder", enabled: false }),
				new MenuItem({ text: "Passwort ändern", icon: "sap-icon://key", startsSection: true, press: () => this.nav("/konto/passwort") }),
				new MenuItem({ text: "Abmelden", icon: "sap-icon://log", press: () => void this.signOut() }),
			],
			closed: () => setTimeout(() => menu.destroy(), 500),
		});
		this.v().addDependent(menu);
		menu.openBy((event.getParameter("avatar" as never) as Control | undefined) ?? (event.getSource() as Control), false);
	}

	private async signOut(): Promise<void> {
		await session.signOut().catch(() => undefined);
		resetPortal();
		// Neu laden: keine Seiten und Daten des Portals im Speicher.
		window.location.assign("/anmelden");
	}
}
