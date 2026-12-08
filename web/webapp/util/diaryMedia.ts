import { dateTime } from "./format";
import type { Option } from "./forms";
import type { FileResponse } from "./models";

/** Höchstgröße eines Videos im Bautagebuch beim Hochladen aus dem Browser (die Apps verkleinern Videos vorher). */
export const DIARY_VIDEO_MAX_MB = 200;
/** Höchstzahlen je Tagesbericht (wie der Server). */
export const DIARY_MAX_PHOTOS = 50;
export const DIARY_MAX_VIDEOS = 10;

type Media = Pick<FileResponse, "id" | "kind" | "state" | "caption" | "originalName" | "capturedAt" | "createdAt" | "durationSeconds">;

/** Länge als „m:ss“ (bzw. „h:mm:ss“); leer ohne Angabe. */
export function durationText(seconds: number | null | undefined): string {
	if (!seconds || seconds <= 0) return "";
	const s = Math.round(seconds);
	const two = (n: number) => String(n).padStart(2, "0");
	return s >= 3600 ? `${Math.floor(s / 3600)}:${two(Math.floor((s % 3600) / 60))}:${two(s % 60)}` : `${Math.floor(s / 60)}:${two(s % 60)}`;
}

/** Auswahl im Tagesbericht: hochgeladene Fotos und Videos der Bauakte, neueste zuerst, Videos mit Länge. */
export function diaryMediaOptions(files: Media[]): Option[] {
	return files.filter((f) => (f.kind === "photo" || f.kind === "video") && f.state === "stored")
		.sort((a, b) => (b.capturedAt ?? b.createdAt).localeCompare(a.capturedAt ?? a.createdAt))
		.map((f) => {
			const length = f.kind === "video" ? durationText(f.durationSeconds) : "";
			return {
				key: f.id,
				text: `${f.kind === "video" ? "Video: " : ""}${f.caption || f.originalName}`,
				additionalText: [dateTime(f.capturedAt ?? f.createdAt), length].filter(Boolean).join(", "),
			};
		});
}

/** Ausgewählte Dateien nach Art trennen (Server: `photoFileIds` und `videoFileIds`); Unbekanntes bleibt Foto (ältere Verknüpfungen). */
export function splitDiaryMedia(ids: string[], files: Pick<FileResponse, "id" | "kind">[]): { photoFileIds: string[]; videoFileIds: string[] } {
	const videos = new Set(files.filter((f) => f.kind === "video").map((f) => f.id));
	const unique = [...new Set(ids)];
	return { photoFileIds: unique.filter((id) => !videos.has(id)), videoFileIds: unique.filter((id) => videos.has(id)) };
}

/** Prüfung vor dem Hochladen: nur Fotos und Videos (MP4, MOV), Videos bis zur Größengrenze. */
export function diaryMediaProblem(file: Pick<File, "name" | "type" | "size">): string | null {
	const name = file.name.toLowerCase();
	const video = file.type.startsWith("video/") || /\.(mp4|mov|m4v)$/.test(name);
	const photo = file.type.startsWith("image/") || /\.(jpe?g|png|heic|heif|webp)$/.test(name);
	if (!video && !photo) return `„${file.name}“ ist weder Foto noch Video.`;
	if (video && file.size > DIARY_VIDEO_MAX_MB * 1024 * 1024) {
		return `„${file.name}“ ist größer als ${DIARY_VIDEO_MAX_MB} MB. Bitte das Video kürzen oder über die App aufnehmen, die Videos automatisch verkleinert.`;
	}
	return null;
}
