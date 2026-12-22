// Verpackt das UI5-Build-Ergebnis für Caddy (docker/web.Dockerfile):
// - Alle Skripte, Stile und Themes liegen unter /ui-<hash>/ – Caddy liefert *.js/*.css als „immutable“ aus,
//   der Inhalts-Hash im Pfad sorgt dafür, dass ein Update sofort ankommt. index.html wird nie zwischengespeichert.
// - Nicht benötigte Dateien (Quelltexte der Themes, Source-Maps, Debug-Varianten, fremde Sprachen) entfallen.
// Aufruf: node scripts/package.mjs <build-ordner> <ziel-ordner>
import { createHash } from 'node:crypto';
import { cpSync, existsSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { join, relative } from 'node:path';

const [source = 'build', target = 'dist'] = process.argv.slice(2);

function walk(dir) {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    return statSync(path).isDirectory() ? walk(path) : [path];
  });
}

function unwanted(path) {
  const name = path.split('/').pop();
  if (/\.(less|map|ts)$/.test(name) || /-dbg\.js$/.test(name) || /-dbg\.[a-z]+\.js$/.test(name) || /-RTL\.css$/.test(name)) {
    return true;
  }
  if (name.endsWith('.properties')) {
    const match = name.match(/_([a-z]{2,3})(?:_[A-Za-z0-9]+)?\.properties$/);
    return match !== null && !['de', 'en'].includes(match[1]);
  }
  return false;
}

// PDF-Anzeige der Baupläne: pdf.js bleibt ein eigenes ES-Modul mit Worker und wird erst beim Öffnen eines Plans geladen.
const pdfjs = join('node_modules', 'pdfjs-dist');
const pdfTarget = join(source, 'thirdparty', 'pdfjs');
for (const [from, to] of [['legacy/build/pdf.min.mjs', 'pdf.min.mjs'], ['legacy/build/pdf.worker.min.mjs', 'pdf.worker.min.mjs'],
  ['standard_fonts', 'standard_fonts'], ['wasm', 'wasm'], ['LICENSE', 'LICENSE']]) {
  cpSync(join(pdfjs, from), join(pdfTarget, to), { recursive: true });
}

rmSync(target, { recursive: true, force: true });
// Einstiegsseiten (nie zwischengespeichert): App und eigenständige Störungs-, Wartungs- und Update-Seite (stoerung.html).
const pages = ['index.html', 'stoerung.html'];
const files = walk(source).filter((f) => !unwanted(f) && !pages.includes(relative(source, f)));
const hash = createHash('sha256');
for (const file of files.sort()) {
  hash.update(relative(source, file));
  hash.update(readFileSync(file));
}
const version = `ui-${hash.digest('hex').slice(0, 12)}`;
const base = join(target, version);
for (const file of files) {
  cpSync(file, join(base, relative(source, file)));
}

for (const page of pages) {
  if (!existsSync(join(source, page))) continue;
  const html = readFileSync(join(source, page), 'utf8')
    .replaceAll('"/resources/', `"/${version}/resources/`)
    .replaceAll('"estrichone": "/"', `"estrichone": "/${version}/"`)
    .replaceAll('href="/boot.css"', `href="/${version}/boot.css"`);
  if (html.includes('"/resources/')) {
    throw new Error(`${page} enthält noch unversionierte Pfade.`);
  }
  writeFileSync(join(target, page), html);
}
if (existsSync('public')) {
  cpSync('public', target, { recursive: true });
}
console.log(`Verpackt: ${files.length} Dateien unter /${version}/`);
