import { describe, expect, it } from 'vitest';
import { matchArticles, requestLines, type RequestDraft } from '../webapp/util/materialLines';

const articles = [
  { id: 'a', name: 'Zementestrich CT-C25-F4', articleNumber: 'ZE-2540', supplierName: 'Baustoffe Muster' },
  { id: 'b', name: 'Randdämmstreifen 10 mm', articleNumber: 'RD-10', supplierName: null },
];
const draft = (changes: Partial<RequestDraft>): RequestDraft => ({ id: '1', text: '', article: null, quantity: 1, unit: 'Stk', notes: '', photoFileId: null, ...changes });

describe('Material anfordern', () => {
  it('sucht in Bezeichnung, Artikelnummer und Lieferant, alle Wörter müssen passen', () => {
    expect(matchArticles(articles, 'rd-10').map((a) => a.id)).toEqual(['b']);
    expect(matchArticles(articles, 'zement muster').map((a) => a.id)).toEqual(['a']);
    expect(matchArticles(articles, 'zement rand')).toEqual([]);
  });

  it('übernimmt Termin und Lieferart für alle Zeilen und lässt leere Zeilen weg', () => {
    const lines = requestLines([draft({ text: ' Fugenband ', notes: ' ' }), draft({ id: '2' })], '2026-12-23', 'pickup');
    expect(lines).toHaveLength(1);
    expect(lines[0]).toMatchObject({ id: '1', description: 'Fugenband', notes: null, neededBy: '2026-12-23', deliveryMode: 'pickup', catalogItemId: null, materialId: null });
  });

  it('behält den Artikelbezug nur bei unverändertem Text', () => {
    const article = { id: 'b', name: 'Randdämmstreifen 10 mm', source: 'material' as const, articleNumber: 'RD-10' };
    expect(requestLines([draft({ text: article.name, article })], '', 'site')[0]).toMatchObject({ materialId: 'b', articleNumber: 'RD-10', neededBy: null });
    expect(requestLines([draft({ text: 'Randdämmstreifen 12 mm', article })], '', 'site')[0]).toMatchObject({ materialId: null, articleNumber: null });
  });
});
