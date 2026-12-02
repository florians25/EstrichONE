/**
 * Subunternehmerportal: Vorschau von PDF und Bildern im Portal, Fotogalerie mit Vollbild und Wischen, Hochladen per Ziehen und
 * Ablegen mit Fortschritt und Mehrfachauswahl.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Carousel from "sap/m/Carousel";
import Image from "sap/m/Image";
import Text from "sap/m/Text";
import Title from "sap/m/Title";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import List from "sap/m/List";
import CustomListItem from "sap/m/CustomListItem";
import ProgressIndicator from "sap/m/ProgressIndicator";
import ObjectStatus from "sap/m/ObjectStatus";
import Input from "sap/m/Input";
import Label from "sap/m/Label";
import IllustratedMessage from "sap/m/IllustratedMessage";
import HTML from "sap/ui/core/HTML";
import Device from "sap/ui/Device";
import { fileSize } from "./format";
import { portalUploadWithProgress, uploadKind } from "./portal";
import { portalFileUrl, type PortalFile } from "./subcontractors";

const isImage = (f: PortalFile) => f.kind === "photo" || f.contentType.startsWith("image/");
const isPdf = (f: PortalFile) => f.contentType === "application/pdf" || f.name.toLowerCase().endsWith(".pdf");

/** Datei im Portal ansehen: PDF im Rahmen, Bilder groß; sonst Hinweis mit Herunterladen. Vor und zurück durch die Liste. */
export function openFileViewer(siteId: string, files: PortalFile[], start: number): void {
	let index = Math.max(0, Math.min(start, files.length - 1));
	const titleText = new Title({ text: "", level: "H2", wrapping: true });
	const body = new VBox({ renderType: "Bare", height: "100%" }).addStyleClass("eoViewerBody");
	const download = new Button({ text: "Herunterladen", icon: "sap-icon://download", type: "Emphasized" });
	const prev = new Button({ icon: "sap-icon://navigation-left-arrow", tooltip: "Vorherige Datei", press: () => show(index - 1) });
	const next = new Button({ icon: "sap-icon://navigation-right-arrow", tooltip: "Nächste Datei", press: () => show(index + 1) });
	const show = (i: number) => {
		index = (i + files.length) % files.length;
		const f = files[index]!;
		titleText.setText(f.name);
		body.destroyItems();
		if (isPdf(f)) {
			body.addItem(new HTML({ content: `<iframe class="eoViewerFrame" title="${escapeAttr(f.name)}" src="${portalFileUrl(siteId, f.id)}"></iframe>`,
				sanitizeContent: false }));
		} else if (isImage(f)) {
			body.addItem(new Image({ src: portalFileUrl(siteId, f.id, f.hasPreview ? "display" : "original"), alt: f.caption ?? f.name, densityAware: false,
				mode: "Background", backgroundSize: "contain", backgroundPosition: "center", width: "100%", height: "100%" }).addStyleClass("eoViewerImage"));
		} else {
			body.addItem(new IllustratedMessage({ illustrationType: "sapIllus-NoData", title: "Keine Vorschau für diesen Dateityp",
				description: `${f.name} (${fileSize(f.sizeBytes)}) lässt sich herunterladen und mit dem passenden Programm öffnen.` }));
		}
		prev.setVisible(files.length > 1);
		next.setVisible(files.length > 1);
	};
	download.attachPress(() => window.open(portalFileUrl(siteId, files[index]!.id, "download"), "_blank", "noopener"));
	const dialog = new Dialog({
		title: "Vorschau", stretch: Device.system.phone, contentWidth: "72rem", contentHeight: "80vh",
		resizable: !Device.system.phone, draggable: !Device.system.phone, verticalScrolling: false,
		content: [new VBox({ height: "100%", renderType: "Bare", items: [titleText.addStyleClass("eoViewerTitle"), body] })],
		buttons: [prev, next, download, new Button({ text: "Schließen", press: () => dialog.close() })],
		afterClose: () => dialog.destroy(),
	}).addStyleClass("eoViewer");
	show(index);
	dialog.open();
}

/** Fotogalerie: Vollbild, Wischen am Handy, Pfeiltasten am Rechner. */
export function openGallery(siteId: string, photos: PortalFile[], start: number): void {
	const caption = new Text({ text: "" });
	const carousel = new Carousel({
		height: "100%", width: "100%", loop: true, showPageIndicator: photos.length > 1 && photos.length <= 20, pageIndicatorPlacement: "Bottom",
		pages: photos.map((p) => new Image({ src: portalFileUrl(siteId, p.id, p.hasPreview ? "display" : "original"), alt: p.caption ?? p.name, densityAware: false,
			mode: "Background", backgroundSize: "contain", backgroundPosition: "center", width: "100%", height: "100%" })),
		pageChanged: () => update(),
	}).addStyleClass("eoGallery");
	const update = () => {
		const i = carousel.getPages().findIndex((p) => p.getId() === carousel.getActivePage());
		const p = photos[Math.max(0, i)];
		caption.setText(p ? `${i + 1} von ${photos.length}${p.caption ? `: ${p.caption}` : ""}` : "");
	};
	const dialog = new Dialog({
		title: "Fotos", stretch: true, verticalScrolling: false, horizontalScrolling: false,
		content: [carousel],
		buttons: [
			new Button({ text: "Original herunterladen", icon: "sap-icon://download", press: () => {
				const i = carousel.getPages().findIndex((p) => p.getId() === carousel.getActivePage());
				window.open(portalFileUrl(siteId, photos[Math.max(0, i)]!.id, "download"), "_blank", "noopener");
			} }),
			new Button({ text: "Schließen", type: "Emphasized", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	}).addStyleClass("eoGalleryDialog");
	dialog.addContent(new HBox({ justifyContent: "Center", items: [caption] }).addStyleClass("eoGalleryCaption"));
	dialog.attachAfterOpen(() => {
		const page = carousel.getPages()[start];
		if (page) carousel.setActivePage(page);
		update();
	});
	dialog.open();
}

interface PendingUpload { file: File; kind: "photo" | "document"; progress: ProgressIndicator; status: ObjectStatus; done: boolean }

/**
 * Hochladen: Dateien hierher ziehen oder auswählen (mehrere), je Datei Fortschritt und Ergebnis. Bilder werden als Foto, alles andere
 * als Dokument abgelegt; der Server prüft Typ und Größe.
 */
export function openUploadDialog(siteId: string, onDone: (count: number) => void): void {
	const pending: PendingUpload[] = [];
	const list = new List({ showSeparators: "Inner", noDataText: "Noch keine Dateien gewählt." });
	const caption = new Input({ width: "100%", maxLength: 500, placeholder: "z. B. Abdichtung Bad EG fertig" });
	let uploaded = 0;
	const input = document.createElement("input");
	input.type = "file";
	input.multiple = true;
	input.accept = "image/*,.pdf,.doc,.docx,.xls,.xlsx,.txt,.heic";
	input.addEventListener("change", () => {
		add(Array.from(input.files ?? []));
		input.value = "";
	});
	const add = (files: File[]) => {
		for (const file of files) {
			const progress = new ProgressIndicator({ percentValue: 0, displayValue: "Bereit", height: "0.5rem", width: "100%", state: "Information", showValue: false });
			const status = new ObjectStatus({ text: "Bereit" });
			const kind = uploadKind(file);
			pending.push({ file, kind, progress, status, done: false });
			list.addItem(new CustomListItem({ content: [new VBox({ renderType: "Bare", items: [
				new HBox({ justifyContent: "SpaceBetween", alignItems: "Center", renderType: "Bare", items: [
					new Text({ text: `${file.name} (${fileSize(file.size)}, ${kind === "photo" ? "Foto" : "Dokument"})`, wrapping: true }), status,
				] }),
				progress,
			] }).addStyleClass("sapUiTinyMargin")] }));
		}
		start.setEnabled(pending.some((p) => !p.done));
	};
	const drop = new VBox({ alignItems: "Center", justifyContent: "Center", renderType: "Bare", items: [
		new Text({ text: "Dateien hierher ziehen" }).addStyleClass("eoPortalDropTitle"),
		new Text({ text: "oder" }).addStyleClass("eoMuted"),
		new Button({ text: "Dateien auswählen", icon: "sap-icon://open-folder", press: () => input.click() }),
		new Text({ text: "Fotos (JPEG, PNG, HEIC) und Dokumente (z. B. PDF), mehrere auf einmal." }).addStyleClass("eoMuted"),
	] }).addStyleClass("eoPortalDropZone");
	drop.addEventDelegate({ onAfterRendering: () => {
		const el = drop.getDomRef() as HTMLElement | null;
		if (!el || el.dataset.eoDrop) return;
		el.dataset.eoDrop = "1";
		el.addEventListener("dragover", (e) => { e.preventDefault(); el.classList.add("eoPortalDropActive"); });
		el.addEventListener("dragleave", () => el.classList.remove("eoPortalDropActive"));
		el.addEventListener("drop", (e) => {
			e.preventDefault();
			el.classList.remove("eoPortalDropActive");
			add(Array.from(e.dataTransfer?.files ?? []));
		});
	} });
	const start = new Button({ text: "Hochladen", type: "Emphasized", icon: "sap-icon://upload", enabled: false, press: async () => {
		start.setEnabled(false);
		for (const p of pending.filter((x) => !x.done)) {
			p.status.setText("Wird hochgeladen");
			try {
				await portalUploadWithProgress(siteId, p.file, p.kind, (fraction) => {
					p.progress.setPercentValue(Math.round(fraction * 100));
				}, caption.getValue().trim() || undefined);
				p.done = true;
				uploaded++;
				p.progress.setState("Success");
				p.status.setText("Hochgeladen").setState("Success");
			} catch (error) {
				p.progress.setState("Error");
				p.status.setText(error instanceof Error ? error.message : "Fehler").setState("Error");
			}
		}
		start.setEnabled(pending.some((x) => !x.done));
		if (pending.every((x) => x.done)) dialog.close();
	} });
	const dialog = new Dialog({
		title: "Fotos und Dokumente hochladen", contentWidth: "36rem", stretch: Device.system.phone,
		content: [new VBox({ renderType: "Bare", items: [drop, new Label({ text: "Beschriftung (optional, für alle Dateien)", labelFor: caption }).addStyleClass("sapUiSmallMarginTop"),
			caption, list] }).addStyleClass("sapUiSmallMargin")],
		buttons: [start, new Button({ text: "Schließen", press: () => dialog.close() })],
		afterClose: () => {
			dialog.destroy();
			if (uploaded > 0) onDone(uploaded);
		},
	});
	dialog.open();
}

function escapeAttr(value: string): string {
	return value.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;");
}
