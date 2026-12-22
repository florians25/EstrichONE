import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import { akte } from "../../util/akteStore";
import { get } from "../../util/api";
import { approvalStatus, decideApproval, requestApproval, type ApprovalResponse } from "../../util/approvals";
import { session } from "../../util/session";
import { documentRows, fileTypeLabel, pdfViewUrl, sortRows } from "../../util/documents";
import { openArchiveProof } from "../../util/archiveProof";
import { dateTime, fileSize } from "../../util/format";
import { documentCategories } from "../../util/labels";
import { fileMedia } from "../../util/media";
import { openMediaViewer } from "../../util/mediaViewer";
import type { BauakteDetail, FileResponse } from "../../util/models";
import type { RouteMatch } from "../../util/router";

/**
 * Dateivorschau über die ganze Breite: PDF und Bilder direkt, Videos mit Wiedergabe, daneben Angaben, Freigaben und Fassungen.
 * Vorherige und nächste Datei der Bauakte (gleiche Art, neueste zuerst wie in der Ablage) ohne Umweg über die Liste.
 * @namespace estrichone.controller.bauakte
 */
export default class Item extends BaseController {
	private bauakteId = "";
	private query = "";
	private akteFor = "";

	onInit(): void {
		this.local({ file: null, kind: "none", frame: "", image: "", video: "", versions: [], busy: false, place: "", placeShort: "", subtitle: "",
			typeText: "", akteText: "Bauakte", previousId: "", nextId: "", previousText: "Vorherige Datei", nextText: "Nächste Datei", siblings: 0 }, "it");
	}

	async show(match: RouteMatch): Promise<void> {
		const m = this.model("it");
		this.bauakteId = match.params.id;
		const query = new URLSearchParams(match.query);
		// Ältere Adressen mit ?voll=1: die Vorschau ist jetzt immer ganzseitig.
		query.delete("voll");
		this.query = query.toString();
		m.setProperty("/busy", true);
		void this.loadAkte();
		try {
			const files = await akte.files(this.bauakteId);
			const file = files.find((f) => f.id === match.params.item);
			if (!file) {
				this.toast("Datei nicht gefunden");
				this.onClose();
				return;
			}
			this.apply(file, files);
			await this.loadApprovals(file);
		} finally {
			m.setProperty("/busy", false);
		}
	}

	/** Nummer und Bauvorhaben für die Brotkrumen (einmal je Bauakte). */
	private async loadAkte(): Promise<void> {
		if (this.akteFor === this.bauakteId) return;
		this.akteFor = this.bauakteId;
		this.model("it").setProperty("/akteText", "Bauakte");
		const b = await get<BauakteDetail>(`bauakten/${this.bauakteId}`).catch(() => null);
		if (b && this.akteFor === b.id) this.model("it").setProperty("/akteText", b.number ? `${b.number}, ${b.title}` : b.title);
	}

	private apply(file: FileResponse, files: FileResponse[]): void {
		const m = this.model("it");
		const url = `/api/v1/files/${file.id}/content`;
		const type = file.contentType;
		const kind = type === "application/pdf" || file.originalName.toLowerCase().endsWith(".pdf") ? "pdf"
			: type.startsWith("image/") ? "image" : type.startsWith("video/") ? "video" : "none";
		m.setProperty("/file", file);
		m.setProperty("/kind", file.state === "stored" ? kind : "none");
		m.setProperty("/frame", kind === "pdf"
			? `<iframe class="eoPreviewFrame" title="Vorschau ${file.originalName.replace(/["<>&]/g, "")}" src="${pdfViewUrl(url)}"></iframe>` : "");
		m.setProperty("/image", kind === "image" ? `${url}?variant=${file.variants === "ready" ? "display" : "original"}` : "");
		m.setProperty("/video", kind === "video" ? `<video controls preload="metadata" class="eoItemMedia eoItemVideo" src="${url}"></video>` : "");
		const place = file.kind === "document"
			? [documentCategories[(file.category ?? "other") as keyof typeof documentCategories]?.text, file.folder].filter(Boolean).join(" / ")
			: file.kind === "photo" ? "Fotos" : "Videos";
		m.setProperty("/place", place);
		m.setProperty("/placeShort", file.kind === "document" ? "Dokumente" : "Fotos und Videos");
		const typeText = fileTypeLabel(file.contentType, file.originalName);
		m.setProperty("/typeText", typeText);
		m.setProperty("/subtitle", [typeText, fileSize(file.sizeBytes), `hochgeladen ${dateTime(file.createdAt)}`, session.shortName(file.uploadedByUserId),
			`Ablage: ${place}`].filter(Boolean).join(", "));
		this.siblings(file, files);
		const row = documentRows(files).find((r) => r.id === file.id);
		const chain = row?.chain ?? [file.id];
		m.setProperty("/versions", chain.map((id, index) => {
			const f = files.find((x) => x.id === id)!;
			return { ...f, number: chain.length - index, current: id === file.id, latest: index === 0 };
		}));
	}

	/** Blättern innerhalb der Bauakte: aktuelle Fassungen derselben Art, neueste zuerst. */
	private siblings(file: FileResponse, files: FileResponse[]): void {
		const m = this.model("it");
		const list = file.kind === "document"
			? sortRows(documentRows(files).filter((r) => !r.superseded || r.id === file.id), "newest")
			: files.filter((f) => f.kind === file.kind).sort((a, b) => (b.capturedAt ?? b.createdAt).localeCompare(a.capturedAt ?? a.createdAt));
		const shown = list.filter((f) => f.state === "stored" || f.id === file.id);
		const index = shown.findIndex((f) => f.id === file.id);
		const previous = index > 0 ? shown[index - 1] : null;
		const next = index >= 0 && index < shown.length - 1 ? shown[index + 1] : null;
		m.setProperty("/siblings", shown.length);
		m.setProperty("/previousId", previous?.id ?? "");
		m.setProperty("/nextId", next?.id ?? "");
		m.setProperty("/previousText", previous ? `Vorherige Datei: ${previous.originalName}` : "Vorherige Datei");
		m.setProperty("/nextText", next ? `Nächste Datei: ${next.originalName}` : "Nächste Datei");
	}

	onPrevious(): void {
		this.open(this.model("it").getProperty("/previousId") as string);
	}

	onNext(): void {
		this.open(this.model("it").getProperty("/nextId") as string);
	}

	private open(id: string): void {
		if (id) this.nav(`/bauakten/${this.bauakteId}/datei/${id}${this.query ? `?${this.query}` : ""}`, true);
	}

	onArchiveProof(): void {
		const file = this.model("it").getProperty("/file") as FileResponse;
		void openArchiveProof({ fileId: file.id, title: file.originalName });
	}

	private async loadApprovals(file: FileResponse): Promise<void> {
		const m = this.model("it");
		const list = file.kind === "document" ? await get<ApprovalResponse[]>(`files/${file.id}/approvals`).catch(() => [] as ApprovalResponse[]) : [];
		m.setProperty("/approvals", list.map((a) => ({
			...a, statusText: approvalStatus[a.status].text, statusState: approvalStatus[a.status].state,
			line: `${a.requestedByName} → ${a.assigneeName}, ${dateTime(a.requestedAt)}${a.message ? `, „${a.message}“` : ""}`,
			decision: a.decidedAt ? `${a.decidedByName ?? "?"}, ${dateTime(a.decidedAt)}${a.decisionComment ? `, „${a.decisionComment}“` : ""}` : "",
		})));
		const pending = list.find((a) => a.status === "pending") ?? null;
		m.setProperty("/pendingApproval", pending);
		m.setProperty("/canRequest", file.kind === "document" && !pending && session.has("files.upload"));
	}

	async onRequestApproval(): Promise<void> {
		const file = this.model("it").getProperty("/file") as FileResponse;
		if (await requestApproval(file)) {
			this.toast("Freigabe angefordert");
			await this.loadApprovals(file);
		}
	}

	async onDecide(event: Event): Promise<void> {
		const approve = (event.getSource() as Control).data("approve") === "true";
		const m = this.model("it");
		if (await decideApproval(m.getProperty("/pendingApproval") as ApprovalResponse, approve)) {
			this.toast(approve ? "Dokument freigegeben" : "Freigabe abgelehnt");
			await this.loadApprovals(m.getProperty("/file") as FileResponse);
		}
	}

	onDownload(): void {
		const file = this.model("it").getProperty("/file") as FileResponse;
		const a = document.createElement("a");
		a.href = `/api/v1/files/${file.id}/content`;
		a.download = file.originalName;
		a.click();
	}

	/** Bild im Detailfenster in voller Größe. */
	onEnlarge(): void {
		const file = this.model("it").getProperty("/file") as FileResponse;
		openMediaViewer([fileMedia(file, `${fileSize(file.sizeBytes)}, ${dateTime(file.capturedAt ?? file.createdAt)}`)], 0);
	}

	onNewTab(): void {
		const file = this.model("it").getProperty("/file") as FileResponse;
		window.open(`/api/v1/files/${file.id}/content`, "_blank", "noopener");
	}

	onVersion(event: Event): void {
		const file = (event.getSource() as Control).getBindingContext("it")?.getObject() as FileResponse;
		this.open(file.id);
	}

	onClose(): void {
		this.nav(`/bauakten/${this.bauakteId}${this.query ? `?${this.query}` : ""}`);
	}
}
