/** Zeilen in das Fragment CustomerChat setzen und zur neuesten Nachricht rollen. */
import type View from "sap/ui/core/mvc/View";
import type JSONModel from "sap/ui/model/json/JSONModel";
import type { ChatRow } from "./customerChat";
import { fileUrl } from "./looseUpload";

export function showCustomerChat(view: View, rows: ChatRow[]): void {
	(view.getModel("chat") as JSONModel).setProperty("/rows", rows.map((r) => ({ ...r, files: r.files.map((f) => ({ ...f, url: fileUrl(f.id) })) })));
	setTimeout(() => {
		const list = view.byId("customerChat")?.getDomRef();
		if (list) list.scrollTop = list.scrollHeight;
	}, 50);
}
