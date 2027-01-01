import BaseController from "../BaseController";
import type Event from "sap/ui/base/Event";
import type Control from "sap/ui/core/Control";
import Filter from "sap/ui/model/Filter";
import FilterOperator from "sap/ui/model/FilterOperator";
import type ListBinding from "sap/ui/model/ListBinding";
import type Table from "sap/m/Table";
import { api, get, post, postForBlob, put } from "../../util/api";
import MessageBox from "sap/m/MessageBox";
import { openForm } from "../../util/forms";
import type { RoleResponse, UserListItem, UserWithPassword } from "../../util/models";
import { accountRisks, accountRiskTexts } from "../../util/accountRisks";
import { clientText, lastSeenText, onlineSummary } from "../../util/userActivity";
import { isLocked, lockedSummary, lockedUntilText, lockReasonText, userState, type UserState } from "../../util/userLock";
import MessageStrip from "sap/m/MessageStrip";
import Button from "sap/m/Button";
import type Dialog from "sap/m/Dialog";

/** Rolle der Portalkonten (Subunternehmerportal), nicht frei vergebbar. */
const SUBCONTRACTOR_ROLE = "01a00000-0000-7000-8000-000000000005";

/** Verwaltung › Benutzer: Einmalpasswort und Zwangswechsel, keine Passwörter per E-Mail. @namespace estrichone.controller.admin */
export default class Users extends BaseController {
	private roles: RoleResponse[] = [];
	private query = "";
	private timer: ReturnType<typeof setInterval> | undefined;

	onInit(): void {
		this.local({ items: [], busy: false, onlineText: "", oneTime: null, stateFilter: "all" });
	}

	onRouteMatched(): void {
		void this.load();
		// „Jetzt online“ bleibt aktuell, solange die Liste offen ist.
		clearInterval(this.timer);
		this.timer = setInterval(() => { if (this.getView()?.getDomRef()) void this.refreshActivity(); else clearInterval(this.timer); }, 60_000);
		void get("chat/admin/settings").then(() => this.model().setProperty("/chatAdmin", true)).catch(() => this.model().setProperty("/chatAdmin", false));
	}

	onExit(): void { clearInterval(this.timer); }

	/** Nur die Spalte „Zuletzt online“ nachführen: Markierung, Suche und Scrollstand bleiben, Fehler stören nicht. */
	private async refreshActivity(): Promise<void> {
		const users = await get<UserListItem[]>("users").catch(() => null);
		if (!users) return;
		const byId = new Map(users.map((u) => [u.id, u]));
		const items = (this.model().getProperty("/items") ?? []) as UserListItem[];
		this.model().setProperty("/items", items.map((i) => ({ ...i, ...this.activity(byId.get(i.id) ?? i) })));
		this.model().setProperty("/onlineText", onlineSummary(users));
	}

	private activity(u: UserListItem) {
		return { isOnline: u.isOnline, lastSeenAt: u.lastSeenAt, seenText: lastSeenText(u), clientText: clientText(u) };
	}

	private async load(): Promise<void> {
		this.model().setProperty("/busy", true);
		const [users, roles] = await Promise.all([
			this.run(() => get<UserListItem[]>("users")),
			this.run(() => get<RoleResponse[]>("access/roles")),
		]);
		this.roles = roles ?? [];
		const name = (id: string) => this.roles.find((r) => r.id === id)?.name ?? "?";
		const now = new Date();
		this.model().setProperty("/items", (users ?? []).map((u) => {
			const locked = isLocked(u, now);
			return {
				...u, ...this.activity(u), roleText: u.roleIds.map(name).join(", ") || "–", state: userState(u, now), locked,
				lockText: locked ? lockedUntilText(u.lockedUntil!, now) : "", lockReasonText: locked ? lockReasonText(u) : "",
			};
		}));
		this.model().setProperty("/busy", false);
		this.applyFilters();
		const list = users ?? [];
		this.model().setProperty("/onlineText", onlineSummary(list));
		const active = list.filter((u) => u.isActive).length;
		const inactive = list.length - active;
		const locked = list.filter((u) => isLocked(u, now)).length;
		this.statusLine([
			locked > 0 && { text: `${lockedSummary(locked)}. Mit „Entsperren“ ist die Anmeldung sofort wieder möglich.`, level: "warning" },
			inactive > 0 && { text: `${inactive} ${inactive === 1 ? "Konto deaktiviert" : "Konten deaktiviert"}`, level: "info" },
			...accountRiskTexts(accountRisks(list, this.roles, now)).map((text) => ({ text, level: "info" as const })),
		], `${active} ${active === 1 ? "aktives Konto" : "aktive Konten"}, ${list.filter((u) => u.twoFactorEnabled).length} mit Zwei-Faktor-Anmeldung`);
	}

	/** Suche und Statusfilter (Alle, Jetzt online, Aktiv, Gesperrt, Deaktiviert) gemeinsam anwenden. */
	private applyFilters(): void {
		const binding = (this.byId("table") as Table | undefined)?.getBinding("items") as ListBinding | undefined;
		if (!binding) return;
		const filters: Filter[] = [];
		const q = this.query;
		if (q) filters.push(new Filter({ filters: ["displayName", "userName", "email"].map((p) => new Filter(p, FilterOperator.Contains, q)), and: false }));
		const state = String(this.model().getProperty("/stateFilter") ?? "all") as UserState | "all" | "online";
		if (state === "online") filters.push(new Filter("isOnline", FilterOperator.EQ, true));
		else if (state !== "all") filters.push(new Filter("state", FilterOperator.EQ, state));
		binding.filter(filters.length ? [new Filter({ filters, and: true })] : []);
	}

	onStateFilter(): void { this.applyFilters(); }

	private row(e: Event): UserListItem {
		return (e.getSource() as Control).getBindingContext("view")?.getObject() as UserListItem;
	}

	onSearch(e: Event): void {
		this.query = String(e.getParameter("newValue" as never) ?? "").trim();
		this.applyFilters();
	}

	async onCopy(): Promise<void> {
		const pw = String(this.model().getProperty("/oneTime/oneTimePassword") ?? "");
		try { await navigator.clipboard.writeText(pw); this.toast("Kopiert"); } catch { this.toast("Kopieren nicht möglich. Bitte markieren und manuell kopieren."); }
	}

	/** Zugangsbrief nach DIN 5008 mit dem gerade vergebenen Einmalpasswort (neuer Tab). */
	async onLetter(): Promise<void> {
		const one = this.model().getProperty("/oneTime") as UserWithPassword & { reset?: boolean } | null;
		if (!one) return;
		try {
			const blob = await postForBlob(`users/${one.user.id}/access-letter`, { password: one.oneTimePassword, reset: one.reset === true });
			const url = URL.createObjectURL(blob);
			const a = document.createElement("a");
			a.href = url;
			a.download = `Zugangsbrief ${one.user.userName}.pdf`;
			a.click();
			setTimeout(() => URL.revokeObjectURL(url), 60_000);
		} catch (error) {
			this.showError(error);
		}
	}

	onCloseOneTime(): void { this.model().setProperty("/oneTime", null); }

	private roleField() {
		// Die Rolle „Subunternehmer“ vergibt nur das Subunternehmerportal (Verwaltung › Subunternehmer).
		return { key: "roleIds", label: "Rollen", type: "multi" as const, options: this.roles.filter((r) => r.id !== SUBCONTRACTOR_ROLE)
			.map((r) => ({ key: r.id, text: r.name, additionalText: r.description ?? "" })) };
	}

	private async ensureRoles(): Promise<void> {
		if (this.roles.length === 0) this.roles = (await this.run(() => get<RoleResponse[]>("access/roles"))) ?? [];
	}

	async onNew(): Promise<void> {
		await this.ensureRoles();
		const result = await openForm<UserWithPassword>({
			title: "Benutzer anlegen", submitText: "Anlegen", initial: { roleIds: [] },
			fields: [
				{ key: "displayName", label: "Name", required: true, maxLength: 200 },
				{ key: "userName", label: "Anmeldename", required: true, maxLength: 100, help: "Für Mitarbeiter ohne E-Mail-Adresse, z. B. „m.huber“." },
				{ key: "email", label: "E-Mail (optional)", type: "email" },
				{ key: "phone", label: "Telefon (optional)" },
				this.roleField(),
			],
			submit: (v) => post<UserWithPassword>("users", {
				displayName: String(v.displayName).trim(), userName: String(v.userName).trim(),
				email: v.email || null, phone: v.phone || null, roleIds: v.roleIds ?? [],
			}),
		});
		if (result) { this.model().setProperty("/oneTime", { ...result, reset: true }); void this.load(); }
	}

	async onEdit(e: Event): Promise<void> {
		const u = this.row(e);
		await this.ensureRoles();
		const locked = isLocked(u);
		const ok = await openForm<boolean>({
			title: "Benutzer bearbeiten", submitText: "Speichern",
			extra: locked ? () => [this.lockStrip(u)] : undefined,
			leftButton: locked ? (dialog) => new Button({
				text: "Entsperren", icon: "sap-icon://unlocked", tooltip: "Sperre nach Fehlversuchen sofort aufheben",
				press: () => void this.unlock(u, dialog),
			}) : undefined,
			initial: { displayName: u.displayName, userName: u.userName, email: u.email ?? "", phone: u.phone ?? "", roleIds: u.roleIds },
			fields: [
				{ key: "displayName", label: "Name", required: true, maxLength: 200 },
				{ key: "userName", label: "Anmeldename", editable: false },
				{ key: "email", label: "E-Mail (optional)", type: "email" },
				{ key: "phone", label: "Telefon (optional)" },
				...(u.isPortalUser ? [{ key: "portalInfo", type: "info" as const,
					help: "Zugang zum Subunternehmerportal: Rolle „Subunternehmer“, Freigaben unter Verwaltung › Subunternehmer." }] : [this.roleField()]),
			],
			submit: async (v) => {
				await put(`users/${u.id}`, { displayName: String(v.displayName).trim(), email: v.email || null, phone: v.phone || null });
				if (!u.isPortalUser) await put(`access/users/${u.id}/roles`, { roleIds: v.roleIds ?? [] });
				return true;
			},
		});
		if (ok) { this.toast("Benutzer gespeichert"); void this.load(); }
	}

	async onReset(e: Event): Promise<void> {
		const u = this.row(e);
		if (!(await this.confirm("Alle Sitzungen der Person werden beendet. Sie erhalten ein Einmalpasswort zum Weitergeben.",
			{ title: `Passwort von ${u.displayName} zurücksetzen?`, action: "Zurücksetzen" }))) return;
		const result = await this.run(() => post<UserWithPassword>(`users/${u.id}/reset-password`));
		if (result) { this.model().setProperty("/oneTime", { ...result, reset: true }); void this.load(); }
	}

	/** Handy verloren: Zwei-Faktor-Anmeldung entfernen; die Person meldet sich mit Passwort an und richtet sie neu ein. */
	async onResetTwoFactor(e: Event): Promise<void> {
		const u = this.row(e);
		if (!(await this.confirm("Die Person wird auf allen Geräten abgemeldet und kann sich danach nur mit dem Passwort anmelden, bis sie die Zwei-Faktor-Anmeldung neu einrichtet. Nur nach sicherer Prüfung der Identität (z. B. persönlich oder per Rückruf).",
			{ title: `Zwei-Faktor-Anmeldung von ${u.displayName} zurücksetzen?`, action: "Zurücksetzen", danger: true }))) return;
		await this.run(() => post(`users/${u.id}/two-factor/reset`), "Zwei-Faktor-Anmeldung zurückgesetzt");
		void this.load();
	}

	/** Bewusst abschalten (z. B. Austritt): bleibt aus, bis jemand „Aktivieren“ wählt. */
	async onDeactivate(e: Event): Promise<void> {
		const u = this.row(e);
		if (!(await this.confirm("Die Person wird sofort auf allen Geräten abgemeldet und kann sich erst wieder anmelden, wenn das Konto aktiviert wird.",
			{ title: `${u.displayName} deaktivieren?`, action: "Deaktivieren", danger: true }))) return;
		await this.run(() => post(`users/${u.id}/deactivate`), "Benutzer deaktiviert");
		void this.load();
	}

	async onActivate(e: Event): Promise<void> {
		await this.run(() => post(`users/${this.row(e).id}/activate`), "Benutzer aktiviert");
		void this.load();
	}

	/** Automatische Sperre nach Fehlversuchen sofort aufheben (Liste). */
	async onUnlockLogin(e: Event): Promise<void> {
		await this.unlock(this.row(e));
	}

	private lockStrip(u: UserListItem): MessageStrip {
		const strip = new MessageStrip({
			type: "Warning", showIcon: true,
			text: `${lockedUntilText(u.lockedUntil!)}. Grund: ${lockReasonText(u)}. Nach Ablauf der Sperrzeit ist die Anmeldung automatisch wieder möglich.`,
		});
		strip.addStyleClass("sapUiSmallMarginTop");
		return strip;
	}

	private async unlock(u: UserListItem, dialog?: Dialog): Promise<void> {
		if (!(await this.confirm(`${lockReasonText(u)}. Die Sperre und der Zähler der Fehlversuche werden sofort zurückgesetzt; ${u.displayName} kann sich danach direkt wieder anmelden. Bitte nur, wenn die Fehlversuche von der Person selbst stammen.`,
			{ title: `${u.displayName} entsperren?`, action: "Entsperren" }))) return;
		const result = await this.run(() => post<UserListItem>(`users/${u.id}/unlock`), `${u.displayName} entsperrt`);
		if (result) {
			dialog?.close();
			void this.load();
		}
	}

	/** Betroffenenrechte: Chatdaten einer Person als JSON ausgeben oder vollständig löschen (Audit ohne Inhalte). */
	async onChatData(e: Event): Promise<void> {
		const u = this.row(e);
		const action = await new Promise<string>((resolve) => {
			MessageBox.show(`Chatdaten von ${u.displayName}: Auskunft (Art. 15 DSGVO) als JSON-Datei oder Löschung aller Nachrichten, Einzelchats und Mitgliedschaften (Art. 17 DSGVO).`, {
				title: "Chatdaten", actions: ["Exportieren", "Alles löschen", MessageBox.Action.CANCEL], emphasizedAction: "Exportieren",
				onClose: (a: string) => resolve(a),
			});
		});
		if (action === "Exportieren") {
			const data = await this.run(() => get<unknown>(`chat/admin/users/${u.id}/export`));
			if (!data) return;
			const url = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: "application/json" }));
			const a = Object.assign(document.createElement("a"), { href: url, download: `chatdaten-${u.userName}-${new Date().toISOString().slice(0, 10)}.json` });
			a.click();
			setTimeout(() => URL.revokeObjectURL(url), 10_000);
		} else if (action === "Alles löschen") {
			if (!(await this.confirm("Alle Nachrichten der Person, ihre Einzelchats und Gruppenmitgliedschaften werden endgültig gelöscht.",
				{ title: `Chatdaten von ${u.displayName} löschen?`, action: "Endgültig löschen", danger: true }))) return;
			const result = await this.run(() => api<{ deletedMessages: number; removedMemberships: number }>(`chat/admin/users/${u.id}/messages`, { method: "DELETE" }));
			if (result) this.toast(`${result.deletedMessages} Nachrichten und ${result.removedMemberships} Mitgliedschaften gelöscht`);
		}
	}
}
