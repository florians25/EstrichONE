import { describe, expect, it } from 'vitest';
import {
  filterMaterialRows, materialDeviationValue, materialImportItems, materialImportText, materialPreviewRows, materialPreviewSummary, materialStateText, materialSyncHelp,
  materialSyncNext, materialSyncStand, type LexwareMaterialPreview, type LexwareMaterialSyncStatus,
} from '../webapp/util/lexware';

const at = (iso: string) => `am ${iso.slice(0, 10)}`;
const status = (extra: Partial<LexwareMaterialSyncStatus> = {}): LexwareMaterialSyncStatus => ({
  mode: 'interval', createInLexware: false, running: false, lastAt: null, lastResult: null, lastError: null, articlesAt: null, articlesCount: 0,
  linked: 0, withDeviations: 0, nextAt: null, ...extra,
});

const article = (id: string, title: string, extra: Partial<LexwareMaterialPreview['items'][number]['article']> = {}) => ({
  id, title, description: null, articleNumber: null, unit: 'Sack', netPrice: 7.9, taxRate: 19, url: `https://app.lexware.de/${id}`, ...extra,
});

const preview: LexwareMaterialPreview = {
  loadedAt: '2026-12-09T10:00:00Z', total: 4, new: 2, linked: 1, duplicates: 1, services: 2,
  items: [
    { article: article('a1', 'Randdämmstreifen 8 mm', { articleNumber: 'RD-8', unit: 'm', netPrice: 0.85 }), state: 'new', match: null },
    { article: article('a2', 'Trittschalldämmung 30 mm'), state: 'new', match: null },
    { article: article('a3', 'Fließestrich CA-C30'), state: 'duplicate',
      match: { materialId: 'm1', name: 'Fließestrich CA C30', number: 'M-0007', unit: 't', linked: false, reasons: ['gleiche Bezeichnung'] } },
    { article: article('a4', 'Zementestrich CT-C25'), state: 'linked',
      match: { materialId: 'm2', name: 'Zementestrich CT-C25', number: 'M-0001', unit: 'Sack', linked: true, reasons: [] } },
  ],
};

describe('Lexware Office: Materialabgleich', () => {
  it('Erläuterung je Grundeinstellung', () => {
    expect(materialSyncHelp('off')).toContain('Jetzt abgleichen');
    expect(materialSyncHelp('interval')).toContain('Alle 2 Stunden');
    expect(materialSyncHelp('immediate')).toContain('15 Minuten');
  });

  it('Stand: läuft, noch nie, Fehler, Ergebnis mit Abweichungen', () => {
    expect(materialSyncStand(status({ running: true }), at).state).toBe('Information');
    expect(materialSyncStand(status({ mode: 'off' }), at).text).toBe('Noch kein Materialabgleich.');
    expect(materialSyncStand(status({ lastAt: '2026-12-09T08:00:00Z', lastError: 'Zeitüberschreitung.' }), at).state).toBe('Error');
    expect(materialSyncStand(status({ lastAt: '2026-12-09T08:00:00Z', lastResult: '2 Artikel aktualisiert' }), at))
      .toEqual({ text: 'Letzter Abgleich am 2026-12-09: 2 Artikel aktualisiert', state: 'Success' });
    expect(materialSyncStand(status({ lastAt: '2026-12-09T08:00:00Z', withDeviations: 1 }), at).state).toBe('Warning');
  });

  it('Nächster Lauf und lokale Artikelliste', () => {
    expect(materialSyncNext(status({ linked: 3, withDeviations: 1, nextAt: '2026-12-09T10:00:00Z', articlesAt: '2026-12-09T08:00:00Z', articlesCount: 12 }), at))
      .toBe('3 Materialien verknüpft, 1 mit Abweichungen. Nächster vollständiger Abgleich: am 2026-12-09. Lokale Artikelliste: 12 Artikel, Stand am 2026-12-09');
    expect(materialSyncNext(status({ mode: 'off', linked: 1, nextAt: '2026-12-09T10:00:00Z' }), at)).toBe('1 Material verknüpft');
  });

  it('Abgleichstand am Material', () => {
    expect(materialStateText(null).text).toBe('Nicht mit Lexware Office verknüpft');
    const deviations = [{ field: 'netPrice', label: 'Preis netto', estrichOne: '8.4', lexware: '8.1' }];
    expect(materialStateText({ materialId: 'm1', state: 'deviations', lexwareArticleId: 'a1', url: null, syncedAt: null, deviations, error: null, origin: 'linked' }))
      .toEqual({ text: 'Eine Abweichung zu Lexware Office', state: 'Warning' });
    expect(materialStateText({ materialId: 'm1', state: 'missing', lexwareArticleId: 'a1', url: null, syncedAt: null, deviations: [], error: null, origin: null }).text)
      .toContain('bleibt alles erhalten');
  });

  it('Vorschau: neue Waren vorausgewählt, Dublette schlägt Verknüpfen vor, Leistungen gezählt', () => {
    const rows = materialPreviewRows(preview);
    expect(rows.map((r) => [r.state, r.selected, r.action])).toEqual([
      ['new', true, 'create'], ['new', true, 'create'], ['duplicate', false, 'link'], ['linked', false, 'create'],
    ]);
    expect(rows[0].priceText).toBe('0,85 € je m');
    expect(rows[2].matchText).toBe('M-0007 Fließestrich CA C30');
    expect(filterMaterialRows(rows, 'open', '').length).toBe(3);
    expect(filterMaterialRows(rows, 'new', 'rand').map((r) => r.id)).toEqual(['a1']);
    expect(materialPreviewSummary(preview)).toBe('4 Waren in Lexware Office, 2 neu, 1 mögliche Dublette, 1 bereits verknüpft. 2 Leistungen werden nicht angeboten; '
      + 'Leistungen pflegen Sie unter „Artikel und Leistungen“.');
  });

  it('„Alle übernehmen“ nimmt nur neue Waren; Auswahl übernimmt die Entscheidung bei Dubletten', () => {
    const rows = materialPreviewRows(preview);
    expect(materialImportItems(rows, true)).toEqual([{ lexwareArticleId: 'a1', action: 'create' }, { lexwareArticleId: 'a2', action: 'create' }]);
    rows[1].selected = false;
    rows[2].selected = true;
    rows[3].selected = true;
    expect(materialImportItems(rows, false)).toEqual([{ lexwareArticleId: 'a1', action: 'create' }, { lexwareArticleId: 'a3', action: 'link', materialId: 'm1' }]);
    rows[2].action = 'createAnyway';
    expect(materialImportItems(rows, false)[1]).toEqual({ lexwareArticleId: 'a3', action: 'createAnyway' });
  });

  it('Abweichungswerte deutsch formatiert', () => {
    expect(materialDeviationValue('netPrice', '8.4')).toBe('8,40\u00a0€');
    expect(materialDeviationValue('taxRate', '7')).toBe('7 %');
    expect(materialDeviationValue('title', null)).toBe('leer');
    expect(materialDeviationValue('unitName', 'Sack')).toBe('Sack');
  });

  it('Ergebnis als Satz ohne Gedankenstriche', () => {
    expect(materialImportText({ created: 2, linked: 1, skipped: 1, issues: [] })).toBe('2 Materialien angelegt, 1 verknüpft, 1 übersprungen');
    expect(materialImportText({ created: 1, linked: 0, skipped: 0, issues: [] })).toBe('1 Material angelegt');
    for (const text of [materialSyncHelp('off'), materialSyncHelp('interval'), materialSyncHelp('immediate'), materialPreviewSummary(preview)]) {
      expect(text).not.toMatch(/[–—·]/);
    }
  });
});
