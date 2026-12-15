import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

// Störungsseite (webapp/stoerung.html): muss ohne App, ohne API und ohne weitere Dateien vollständig funktionieren.
const html = readFileSync(resolve(process.cwd(), 'webapp/stoerung.html'), 'utf8');

describe('Störungsseite', () => {
  it('ist in sich geschlossen: keine externen Skripte, Stylesheets, Bilder oder Schriften', () => {
    expect(html).not.toMatch(/<script[^>]+src=/i);
    expect(html).not.toMatch(/<link[^>]+rel="stylesheet"/i);
    expect(html).not.toMatch(/<img[^>]+src="(?!data:)/i);
    expect(html).not.toMatch(/url\((?!["']?data:)/i);
    expect(html).not.toMatch(/https?:\/\/(?!www\.w3\.org\/2000\/svg)/i);
    expect(html).not.toContain('/resources/');
  });

  it('hell und dunkel, für Telefone, auf Deutsch', () => {
    expect(html).toContain('<html lang="de">');
    expect(html).toContain('prefers-color-scheme: dark');
    expect(html).toContain('name="viewport"');
  });

  it('fragt Wartung, Update, Schema-Update und Bereitschaft ab und kehrt selbst zurück', () => {
    for (const url of ['/wartung-status.json', '/update-status.json', '/migration-status.json', '/health/ready']) expect(html).toContain(url);
    expect(html).toContain('location.replace(back)');
    expect(html).toMatch(/OUTAGE_SECONDS = 1[0-5]/);
  });

  it('nennt keine technischen Einzelheiten und keine Firma', () => {
    expect(html).not.toMatch(/stack|exception|traceId|docker compose/i);
    expect(html).not.toContain(' – ');
  });
});
