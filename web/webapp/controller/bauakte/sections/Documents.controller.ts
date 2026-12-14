import SectionBase from "./SectionBase";
import { openCustomerMail } from "../../../util/customerMail";
import JSONModel from "sap/ui/model/json/JSONModel";
import EventBus from "sap/ui/core/EventBus";
import ResizeHandler from "sap/ui/core/ResizeHandler";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import type Table from "sap/m/Table";
import type Tree from "sap/m/Tree";
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import Label from "sap/m/Label";
import Text from "sap/m/Text";
import VBox from "sap/m/VBox";
import MessageStrip from "sap/m/MessageStrip";
import FileUploader from "sap/ui/unified/FileUploader";
import MessageBox from "sap/m/MessageBox";
import { del, get, problemMessage, put } from "../../../util/api";
import { approvalStatus, requestApproval, type ApprovalStatus } from "../../../util/approvals";
import { confirmationLine, confirmationStates, requestConfirmation, resendConfirmation, revokeConfirmation, type ConfirmationResponse } from "../../../util/confirmations";
import { dateTime } from "../../../util/format";
import { catalog, type FolderTemplate } from "../../../util/catalog";
import { akte } from "../../../util/akteStore";
import {
	documentRows, fileIcon, fileTypeLabel, flattenFolders, folderTree, inFolder, sortRows, type DocumentRow, type DocumentSort, type FolderOption,
} from "../../../util/documents";
import { openForm, prompt } from "../../../util/forms";
import { documentCategories, options } from "../../../util/labels";
import type { DocumentCategory, FileResponse } from "../../../util/models";
import { navTo } from "../../../util/navigation";
import { session } from "../../../util/session";
import { uploadFile } from "../../../util/upload";
import { openUploadDialog } from "../../../util/uploadDialog";
import { openPreview } from "../../../util/previewDialog";
import { openArchiveProof } from "../../../util/archiveProof";
import { akteContextOf } from "../../../util/akteHeader";

/**
 * Dokumente der Bauakte: Ablage nach Dokumentart und Unterordnern, Mehrfach-Upload per Ziehen (UploadSet),
 * Fassungen, Vorschau, Umbenennen, Verschieben, Löschen, ZIP-Download, Suche und Sortierung.
 * @namespace estrichone.controller.bauakte.sections
 */
export default class Documents extends SectionBase {
	protected watches = ["files"];
	private rows: DocumentRow[] = [];
	private extraFolders: string[] = [];
	/** Unterordner aus den Ordnervorlagen (Stammdaten), in jeder Bauakte angeboten. */
	private templateFolders: string[] = [];
	private dropReady = false;
	private resizeId: string | null = null;

	protected init(): void {
		const model = new JSONModel({ tree: [], folders: [], rows: [], selected: "", category: null, folder: null, query: "", sort: "newest", allVersions: false,
			selectedCount: 0, title: "", noData: "", compact: false, shown: true, confirmations: [] });
		model.setSizeLimit(5000);
		this.v().setModel(model, "doc");
		EventBus.getInstance().subscribe("bauakte", "side", (_c: string, _e: string, data: object) => {
			if ((data as { id: string }).id === this.bauakteId && this.rows.length >= 0) this.refreshTree();
		});
	}

	/**
	 * Ablage neben der Liste nur, wenn beide genug Platz haben (Ablage 17rem, Liste mindestens 30rem). Sonst steht die Ablage
	 * als Auswahl über der Liste. Gemessen wird der Abschnitt selbst, nicht der Bildschirm: Mit eingeblendeter Bauaktenliste
	 * ist die Spalte auch auf großen Bildschirmen schmal.
	 */
	private watchWidth(): void {
		const layout = this.v().byId("docLayout") as Control | undefined;
		if (!layout || this.resizeId) return;
		const measure = () => {
			const width = layout.getDomRef()?.getBoundingClientRect().width ?? 0;
			// Ausgeblendete Spalte (Vorschau ganzseitig): Werkzeugleisten erst beim Einblenden neu aufbauen lassen, sonst merken sie sich
			// die Breiten aus dem unsichtbaren Zustand und schieben „Hochladen“ über den Rand statt ins Überlaufmenü.
			if ((width > 0) !== this.doc().getProperty("/shown")) this.doc().setProperty("/shown", width > 0);
			if (!width) return;
			const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
			const compact = width < 48 * rem;
			if (compact !== this.doc().getProperty("/compact")) this.doc().setProperty("/compact", compact);
		};
		this.resizeId = ResizeHandler.register(layout, measure);
		measure();
	}

	onExit(): void {
		if (this.resizeId) ResizeHandler.deregister(this.resizeId);
		this.resizeId = null;
	}

	/** Dateien direkt auf die Liste ziehen: öffnet den Hochladen-Dialog mit dem gewählten Ordner. */
	onAfterRendering(): void {
		this.watchWidth();
		const dom = this.v().byId("docTable")?.getDomRef() as HTMLElement | null;
		if (!dom || this.dropReady) return;
		this.dropReady = true;
		const files = (event: DragEvent) => [...(event.dataTransfer?.types ?? [])].includes("Files");
		dom.addEventListener("dragover", (event) => {
			if (!files(event) || !session.has("files.upload") || !this.writable()) return;
			event.preventDefault();
			dom.classList.add("eoDropActive");
		});
		dom.addEventListener("dragleave", () => dom.classList.remove("eoDropActive"));
		dom.addEventListener("drop", (event) => {
			if (!files(event) || !session.has("files.upload") || !this.writable()) return;
			event.preventDefault();
			dom.classList.remove("eoDropActive");
			this.openUpload([...(event.dataTransfer?.files ?? [])]);
		});
	}

	private context() {
		return akteContextOf((this.v().getModel("akte") as JSONModel | undefined)?.getData() as Parameters<typeof akteContextOf>[0]);
	}

	onUpload(): void {
		this.openUpload([]);
	}

	private openUpload(files: File[]): void {
		const m = this.doc();
		openUploadDialog({
			title: "Dokumente hochladen", bauakteId: this.bauakteId, context: this.context(), kind: "documents", files,
			category: (m.getProperty("/category") as DocumentCategory | null) ?? "other", folder: m.getProperty("/folder") as string | null,
			folderSuggestions: this.folderSuggestions(),
			onUploaded: (count) => {
				this.toast(`${count} ${count === 1 ? "Datei" : "Dateien"} hochgeladen.`);
				akte.invalidate(this.bauakteId, "files");
			},
		});
	}

	private doc(): JSONModel {
		return this.v().getModel("doc") as JSONModel;
	}

	protected async load(): Promise<void> {
		const confirmationsOn = session.model.getProperty("/modules/confirmations") === true;
		const [files, approvals, templates, archived, rules, confirmations] = await Promise.all([
			akte.files(this.bauakteId),
			get<{ items: { file: { id: string }; approvalStatus: ApprovalStatus | null; approvalAssignee: string | null }[] }>("documents", { bauakteId: this.bauakteId, limit: 1000 })
				.catch(() => ({ items: [] })),
			catalog<FolderTemplate>("folderTemplate"),
			get<{ fileId: string; status: "Pending" | "Archived" | "Failed" | string; retainUntil: string | null }[]>(`archive/bauakten/${this.bauakteId}`).catch(() => []),
			get<{ documentType: string; enabled: boolean; trigger: string; retentionYears: number }[]>("archive/rules").catch(() => []),
			confirmationsOn ? get<ConfirmationResponse[]>(`bauakten/${this.bauakteId}/confirmations`).catch(() => [] as ConfirmationResponse[]) : Promise.resolve([] as ConfirmationResponse[]),
		]);
		// Bestätigungen: neueste Anfrage je Dokument für die Zeile, alle für die Liste unter den Dokumenten.
		const confirmationOf = new Map<string, ConfirmationResponse>();
		for (const c of confirmations) if (!confirmationOf.has(c.fileId)) confirmationOf.set(c.fileId, c);
		this.doc().setProperty("/confirmations", confirmations.map((c) => ({
			...c, stateText: confirmationStates[c.state].text, stateState: confirmationStates[c.state].state, line: confirmationLine(c, dateTime),
			recipient: c.recipientName ? `${c.recipientName} <${c.recipientEmail}>` : c.recipientEmail,
		})));
		const archiveById = new Map(archived.map((r) => [r.fileId, r]));
		const ruleOf = new Map(rules.map((r) => [r.documentType, r]));
		this.templateFolders = templates.flatMap((t) => (t.content.folders ?? []).map((f) => `${t.content.category}/${f}`));
		const byId = new Map(approvals.items.map((i) => [i.file.id, i]));
		this.rows = documentRows(files).map((r) => {
			const a = byId.get(r.id);
			return {
				...r, icon: fileIcon(r.contentType, r.originalName), typeText: fileTypeLabel(r.contentType, r.originalName), approvalStatus: a?.approvalStatus ?? null,
				approvalText: a?.approvalStatus ? `${approvalStatus[a.approvalStatus].text}${a.approvalStatus === "pending" && a.approvalAssignee ? ` (${a.approvalAssignee})` : ""}` : "",
				approvalState: a?.approvalStatus ? approvalStatus[a.approvalStatus].state : "None",
				isPdf: r.contentType === "application/pdf" || r.originalName.toLowerCase().endsWith(".pdf"),
				confirmationText: confirmationOf.get(r.id) ? confirmationStates[confirmationOf.get(r.id)!.state].text : "",
				confirmationState: confirmationOf.get(r.id) ? confirmationStates[confirmationOf.get(r.id)!.state].state : "None",
				...archiveInfo(archiveById.get(r.id), ruleOf.get(r.kind === "document" ? r.category ?? "other" : r.kind), rules.length > 0, r.archived),
			};
		});
		this.refreshTree();
		this.refreshRows();
	}

	private refreshTree(): void {
		const tree = folderTree(this.rows, [...this.extraFolders, ...this.templateFolders]);
		// Gleiche Gliederung wie die zentrale Dokumentverwaltung: Kunde → Bauakte → Dokumentarten.
		const data = (this.v().getModel("akte") as JSONModel | undefined)?.getData() as { bauakte?: { number: string | null; title: string }; customer?: { name: string } | null } | undefined;
		if (data?.bauakte) tree.text = `Bauakte ${data.bauakte.number ?? "(neu)"}`;
		const root = { key: "__customer", text: data?.customer?.name ?? "Ohne Kunde", icon: "sap-icon://customer", count: tree.count, category: null, folder: null, nodes: [tree] };
		this.doc().setProperty("/tree", [root]);
		this.doc().setProperty("/folders", flattenFolders([root]));
		setTimeout(() => (this.v().byId("folderTree") as Tree).expandToLevel(3), 0);
	}

	refreshRows(): void {
		const m = this.doc();
		const category = m.getProperty("/category") as DocumentCategory | null;
		const folder = m.getProperty("/folder") as string | null;
		const query = String(m.getProperty("/query") ?? "").trim().toLowerCase();
		const all = m.getProperty("/allVersions") as boolean;
		const shown = sortRows(this.rows.filter((r) => (all || !r.superseded) && inFolder(r, category, folder)
			&& (!query || [r.originalName, r.caption, r.folder, documentCategories[r.categoryKey].text].some((v) => v?.toLowerCase().includes(query)))),
		m.getProperty("/sort") as DocumentSort);
		m.setProperty("/rows", shown);
		const place = category ? [documentCategories[category].text, folder].filter(Boolean).join(" / ") : "Alle Dokumente";
		m.setProperty("/title", `${place} (${shown.length})`);
		m.setProperty("/noData", query ? "Keine Treffer." : "Noch keine Dokumente in diesem Ordner. Dateien hierher ziehen oder „Hochladen“ wählen.");
		(this.v().byId("docTable") as Table).removeSelections(true);
		m.setProperty("/selectedCount", 0);
	}

	onFolder(event: Event): void {
		const item = (event as unknown as { getParameter(n: string): Control }).getParameter("listItem");
		const node = item.getBindingContext("doc")?.getObject() as { key: string; category: DocumentCategory | null; folder: string | null };
		const m = this.doc();
		m.setProperty("/selected", node.key);
		m.setProperty("/category", node.category);
		m.setProperty("/folder", node.folder);
		this.refreshRows();
	}

	/** Ordnerauswahl bei wenig Platz (statt des Baums). */
	onFolderSelect(): void {
		const m = this.doc();
		const key = m.getProperty("/selected") as string;
		const node = (m.getProperty("/folders") as FolderOption[]).find((f) => f.key === key);
		if (!node) return;
		m.setProperty("/category", node.category);
		m.setProperty("/folder", node.folder);
		this.refreshRows();
	}

	onSearch(): void {
		this.refreshRows();
	}

	onSelection(): void {
		this.doc().setProperty("/selectedCount", (this.v().byId("docTable") as Table).getSelectedItems().length);
	}

	private selected(): DocumentRow[] {
		return (this.v().byId("docTable") as Table).getSelectedItems().map((i) => i.getBindingContext("doc")?.getObject() as DocumentRow);
	}

	private rowOf(event: Event): DocumentRow {
		let control = event.getSource() as Control | null;
		// Menüeinträge hängen nicht im Zeilenkontext: über den MenuButton zur Zeile.
		while (control && !control.getBindingContext("doc")) {
			control = (control.getParent() as Control | null) ?? null;
		}
		return control?.getBindingContext("doc")?.getObject() as DocumentRow;
	}

	async onNewFolder(): Promise<void> {
		const m = this.doc();
		const category = (m.getProperty("/category") as DocumentCategory | null) ?? "other";
		const parent = m.getProperty("/folder") as string | null;
		const name = await prompt("Neuer Unterordner", `Name des Ordners in „${[documentCategories[category].text, parent].filter(Boolean).join(" / ")}“`, {
			intro: "Ordner entstehen mit der ersten Datei darin. Neue Dateien landen nach dem Anlegen direkt hier.",
		});
		if (!name) return;
		const folder = [parent, name.replace(/\//g, "-").trim()].filter(Boolean).join("/");
		this.extraFolders.push(`${category}/${folder}`);
		m.setProperty("/category", category);
		m.setProperty("/folder", folder);
		m.setProperty("/selected", `${category}/${folder}`);
		this.refreshTree();
		this.refreshRows();
	}

	// Aktionen je Dokument

	onPreview(event: Event): void {
		const row = this.rowOf(event);
		const rows = (this.doc().getProperty("/rows") as DocumentRow[]).filter((r) => r.state === "stored");
		openPreview({
			files: rows, index: Math.max(0, rows.findIndex((r) => r.id === row.id)), context: this.context(),
			onDetails: (file) => navTo(`/bauakten/${this.bauakteId}/datei/${file.id}?abschnitt=dokumente`),
		});
	}

	/** Dokument per E-Mail an Kunden oder Beteiligte (Vorlage „Unterlagen“ mit dem Dokument als Anhang). */
	onMail(event: Event): void {
		const row = this.rowOf(event);
		void openCustomerMail({ scope: { kind: "bauakte", id: this.bauakteId }, attachments: [`file:${row.id}`], onSent: () => akte.invalidate(this.bauakteId) });
	}

	onMailSelected(): void {
		const rows = this.selected().filter((r) => r.state === "stored" && r.kind === "document");
		if (!rows.length) { this.toast("Bitte Dokumente auswählen (Fotos und Videos lassen sich nicht anhängen)."); return; }
		void openCustomerMail({ scope: { kind: "bauakte", id: this.bauakteId }, attachments: rows.map((r) => `file:${r.id}`), onSent: () => akte.invalidate(this.bauakteId) });
	}

	onArchiveProof(event: Event): void {
		const row = this.rowOf(event);
		void openArchiveProof({ fileId: row.id, title: row.originalName });
	}

	async onRequestApproval(event: Event): Promise<void> {
		const row = this.rowOf(event);
		if (await requestApproval(row)) {
			this.toast("Freigabe angefordert");
			void this.load();
		}
	}

	async onRequestConfirmation(event: Event): Promise<void> {
		const row = this.rowOf(event);
		const created = await requestConfirmation(this.bauakteId, row);
		if (created) {
			this.toast(created.length === 1 ? `Bitte um Bestätigung an ${created[0].recipientEmail} gesendet` : `Bitte um Bestätigung an ${created.length} Empfänger gesendet`);
			void this.load();
		}
	}

	private confirmationOf(event: Event): ConfirmationResponse {
		return (event.getSource() as Control).getBindingContext("doc")!.getObject() as ConfirmationResponse;
	}

	onRevokeConfirmation(event: Event): void {
		const c = this.confirmationOf(event);
		MessageBox.confirm(`Bitte um Bestätigung an ${c.recipientEmail} widerrufen? Der Link in der E-Mail ist danach sofort ungültig.`, {
			title: "Widerrufen", actions: ["Widerrufen", MessageBox.Action.CANCEL], emphasizedAction: "Widerrufen",
			onClose: async (action: string) => {
				if (action !== "Widerrufen") return;
				try {
					await revokeConfirmation(c);
					this.toast("Widerrufen");
					void this.load();
				} catch (error) {
					MessageBox.error(problemMessage(error));
				}
			},
		});
	}

	async onResendConfirmation(event: Event): Promise<void> {
		const c = this.confirmationOf(event);
		try {
			await resendConfirmation(c);
			this.toast(`Neuer Link an ${c.recipientEmail} gesendet, der bisherige Link ist ungültig`);
			void this.load();
		} catch (error) {
			MessageBox.error(problemMessage(error));
		}
	}

	onOpenEvidence(event: Event): void {
		const c = this.confirmationOf(event);
		if (c.evidenceFileId) window.open(`/api/v1/files/${c.evidenceFileId}/content`, "_blank", "noopener");
	}

	onDownload(event: Event): void {
		const row = this.rowOf(event);
		const a = document.createElement("a");
		a.href = `/api/v1/files/${row.id}/content`;
		a.download = row.originalName;
		a.click();
	}

	private async details(row: FileResponse, changes: Partial<{ originalName: string; caption: string | null; category: string | null; folder: string | null }>): Promise<void> {
		await put(`files/${row.id}/details`, {
			originalName: row.originalName, caption: row.caption, category: row.category, folder: row.folder, roomId: row.roomId,
			workItemId: row.workItemId, ...changes,
		});
	}

	async onRename(event: Event): Promise<void> {
		const row = this.rowOf(event);
		const name = await openForm({
			title: "Umbenennen", submitText: "Umbenennen",
			initial: { name: row.originalName, caption: row.caption ?? "" },
			fields: [
				{ key: "name", label: "Dateiname", required: true, maxLength: 255 },
				{ key: "caption", label: "Beschreibung", maxLength: 500, placeholder: "optional, z. B. Stand Bauantrag" },
			],
			submit: async (v) => {
				const ext = row.originalName.includes(".") ? row.originalName.slice(row.originalName.lastIndexOf(".")) : "";
				let next = String(v.name);
				if (ext && !next.toLowerCase().endsWith(ext.toLowerCase())) next += ext;
				await this.details(row, { originalName: next, caption: (v.caption as string) || null });
				return next;
			},
		});
		if (name) {
			this.toast("Umbenannt");
			akte.invalidate(this.bauakteId, "files");
		}
	}

	private folderSuggestions(): string[] {
		return [...new Set([...this.rows.map((r) => r.folder).filter((f): f is string => !!f), ...[...this.extraFolders, ...this.templateFolders].map((e) => e.split("/").slice(1).join("/"))])].sort();
	}

	private async move(rows: DocumentRow[]): Promise<void> {
		const first = rows[0];
		const done = await openForm({
			title: rows.length === 1 ? `„${first.originalName}“ verschieben` : `${rows.length} Dokumente verschieben`, submitText: "Verschieben",
			initial: { category: first.categoryKey, folder: rows.length === 1 ? first.folder ?? "" : "" },
			fields: [
				{ key: "category", label: "Dokumentart", type: "select", required: true, options: options(documentCategories) },
				{ key: "folder", label: "Unterordner", placeholder: "leer = direkt in der Dokumentart, z. B. Pläne/EG", suggestions: this.folderSuggestions(), maxLength: 200 },
			],
			submit: async (v) => {
				for (const row of rows) {
					await this.details(row, { category: String(v.category), folder: (v.folder as string) || null });
				}
				return true;
			},
		});
		if (done) {
			this.toast(rows.length === 1 ? "Verschoben" : `${rows.length} Dokumente verschoben`);
			akte.invalidate(this.bauakteId, "files");
		}
	}

	onMove(event: Event): void {
		void this.move([this.rowOf(event)]);
	}

	onMoveSelected(): void {
		const rows = this.selected();
		if (rows.length) void this.move(rows);
	}

	private async remove(rows: DocumentRow[]): Promise<void> {
		const text = rows.length === 1 ? `„${rows[0].originalName}“ löschen?` : `${rows.length} Dokumente löschen?`;
		if (!(await this.confirm(`${text} Die Datei ist danach für alle nicht mehr sichtbar.`, { title: "Löschen", action: "Löschen", danger: true }))) return;
		const errors: string[] = [];
		for (const row of rows) {
			try {
				await del(`files/${row.id}`);
			} catch (error) {
				errors.push(`${row.originalName}: ${problemMessage(error)}`);
			}
		}
		if (errors.length) MessageBox.error(errors.join("\n"));
		else this.toast(rows.length === 1 ? "Gelöscht" : `${rows.length} Dokumente gelöscht`);
		akte.invalidate(this.bauakteId, "files");
	}

	onDelete(event: Event): void {
		void this.remove([this.rowOf(event)]);
	}

	onDeleteSelected(): void {
		const rows = this.selected();
		if (rows.length) void this.remove(rows);
	}

	onDownloadSelected(): void {
		const rows = this.selected().filter((r) => r.state === "stored");
		if (!rows.length) return;
		if (rows.length === 1) {
			const a = document.createElement("a");
			a.href = `/api/v1/files/${rows[0].id}/content`;
			a.download = rows[0].originalName;
			a.click();
			return;
		}
		window.location.href = `/api/v1/bauakten/${this.bauakteId}/files/archive?ids=${rows.map((r) => r.id).join(",")}`;
	}

	/** Neue Fassung: Datei wählen, als Nachfolger hochladen (gleiche Ablage). */
	onNewVersion(event: Event): void {
		const row = this.rowOf(event);
		const error = new MessageStrip({ type: "Error", showIcon: true, visible: false });
		const picker = new FileUploader({ buttonText: "Datei wählen …", width: "100%", sameFilenameAllowed: true, placeholder: "Neue Fassung auswählen" });
		const upload = new Button({
			text: "Als neue Fassung hochladen", type: "Emphasized",
			press: async () => {
				const input = picker.getDomRef()?.querySelector("input[type=file]") as HTMLInputElement | null;
				const file = input?.files?.[0];
				if (!file) {
					error.setText("Bitte eine Datei wählen.");
					error.setVisible(true);
					return;
				}
				dialog.setBusy(true);
				try {
					await uploadFile(file, { bauakteId: this.bauakteId, previousVersionId: row.id });
					dialog.close();
					this.toast("Neue Fassung hochgeladen");
					akte.invalidate(this.bauakteId, "files");
				} catch (e) {
					error.setText(problemMessage(e));
					error.setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			},
		});
		const dialog = new Dialog({
			title: "Neue Fassung hochladen", contentWidth: "30rem",
			content: [new VBox({ items: [
				new Text({ text: `Ersetzt „${row.originalName}“ (Fassung ${row.versionNumber}). Ältere Fassungen bleiben erhalten und sind über „Alle Fassungen“ sichtbar.` }),
				new Label({ text: "Datei", labelFor: picker }).addStyleClass("sapUiSmallMarginTop"), picker, error,
			] }).addStyleClass("sapUiSmallMargin")],
			beginButton: upload,
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => dialog.destroy(),
		});
		dialog.open();
	}
}

const triggerTexts: Record<string, string> = {
	OnUpload: "nach dem Hochladen", onUpload: "nach dem Hochladen", OnApproval: "nach der Freigabe", onApproval: "nach der Freigabe",
	OnBauakteCompleted: "bei Abschluss der Bauakte", onBauakteCompleted: "bei Abschluss der Bauakte", Manual: "nur manuell", manual: "nur manuell",
};

/** Archivstatus je Dokument (B5): archiviert / wird archiviert / nicht archivpflichtig. */
function archiveInfo(record: { status: string; retainUntil: string | null } | undefined, rule: { enabled: boolean; trigger: string; retentionYears: number } | undefined,
	known: boolean, contentArchived = false): { archiveIcon: string; archiveText: string; archiveColor: string } {
	// Akte ausgelagert: Das Original liegt nur noch auf dem Archivserver und wird beim Öffnen von dort geladen.
	if (contentArchived) return { archiveIcon: "sap-icon://inbox", archiveText: "Im Archiv, wird beim Öffnen vom Archivserver geladen", archiveColor: "Neutral" };
	const status = record?.status.toLowerCase();
	if (status === "archived") return { archiveIcon: "sap-icon://locked", archiveText: `Archiviert${record?.retainUntil ? ` (aufbewahrt bis ${new Date(record.retainUntil).toLocaleDateString("de-DE")})` : ""}`, archiveColor: "Positive" };
	if (status === "pending") return { archiveIcon: "sap-icon://pending", archiveText: "Wird archiviert", archiveColor: "Critical" };
	if (status === "failed") return { archiveIcon: "sap-icon://alert", archiveText: "Archivierung fehlgeschlagen, wird wiederholt", archiveColor: "Negative" };
	if (!known) return { archiveIcon: "", archiveText: "", archiveColor: "Default" };
	if (rule?.enabled && rule.trigger.toLowerCase() !== "manual") {
		return { archiveIcon: "sap-icon://history", archiveText: `Archivpflichtig (${rule.retentionYears} Jahre), wird ${triggerTexts[rule.trigger] ?? ""} archiviert`, archiveColor: "Neutral" };
	}
	return { archiveIcon: "sap-icon://unlocked", archiveText: "Nicht archivpflichtig", archiveColor: "Default" };
}
