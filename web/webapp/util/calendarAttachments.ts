/**
 * Anhänge eines Termins: höchstens drei Dateien (Server prüft ebenso). Beim Versuch, eine vierte hinzuzufügen, erscheint ein
 * Hinweis auf die Bauakte, mit Sprung zu deren Dokumenten, wenn der Termin mit einer Bauakte verknüpft ist.
 */
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import Button from "sap/m/Button";
import Link from "sap/m/Link";
import Text from "sap/m/Text";
import MessageStrip from "sap/m/MessageStrip";
import BusyIndicator from "sap/m/BusyIndicator";
import { uploadLoose, fileUrl } from "./looseUpload";
import { navTo } from "./navigation";
import { attachmentRoom, sizeText } from "./calendarEventText";
import { MAX_EVENT_ATTACHMENTS, TOO_MANY_ATTACHMENTS, type CalendarAttachment } from "./planningModels";

export interface AttachmentsField {
	control: VBox;
	ids(): string[];
	/** Läuft noch ein Hochladen? */
	busy(): boolean;
}

/** Datei-Symbol nach Art. */
export const attachmentIcon = (contentType: string): string =>
	contentType.startsWith("image/") ? "sap-icon://attachment-photo" : contentType === "application/pdf" ? "sap-icon://pdf-attachment"
		: contentType.startsWith("video/") ? "sap-icon://attachment-video" : "sap-icon://document";

/** Anhang als Link (öffnet in neuem Tab). */
export function attachmentLink(a: CalendarAttachment): Link {
	return new Link({ text: a.fileName, href: fileUrl(a.id), target: "_blank", tooltip: `${a.fileName} öffnen (${sizeText(a.sizeBytes)})` })
		.addStyleClass("eoAttachmentLink");
}

function pickFiles(): Promise<File[]> {
	return new Promise((resolve) => {
		const input = document.createElement("input");
		input.type = "file";
		input.multiple = true;
		input.addEventListener("change", () => resolve(Array.from(input.files ?? [])));
		input.click();
	});
}

export function attachmentsField(options: {
	initial: CalendarAttachment[]; editable: boolean; bauakteId: () => string | null; beforeNavigate?: () => void;
}): AttachmentsField {
	const items: CalendarAttachment[] = [...options.initial];
	let uploading = 0;
	const list = new VBox({ width: "100%" });
	const progress = new BusyIndicator({ size: "1rem", visible: false, text: "Wird hochgeladen" });
	const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
	const hint = new MessageStrip({ type: "Warning", showIcon: true, visible: false, text: TOO_MANY_ATTACHMENTS }).addStyleClass("eoAttachmentHint");
	const openAkte = new Link({
		text: "Dokumente der Bauakte öffnen", visible: false,
		press: () => {
			const id = options.bauakteId();
			if (!id) return;
			options.beforeNavigate?.();
			navTo(`/bauakten/${id}?abschnitt=dokumente`);
		},
	});
	const showHint = () => {
		hint.setVisible(true);
		openAkte.setVisible(!!options.bauakteId());
	};
	const render = () => {
		list.destroyItems();
		for (const a of items) {
			list.addItem(new HBox({
				alignItems: "Center", width: "100%",
				items: [
					new Button({ icon: attachmentIcon(a.contentType), type: "Transparent", enabled: false, tooltip: a.contentType }),
					new VBox({ items: [attachmentLink(a), new Text({ text: sizeText(a.sizeBytes) }).addStyleClass("eoMuted")] }),
					...(options.editable ? [new Button({
						icon: "sap-icon://decline", type: "Transparent", tooltip: `Anhang ${a.fileName} entfernen`,
						press: () => {
							items.splice(items.indexOf(a), 1);
							hint.setVisible(false);
							openAkte.setVisible(false);
							render();
						},
					}).addStyleClass("sapUiTinyMarginBegin")] : []),
				],
			}).addStyleClass("eoAttachmentRow"));
		}
		add.setText(`Anhang hinzufügen (${items.length} von ${MAX_EVENT_ATTACHMENTS})`);
	};
	const add = new Button({
		text: "Anhang hinzufügen", icon: "sap-icon://attachment", visible: options.editable,
		press: async () => {
			error.setVisible(false);
			if (items.length >= MAX_EVENT_ATTACHMENTS) {
				showHint();
				return;
			}
			const files = await pickFiles();
			if (!files.length) return;
			const room = attachmentRoom(items.length, files.length, MAX_EVENT_ATTACHMENTS);
			if (room.rejected > 0) showHint();
			uploading++;
			progress.setVisible(true);
			try {
				for (const file of files.slice(0, room.accepted)) {
					const id = await uploadLoose(file);
					items.push({ id, fileName: file.name, contentType: file.type || "application/octet-stream", sizeBytes: file.size });
					render();
				}
			} catch (e) {
				error.setText((e as Error).message);
				error.setVisible(true);
			} finally {
				uploading--;
				progress.setVisible(uploading > 0);
			}
		},
	});
	render();
	const control = new VBox({
		width: "100%",
		items: [list, new HBox({ alignItems: "Center", items: [add, progress] }), error, hint, openAkte],
	}).addStyleClass("eoAttachments");
	return { control, ids: () => items.map((a) => a.id), busy: () => uploading > 0 };
}
