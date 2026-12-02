/**
 * Dialoge des Subunternehmerportals in der Verwaltung und in der Bauakte: Subunternehmer anlegen, Zugang einladen,
 * Bauakte freigeben (Zeitraum, Bereiche, einzelne Dokumente), Termine pflegen und Rückmeldungen beantworten.
 */
import Dialog from "sap/m/Dialog";
import Button from "sap/m/Button";
import MessageBox from "sap/m/MessageBox";
import MessageStrip from "sap/m/MessageStrip";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import Text from "sap/m/Text";
import TextArea from "sap/m/TextArea";
import VBox from "sap/m/VBox";
import List from "sap/m/List";
import FeedListItem from "sap/m/FeedListItem";
import MultiComboBox from "sap/m/MultiComboBox";
import ListItem from "sap/ui/core/ListItem";
import { del, get, post, problemMessage, put } from "./api";
import { bauakteInput, openForm, type Field, type FormHandle } from "./forms";
import Title from "sap/m/Title";
import Label from "sap/m/Label";
import Switch from "sap/m/Switch";
import DatePicker from "sap/m/DatePicker";
import Select from "sap/m/Select";
import FlexBox from "sap/m/FlexBox";
import HBox from "sap/m/HBox";
import Icon from "sap/ui/core/Icon";
import Item from "sap/ui/core/Item";
import { uuidv7 } from "./ids";
import type { ContactResponse, FileResponse } from "./models";
import { session } from "./session";
import {
	appointmentText, periodText, SHARE_AREAS, shareableDocument, siteAddress, type PortalSiteDetail, type SubcontractorAccountCreated, type SubcontractorAppointment, type SubcontractorDetail,
	type SubcontractorListItem, type SubcontractorMessage, type SubcontractorShare,
} from "./subcontractors";

interface SupplierOption { id: string; name: string; email: string | null; phone: string | null; isActive: boolean }

/** Subunternehmer anlegen oder ändern; Name und Kontaktdaten lassen sich aus Kontakt oder Lieferant übernehmen. */
export async function editSubcontractor(item: SubcontractorDetail | null): Promise<SubcontractorDetail | null> {
	const suppliers = session.has("materials.read") && session.moduleOn("materials")
		? await get<SupplierOption[]>("suppliers").catch(() => [] as SupplierOption[]) : [];
	const fill = (form: FormHandle, source: { name: string; email: string | null; phone: string | null }) => {
		if (!form.get("name")) form.set("name", source.name);
		if (!form.get("email") && source.email) form.set("email", source.email);
		if (!form.get("phone") && source.phone) form.set("phone", source.phone);
	};
	const fields: Field[] = [
		{ key: "contactId", label: "Aus Kontakt übernehmen", type: "customer", displayText: undefined,
			help: "Optional: vorhandener Kontakt (z. B. Firma aus der Kundenkartei); Name und Kontaktdaten werden übernommen.",
			onChange: (value, form) => {
				if (typeof value === "string" && value) void get<ContactResponse>(`contacts/${value}`).then((c) => fill(form, c)).catch(() => undefined);
			} },
		...(suppliers.length ? [{
			key: "supplierId", label: "Aus Lieferant übernehmen", type: "combo" as const,
			options: suppliers.filter((s) => s.isActive).map((s) => ({ key: s.id, text: s.name })),
			onChange: (value: unknown, form: FormHandle) => {
				const s = suppliers.find((x) => x.id === value);
				if (s) fill(form, s);
			},
		}] : []),
		{ key: "name", label: "Firma", required: true, maxLength: 200 },
		{ key: "trade", label: "Gewerk", maxLength: 100, placeholder: "z. B. Fliesen, Bodenbelag, Heizung" },
		{ key: "email", label: "E-Mail", type: "email", maxLength: 320 },
		{ key: "phone", label: "Telefon", maxLength: 50 },
		{ key: "notes", label: "Interne Notiz", type: "textarea", rows: 2, maxLength: 2000, help: "Nur für das Büro sichtbar, nie im Portal." },
		{ key: "isActive", label: "Aktiv", type: "switch", help: "Inaktive Subunternehmer sehen im Portal nichts mehr." },
		{ key: "notifyByEmail", label: "Benachrichtigungen", type: "switch",
			help: "Die Zugänge erhalten bei neuer Freigabe, neuen Dokumenten und Antworten des Büros eine E-Mail und in der App eine Pushnachricht." },
	];
	return openForm<SubcontractorDetail>({
		title: item ? "Subunternehmer bearbeiten" : "Subunternehmer anlegen", width: "40rem",
		initial: item ? { ...item, notifyByEmail: item.notifyByEmail !== false } : { isActive: true, notifyByEmail: true },
		fields,
		submit: async (v) => {
			const id = item?.id ?? uuidv7();
			const text = (k: string) => (v[k] ? String(v[k]).trim() || null : null);
			return put<SubcontractorDetail>(`subcontractors/${id}`, {
				name: v.name, trade: text("trade"), email: text("email"), phone: text("phone"), notes: text("notes"),
				contactId: text("contactId"), supplierId: text("supplierId"), isActive: !!v.isActive,
				notifyByEmail: !!v.notifyByEmail, version: item?.version,
			});
		},
	});
}

/** Einmalpasswort und Einladung anzeigen (nur jetzt sichtbar). */
function showAccess(created: SubcontractorAccountCreated, title: string): void {
	const mail = created.emailed
		? `Die Einladung mit den Zugangsdaten wurde an ${created.account.email ?? "die E-Mail-Adresse"} gesendet.`
		: "Es wurde keine E-Mail gesendet (kein E-Mail-Konto eingerichtet oder Versand der Zugangsdaten abgeschaltet). Bitte geben Sie die Daten sicher weiter.";
	MessageBox.information(`${mail}\n\nAnmeldung: ${created.portalUrl}\nBenutzername: ${created.account.userName}\nEinmalpasswort: ${created.oneTimePassword}\n\n`
		+ "Das Einmalpasswort ist nur jetzt sichtbar. Bei der ersten Anmeldung vergibt der Subunternehmer ein eigenes Passwort. "
		+ "Das Portal steht auch in der App EstrichONE zur Verfügung.", { title });
}

/** Zugang (Benutzerkonto mit Rolle Subunternehmer) anlegen und einladen. */
export async function createAccount(firm: SubcontractorDetail): Promise<boolean> {
	const created = await openForm<SubcontractorAccountCreated>({
		title: "Zugang anlegen und einladen", width: "36rem",
		intro: "Der Zugang sieht nur Baustellen, die Sie dieser Firma freigeben. Er zählt nicht als Mitarbeiter (Planung, Personal, Verzeichnis).",
		initial: { email: firm.email ?? "" },
		fields: [
			{ key: "displayName", label: "Name", required: true, maxLength: 200, placeholder: "z. B. Vor- und Nachname des Bauleiters" },
			{ key: "email", label: "E-Mail", type: "email", required: true, maxLength: 320, help: "An diese Adresse geht die Einladung; sie ist auch der Anmeldename." },
		],
		submitText: "Anlegen und einladen",
		submit: (v) => post<SubcontractorAccountCreated>(`subcontractors/${firm.id}/accounts`, { displayName: v.displayName, email: v.email }),
	});
	if (created) showAccess(created, "Zugang angelegt");
	return !!created;
}

export async function resetAccount(firm: SubcontractorDetail, userId: string): Promise<void> {
	const created = await post<SubcontractorAccountCreated>(`subcontractors/${firm.id}/accounts/${userId}/reset-password`);
	showAccess(created, "Neues Einmalpasswort");
}

export async function setAccountActive(firm: SubcontractorDetail, userId: string, active: boolean): Promise<void> {
	await post(`subcontractors/${firm.id}/accounts/${userId}/${active ? "activate" : "deactivate"}`);
}

interface DocOption { key: string; text: string; additionalText?: string }

/** Dateien der Bauakte für die Freigabe: freigebbare Dokumente (ohne Pläne und Belege mit Preisen), Zahl der Pläne und Fotos. */
async function bauakteFiles(bauakteId: string): Promise<{ documents: DocOption[]; plans: number; photos: number }> {
	const files = await get<FileResponse[]>(`bauakten/${bauakteId}/files`).catch(() => [] as FileResponse[]);
	const superseded = new Set(files.map((f) => f.previousVersionId).filter(Boolean));
	const current = files.filter((f) => f.state === "stored" && !superseded.has(f.id));
	return {
		documents: current.filter((f) => f.kind === "document" && shareableDocument(f.category) && f.category !== "plan")
			.map((f) => ({ key: f.id, text: f.originalName, additionalText: f.folder ?? undefined })),
		plans: current.filter((f) => f.kind === "document" && f.category === "plan").length,
		photos: current.filter((f) => f.kind === "photo").length,
	};
}

/** Erklärung der Bereiche einer Freigabe. */
export const AREA_HELP: Record<string, string> = {
	showPlans: "Alle Dokumente der Art „Plan“ in der aktuellen Fassung ansehen und herunterladen.",
	showDocuments: "Nur die unten ausgewählten Dokumente. Angebote, Aufträge und Rechnungen sind wegen der Preise ausgeschlossen.",
	showInfo: "„Hinweise und Zugang“ der Bauakte und Ihr Hinweis an den Subunternehmer.",
	showAppointments: "Termine dieser Freigabe, auch als Kalenderdatei.",
	showPhotos: "Fotos der Bauakte (ohne Uploads anderer Subunternehmer).",
	allowUpload: "Der Subunternehmer darf Fotos und Dokumente hochladen. Sie liegen in der Bauakte im Ordner des Subunternehmers.",
	allowMessages: "Der Subunternehmer schreibt Rückmeldungen an das Büro, Sie antworten hier.",
};

/**
 * Bauakte für einen Subunternehmer freigeben bzw. Freigabe ändern: Zeitraum, Bereiche als Schalter mit Erklärung, einzelne Dokumente,
 * Hinweis, daneben „So sieht der Subunternehmer die Baustelle“. Aus der Bauakte (bauakteId) wird der Subunternehmer gewählt, aus der
 * Verwaltung (firmId) die Bauakte.
 */
export async function editShare(options: { share?: SubcontractorShare; firmId?: string; bauakteId?: string; bauakteTitle?: string }):
	Promise<SubcontractorShare | null> {
	const share = options.share;
	const firms = !share && !options.firmId ? (await get<SubcontractorListItem[]>("subcontractors")).filter((f) => f.isActive) : [];
	if (!share && !options.firmId && firms.length === 0) {
		MessageBox.information("Bitte legen Sie zuerst unter Verwaltung › Subunternehmer einen Subunternehmer an.", { title: "Kein Subunternehmer" });
		return null;
	}
	let bauakteId = share?.bauakteId ?? options.bauakteId ?? "";
	let info = bauakteId ? await bauakteFiles(bauakteId) : { documents: [] as DocOption[], plans: 0, photos: 0 };
	const values: Record<string, unknown> = share ? { ...share } : {
		showPlans: true, showDocuments: false, showInfo: true, showAppointments: true, showPhotos: false, allowUpload: true, allowMessages: true,
		documentFileIds: [], subcontractorId: firms[0]?.id, validFrom: null, validUntil: null, info: "",
	};

	return new Promise((resolve) => {
		let result: SubcontractorShare | null = null;
		const error = new MessageStrip({ type: "Error", showIcon: true, visible: false }).addStyleClass("sapUiSmallMarginBottom");
		const left = new VBox({ renderType: "Bare" }).addStyleClass("eoShareForm");
		const summary = new VBox({ renderType: "Bare" }).addStyleClass("eoSharePreview");
		const docs = new MultiComboBox({ width: "100%", placeholder: "Dokumente auswählen", showSelectAll: false,
			selectionFinish: () => { values.documentFileIds = docs.getSelectedKeys(); refresh(); } });
		const fillDocs = () => {
			docs.removeAllItems();
			for (const d of info.documents) docs.addItem(new ListItem({ key: d.key, text: d.text, additionalText: d.additionalText }));
			docs.setSelectedKeys((values.documentFileIds as string[]) ?? []);
			docs.setPlaceholder(info.documents.length ? "Dokumente auswählen" : "Keine freigebbaren Dokumente");
		};
		fillDocs();

		if (share) {
			left.addItem(new Title({ text: `${share.subcontractorName}: ${[share.bauakteNumber, share.bauakteTitle].filter(Boolean).join(" ")}`, level: "H3", wrapping: true })
				.addStyleClass("sapUiSmallMarginBottom"));
		} else if (options.firmId) {
			const picker = bauakteInput(`shareBauakte${Date.now()}`, null, undefined, (v) => {
				bauakteId = v ?? "";
				if (!bauakteId) return;
				void bauakteFiles(bauakteId).then((loaded) => { info = loaded; fillDocs(); refresh(); });
			});
			left.addItem(new Label({ text: "Bauakte", required: true, labelFor: picker.control }));
			left.addItem(picker.control);
		} else {
			const select = new Select({ width: "100%", selectedKey: String(values.subcontractorId ?? ""), change: () => { values.subcontractorId = select.getSelectedKey(); refresh(); },
				items: firms.map((f) => new Item({ key: f.id, text: f.trade ? `${f.name} (${f.trade})` : f.name })) });
			left.addItem(new Label({ text: "Subunternehmer", required: true, labelFor: select }));
			left.addItem(select);
		}

		const from = new DatePicker({ value: (values.validFrom as string) ?? "", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", placeholder: "ab sofort",
			change: () => { values.validFrom = from.getValue() || null; refresh(); } });
		const until = new DatePicker({ value: (values.validUntil as string) ?? "", valueFormat: "yyyy-MM-dd", displayFormat: "dd.MM.yyyy", placeholder: "unbefristet",
			change: () => { values.validUntil = until.getValue() || null; refresh(); } });
		left.addItem(new Title({ text: "Zeitraum", level: "H4" }).addStyleClass("sapUiSmallMarginTop"));
		left.addItem(new HBox({ renderType: "Bare", wrap: "Wrap", items: [
			new VBox({ items: [new Label({ text: "Freigabe ab", labelFor: from }), from] }).addStyleClass("eoShareDate"),
			new VBox({ items: [new Label({ text: "Freigabe bis", labelFor: until }), until] }).addStyleClass("eoShareDate"),
		] }).addStyleClass("eoShareDates"));
		left.addItem(new Text({ text: "Außerhalb des Zeitraums sieht der Subunternehmer die Baustelle nicht." }).addStyleClass("eoHelpText"));

		left.addItem(new Title({ text: "Was der Subunternehmer sieht und darf", level: "H4" }).addStyleClass("sapUiSmallMarginTop"));
		for (const area of SHARE_AREAS) {
			const sw = new Switch({ state: values[area.key] === true, customTextOn: " ", customTextOff: " ",
				change: () => { values[area.key] = sw.getState(); refresh(); } }).data("area", area.key, true);
			left.addItem(new HBox({ alignItems: "Start", justifyContent: "SpaceBetween", renderType: "Bare", items: [
				new VBox({ renderType: "Bare", items: [new Label({ text: area.label, labelFor: sw, design: "Bold" }), new Text({ text: AREA_HELP[area.key] ?? "" }).addStyleClass("eoHelpText")] }),
				sw,
			] }).addStyleClass("eoShareArea"));
			if (area.key === "showDocuments") left.addItem(new VBox({ renderType: "Bare", items: [docs] }).addStyleClass("eoShareDocs"));
		}
		const note = new TextArea({ value: String(values.info ?? ""), rows: 3, width: "100%", maxLength: 3000, growing: true,
			placeholder: "z. B. Leistungsumfang, Besonderheiten, Ansprechpartner. Erscheint unter „Infos und Hinweise“.",
			liveChange: () => { values.info = note.getValue(); refresh(); } });
		left.addItem(new Label({ text: "Hinweis an den Subunternehmer", labelFor: note }).addStyleClass("sapUiSmallMarginTop"));
		left.addItem(note);

		const refresh = () => {
			docs.setEnabled(values.showDocuments === true);
			summary.destroyItems();
			summary.addItem(new Title({ text: "So sieht der Subunternehmer die Baustelle", level: "H4", wrapping: true }));
			const firmName = share?.subcontractorName ?? firms.find((f) => f.id === values.subcontractorId)?.name;
			if (firmName) summary.addItem(new Text({ text: firmName }).addStyleClass("eoMuted"));
			const lines: { icon: string; text: string; on: boolean }[] = [
				{ icon: "sap-icon://date-time", text: `Zeitraum: ${periodText((values.validFrom as string) || null, (values.validUntil as string) || null)}`, on: true },
				{ icon: "sap-icon://map", text: "Adresse, Karte und Route", on: true },
				{ icon: "sap-icon://person-placeholder", text: "Bauleitung und Ansprechpartner mit Telefon", on: true },
				{ icon: "sap-icon://pdf-attachment", text: bauakteId ? `Pläne (${info.plans})` : "Pläne", on: values.showPlans === true },
				{ icon: "sap-icon://documents", text: `Dokumente (${((values.documentFileIds as string[]) ?? []).length} ausgewählt)`, on: values.showDocuments === true },
				{ icon: "sap-icon://message-information", text: values.info ? "Infos und Hinweise mit Ihrem Hinweis" : "Infos und Hinweise", on: values.showInfo === true },
				{ icon: "sap-icon://appointment-2", text: "Termine und Kalenderdatei", on: values.showAppointments === true },
				{ icon: "sap-icon://camera", text: bauakteId ? `Fotos (${info.photos})` : "Fotos", on: values.showPhotos === true },
				{ icon: "sap-icon://upload", text: "Fotos und Dokumente hochladen", on: values.allowUpload === true },
				{ icon: "sap-icon://post", text: "Nachrichten an das Büro", on: values.allowMessages === true },
			];
			for (const l of lines) {
				summary.addItem(new HBox({ alignItems: "Center", renderType: "Bare", items: [
					new Icon({ src: l.on ? l.icon : "sap-icon://hide", color: l.on ? "Default" : "NonInteractive" }).addStyleClass("eoSharePreviewIcon"),
					new Text({ text: l.on ? l.text : `${l.text}: nicht sichtbar` }).addStyleClass(l.on ? "eoSharePreviewOn" : "eoSharePreviewOff"),
				] }).addStyleClass("eoSharePreviewLine"));
			}
			summary.addItem(new Text({ text: "Nie sichtbar: Preise, Belege, Kundendaten, interne Notizen und andere Bauakten." }).addStyleClass("eoHelpText sapUiSmallMarginTop"));
			if (share) {
				summary.addItem(new Button({ text: "Vollständige Vorschau", icon: "sap-icon://show", type: "Transparent", press: () => void openSharePreview(share) })
					.addStyleClass("sapUiSmallMarginTop"));
			}
		};
		refresh();

		const dialog = new Dialog({
			title: share ? "Freigabe bearbeiten" : "Für Subunternehmer freigeben", contentWidth: "60rem", resizable: true, draggable: true,
			content: [new VBox({ renderType: "Bare", items: [error, new FlexBox({ wrap: "Wrap", renderType: "Bare", items: [left, summary] }).addStyleClass("eoShareLayout")] })
				.addStyleClass("sapUiSmallMargin")],
			beginButton: new Button({ text: share ? "Speichern" : "Freigeben", type: "Emphasized", press: async () => {
				error.setVisible(false);
				const target = share?.bauakteId ?? options.bauakteId ?? bauakteId;
				if (!target) {
					error.setText("Bitte wählen Sie eine Bauakte.").setVisible(true);
					return;
				}
				if (values.validFrom && values.validUntil && String(values.validUntil) < String(values.validFrom)) {
					error.setText("Das Ende der Freigabe liegt vor dem Beginn.").setVisible(true);
					return;
				}
				dialog.setBusy(true);
				try {
					result = await put<SubcontractorShare>(`subcontractors/shares/${share?.id ?? uuidv7()}`, {
						subcontractorId: share?.subcontractorId ?? options.firmId ?? values.subcontractorId, bauakteId: target,
						validFrom: values.validFrom || null, validUntil: values.validUntil || null,
						...Object.fromEntries(SHARE_AREAS.map((a) => [a.key, values[a.key] === true])),
						info: values.info ? String(values.info) : null,
						documentFileIds: values.showDocuments === true ? (values.documentFileIds as string[]) ?? [] : [],
						version: share?.version,
					});
					dialog.close();
				} catch (e) {
					error.setText(problemMessage(e)).setVisible(true);
				} finally {
					dialog.setBusy(false);
				}
			} }),
			endButton: new Button({ text: "Abbrechen", press: () => dialog.close() }),
			afterClose: () => { dialog.destroy(); resolve(result); },
		}).addStyleClass("eoShareDialog");
		dialog.open();
	});
}

/** „So sieht der Subunternehmer die Baustelle“: die Baustelle mit den Augen des Subunternehmers (Inhalte vom Server). */
export async function openSharePreview(share: SubcontractorShare): Promise<void> {
	const d = await get<PortalSiteDetail>(`subcontractors/shares/${share.id}/preview`);
	const box = new VBox({ renderType: "Bare" }).addStyleClass("sapUiSmallMargin eoSharePreviewFull");
	box.addItem(new Title({ text: [d.site.number, d.site.title].filter(Boolean).join(" "), level: "H2", wrapping: true }));
	box.addItem(new Text({ text: `${siteAddress(d.site) || "Adresse folgt"}. Freigabe: ${periodText(d.site.validFrom, d.site.validUntil)}` }).addStyleClass("eoMuted"));
	const section = (title: string, lines: string[], empty: string) => {
		box.addItem(new Title({ text: title, level: "H4" }).addStyleClass("sapUiSmallMarginTop"));
		box.addItem(new Text({ text: lines.length ? lines.join("\n") : empty, renderWhitespace: true }));
	};
	section("Ansprechpartner", d.contacts.map((c) => `${c.role}: ${c.name}${c.phone ? `, ${c.phone}` : ""}`), "keine");
	if (d.site.areas.info) section("Infos und Hinweise", [d.info, d.siteNotes].filter((x): x is string => !!x), "keine Hinweise");
	if (d.site.areas.appointments) section("Termine", d.appointments.map((a) => `${appointmentText(a)}: ${a.title}`), "keine Termine");
	if (d.site.areas.plans) section("Pläne", d.plans.map((f) => f.name), "keine Pläne");
	if (d.site.areas.documents) section("Dokumente", d.documents.map((f) => f.name), "keine Dokumente");
	if (d.site.areas.photos) section("Fotos", d.photos.length ? [`${d.photos.length} Fotos`] : [], "keine Fotos");
	section("Uploads des Subunternehmers", d.uploads.map((f) => f.name), "keine");
	const dialog = new Dialog({
		title: `Vorschau: ${share.subcontractorName}`, contentWidth: "40rem", resizable: true, draggable: true,
		content: [new MessageStrip({ text: "So sieht der Subunternehmer diese Baustelle heute im Portal und in der App.", type: "Information", showIcon: true })
			.addStyleClass("sapUiSmallMargin"), box],
		endButton: new Button({ text: "Schließen", press: () => dialog.close() }),
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}

/** Freigabe beenden (mit Rückfrage). */
export async function endShare(share: SubcontractorShare): Promise<boolean> {
	const ok = await new Promise<boolean>((resolve) => MessageBox.confirm(
		`Freigabe für „${share.subcontractorName}“ beenden? Der Subunternehmer sieht die Baustelle danach nicht mehr. Seine Uploads bleiben in der Bauakte.`,
		{ title: "Freigabe beenden", actions: ["Beenden", MessageBox.Action.CANCEL], emphasizedAction: "Beenden", onClose: (a: unknown) => resolve(a === "Beenden") }));
	if (!ok) return false;
	await del(`subcontractors/shares/${share.id}`);
	return true;
}

/** Termine einer Freigabe: Liste mit Anlegen, Ändern und Löschen. */
export function openAppointments(share: SubcontractorShare, changed: () => void): void {
	let items = [...share.appointments];
	const table = new Table({ noDataText: "Noch keine Termine.", columns: [
		new Column({ header: new Text({ text: "Termin" }) }), new Column({ header: new Text({ text: "Bezeichnung" }) }),
		new Column({ header: new Text({ text: "" }), hAlign: "End", width: "6rem" }),
	] });
	const render = () => {
		table.removeAllItems();
		for (const a of items) {
			table.addItem(new ColumnListItem({ cells: [
				new Text({ text: appointmentText(a) }),
				new Text({ text: a.note ? `${a.title}\n${a.note}` : a.title }),
				new VBox({ renderType: "Bare", items: [
					new Button({ icon: "sap-icon://edit", type: "Transparent", tooltip: "Termin bearbeiten", press: () => void edit(a) }),
					new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: "Termin löschen", press: () => void remove(a) }),
				] }),
			] }));
		}
	};
	const edit = async (a: SubcontractorAppointment | null) => {
		const saved = await openForm<SubcontractorAppointment>({
			title: a ? "Termin bearbeiten" : "Termin anlegen", width: "34rem", initial: a ? { ...a } : {},
			fields: [
				{ key: "date", label: "Datum", type: "date", required: true },
				{ key: "endDate", label: "Bis (mehrtägig)", type: "date" },
				{ key: "startTime", label: "Beginn", type: "time" },
				{ key: "endTime", label: "Ende", type: "time" },
				{ key: "title", label: "Bezeichnung", required: true, maxLength: 200, placeholder: "z. B. Fliesen Bad EG" },
				{ key: "note", label: "Hinweis", type: "textarea", rows: 2, maxLength: 2000 },
			],
			submit: (v) => put<SubcontractorAppointment>(`subcontractors/shares/${share.id}/appointments/${a?.id ?? uuidv7()}`, {
				date: v.date, endDate: v.endDate || null, startTime: v.startTime || null, endTime: v.endTime || null, title: v.title, note: v.note || null,
			}),
		});
		if (saved) {
			items = [...items.filter((x) => x.id !== saved.id), saved].sort((x, y) => x.date.localeCompare(y.date));
			render();
			changed();
		}
	};
	const remove = async (a: SubcontractorAppointment) => {
		try {
			await del(`subcontractors/shares/${share.id}/appointments/${a.id}`);
			items = items.filter((x) => x.id !== a.id);
			render();
			changed();
		} catch (error) {
			MessageBox.error(problemMessage(error));
		}
	};
	render();
	const dialog = new Dialog({
		title: `Termine: ${share.subcontractorName}`, contentWidth: "40rem", resizable: true, draggable: true,
		content: [new MessageStrip({ text: share.showAppointments ? "Termine erscheinen im Portal und in der App des Subunternehmers."
			: "Der Bereich „Termine“ ist für diese Freigabe aus; die Termine sind im Portal nicht sichtbar.", type: share.showAppointments ? "Information" : "Warning",
		showIcon: true }).addStyleClass("sapUiSmallMargin"), table],
		buttons: [new Button({ text: "Termin anlegen", icon: "sap-icon://add", type: "Emphasized", press: () => void edit(null) }),
			new Button({ text: "Schließen", press: () => dialog.close() })],
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}

/** Rückmeldungen einer Freigabe lesen (markiert sie gelesen) und beantworten. */
export async function openMessages(share: SubcontractorShare, changed: () => void): Promise<void> {
	let messages = await get<SubcontractorMessage[]>(`subcontractors/shares/${share.id}/messages`);
	changed();
	const list = new List({ noDataText: "Noch keine Nachrichten.", showSeparators: "Inner" });
	const render = () => {
		list.removeAllItems();
		for (const m of messages) {
			list.addItem(new FeedListItem({ sender: m.fromOffice ? `${m.authorName} (Büro)` : `${m.authorName} (${share.subcontractorName})`,
				text: m.text, timestamp: new Date(m.createdAt).toLocaleString("de-DE", { dateStyle: "short", timeStyle: "short" }), showIcon: false }));
		}
	};
	const reply = new TextArea({ width: "100%", rows: 3, maxLength: 4000, placeholder: "Antwort an den Subunternehmer", enabled: share.allowMessages });
	render();
	const dialog = new Dialog({
		title: `Nachrichten: ${share.subcontractorName}`, contentWidth: "40rem", resizable: true, draggable: true,
		content: [list, new VBox({ items: [reply] }).addStyleClass("sapUiSmallMargin")],
		buttons: [
			new Button({ text: "Antworten", type: "Emphasized", enabled: share.allowMessages, press: async () => {
				if (!reply.getValue().trim()) return;
				try {
					messages = await post<SubcontractorMessage[]>(`subcontractors/shares/${share.id}/messages`, { text: reply.getValue() });
					reply.setValue("");
					render();
				} catch (error) {
					MessageBox.error(problemMessage(error));
				}
			} }),
			new Button({ text: "Schließen", press: () => dialog.close() }),
		],
		afterClose: () => dialog.destroy(),
	});
	dialog.open();
}
