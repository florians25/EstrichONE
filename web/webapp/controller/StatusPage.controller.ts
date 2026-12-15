import BaseController from "./BaseController";
import type { RouteMatch } from "../util/router";
import { session } from "../util/session";

/** Texte der Hinweisseiten; der Firmenname macht klar, in welchem EstrichONE man ist (mandantenneutral, vom Server). */
export function statusTexts(kind: string, company: string): { illustration: string; title: string; text: string } {
	const where = company ? ` in ${company}` : "";
	if (kind === "forbidden") {
		return {
			illustration: "sapIllus-NoActivities", title: "Keine Berechtigung",
			text: `Für diese Seite fehlt Ihnen${where} die Berechtigung. Wenn Sie sie brauchen, wenden Sie sich bitte an die Verwaltung; sie kann die Rolle anpassen.`,
		};
	}
	return {
		illustration: "sapIllus-PageNotFound", title: "Seite nicht gefunden",
		text: "Diese Adresse gibt es nicht (mehr). Vielleicht wurde der Eintrag gelöscht, oder der Link ist veraltet. Über die Startseite geht es weiter.",
	};
}

/**
 * Hinweisseite „Seite nicht gefunden“ bzw. „Keine Berechtigung“ im Programmrahmen. Die Adresse bleibt stehen (zum Melden);
 * „Zur Startseite“ und „Zurück“ führen weiter.
 * @namespace estrichone.controller
 */
export default class StatusPage extends BaseController {
	onInit(): void {
		this.local({ illustration: "sapIllus-PageNotFound", title: "", text: "", canGoBack: false });
	}

	onRouteMatched(match?: RouteMatch): void {
		const texts = statusTexts(match?.params.kind ?? "notFound", session.data.server?.serverName ?? "");
		const m = this.model();
		m.setProperty("/illustration", texts.illustration);
		m.setProperty("/title", texts.title);
		m.setProperty("/text", texts.text);
		m.setProperty("/canGoBack", window.history.length > 1);
	}

	onHome(): void {
		this.nav("/start");
	}

	onBack(): void {
		window.history.back();
	}
}
