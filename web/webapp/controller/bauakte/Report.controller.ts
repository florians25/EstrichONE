import BaseController from "../BaseController";
import type { RouteMatch } from "../../util/router";
import { openPdf, pdfFrame, reportUrl, type ReportKind } from "../../util/serverPdf";

const titles: Record<ReportKind, string> = { bericht: "Baustellenbericht", abnahme: "Abnahmeprotokoll", blatt: "Bauaktenblatt" };

/**
 * Druckansichten der Bauakte (ältere Links): Baustellenbericht, Abnahmeprotokoll zum Unterschreiben und Bauaktenblatt als PDF vom Server,
 * im selben Layout wie alle anderen Ausdrucke.
 * @namespace estrichone.controller.bauakte
 */
export default class Report extends BaseController {
	private bauakteId = "";
	private url = "";

	onInit(): void {
		this.local({ html: "", title: "", busy: false });
	}

	onRouteMatched(match: RouteMatch): void {
		this.bauakteId = match.params.id;
		const art = match.query.get("art") ?? "";
		const kind: ReportKind = art === "abnahme" || art === "blatt" ? art : "bericht";
		this.url = reportUrl(this.bauakteId, kind, match.query);
		const m = this.model();
		m.setProperty("/title", titles[kind]);
		m.setProperty("/html", pdfFrame(this.url, titles[kind]));
		document.title = titles[kind];
	}

	onPrint(): void {
		if (this.url) openPdf(this.url);
	}

	onBack(): void {
		this.nav(`/bauakten/${this.bauakteId}?abschnitt=dokumentation`);
	}
}
