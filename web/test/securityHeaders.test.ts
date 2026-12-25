import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

// Sicherheitsheader der Weboberfläche (deploy/Caddyfile) und security.txt (RFC 9116) – docs/sicherheit.md, Abschnitt App.
const caddyfile = readFileSync(resolve(process.cwd(), '../deploy/Caddyfile'), 'utf8');
const headers = (name: string) => [...caddyfile.matchAll(new RegExp(`${name} "([^"]+)"`, 'g'))].map((m) => m[1]);
// Header der App (die Störungsseite hat eine eigene, engere CSP, siehe unten).
const header = (name: string) => headers(name).find((v) => name !== 'Content-Security-Policy' || v.startsWith("default-src 'self'")) ?? '';

describe('Sicherheitsheader', () => {
  it('CSP ohne unsafe-eval und Inline-Skripte, ohne Einbetten in fremde Seiten', () => {
    const csp = header('Content-Security-Policy');
    expect(csp).toMatch(/^default-src 'self'/);
    expect(csp).toContain("script-src 'self';");
    expect(csp).not.toContain('unsafe-eval');
    expect(csp).not.toMatch(/script-src[^;]*unsafe-inline/);
    expect(csp).toContain("frame-ancestors 'none'");
    expect(csp).toContain("object-src 'none'");
    expect(csp).toContain("base-uri 'self'");
  });

  it('Störungsseite: CSP ohne fremde Quellen, Skript nur eingebettet, Abfragen nur an diesen Server', () => {
    const csp = headers('Content-Security-Policy').find((v) => v.startsWith("default-src 'none'")) ?? '';
    expect(csp).toContain("script-src 'unsafe-inline';");
    expect(csp).toContain("connect-src 'self';");
    expect(csp).toContain("frame-ancestors 'none'");
    expect(csp).not.toMatch(/https?:|\*/);
  });

  it('Webformulare: kurze Adressen zur API, ohne die Einbettungssperre der Weboberfläche', () => {
    for (const [short, api] of [['formular', 'forms'], ['anfrage', 'status']]) {
      const block = caddyfile.match(new RegExp(`\\thandle /${short}/\\* \\{([^}]*)\\}`))?.[1] ?? '';
      expect(block).toContain(`/api/v1/public/inquiries/${api}/`);
      expect(block).not.toContain('header');
    }
  });

  it('Permissions-Policy nur für Kamera, Mikrofon, Standort (eigene Seite)', () => {
    const policy = header('Permissions-Policy');
    expect(policy).toContain('camera=(self)');
    expect(policy).toContain('payment=()');
    expect(policy).toContain('usb=()');
    expect(header('X-Frame-Options')).toBe('DENY');
    expect(header('Cross-Origin-Opener-Policy')).toBe('same-origin');
  });

  it('security.txt mit Kontakt und gültigem Ablaufdatum', () => {
    const text = readFileSync(resolve(process.cwd(), 'public/.well-known/security.txt'), 'utf8');
    expect(text).toMatch(/^Contact: https:\/\//m);
    const expires = Date.parse(text.match(/^Expires: (.+)$/m)?.[1] ?? '');
    expect(expires).toBeGreaterThan(Date.now());
    expect(expires).toBeLessThan(Date.now() + 400 * 24 * 3600 * 1000); // höchstens ein Jahr im Voraus (RFC 9116)
  });
});
