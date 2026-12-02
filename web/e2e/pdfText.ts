import { constants, inflateSync } from 'node:zlib';
import type { Page } from '@playwright/test';

/**
 * Text eines vom Server erzeugten PDFs (PDFsharp/MigraDoc) für Prüfungen, ohne zusätzliche Bibliothek: Objekte lesen, Datenströme
 * entpacken (FlateDecode), Zeichenzuordnung der Schriften (ToUnicode) auswerten und die Textbefehle (Tf, Tj, TJ) der Seiten in Text
 * umsetzen. Je Textbefehl ein Wort bzw. eine Wortfolge, durch Leerzeichen getrennt.
 */
export function pdfText(bytes: Buffer): string {
  const raw = bytes.toString('latin1');
  const objects = new Map<string, { dict: string; stream: string | null }>();
  for (const m of raw.matchAll(/(\d+) 0 obj([\s\S]*?)endobj/g)) {
    const body = m[2];
    const at = body.search(/stream\r?\n/);
    let stream: string | null = null;
    let dict = body;
    if (at >= 0) {
      dict = body.slice(0, at);
      const start = body.indexOf('\n', at) + 1;
      const end = body.lastIndexOf('endstream');
      const data = Buffer.from(body.slice(start, end).replace(/\r?\n$/, ''), 'latin1');
      try {
        // PDFsharp schließt den Datenstrom nicht immer formal ab: bis zum letzten vollständigen Block entpacken.
        stream = (/FlateDecode/.test(dict) ? inflateSync(data, { finishFlush: constants.Z_SYNC_FLUSH }) : data).toString('latin1');
      } catch {
        stream = null;
      }
    }
    objects.set(m[1], { dict, stream });
  }

  // Zeichenzuordnung je Schriftobjekt und Schriftname der Seiten (/F0 12 0 R).
  const cmaps = new Map<string, Map<number, string>>();
  for (const [id, o] of objects) {
    const ref = /\/ToUnicode (\d+) 0 R/.exec(o.dict);
    const cmap = ref ? objects.get(ref[1])?.stream : null;
    if (cmap) cmaps.set(id, parseCmap(cmap));
  }
  const fonts = new Map<string, Map<number, string>>();
  for (const o of objects.values()) {
    for (const block of o.dict.matchAll(/\/Font\s*<<([^>]*)>>/g)) {
      for (const f of block[1].matchAll(/\/([\w.+-]+) (\d+) 0 R/g)) {
        const map = cmaps.get(f[2]);
        if (map) fonts.set(f[1], map);
      }
    }
  }

  const out: string[] = [];
  for (const o of objects.values()) {
    if (!o.stream || !/\bBT\b/.test(o.stream) || /\/ToUnicode|begincmap/.test(o.stream)) continue;
    let font = new Map<number, string>();
    for (const t of o.stream.matchAll(/\/([\w.+-]+)\s+[\d.]+\s+Tf|\[((?:[^\]\\]|\\.)*)\]\s*TJ|(<[0-9A-Fa-f\s]*>|\((?:[^)\\]|\\.)*\))\s*Tj|\bET\b/g)) {
      if (t[1]) font = fonts.get(t[1]) ?? font;
      else if (t[2] !== undefined) out.push([...t[2].matchAll(/<[0-9A-Fa-f\s]*>|\((?:[^)\\]|\\.)*\)/g)].map((s) => decode(s[0], font)).join(''));
      else if (t[3]) out.push(decode(t[3], font));
      else out.push('\n');
    }
  }
  // MigraDoc setzt nach einem Bindestrich ein neues Wort: wieder zusammenfügen; bedingte Trennstriche entfernen.
  return out.join(' ').replace(/[ \t]+/g, ' ').replace(/(\S)- (?=\S)/g, '$1-').replace(/\u00AD/g, '');
}

function parseCmap(cmap: string): Map<number, string> {
  const map = new Map<number, string>();
  const text = (hex: string) => String.fromCodePoint(...(hex.match(/.{4}/g) ?? []).map((h) => parseInt(h, 16)));
  for (const block of cmap.matchAll(/beginbfchar([\s\S]*?)endbfchar/g)) {
    for (const p of block[1].matchAll(/<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>/g)) map.set(parseInt(p[1], 16), text(p[2]));
  }
  for (const block of cmap.matchAll(/beginbfrange([\s\S]*?)endbfrange/g)) {
    for (const r of block[1].matchAll(/<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>/g)) {
      const from = parseInt(r[1], 16);
      const base = parseInt(r[3], 16);
      for (let c = from; c <= parseInt(r[2], 16); c++) map.set(c, String.fromCodePoint(base + c - from));
    }
  }
  return map;
}

function decode(token: string, font: Map<number, string>): string {
  if (token.startsWith('<')) {
    const hex = token.slice(1, -1).replace(/\s/g, '');
    const width = font.size > 0 ? 4 : 2;
    return (hex.match(new RegExp(`.{${width}}`, 'g')) ?? []).map((h) => font.get(parseInt(h, 16)) ?? '').join('');
  }
  // Einfache Schrift (WinAnsiEncoding): Escapes auflösen, Sonderzeichen von Windows-1252 übersetzen.
  return token
    .slice(1, -1)
    .replace(/\\([0-7]{1,3}|[()\\nrt])/g, (_, e: string) =>
      /^[0-7]/.test(e) ? String.fromCharCode(parseInt(e, 8)) : ({ n: '\n', r: '\r', t: '\t' } as Record<string, string>)[e] ?? e)
    .replace(/[\x80-\x9f]/g, (c) => winAnsi[c.charCodeAt(0)] ?? c);
}

const winAnsi: Record<number, string> = { 0x80: '€', 0x84: '„', 0x85: '…', 0x93: '“', 0x94: '”', 0x96: '–', 0x97: '—', 0x91: '‘', 0x92: '’' };

/** PDF über die angemeldete Sitzung der Seite laden und seinen Text liefern. */
export async function fetchPdfText(page: Page, url: string): Promise<string> {
  const base64 = await page.evaluate(async (u) => {
    const bytes = new Uint8Array(await (await fetch(u)).arrayBuffer());
    let text = '';
    for (const b of bytes) text += String.fromCharCode(b);
    return btoa(text);
  }, url);
  return pdfText(Buffer.from(base64, 'base64'));
}
