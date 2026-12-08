/**
 * Verwaltung › Rollen und Rechte: Rechte nach Bereich, Zustand eines Bereichs je Rolle und Vorlagen für neue Rollen.
 * Ohne UI5-Abhängigkeit (mit Vitest geprüft).
 */

export interface PermissionInfo { code: string; group: string; description: string; label?: string }
export interface PermissionGroupInfo { name: string; description: string }
export interface RoleTemplate { key: string; name: string; description: string; permissions: string[] }

export interface PermissionGroup { name: string; description: string; permissions: PermissionInfo[] }

/** Kurzer Name eines Rechts (ältere Server ohne Namen: die Beschreibung). */
export function permissionLabel(p: PermissionInfo): string {
	return p.label?.trim() || p.description;
}

/** Rechte je Bereich in der Reihenfolge der Bereiche; Bereiche ohne Beschreibung (ältere Server) folgen in Katalogreihenfolge. */
export function groupPermissions(catalog: PermissionInfo[], groups: PermissionGroupInfo[]): PermissionGroup[] {
	const order = groups.map((g) => g.name);
	for (const p of catalog) if (!order.includes(p.group)) order.push(p.group);
	return order
		.map((name) => ({ name, description: groups.find((g) => g.name === name)?.description ?? "", permissions: catalog.filter((p) => p.group === name) }))
		.filter((g) => g.permissions.length > 0);
}

/** Suche über Name, Beschreibung, Code und Bereich. */
export function matchesPermission(p: PermissionInfo, query: string): boolean {
	const q = query.trim().toLowerCase();
	if (!q) return true;
	const text = [permissionLabel(p), p.description, p.code, p.group].join(" ").toLowerCase();
	return q.split(/\s+/).every((term) => text.includes(term));
}

/** Zustand eines Bereichs für eine Rolle: alle, einige oder keine Rechte vergeben. */
export function groupState(granted: ReadonlySet<string>, codes: string[]): "all" | "some" | "none" {
	const count = codes.filter((c) => granted.has(c)).length;
	return count === 0 ? "none" : count === codes.length ? "all" : "some";
}

/** Auswahl „Rechte übernehmen von“ beim Anlegen: zuerst die Vorlagen, dann die vorhandenen Rollen. */
export function startOptions(templates: RoleTemplate[], roles: { id: string; name: string }[]): { key: string; text: string; additionalText?: string }[] {
	return [
		{ key: "", text: "Leer beginnen" },
		...templates.map((t) => ({ key: `vorlage:${t.key}`, text: `Vorlage ${t.name}` })),
		...roles.map((r) => ({ key: `rolle:${r.id}`, text: `Wie Rolle ${r.name}` })),
	];
}

/** Rechte zur Auswahl aus {@link startOptions}. */
export function startPermissions(choice: string, templates: RoleTemplate[], roles: { id: string; permissions: string[] }[]): string[] {
	if (choice.startsWith("vorlage:")) return [...(templates.find((t) => `vorlage:${t.key}` === choice)?.permissions ?? [])];
	if (choice.startsWith("rolle:")) return [...(roles.find((r) => `rolle:${r.id}` === choice)?.permissions ?? [])];
	return [];
}

/** Erklärung zur Auswahl (Vorlagenbeschreibung) für die Hinweiszeile im Formular. */
export function startHelp(choice: string, templates: RoleTemplate[]): string {
	const template = templates.find((t) => `vorlage:${t.key}` === choice);
	return template ? template.description : "Die Rechte lassen sich danach in der Rechtematrix je Bereich anpassen.";
}
