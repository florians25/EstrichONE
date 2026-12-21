import { describe, expect, it } from 'vitest';
import type { RouteDef } from '../webapp/util/router';
import { routes } from '../webapp/util/routes';

// Rechte der Standardrolle „Baustelle“ (Bauarbeiter), wie der Server sie meldet.
const worker = new Set(['bauakten.read', 'diary.write', 'files.upload', 'materials.request', 'planning.own', 'chat.use', 'devices.self_enroll']);

function allowed(route: RouteDef, granted: Set<string>): boolean {
  if (route.permission && !granted.has(route.permission)) return false;
  if (route.anyPermission && !route.anyPermission.some((p) => granted.has(p))) return false;
  return true;
}

describe('Bauarbeiter: Seiten nach Rechten', () => {
  const byName = (name: string) => routes.find((r) => r.name === name)!;

  it('erreicht Bauakten, aber keine Karte, Dokumente, Stammdaten oder das Aktenarchiv', () => {
    expect(allowed(byName('bauakten'), worker)).toBe(true);
    expect(allowed(byName('bauakte'), worker)).toBe(true);
    for (const name of ['siteMap', 'documents', 'masterData', 'dossiers']) {
      expect(allowed(byName(name), worker), name).toBe(false);
    }
  });

  it('Büro mit „Alle Bauakten sehen“ und „Dokumente sehen“ behält alle Seiten', () => {
    const office = new Set([...worker, 'bauakten.read_unassigned', 'documents.read']);
    for (const name of ['siteMap', 'documents', 'masterData', 'dossiers']) {
      expect(allowed(byName(name), office), name).toBe(true);
    }
  });
});
