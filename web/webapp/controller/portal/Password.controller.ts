import PortalBase from "./PortalBase";
import { problemMessage } from "../../util/api";
import { session } from "../../util/session";

/** Subunternehmerportal: Passwort ändern, bei der ersten Anmeldung Pflicht. @namespace estrichone.controller.portal */
export default class Password extends PortalBase {
	onInit(): void {
		this.local({ current: "", next: "", repeat: "", error: "", busy: false });
		this.portalModel();
	}

	async onRouteMatched(): Promise<void> {
		this.model().setData({ current: "", next: "", repeat: "", error: "", busy: false });
		// Vor dem Pflichtwechsel gibt der Server das Profil nicht heraus: dann nur Name des Betriebs aus server-info.
		if (!session.data.mustChangePassword) await this.loadProfile().catch(() => undefined);
		setTimeout(() => this.v().byId("portalPwCurrent")?.focus(), 200);
	}

	async onSubmit(): Promise<void> {
		const m = this.model();
		const { current, next, repeat } = m.getData() as { current: string; next: string; repeat: string };
		if (!current || !next) {
			m.setProperty("/error", "Bitte alle Felder ausfüllen.");
			return;
		}
		if (next !== repeat) {
			m.setProperty("/error", "Die beiden neuen Passwörter stimmen nicht überein.");
			return;
		}
		m.setProperty("/busy", true);
		m.setProperty("/error", "");
		try {
			await session.changePassword(current, next);
			this.toast("Passwort gespeichert");
			this.nav("/portal", true);
		} catch (error) {
			m.setProperty("/error", problemMessage(error));
		} finally {
			m.setProperty("/busy", false);
		}
	}
}
