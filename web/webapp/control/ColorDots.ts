import Control from "sap/ui/core/Control";
import type { $ControlSettings } from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type UI5Event from "sap/ui/base/Event";
import type { MetadataOptions } from "sap/ui/core/Element";
import { palette, type PaletteColor } from "../util/calendarColors";
import { textColorOn } from "../util/calendarLayout";

export interface ColorDotsSettings {
	selectedKey?: string; noneText?: string; noneColor?: string; label?: string; colors?: PaletteColor[]; enabled?: boolean;
	change?: (e: UI5Event) => void; visible?: boolean;
}

/**
 * Farbauswahl als Reihe runder Farbpunkte (Kalender, Termine, Ebenen): eine Optionsgruppe mit Pfeiltasten, die gewählte
 * Farbe mit Haken in lesbarer Schrift. Optional ein erster Punkt „ohne eigene Farbe“ (z. B. Farbe des Kalenders).
 * Farben werden nach dem Rendern per CSSOM gesetzt (CSP ohne Inline-Styles).
 * @namespace estrichone.control
 */
export default class ColorDots extends Control {
	// UI5 ruft beim Klonen new C(id, settings) auf: beide Formen weiterreichen.
	constructor(idOrSettings?: string | ColorDotsSettings, settings?: ColorDotsSettings) {
		if (typeof idOrSettings === "string") super(idOrSettings, settings as $ControlSettings);
		else super(idOrSettings as $ControlSettings);
	}

	static readonly metadata: MetadataOptions = {
		properties: {
			selectedKey: { type: "string", defaultValue: "" },
			/** Text des Punkts ohne eigene Farbe; leer = kein solcher Punkt. */
			noneText: { type: "string", defaultValue: "" },
			/** Farbe, die der Punkt ohne eigene Farbe zeigt (z. B. Kalenderfarbe). */
			noneColor: { type: "string", defaultValue: "" },
			/** Beschriftung der Gruppe für Screenreader. */
			label: { type: "string", defaultValue: "Farbe" },
			colors: { type: "object", defaultValue: null },
			enabled: { type: "boolean", defaultValue: true },
		},
		events: {
			change: { parameters: { key: { type: "string" } } },
		},
	};

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, control: ColorDots): void {
			const selected = control.getSelected();
			const none = String(control.getProperty("noneText") || "");
			rm.openStart("div", control).class("eoColorDots").attr("role", "radiogroup").attr("aria-label", String(control.getProperty("label")));
			if (!control.getProperty("enabled")) rm.attr("aria-disabled", "true").class("eoColorDotsDisabled");
			rm.openEnd();
			const options = [...(none ? [{ key: "", text: none }] : []), ...control.options()];
			options.forEach((o) => {
				const on = o.key.toUpperCase() === selected;
				rm.openStart("button").class("eoColorDot").attr("type", "button").attr("role", "radio").attr("aria-checked", on ? "true" : "false")
					.attr("data-key", o.key).attr("title", o.text).attr("aria-label", o.text).attr("tabindex", on ? "0" : "-1");
				if (!o.key) rm.class("eoColorDotNone");
				if (on) rm.class("eoColorDotOn");
				if (!control.getProperty("enabled")) rm.attr("disabled", "disabled");
				rm.openEnd().close("button");
			});
			rm.close("div");
		},
	};

	options(): PaletteColor[] { return (this.getProperty("colors") as PaletteColor[] | null) ?? palette; }

	/** Gewählte Farbe in Großbuchstaben, leer = ohne eigene Farbe. */
	getSelected(): string { return String(this.getProperty("selectedKey") || "").toUpperCase(); }

	onAfterRendering(): void {
		const root = this.getDomRef() as HTMLElement | null;
		if (!root) return;
		const buttons = Array.from(root.querySelectorAll<HTMLButtonElement>(".eoColorDot"));
		// Ohne gewählte Farbe ist der erste Punkt per Tab erreichbar.
		if (!buttons.some((b) => b.tabIndex === 0) && buttons[0]) buttons[0].tabIndex = 0;
		for (const b of buttons) {
			const color = b.dataset.key || String(this.getProperty("noneColor") || "");
			if (/^#[0-9a-fA-F]{6}$/.test(color)) {
				b.style.background = color;
				b.style.setProperty("--eoDotInk", textColorOn(color));
			}
		}
		root.onclick = (e) => {
			const b = (e.target as HTMLElement).closest<HTMLButtonElement>(".eoColorDot");
			if (b && !b.disabled) this.pick(b.dataset.key ?? "");
		};
		root.onkeydown = (e) => {
			const index = buttons.indexOf(e.target as HTMLButtonElement);
			if (index < 0) return;
			const step = e.key === "ArrowRight" || e.key === "ArrowDown" ? 1 : e.key === "ArrowLeft" || e.key === "ArrowUp" ? -1 : 0;
			if (!step) return;
			e.preventDefault();
			const next = buttons[(index + step + buttons.length) % buttons.length];
			const key = next.dataset.key ?? "";
			this.pick(key);
			// Nach dem Neuzeichnen den Fokus auf den gewählten Punkt setzen.
			setTimeout(() => (this.getDomRef() as HTMLElement | null)?.querySelector<HTMLButtonElement>(`.eoColorDot[data-key="${key}"]`)?.focus(), 30);
		};
	}

	private pick(key: string): void {
		if (key.toUpperCase() === this.getSelected()) return;
		this.setProperty("selectedKey", key, false);
		this.fireEvent("change", { key });
	}
}
