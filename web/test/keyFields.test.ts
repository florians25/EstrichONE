import { describe, expect, it } from 'vitest';
import { keyFieldRows, moveKeyField } from '../webapp/util/keyFields';
import { DEFAULT_KEY_FIELDS, KEY_FIELDS_MAX, keyFacts, keyFieldKeys, viewGroups, type FormSchema } from '../webapp/util/formSchema';
import { freeTextBlocks } from '../webapp/util/freeText';

const schema: FormSchema = {
  id: 's', key: 'bauakte', version: 3, lists: { screedType: [{ key: 'ct', label: 'Zementestrich (CT)', shortLabel: 'CT' }] },
  groups: [
    { key: 'bauvorhaben', label: 'Bauvorhaben', fields: [
      { key: 'objectType', label: 'Objektart', type: 'text', path: 'project.objectType' },
      { key: 'totalArea', label: 'Gesamtfläche', type: 'number', path: 'project.totalArea', unit: 'm²' },
      { key: 'plannedStart', label: 'Ausführung von', type: 'date', path: 'plannedStart' },
      { key: 'desiredDate', label: 'Wunschtermin', type: 'date', path: 'project.desiredDate' },
    ] },
    { key: 'estrich', label: 'Estrich', fields: [
      { key: 'screedType', label: 'Estrichart', type: 'select', path: 'project.screedType', list: 'screedType' },
      { key: 'nominalThicknessMm', label: 'Nenndicke', type: 'integer', path: 'project.nominalThicknessMm', unit: 'mm' },
      { key: 'notizen', label: 'Notizen', type: 'textarea', path: 'project.custom.notizen' },
    ] },
  ],
};
const akte = { project: { screedType: 'ct', nominalThicknessMm: 65, totalArea: 120 }, plannedStart: '2026-12-10', plannedEnd: null } as never;

describe('Wichtigste Angaben', () => {
  it('nimmt die Auswahl des Servers in ihrer Reihenfolge, ohne Freitexte und unbekannte oder doppelte Felder', () => {
    expect(keyFieldKeys({ ...schema, keyFields: ['totalArea', 'notizen', 'gibtEsNicht', 'screedType'] })).toEqual(['totalArea', 'screedType']);
    expect(keyFieldKeys({ ...schema, keyFields: ['totalArea', 'screedType', 'objectType', 'plannedStart', 'nominalThicknessMm', 'totalArea'] }))
      .toHaveLength(5);
    expect(keyFieldKeys({ ...schema, keyFields: [] })).toEqual([]);
  });

  it('nutzt bei älteren Servern ohne Auswahl die Vorgabe', () => {
    expect(DEFAULT_KEY_FIELDS.length).toBeLessThanOrEqual(KEY_FIELDS_MAX);
    expect(DEFAULT_KEY_FIELDS).toEqual(expect.arrayContaining(['projectType', 'baseLeveling', 'construction', 'strengthClass', 'heatingType']));
    expect(keyFieldKeys(schema)).toEqual(['screedType', 'nominalThicknessMm', 'totalArea', 'desiredDate']);
  });

  it('zeigt die Wichtigsten Angaben oben und den Rest unter Alle Basisdaten', () => {
    const s = { ...schema, keyFields: ['nominalThicknessMm', 'screedType'] };
    expect(keyFacts(s, akte)).toEqual([
      { key: 'nominalThicknessMm', label: 'Nenndicke', value: '65 mm' },
      { key: 'screedType', label: 'Estrichart', value: 'Zementestrich (CT)' },
    ]);
    const rest = viewGroups(s, akte, { skipTextareas: true, skipKeys: keyFieldKeys(s) });
    expect(rest.flatMap((g) => g.rows.map((r) => r.label))).toEqual(['Objektart', 'Gesamtfläche', 'Ausführung von', 'Wunschtermin']);
  });

  it('Übersicht: leere Felder und Gruppen ohne Werte entfallen auf Wunsch', () => {
    const s = { ...schema, keyFields: ['nominalThicknessMm', 'screedType'] };
    const rest = viewGroups(s, akte, { skipTextareas: true, skipEmpty: true, skipKeys: [...keyFieldKeys(s), 'plannedStart'] });
    expect(rest).toEqual([{ label: 'Bauvorhaben', rows: [{ label: 'Gesamtfläche', value: '120,00 m²' }] }]);
    expect(viewGroups(s, { project: {}, plannedStart: null, plannedEnd: null } as never, { skipEmpty: true })).toEqual([]);
  });

  it('Bemerkungen stehen immer als Textblock, auch leer', () => {
    const blocks = freeTextBlocks(schema, { siteNotes: null, description: null, project: {} } as never);
    const remarks = blocks.find((b) => b.key === 'description')!;
    expect(remarks.label).toBe('Bemerkungen');
    expect(remarks.text).toBe('');
    expect(remarks.emptyText).toBe('Keine Bemerkungen');
  });

  it('Verwaltung: Zeilen mit Platz, Verschieben am Rand ohne Wirkung', () => {
    const available = [{ key: 'a', label: 'A', type: 'text', group: 'G' }, { key: 'b', label: 'B', type: 'text', group: 'G' }];
    expect(keyFieldRows(['b', 'x', 'a'], available)).toEqual([
      { key: 'b', position: 1, label: 'B', group: 'G', typeText: 'Text' }, { key: 'a', position: 2, label: 'A', group: 'G', typeText: 'Text' },
    ]);
    expect(moveKeyField(['a', 'b', 'c'], 'c', -1)).toEqual(['a', 'c', 'b']);
    expect(moveKeyField(['a', 'b'], 'a', -1)).toEqual(['a', 'b']);
  });
});
