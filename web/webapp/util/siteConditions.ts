import type { BauakteProject } from "./project";

/** Eine Baustellenbedingung zum Lesen, z. B. „Wasser vor Ort“: „ja, Außenhahn an der Garage“. */
export interface SiteCondition {
	key: "buildingAccess" | "delivery" | "mixingSite" | "water" | "power" | "residualSand";
	label: string;
	value: string;
}

export const NOT_RECORDED = "nicht erfasst";

/** Bezeichnungen der Werteliste „Restsand“, falls das Formular-Schema (noch) nicht geladen ist. */
const RESIDUAL_SAND: Record<string, string> = { container: "Container", bigPack: "BigPack", staysOnSite: "Bleibt vor Ort" };

/**
 * Formularfelder, die in „Baustellenbedingungen“ stehen (und deshalb nicht noch einmal unter „Alle Basisdaten“).
 * Der Wunschtermin steht bei den Terminen.
 */
export const SITE_CONDITION_FIELDS = ["buildingAccess", "mixingSite", "semiTrailerAccess", "semiTrailerNote", "waterOnSite", "waterOnSiteLocation",
	"powerOnSite", "powerOnSiteLocation", "residualSand"];

function text(value: string | null | undefined): string | null {
	const t = (value ?? "").trim();
	return t ? t : null;
}

function join(first: string | null, second: string | null | undefined): string | null {
	return [first, text(second)].filter((x): x is string => !!x).join(", ") || null;
}

function supply(onSite: boolean | null | undefined, location: string | null | undefined): string | null {
	if (onSite === true) return join("ja", location);
	if (onSite === false) return "nein";
	return null;
}

/**
 * Baustellenbedingungen als lesbare Zeilen, wie auf dem Server (SiteConditions.cs), in iOS und Android: Zugang zum Gebäude, Anlieferung
 * (Sattelzug), Mischplatz, Wasser, Strom, Restsand. Leere Angaben entfallen; „nicht erfasst“ nur bei Wasser und Strom und nur, wenn sonst
 * etwas erfasst ist.
 */
export function siteConditions(project: BauakteProject | null | undefined, residualSandLabel?: (key: string) => string | undefined): SiteCondition[] {
	if (!project) return [];
	const out: SiteCondition[] = [];
	const add = (key: SiteCondition["key"], label: string, value: string | null) => {
		const t = text(value);
		if (t) out.push({ key, label, value: t });
	};
	add("buildingAccess", "Zugang zum Gebäude", project.buildingAccess ?? null);
	add("delivery", "Anlieferung", join(project.semiTrailerAccess === true ? "Sattelzug möglich" : project.semiTrailerAccess === false ? "kein Sattelzug" : null,
		project.semiTrailerNote));
	const photos = project.mixingSitePhotoIds?.length ?? 0;
	add("mixingSite", "Mischplatz", text(project.mixingSite) ?? (photos === 0 ? null : photos === 1 ? "1 Foto" : `${photos} Fotos`));
	const water = supply(project.waterOnSite, project.waterOnSiteLocation);
	const power = supply(project.powerOnSite, project.powerOnSiteLocation);
	const sandKey = text(project.residualSand);
	const sand = sandKey ? residualSandLabel?.(sandKey) ?? RESIDUAL_SAND[sandKey] ?? sandKey : null;
	const any = out.length > 0 || !!water || !!power || !!sand;
	add("water", "Wasser vor Ort", water ?? (any ? NOT_RECORDED : null));
	add("power", "Strom vor Ort", power ?? (any ? NOT_RECORDED : null));
	add("residualSand", "Restsand", sand);
	return out;
}
