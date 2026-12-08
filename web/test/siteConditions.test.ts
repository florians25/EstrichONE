import { describe, expect, it } from 'vitest';
import { isShown, keyFacts, photoKey, textMaxLength, viewGroups, writeValues, type FormSchema, type SchemaField } from '../webapp/util/formSchema';

const f = (key: string, type: SchemaField['type'], extra: Partial<SchemaField> = {}): SchemaField =>
  ({ key, label: key, type, path: `project.${key}`, builtin: true, ...extra });

const schema: FormSchema = {
  id: 's', key: 'bauakte', version: 1, lists: { residualSand: [{ key: 'bigPack', label: 'BigPack' }] },
  keyFields: ['desiredDate', 'residualSand'],
  groups: [
    { key: 'bauvorhaben', label: 'Bauvorhaben', fields: [f('desiredDate', 'date')] },
    { key: 'baustelle', label: 'Baustelle', fields: [
      f('mixingSite', 'text', { photos: true }),
      f('waterOnSite', 'boolean'), f('waterOnSiteLocation', 'text', { showIf: 'waterOnSite' }),
      f('residualSand', 'select', { list: 'residualSand' }),
    ] },
  ],
} as FormSchema;

describe('Baustellenbedingungen in den Basisdaten', () => {
  it('Ort des Wasseranschlusses nur bei „ja“ sichtbar und gespeichert', () => {
    const field = schema.groups[1].fields[2];
    expect(isShown(schema, field, () => true)).toBe(true);
    expect(isShown(schema, field, () => false)).toBe(false);
    expect(isShown(schema, field, () => null)).toBe(false);
    const base = { waterOnSite: true, waterOnSiteLocation: 'Außenhahn Garage' };
    expect(writeValues(schema, { waterOnSite: false, waterOnSiteLocation: 'Außenhahn Garage' }, base).project.waterOnSiteLocation).toBeNull();
    expect(writeValues(schema, { waterOnSite: true, waterOnSiteLocation: ' Keller ' }, base).project.waterOnSiteLocation).toBe('Keller');
  });

  it('Anzeige blendet den Ort bei „nein“ aus und zeigt Restsand und Wunschtermin', () => {
    const b = { project: { waterOnSite: false, waterOnSiteLocation: 'alt', residualSand: 'bigPack', desiredDate: '2027-03-15' }, plannedStart: null, plannedEnd: null };
    const rows = viewGroups(schema, b).flatMap((g) => g.rows.map((r) => r.label));
    expect(rows).not.toContain('waterOnSiteLocation');
    expect(rows).toContain('residualSand');
    expect(keyFacts(schema, b).map((x) => x.value)).toEqual(['15.03.2027', 'BigPack']);
  });

  it('Fotos zum Mischplatz unter mixingSitePhotoIds, Längen wie auf dem Server', () => {
    expect(photoKey(schema.groups[1].fields[0])).toBe('mixingSitePhotoIds');
    expect(photoKey(schema.groups[1].fields[1])).toBeNull();
    expect(photoKey({ ...schema.groups[1].fields[0], path: 'project.custom.platz', builtin: false })).toBeNull();
    expect(textMaxLength(schema.groups[1].fields[0])).toBe(1000);
    expect(textMaxLength(schema.groups[1].fields[2])).toBe(200);
    expect(textMaxLength(f('title', 'text', { builtin: false }))).toBe(2000);
  });
});
