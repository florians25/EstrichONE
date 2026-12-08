import BaseController from "../BaseController";
import Table from "sap/m/Table";
import Column from "sap/m/Column";
import ColumnListItem from "sap/m/ColumnListItem";
import GroupHeaderListItem from "sap/m/GroupHeaderListItem";
import CheckBox from "sap/m/CheckBox";
import Text from "sap/m/Text";
import Label from "sap/m/Label";
import VBox from "sap/m/VBox";
import HBox from "sap/m/HBox";
import Button from "sap/m/Button";
import type Control from "sap/ui/core/Control";
import { del, get, put } from "../../util/api";
import { openForm } from "../../util/forms";
import { uuidv7 } from "../../util/ids";
import type { RoleResponse } from "../../util/models";
import {
	groupPermissions, groupState, matchesPermission, permissionLabel, startHelp, startOptions, startPermissions,
	type PermissionGroupInfo, type PermissionInfo, type RoleTemplate,
} from "../../util/roles";

/**
 * Verwaltung › Rollen und Rechte: Rechtematrix (Zeilen Rechte nach Bereich mit kurzem Namen und Erklärung, Spalten
 * Rollen), je Bereich ein Schalter „ganzer Bereich“, eigene Rollen aus Vorlagen (Bauleitung, Büro, Kolonnenführer,
 * Mitarbeiter Baustelle) oder vorhandenen Rollen anlegen, umbenennen und löschen. Gespeichert wird je geänderter Rolle.
 * @namespace estrichone.controller.admin
 */
export default class Roles extends BaseController {
	private roles: RoleResponse[] = [];
	private catalog: PermissionInfo[] = [];
	private groups: PermissionGroupInfo[] = [];
	private templates: RoleTemplate[] = [];
	private draft = new Map<string, Set<string>>();
	/** Kästchen der Matrix, damit ein Klick nur die betroffenen Kästchen nachführt (Scrollstand bleibt). */
	private boxes: { roleId: string; codes: string[]; box: CheckBox }[] = [];

	onInit(): void {
		this.local({ dirty: false, filter: "", group: "", groups: [], canManage: false });
	}

	onRouteMatched(): void {
		this.model().setProperty("/canManage", this.has("roles.manage"));
		void this.load();
	}

	private rolesStatus(): void {
		const changed = this.changedRoles().length;
		const own = this.roles.filter((r) => !r.isSystem).length;
		this.statusLine([changed > 0 && `${changed} ${changed === 1 ? "Rolle geändert" : "Rollen geändert"}. Bitte mit „Änderungen speichern“ übernehmen.`],
			`${this.roles.length} Rollen (${own} eigene), ${this.catalog.length} Rechte`);
	}

	private async load(): Promise<void> {
		const manage = this.has("roles.manage");
		const [roles, catalog, groups, templates] = await Promise.all([
			this.run(() => get<RoleResponse[]>("access/roles")),
			manage ? this.run(() => get<PermissionInfo[]>("access/permissions")) : Promise.resolve(undefined),
			// Ältere Server ohne Bereiche und Vorlagen: Matrix wie bisher.
			manage ? get<PermissionGroupInfo[]>("access/permission-groups").catch(() => []) : Promise.resolve([]),
			manage ? get<RoleTemplate[]>("access/role-templates").catch(() => []) : Promise.resolve([]),
		]);
		this.roles = (roles ?? []).sort((a, b) => Number(b.isSystem) - Number(a.isSystem) || a.name.localeCompare(b.name, "de"));
		this.catalog = catalog ?? [...new Set(this.roles.flatMap((r) => r.permissions))].map((code) => ({ code, group: code.split(".")[0], description: code }));
		this.groups = groups;
		this.templates = templates;
		this.model().setProperty("/groups", [{ key: "", text: "Alle Bereiche" },
			...groupPermissions(this.catalog, this.groups).map((g) => ({ key: g.name, text: g.name }))]);
		this.draft = new Map(this.roles.map((r) => [r.id, new Set(r.permissions)]));
		this.model().setProperty("/dirty", false);
		this.rolesStatus();
		this.render();
	}

	onFilter(): void { this.render(); }

	private render(): void {
		const host = this.byId("matrixHost") as VBox;
		host.destroyItems();
		this.boxes = [];
		const canManage = this.model().getProperty("/canManage") === true;
		const q = String(this.model().getProperty("/filter") ?? "").trim().toLowerCase();
		const table = new Table({ fixedLayout: false, sticky: ["ColumnHeaders"], ariaLabelledBy: [] });
		// Mindestbreite: Rollen-Spalten bleiben lesbar (kein Umbruch mitten in „Standardrolle“); reicht der Platz nicht
		// (z. B. 1280 px mit 150 %), scrollt die Matrix waagerecht in ihrem Bereich, die Seite selbst nicht.
		const minWidth = `${16 + this.roles.length * 8.5}rem`;
		table.addEventDelegate({ onAfterRendering: () => { const dom = table.getDomRef() as HTMLElement | null; if (dom) dom.style.minWidth = minWidth; } });
		host.addStyleClass("eoScrollX");
		table.addColumn(new Column({ width: "16rem", header: new Text({ text: "Recht" }) }));
		for (const role of this.roles) {
			const header = new VBox({ alignItems: "Center", items: [
				new Label({ text: role.name, design: "Bold", wrapping: true, textAlign: "Center" }),
				new Text({ text: role.isSystem ? "Standardrolle" : "eigene Rolle" }).addStyleClass("eoMuted"),
				...(canManage ? [new HBox({ justifyContent: "Center", items: [
					new Button({ icon: "sap-icon://edit", type: "Transparent", tooltip: `${role.name} umbenennen`, press: () => void this.edit(role) }),
					...(role.isSystem ? [] : [new Button({ icon: "sap-icon://delete", type: "Transparent", tooltip: `${role.name} löschen`, press: () => void this.remove(role) })]),
				] })] : []),
			] });
			table.addColumn(new Column({ hAlign: "Center", width: "8.5rem", header }));
		}
		const only = String(this.model().getProperty("/group") ?? "");
		for (const group of groupPermissions(this.catalog, this.groups).filter((g) => !only || g.name === only)) {
			const visible = group.permissions.filter((p) => matchesPermission(p, q));
			if (visible.length === 0) continue;
			table.addItem(new GroupHeaderListItem({ title: group.name, count: `${group.permissions.length} Rechte` }));
			// Erste Zeile je Bereich: kurze Erklärung und ein Schalter je Rolle für den ganzen Bereich.
			const codes = group.permissions.map((p) => p.code);
			const head: Control[] = [new VBox({ items: [
				new Text({ text: "Ganzer Bereich" }).addStyleClass("eoStrong"),
				...(group.description ? [new Text({ text: group.description }).addStyleClass("eoMuted")] : []),
			] })];
			for (const role of this.roles) {
				const admin = role.isSystem && role.name === "Administrator";
				const state = groupState(this.draft.get(role.id) ?? new Set(), codes);
				head.push(this.box(role.id, codes, new CheckBox({
					selected: state !== "none", partiallySelected: state === "some", enabled: canManage && !admin,
					tooltip: `${role.name}: alle Rechte im Bereich ${group.name} vergeben oder entziehen`,
					select: (e) => {
						const set = this.draft.get(role.id)!;
						for (const code of codes) if (e.getParameter("selected")) set.add(code); else set.delete(code);
						this.changed();
					},
				})));
			}
			table.addItem(new ColumnListItem({ cells: head }).addStyleClass("eoRoleGroupRow"));
			for (const p of visible) {
				const cells: Control[] = [new VBox({ items: [
					new Text({ text: permissionLabel(p), tooltip: p.code }).addStyleClass("eoStrong"),
					...(permissionLabel(p) !== p.description ? [new Text({ text: p.description })] : []),
					new Text({ text: p.code }).addStyleClass("eoMuted eoTabular"),
				] })];
				for (const role of this.roles) {
					const admin = role.isSystem && role.name === "Administrator";
					cells.push(this.box(role.id, [p.code], new CheckBox({
						selected: this.draft.get(role.id)?.has(p.code) ?? false,
						enabled: canManage && !admin,
						tooltip: `${role.name}: ${permissionLabel(p)}`,
						select: (e) => {
							const set = this.draft.get(role.id)!;
							if (e.getParameter("selected")) set.add(p.code); else set.delete(p.code);
							this.changed();
						},
					})));
				}
				table.addItem(new ColumnListItem({ cells }));
			}
		}
		host.addItem(table);
	}

	private box(roleId: string, codes: string[], box: CheckBox): CheckBox {
		this.boxes.push({ roleId, codes, box });
		return box;
	}

	/** Nach einer Änderung: alle Kästchen (Einzelrecht und ganzer Bereich) aus dem Entwurf nachführen, Status aktualisieren. */
	private changed(): void {
		for (const { roleId, codes, box } of this.boxes) {
			const state = groupState(this.draft.get(roleId) ?? new Set(), codes);
			box.setSelected(state !== "none");
			box.setPartiallySelected(codes.length > 1 && state === "some");
		}
		this.model().setProperty("/dirty", this.changedRoles().length > 0);
		this.rolesStatus();
	}

	private changedRoles(): RoleResponse[] {
		return this.roles.filter((r) => {
			const now = this.draft.get(r.id)!;
			return now.size !== r.permissions.length || r.permissions.some((p) => !now.has(p));
		});
	}

	async onSave(): Promise<void> {
		const changed = this.changedRoles();
		const done = await this.run(async () => {
			for (const role of changed) {
				await put(`access/roles/${role.id}`, { name: role.name, description: role.description, permissions: [...this.draft.get(role.id)!], version: role.version });
			}
			return true;
		});
		if (done) {
			this.toast(`${changed.length} ${changed.length === 1 ? "Rolle" : "Rollen"} gespeichert`);
			await this.load();
		}
	}

	onDiscard(): void { void this.load(); }

	async onNew(): Promise<void> {
		const first = this.templates.length > 0 ? `vorlage:${this.templates[this.templates.length - 1].key}` : "";
		const created = await openForm<RoleResponse>({
			title: "Rolle anlegen", submitText: "Anlegen",
			intro: "Wählen Sie eine Vorlage oder eine vorhandene Rolle als Ausgangspunkt. Die Rechte passen Sie danach in der Matrix an. "
				+ "Die Vorlagen für die Baustelle enthalten keine Rechte für Lexware Office.",
			initial: { copyFrom: first, name: this.templates.find((t) => `vorlage:${t.key}` === first)?.name ?? "", description: "" },
			fields: [
				{ key: "copyFrom", label: "Ausgangspunkt", type: "select", required: true, options: startOptions(this.templates, this.roles),
					help: startHelp(first, this.templates),
					onChange: (value, form) => {
						const template = this.templates.find((t) => `vorlage:${t.key}` === value);
						if (template && !String(form.get("name") ?? "").trim()) form.set("name", template.name);
						const select = form.control("copyFrom") as unknown as { setValueState?: (s: string) => void; setValueStateText?: (t: string) => void };
						select.setValueStateText?.(startHelp(String(value ?? ""), this.templates));
						select.setValueState?.("Information");
					} },
				{ key: "name", label: "Name", required: true, maxLength: 100, placeholder: "z. B. Disposition" },
				{ key: "description", label: "Beschreibung", type: "textarea", rows: 2, maxLength: 500 },
			],
			submit: (v) => put<RoleResponse>(`access/roles/${uuidv7()}`, {
				name: String(v.name).trim(),
				description: (v.description as string) || this.templates.find((t) => `vorlage:${t.key}` === v.copyFrom)?.description || null,
				permissions: startPermissions(String(v.copyFrom ?? ""), this.templates, this.roles),
			}),
		});
		if (created) {
			this.toast("Rolle angelegt");
			await this.load();
		}
	}

	private async edit(role: RoleResponse): Promise<void> {
		const saved = await openForm<RoleResponse>({
			title: "Rolle bearbeiten", submitText: "Speichern", initial: { name: role.name, description: role.description ?? "" },
			fields: [
				{ key: "name", label: "Name", required: true, maxLength: 100 },
				{ key: "description", label: "Beschreibung", type: "textarea", rows: 2, maxLength: 500 },
			],
			submit: (v) => put<RoleResponse>(`access/roles/${role.id}`, {
				name: String(v.name).trim(), description: (v.description as string) || null, permissions: role.permissions, version: role.version,
			}),
		});
		if (saved) await this.load();
	}

	private async remove(role: RoleResponse): Promise<void> {
		if (!(await this.confirm(`Rolle „${role.name}“ löschen? Benutzer mit dieser Rolle verlieren deren Rechte.`, { action: "Löschen", danger: true }))) return;
		if (await this.run(async () => { await del(`access/roles/${role.id}`); return true; })) {
			this.toast("Rolle gelöscht");
			await this.load();
		}
	}
}
