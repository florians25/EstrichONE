import { describe, expect, it } from 'vitest';
import {
  allItems, allText, filterRows, importItems, previewRows, previewSummary, progressPercent, progressText, resultText, startText,
  type LexwareImportJobStatus, type LexwareImportPreview,
} from '../webapp/util/lexwareImport';

const contact = (id: string, name: string, extra: Record<string, unknown> = {}) => ({
  id, name, isCompany: true, customerNumber: null, street: 'Musterweg 1', postalCode: '12345', city: 'Musterstadt', email: null, phone: null,
  url: `https://app.lexware.de/${id}`, linkedContactId: null, linkedContactName: null, ...extra,
});
const customer = (id: string, name: string, linked: string | null = null) => ({
  id, name, isCompany: true, customerNumber: 'K-1001', street: null, postalCode: null, city: null, email: null, phone: null, archived: false,
  linkedLexwareContactId: linked,
});

const preview: LexwareImportPreview = {
  loadedAt: '2026-12-08T10:00:00Z', total: 4, new: 1, linked: 1, duplicates: 2, truncated: false,
  items: [
    { contact: contact('lx-1', 'Bau Nord GmbH'), state: 'new', match: null },
    { contact: contact('lx-2', 'Estrich Süd GmbH'), state: 'duplicate', match: { customer: customer('c-2', 'Estrich Süd GmbH'), score: 80, reasons: ['gleicher Name'], strong: false } },
    { contact: contact('lx-3', 'Fliesen West KG'), state: 'duplicate', match: { customer: customer('c-3', 'Fliesen West KG', 'lx-9'), score: 70, reasons: ['gleiche Anschrift'], strong: false } },
    { contact: contact('lx-4', 'Holzbau Ost'), state: 'linked', match: { customer: customer('c-4', 'Holzbau Ost', 'lx-4'), score: 100, reasons: [], strong: true } },
  ],
};

describe('Kunden aus Lexware übernehmen', () => {
  it('Vorschau: neue vorausgewählt, Dubletten bewusst entscheiden, verknüpfte nicht wählbar', () => {
    const rows = previewRows(preview, true);
    expect(rows.map((r) => [r.id, r.selected, r.selectable, r.action])).toEqual([
      ['lx-1', true, true, 'create'], ['lx-2', false, true, 'link'], ['lx-3', false, true, 'createAnyway'], ['lx-4', false, false, 'create'],
    ]);
    expect(rows[1].matchReasons).toBe('gleicher Name');
    expect(rows[1].stateText).toBe('Mögliche Dublette');
    expect(rows[3].matchReasons).toBe('');
    // Ohne Recht zum Verknüpfen nur „trotzdem neu anlegen“.
    expect(previewRows(preview, false)[1].action).toBe('createAnyway');
  });

  it('Filter und Suche', () => {
    const rows = previewRows(preview, true);
    expect(filterRows(rows, 'open', '').map((r) => r.id)).toEqual(['lx-1', 'lx-2', 'lx-3']);
    expect(filterRows(rows, 'linked', '').map((r) => r.id)).toEqual(['lx-4']);
    expect(filterRows(rows, 'duplicate', 'fliesen').map((r) => r.id)).toEqual(['lx-3']);
    expect(filterRows(rows, 'open', 'musterstadt nord').map((r) => r.id)).toEqual(['lx-1']);
  });

  it('Auftrag nur aus wählbaren, ausgewählten Zeilen; verknüpfen nur mit freiem Treffer', () => {
    const rows = previewRows(preview, true);
    rows.forEach((r) => { r.selected = true; });
    rows[2].action = 'link'; // Treffer bereits anderweitig verknüpft
    expect(importItems(rows)).toEqual([
      { lexwareContactId: 'lx-1', action: 'create' },
      { lexwareContactId: 'lx-2', action: 'link', contactId: 'c-2' },
      { lexwareContactId: 'lx-3', action: 'createAnyway' },
    ]);
  });

  it('Texte', () => {
    expect(previewSummary(preview)).toBe('4 Kunden in Lexware Office: 1 neu, 1 bereits verknüpft, 2 mögliche Dubletten');
    expect(startText(0)).toBe('Ausgewählte übernehmen');
    expect(startText(12)).toBe('12 Kunden übernehmen');
    const job: LexwareImportJobStatus = { running: true, total: 120, processed: 45, created: 40, linked: 3, skipped: 2, failed: 0, startedAt: null,
      finishedAt: null, message: null, issues: [] };
    expect(progressPercent(job)).toBe(38);
    expect(progressText(job)).toBe('45 von 120 bearbeitet');
    expect(resultText(job)).toBe('40 Kunden angelegt, 3 verknüpft, 2 übersprungen.');
    expect(resultText({ ...job, created: 1, failed: 1 })).toBe('1 Kunde angelegt, 3 verknüpft, 2 übersprungen, 1 fehlgeschlagen.');
    for (const text of [previewSummary(preview), resultText(job)]) expect(text).not.toMatch(/[–—·]/);
  });

  it('Alle übernehmen: alle neuen anlegen, Dubletten und verknüpfte bleiben stehen, unabhängig von Auswahl und Filter', () => {
    const rows = previewRows(preview, true);
    rows[0].selected = false;
    rows[1].selected = true;
    rows[2].selected = true;
    expect(allItems(rows)).toEqual([{ lexwareContactId: 'lx-1', action: 'create' }]);
    expect(allText(rows)).toBe('Alle übernehmen (1)');
    expect(allText(rows.filter((r) => r.state !== 'new'))).toBe('Alle übernehmen');
    expect(allItems([])).toEqual([]);
  });
});
