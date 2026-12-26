/** Zeilen in das Fragment CustomerChat setzen und zur neuesten Nachricht rollen (auch beim Öffnen eines Registers). */
import type View from "sap/ui/core/mvc/View";
import type JSONModel from "sap/ui/model/json/JSONModel";
import type { ChatRow } from "./customerChat";
import { fileUrl } from "./looseUpload";

export function showCustomerChat(view: View, rows: ChatRow[]): void {
	(view.getModel("chat") as JSONModel).setProperty("/rows", rows.map((r) => ({ ...r, files: r.files.map((f) => ({ ...f, url: fileUrl(f.id) })) })));
	scrollCustomerChat(view);
}

export function scrollCustomerChat(view: View): void {
	setTimeout(() => {
		const list = view.byId("customerChat")?.getDomRef();
		if (list) list.scrollTop = list.scrollHeight;
	}, 50);
}
