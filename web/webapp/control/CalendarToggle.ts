import Control from "sap/ui/core/Control";
import type { $ControlSettings } from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type { MetadataOptions } from "sap/ui/core/Element";
import { textColorOn } from "../util/calendarLayout";

/**
 * Kontrollkästchen in der Farbe eines Kalenders oder einer Kategorie (Seitenleiste des Kalenders): natives
 * Kontrollkästchen mit Beschriftung, gefüllt in der Farbe, Haken in lesbarer Farbe, Name einzeilig mit „…“.
 * Die Farbe wird nach dem Rendern per CSSOM gesetzt (CSP ohne Inline-Styles).
 * @namespace estrichone.control
 */
export default class CalendarToggle extends Control {
	// UI5 ruft beim Klonen (Listenvorlage) new C(id, settings) auf: beide Formen weiterreichen.
	constructor(idOrSettings?: string | $ControlSettings, settings?: $ControlSettings) {
		if (typeof idOrSettings === "string") super(idOrSettings, settings);
		else super(idOrSettings);
	}

	static readonly metadata: MetadataOptions = {
		properties: {
			text: { type: "string", defaultValue: "" },
			color: { type: "string", defaultValue: "" },
			selected: { type: "boolean", defaultValue: false },
		},
		events: {
			select: { parameters: { selected: { type: "boolean" } } },
		},
	};

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, control: CalendarToggle): void {
			const tooltip = control.getTooltip_AsString();
			rm.openStart("label", control).class("eoCalToggle");
			if (tooltip) rm.attr("title", tooltip);
			rm.openEnd();
			rm.voidStart("input", `${control.getId()}-cb`).attr("type", "checkbox").class("eoCalToggleBox");
			if (control.getProperty("selected")) rm.attr("checked", "checked");
			rm.voidEnd();
			rm.openStart("span").class("eoCalToggleText").openEnd().text(String(control.getProperty("text") ?? "")).close("span");
			rm.close("label");
		},
	};

	private readonly onChange = (e: globalThis.Event): void => {
		const selected = (e.target as HTMLInputElement).checked;
		// Ohne neues Rendern: die Bindung (view>visible) übernimmt den Wert, danach das Ereignis wie bei sap.m.CheckBox.
		this.setProperty("selected", selected, true);
		this.fireEvent("select", { selected });
	};

	onBeforeRendering(): void {
		this.getDomRef()?.querySelector("input")?.removeEventListener("change", this.onChange);
	}

	onAfterRendering(): void {
		const el = this.getDomRef() as HTMLElement | null;
		if (!el) return;
		const color = String(this.getProperty("color") || "");
		const valid = /^#[0-9a-fA-F]{6}$/.test(color);
		el.style.setProperty("--eoToggleColor", valid ? color : "var(--sapNeutralBorderColor)");
		el.classList.toggle("eoCalToggleDark", valid && textColorOn(color) !== "#FFFFFF");
		const input = el.querySelector("input");
		if (input) {
			input.checked = !!this.getProperty("selected");
			input.addEventListener("change", this.onChange);
		}
	}

	exit(): void {
		this.getDomRef()?.querySelector("input")?.removeEventListener("change", this.onChange);
	}
}
