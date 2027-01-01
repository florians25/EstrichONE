/** Hinweise zur Kontosicherheit für die Verwaltung. Ohne UI5-Abhängigkeit (mit Vitest geprüft). */
import type { RoleResponse, UserListItem } from "./models";
import { lastSeen } from "./userActivity";

/** Rechte mit Verwaltungszugriff, wie Permissions.Privileged im Server. */
const privileged = new Set(["users.manage", "roles.manage", "settings.manage", "settings.integrations", "lexware.settings", "teams.delete", "backup.manage",
	"devices.manage", "devices.wipe", "audit.read", "archive.unlock"]);

/** So lange ohne Nutzung gilt ein aktives Konto als unbenutzt. */
export const UNUSED_DAYS = 180;

export interface AccountRisks {
	/** Aktive Konten mit Verwaltungsrechten ohne Zwei-Faktor-Anmeldung. */
	adminsWithoutSecondFactor: string[];
	/** Aktive Konten, die lange nicht online waren (nie angemeldete zählen nicht: noch nicht eingewiesen). */
	unused: string[];
}

export function accountRisks(users: UserListItem[], roles: RoleResponse[], now = new Date()): AccountRisks {
	const adminRoles = new Set(roles.filter((r) => r.permissions.some((p) => privileged.has(p))).map((r) => r.id));
	const active = users.filter((u) => u.isActive && !u.isPortalUser);
	const limit = now.getTime() - UNUSED_DAYS * 86_400_000;
	return {
		// Ältere Server ohne Angabe zur Zwei-Faktor-Anmeldung: kein Hinweis.
		adminsWithoutSecondFactor: active.filter((u) => u.twoFactorEnabled === false && u.roleIds.some((r) => adminRoles.has(r))).map((u) => u.displayName),
		unused: active.filter((u) => { const at = lastSeen(u); return at && new Date(at).getTime() < limit; }).map((u) => u.displayName),
	};
}

const names = (list: string[]) => (list.length > 3 ? `${list.slice(0, 3).join(", ")} und ${list.length - 3} weitere` : list.join(", "));

/** Kurze Sätze für die Statuszeile; ohne Befund leer. */
export function accountRiskTexts(risks: AccountRisks): string[] {
	const texts: string[] = [];
	if (risks.adminsWithoutSecondFactor.length) texts.push(`Verwaltungsrechte ohne Zwei-Faktor-Anmeldung: ${names(risks.adminsWithoutSecondFactor)}`);
	if (risks.unused.length) texts.push(`seit über ${UNUSED_DAYS} Tagen nicht online: ${names(risks.unused)}`);
	return texts;
}
