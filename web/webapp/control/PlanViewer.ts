import Control from "sap/ui/core/Control";
import type RenderManager from "sap/ui/core/RenderManager";
import type { MetadataOptions } from "sap/ui/core/Element";
import { measure, shapeColors, snapAngle, distance, type PlanPoint, type PlanShape, type PlanTool } from "../util/plans";

interface PdfPage { getViewport(options: { scale: number }): { width: number; height: number }; render(options: object): { promise: Promise<void>; cancel(): void } }
interface PdfDocument { numPages: number; getPage(page: number): Promise<PdfPage>; destroy(): Promise<void> }
interface PdfLibrary { GlobalWorkerOptions: { workerSrc: string }; getDocument(options: object): { promise: Promise<PdfDocument> } }

const base = (): string => new URL(sap.ui.require.toUrl("estrichone/thirdparty/pdfjs"), document.baseURI).href;
let library: Promise<PdfLibrary> | null = null;

/** pdf.js erst laden, wenn ein PDF-Plan geöffnet wird (eigenes Modul vom eigenen Server, CSP „self“). */
function pdfLibrary(): Promise<PdfLibrary> {
	library ??= new Promise<PdfLibrary>((resolve, reject) => {
		const script = document.createElement("script");
		script.type = "module";
		script.src = `${base()}/pdf.min.mjs`;
		script.onload = () => {
			const lib = (globalThis as unknown as { pdfjsLib?: PdfLibrary }).pdfjsLib;
			if (!lib) return reject(new Error("Die PDF-Anzeige konnte nicht geladen werden."));
			lib.GlobalWorkerOptions.workerSrc = `${base()}/pdf.worker.min.mjs`;
			resolve(lib);
		};
		script.onerror = () => {
			library = null;
			reject(new Error("Die PDF-Anzeige konnte nicht geladen werden."));
		};
		document.head.appendChild(script);
	});
	return library;
}

const SVG = "http://www.w3.org/2000/svg";
/** Obergrenze der gezeichneten Fläche: große Pläne bleiben bedienbar, Tablets haben wenig Bildspeicher. */
const MAX_PIXELS = 16_000_000;
const MIN_ZOOM = 0.05;
const MAX_ZOOM = 12;

/**
 * Bauplan anzeigen und bemaßen: PDF-Seite oder Bild als Zeichenfläche, darüber die Messungen als SVG in Seiteneinheiten.
 * Ziehen verschiebt, Rad bzw. zwei Finger zoomen. Zeichnen: Punkt je Klick, Doppelklick oder Eingabetaste beendet, Umschalt hält Winkel,
 * Rücktaste nimmt den letzten Punkt zurück, Escape bricht ab.
 * @namespace estrichone.control
 */
export default class PlanViewer extends Control {
	static readonly metadata: MetadataOptions = {
		properties: {
			shapes: { type: "object", defaultValue: [] },
			tool: { type: "string", defaultValue: "select" },
			metersPerUnit: { type: "float", defaultValue: 0 },
			selected: { type: "string", defaultValue: "" },
		},
		events: {
			opened: { parameters: { pages: { type: "int" }, pdf: { type: "boolean" } } },
			failed: { parameters: { error: { type: "object" } } },
			drawn: { parameters: { tool: { type: "string" }, points: { type: "object" } } },
			shapePress: { parameters: { id: { type: "string" } } },
			drawing: { parameters: { points: { type: "int" }, text: { type: "string" } } },
		},
	};

	static renderer = {
		apiVersion: 2,
		render(rm: RenderManager, viewer: PlanViewer): void {
			rm.openStart("div", viewer);
			rm.class("eoPlanViewer").attr("tabindex", "0").attr("role", "application").attr("aria-label", "Bauplan").openEnd();
			rm.close("div");
		},
	};

	private stage?: HTMLDivElement;
	private canvas?: HTMLCanvasElement;
	private overlay?: SVGSVGElement;
	private pdf: PdfDocument | null = null;
	private page: PdfPage | null = null;
	private image: HTMLImageElement | null = null;
	private size: [number, number] = [0, 0];
	private zoom = 1;
	private offset: PlanPoint = [0, 0];
	private draft: PlanPoint[] = [];
	private cursor: PlanPoint | null = null;
	private readonly pointers = new Map<number, PlanPoint>();
	private moved = false;
	/** Letzter gesetzter Punkt: Doppelklick selbst erkennen, denn die Zeichnung wird dazwischen neu aufgebaut und der Browser meldet ihn dann nicht. */
	private last: { at: PlanPoint; time: number } | null = null;
	private renderTimer?: ReturnType<typeof setTimeout>;
	private task: { cancel(): void } | null = null;
	private request = 0;

	/** Plan öffnen (Adresse der Datei auf dem eigenen Server). */
	async open(url: string, contentType: string): Promise<void> {
		const request = ++this.request;
		this.clear();
		try {
			if (contentType === "application/pdf") {
				const lib = await pdfLibrary();
				const pdf = await lib.getDocument({ url, withCredentials: true, standardFontDataUrl: `${base()}/standard_fonts/`, useWasm: false, isEvalSupported: false, wasmUrl: `${base()}/wasm/` }).promise;
				if (request !== this.request) return void pdf.destroy();
				this.pdf = pdf;
				this.fireEvent("opened", { pages: pdf.numPages, pdf: true });
				await this.showPage(1);
				return;
			}
			const image = new Image();
			image.src = url;
			await image.decode();
			if (request !== this.request) return;
			this.image = image;
			this.size = [image.naturalWidth, image.naturalHeight];
			this.fireEvent("opened", { pages: 1, pdf: false });
			this.fit();
		} catch (error) {
			if (request === this.request) this.fireEvent("failed", { error });
		}
	}

	async showPage(page: number): Promise<void> {
		if (!this.pdf) return;
		const request = this.request;
		const loaded = await this.pdf.getPage(page);
		if (request !== this.request) return;
		this.cancelDrawing();
		this.page = loaded;
		const view = loaded.getViewport({ scale: 1 });
		this.size = [view.width, view.height];
		this.fit();
	}

	private clear(): void {
		this.task?.cancel();
		void this.pdf?.destroy();
		this.pdf = null;
		this.page = null;
		this.image = null;
		this.size = [0, 0];
		this.draft = [];
		if (this.canvas) this.canvas.width = this.canvas.height = 0;
		this.overlay?.replaceChildren();
	}

	exit(): void {
		this.request++;
		clearTimeout(this.renderTimer);
		this.clear();
	}

	/** Ganzer Plan sichtbar, mittig. */
	fit(): void {
		const box = this.getDomRef() as HTMLElement | null;
		if (!box || !this.size[0]) return;
		this.zoom = Math.max(MIN_ZOOM, Math.min(box.clientWidth / this.size[0], box.clientHeight / this.size[1]) * 0.98);
		this.offset = [(box.clientWidth - this.size[0] * this.zoom) / 2, (box.clientHeight - this.size[1] * this.zoom) / 2];
		this.place();
	}

	zoomBy(factor: number, center?: PlanPoint): void {
		const box = this.getDomRef() as HTMLElement | null;
		if (!box || !this.size[0]) return;
		const [cx, cy] = center ?? [box.clientWidth / 2, box.clientHeight / 2];
		const zoom = Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, this.zoom * factor));
		const scale = zoom / this.zoom;
		this.offset = [cx - (cx - this.offset[0]) * scale, cy - (cy - this.offset[1]) * scale];
		this.zoom = zoom;
		this.place();
	}

	/** Messung in die Mitte holen. */
	reveal(shape: PlanShape): void {
		const box = this.getDomRef() as HTMLElement | null;
		if (!box || !shape.points.length) return;
		const x = shape.points.reduce((s, p) => s + p[0], 0) / shape.points.length;
		const y = shape.points.reduce((s, p) => s + p[1], 0) / shape.points.length;
		this.offset = [box.clientWidth / 2 - x * this.zoom, box.clientHeight / 2 - y * this.zoom];
		this.place();
	}

	setTool(tool: PlanTool): this {
		this.setProperty("tool", tool, true);
		this.cancelDrawing();
		const box = this.getDomRef();
		box?.classList.toggle("eoPlanDraw", tool !== "select");
		return this;
	}

	setShapes(shapes: PlanShape[]): this {
		this.setProperty("shapes", shapes, true);
		this.paint();
		return this;
	}

	setMetersPerUnit(value: number): this {
		this.setProperty("metersPerUnit", value, true);
		this.paint();
		return this;
	}

	setSelected(id: string): this {
		this.setProperty("selected", id, true);
		this.paint();
		return this;
	}

	cancelDrawing(): void {
		this.draft = [];
		this.cursor = null;
		this.paint();
		this.report();
	}

	/** Zeichnung abschließen (Doppelklick, Eingabetaste oder Knopf); zu wenige Punkte zählen nicht. */
	finishDrawing(): void {
		const tool = this.getProperty("tool") as PlanTool;
		// Der Doppelklick setzt denselben Punkt zweimal.
		const points = this.draft.filter((p, i) => i === 0 || distance(p, this.draft[i - 1]) * this.zoom > 3);
		if (points.length < (tool === "area" ? 3 : 2)) return;
		this.draft = [];
		this.cursor = null;
		this.fireEvent("drawn", { tool, points });
		this.paint();
		this.report();
	}

	private report(): void {
		const kind = this.getProperty("tool") === "area" ? "area" as const : "length" as const;
		const points = this.cursor ? [...this.draft, this.cursor] : this.draft;
		const enough = points.length >= (kind === "area" ? 3 : 2);
		const text = enough && this.getProperty("tool") !== "scale" ? measure({ id: "", page: 1, kind, points, name: "" }, this.getProperty("metersPerUnit") as number).text : "";
		this.fireEvent("drawing", { points: this.draft.length, text });
	}

	onAfterRendering(): void {
		const box = this.getDomRef() as HTMLElement;
		if (!this.stage) {
			this.stage = document.createElement("div");
			this.stage.className = "eoPlanStage";
			this.canvas = document.createElement("canvas");
			this.overlay = document.createElementNS(SVG, "svg");
			this.stage.append(this.canvas, this.overlay);
		}
		box.append(this.stage);
		box.classList.toggle("eoPlanDraw", this.getProperty("tool") !== "select");
		box.addEventListener("wheel", (e) => {
			e.preventDefault();
			this.zoomBy(Math.exp(-e.deltaY * (e.ctrlKey ? 0.01 : 0.0015)), this.local(e));
		}, { passive: false });
		box.addEventListener("pointerdown", (e) => this.down(e));
		box.addEventListener("pointermove", (e) => this.move(e));
		box.addEventListener("pointerup", (e) => this.up(e));
		box.addEventListener("pointercancel", (e) => this.pointers.delete(e.pointerId));
		box.addEventListener("keydown", (e) => this.key(e));
		if (this.size[0]) this.fit();
	}

	private local(e: { clientX: number; clientY: number }): PlanPoint {
		const rect = (this.getDomRef() as HTMLElement).getBoundingClientRect();
		return [e.clientX - rect.left, e.clientY - rect.top];
	}

	private toPlan([x, y]: PlanPoint): PlanPoint {
		return [(x - this.offset[0]) / this.zoom, (y - this.offset[1]) / this.zoom];
	}

	private down(e: PointerEvent): void {
		(this.getDomRef() as HTMLElement).focus({ preventScroll: true });
		(e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
		this.pointers.set(e.pointerId, this.local(e));
		this.moved = this.pointers.size > 1;
	}

	private move(e: PointerEvent): void {
		const now = this.local(e);
		const before = this.pointers.get(e.pointerId);
		if (before && this.pointers.size === 2) {
			const other = [...this.pointers.entries()].find(([id]) => id !== e.pointerId)![1];
			const factor = distance(now, other) / Math.max(1, distance(before, other));
			this.offset = [this.offset[0] + (now[0] - before[0]) / 2, this.offset[1] + (now[1] - before[1]) / 2];
			this.pointers.set(e.pointerId, now);
			this.moved = true;
			this.zoomBy(factor, [(now[0] + other[0]) / 2, (now[1] + other[1]) / 2]);
			return;
		}
		// Ziehen verschiebt in jedem Werkzeug; erst ab einigen Pixeln, damit ein Klick mit unruhiger Hand ein Punkt bleibt.
		if (before && (this.moved || distance(before, now) > (e.pointerType === "touch" ? 10 : 5))) {
			this.moved = true;
			this.offset = [this.offset[0] + now[0] - before[0], this.offset[1] + now[1] - before[1]];
			this.pointers.set(e.pointerId, now);
			this.place();
			return;
		}
		if (this.draft.length) {
			this.cursor = this.point(now, e.shiftKey);
			this.paint();
			this.report();
		}
	}

	private point(at: PlanPoint, snap: boolean): PlanPoint {
		const p = this.toPlan(at);
		return snap && this.draft.length ? snapAngle(this.draft[this.draft.length - 1], p) : p;
	}

	private up(e: PointerEvent): void {
		const known = this.pointers.delete(e.pointerId);
		if (this.moved) {
			if (this.pointers.size === 0) this.moved = false;
			return;
		}
		if (!known || !this.size[0] || e.button > 0) return;
		const at = this.local(e);
		const tool = this.getProperty("tool") as PlanTool;
		if (tool === "select") {
			const hit = document.elementsFromPoint(e.clientX, e.clientY).find((n) => (n as SVGElement).dataset?.["shape"]) as SVGElement | undefined;
			this.fireEvent("shapePress", { id: hit?.dataset["shape"] ?? "" });
			return;
		}
		const p = this.point(at, e.shiftKey);
		if (tool === "pin") {
			this.fireEvent("drawn", { tool, points: [p] });
			return;
		}
		// Klick auf den ersten Punkt schließt die Fläche.
		if (tool === "area" && this.draft.length >= 3 && distance(this.draft[0], p) * this.zoom < 12) return this.finishDrawing();
		const double = !!this.last && e.timeStamp - this.last.time < 400 && distance(this.last.at, at) < 8;
		this.last = double ? null : { at, time: e.timeStamp };
		if (double && tool !== "scale" && this.draft.length >= (tool === "area" ? 3 : 2)) return this.finishDrawing();
		this.draft = [...this.draft, p];
		if (tool === "scale" && this.draft.length === 2) return this.finishDrawing();
		this.paint();
		this.report();
	}

	private key(e: KeyboardEvent): void {
		const box = this.getDomRef() as HTMLElement;
		const step = 60;
		const pan: Record<string, PlanPoint> = { ArrowLeft: [step, 0], ArrowRight: [-step, 0], ArrowUp: [0, step], ArrowDown: [0, -step] };
		if (e.key === "Enter" && this.draft.length) this.finishDrawing();
		else if (e.key === "Escape" && this.draft.length) this.cancelDrawing();
		else if (e.key === "Backspace" && this.draft.length) {
			this.draft = this.draft.slice(0, -1);
			this.paint();
			this.report();
		} else if (e.key === "+" || e.key === "-") this.zoomBy(e.key === "+" ? 1.25 : 0.8);
		else if (pan[e.key] && e.target === box) {
			this.offset = [this.offset[0] + pan[e.key][0], this.offset[1] + pan[e.key][1]];
			this.place();
		} else return;
		e.preventDefault();
		e.stopPropagation();
	}

	/** Lage und Größe sofort setzen, scharf zeichnen erst nach kurzer Ruhe. */
	private place(): void {
		if (!this.stage || !this.overlay || !this.canvas) return;
		const [w, h] = this.size;
		this.stage.style.transform = `translate(${this.offset[0]}px, ${this.offset[1]}px)`;
		this.stage.style.width = this.canvas.style.width = `${w * this.zoom}px`;
		this.stage.style.height = this.canvas.style.height = `${h * this.zoom}px`;
		this.overlay.setAttribute("viewBox", `0 0 ${w} ${h}`);
		this.paint();
		clearTimeout(this.renderTimer);
		this.renderTimer = setTimeout(() => void this.draw(), 120);
	}

	private async draw(): Promise<void> {
		const canvas = this.canvas;
		const [w, h] = this.size;
		if (!canvas || !w) return;
		const wanted = this.zoom * (window.devicePixelRatio || 1);
		const scale = Math.min(wanted, Math.sqrt(MAX_PIXELS / (w * h)), this.image ? 1 : Infinity);
		// Neben der Anzeige zeichnen und dann tauschen, sonst blinkt der Plan bei jedem Zoom.
		const target = document.createElement("canvas");
		target.width = Math.max(1, Math.round(w * scale));
		target.height = Math.max(1, Math.round(h * scale));
		const context = target.getContext("2d");
		if (!context) return;
		this.task?.cancel();
		if (this.page) {
			const page = this.page;
			const task = page.render({ canvas: target, canvasContext: context, viewport: page.getViewport({ scale }) });
			this.task = task;
			try {
				await task.promise;
			} catch {
				return;
			}
			if (page !== this.page || task !== this.task) return;
		} else if (this.image) context.drawImage(this.image, 0, 0, target.width, target.height);
		canvas.width = target.width;
		canvas.height = target.height;
		canvas.getContext("2d")?.drawImage(target, 0, 0);
	}

	private paint(): void {
		const svg = this.overlay;
		if (!svg || !this.size[0]) return;
		const px = 1 / this.zoom;
		const scale = this.getProperty("metersPerUnit") as number;
		const selected = this.getProperty("selected") as string;
		const add = (name: string, attributes: Record<string, string | number>, text?: string): void => {
			const node = document.createElementNS(SVG, name);
			for (const [key, value] of Object.entries(attributes)) node.setAttribute(key, String(value));
			if (text !== undefined) node.textContent = text;
			svg.append(node);
		};
		const list = (points: PlanPoint[]) => points.map((p) => p.map((v) => v.toFixed(2)).join(",")).join(" ");
		svg.replaceChildren();
		for (const s of this.getProperty("shapes") as PlanShape[]) {
			const color = s.color || shapeColors[s.kind];
			const active = s.id === selected;
			const common = { "data-shape": s.id, stroke: color, "stroke-width": (active ? 3.5 : 2) * px };
			if (s.kind === "area") add("polygon", { ...common, points: list(s.points), fill: color, "fill-opacity": active ? 0.35 : 0.18 });
			else if (s.kind === "length") {
				add("polyline", { ...common, points: list(s.points), fill: "none" });
				// Breite unsichtbare Linie, damit die Strecke auch mit dem Finger zu treffen ist.
				add("polyline", { "data-shape": s.id, points: list(s.points), fill: "none", stroke: "transparent", "stroke-width": 16 * px, "pointer-events": "stroke" });
			} else add("circle", { "data-shape": s.id, cx: s.points[0][0], cy: s.points[0][1], r: (active ? 10 : 8) * px, fill: color, stroke: "#fff", "stroke-width": 2 * px });
			const anchor: PlanPoint = s.kind === "area" ? [s.points.reduce((a, p) => a + p[0], 0) / s.points.length, s.points.reduce((a, p) => a + p[1], 0) / s.points.length]
				: s.kind === "length" ? [(s.points[0][0] + s.points[1][0]) / 2, (s.points[0][1] + s.points[1][1]) / 2 - 24 * px] : [s.points[0][0], s.points[0][1] - 14 * px];
			const label = { x: anchor[0], y: anchor[1], "text-anchor": "middle", class: "eoPlanLabel", "stroke-width": 3 * px, "data-shape": s.id };
			add("text", { ...label, "font-size": 13 * px, "font-weight": 700 }, s.name);
			if (s.kind !== "pin") add("text", { ...label, y: anchor[1] + 15 * px, "font-size": 13 * px }, measure(s, scale).text);
		}
		if (!this.draft.length) return;
		const tool = this.getProperty("tool") as PlanTool;
		const color = tool === "area" ? shapeColors.area : tool === "scale" ? "#7800a4" : shapeColors.length;
		const points = this.cursor ? [...this.draft, this.cursor] : this.draft;
		add(tool === "area" && points.length > 2 ? "polygon" : "polyline", { points: list(points), stroke: color, "stroke-width": 2 * px, "stroke-dasharray": `${6 * px} ${4 * px}`,
			fill: tool === "area" ? color : "none", "fill-opacity": 0.12 });
		for (const p of this.draft) add("circle", { cx: p[0], cy: p[1], r: 4 * px, fill: "#fff", stroke: color, "stroke-width": 2 * px });
	}
}
