import BaseController from "../BaseController";
import { get } from "../../util/api";
import type { OrderResponse } from "../../util/models";
import { previewUrl } from "../../util/orderDialogs";
import type { RouteMatch } from "../../util/router";
import { openPdf, pdfFrame } from "../../util/serverPdf";

/** Druckseite für den Bestellschein: zeigt das Bestell-PDF vom Server (gleiches Layout wie der E-Mail-Anhang). @namespace estrichone.controller.materials */
export default class OrderPrint extends BaseController {
	private url = "";

	onInit(): void {
		this.local({ html: "", title: "Bestellschein", busy: false });
	}

	async onRouteMatched(match: RouteMatch): Promise<void> {
		const m = this.model();
		m.setProperty("/busy", true);
		try {
			const order = await get<OrderResponse>(`material-orders/${match.params.id}`);
			this.url = previewUrl(order);
			m.setProperty("/title", `Bestellung ${order.number}`);
			m.setProperty("/html", pdfFrame(this.url, `Bestellung ${order.number}`));
		} catch (error) {
			this.showError(error);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	onPrint(): void {
		if (this.url) openPdf(this.url);
	}

	onClose(): void {
		window.close();
		this.nav("/bestellungen");
	}
}
