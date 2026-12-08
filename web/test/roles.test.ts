import { describe, expect, it } from 'vitest';
import { groupPermissions, groupState, matchesPermission, permissionLabel, startHelp, startOptions, startPermissions } from '../webapp/util/roles';

const catalog = [
  { code: 'bauakten.read', group: 'Bauakten', description: 'Alle Bauakten sehen', label: 'Bauakten sehen' },
  { code: 'invoices.read', group: 'Lexware Office', description: 'Belege aus Lexware Office sehen', label: 'Belege und Beträge sehen' },
  { code: 'lexware.open', group: 'Lexware Office', description: 'Belege als PDF öffnen', label: 'Beleg-PDF öffnen' },
  { code: 'chat.use', group: 'Chat', description: 'Chat nutzen' },
];
const groups = [{ name: 'Lexware Office', description: 'Belege, Beträge und Kunden aus Lexware Office.' }, { name: 'Bauakten', description: 'Bauakten.' }];
const templates = [
  { key: 'buero', name: 'Büro', description: 'Büro mit Lexware Office.', permissions: ['bauakten.read', 'invoices.read', 'lexware.open'] },
  { key: 'baustelle', name: 'Mitarbeiter Baustelle', description: 'Ohne Lexware Office.', permissions: ['bauakten.read'] },
];

describe('Rollen und Rechte', () => {
  it('Bereiche in fester Reihenfolge, unbekannte Bereiche danach', () => {
    const grouped = groupPermissions(catalog, groups);
    expect(grouped.map((g) => g.name)).toEqual(['Lexware Office', 'Bauakten', 'Chat']);
    expect(grouped[0].permissions.map((p) => p.code)).toEqual(['invoices.read', 'lexware.open']);
    expect(grouped[2].description).toBe('');
  });

  it('Kurzer Name, Suche über Name, Erklärung und Code', () => {
    expect(permissionLabel(catalog[1])).toBe('Belege und Beträge sehen');
    expect(permissionLabel(catalog[3])).toBe('Chat nutzen');
    expect(matchesPermission(catalog[2], 'pdf')).toBe(true);
    expect(matchesPermission(catalog[2], 'lexware.open')).toBe(true);
    expect(matchesPermission(catalog[2], 'lexware chat')).toBe(false);
  });

  it('Zustand eines Bereichs je Rolle', () => {
    expect(groupState(new Set(['invoices.read', 'lexware.open']), ['invoices.read', 'lexware.open'])).toBe('all');
    expect(groupState(new Set(['invoices.read']), ['invoices.read', 'lexware.open'])).toBe('some');
    expect(groupState(new Set(), ['invoices.read'])).toBe('none');
  });

  it('Vorlagen und vorhandene Rollen als Ausgangspunkt', () => {
    const roles = [{ id: 'r1', name: 'Disposition', permissions: ['chat.use'] }];
    expect(startOptions(templates, roles).map((o) => o.key)).toEqual(['', 'vorlage:buero', 'vorlage:baustelle', 'rolle:r1']);
    expect(startPermissions('vorlage:baustelle', templates, roles)).toEqual(['bauakten.read']);
    expect(startPermissions('rolle:r1', templates, roles)).toEqual(['chat.use']);
    expect(startPermissions('', templates, roles)).toEqual([]);
    expect(startHelp('vorlage:baustelle', templates)).toBe('Ohne Lexware Office.');
    for (const o of startOptions(templates, roles)) expect(o.text).not.toMatch(/[–—·]/);
  });
});
