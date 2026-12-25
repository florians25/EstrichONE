/** Einbettungscode und Link eines Webformulars zum Kopieren. */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import TextArea from "sap/m/TextArea";
import Input from "sap/m/Input";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import MessageStrip from "sap/m/MessageStrip";
import VBox from "sap/m/VBox";
import { showToast } from "./toast";
import type { InquiryFormDto } from "./models";

const copy = (text: string, done: string) => void navigator.clipboard?.writeText(text).then(() => showToast(done));

export function showEmbedCode(form: InquiryFormDto): void {
	const code = new TextArea({ width: "100%", rows: 11, editable: false }).setValue(form.embedCode).addStyleClass("eoCode");
	const link = new Input({ width: "100%", editable: false }).setValue(form.url);
	const dialog = new Dialog({
		title: "Formular verwenden", contentWidth: "46rem",
		content: [new VBox({ renderType: "Bare", items: [
			...(form.active ? [] : [new MessageStrip({ type: "Warning", showIcon: true, text: "Das Formular ist ausgeschaltet. Besucher sehen einen Hinweis, bis Sie es einschalten." }).addStyleClass("sapUiSmallMarginBottom")]),
			...(form.sites.length ? [] : [new MessageStrip({ type: "Warning", showIcon: true, text: "Tragen Sie im Formular unter „Websites“ zuerst die Adresse Ihrer Website ein. Nur dort lässt es sich einbetten." }).addStyleClass("sapUiSmallMarginBottom")]),
			new Label({ text: "Code für Ihre Website", labelFor: code }), code,
			new Text({ text: "Fügen Sie den Code dort ein, wo das Formular erscheinen soll (HTML-Block). Ihre Webagentur kann das in wenigen Minuten erledigen." }).addStyleClass("eoMuted sapUiSmallMarginBottom"),
			new Label({ text: "Direkter Link", labelFor: link }), link,
			new Text({ text: "Für E-Mail-Signatur, soziale Medien oder eine Schaltfläche auf der Website." }).addStyleClass("eoMuted"),
		] }).addStyleClass("sapUiSmallMargin")],
		beginButton: new Button({ text: "Code kopieren", type: "Emphasized", icon: "sap-icon://copy", press: () => copy(form.embedCode, "Code kopiert") }),
		endButton: new Button({ text: "Schließen", press: () => dialog.close() }),
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}
