import { describe, expect, it } from 'vitest';
import { formFields, keyFacts, viewGroups, writeValues, type FormSchema } from '../webapp/util/formSchema';

const schema: FormSchema = {
  id: 's', key: 'bauakte', version: 1,
  lists: { heatingType: [{ key: 'water', label: 'Warmwasser-Fußbodenheizung', shortLabel: null }, { key: 'dry', label: 'Trockensystem', shortLabel: null }] },
  groups: [{ key: 'estrich', label: 'Estrich', fields: [
    { key: 'underfloorHeating', label: 'Fußbodenheizung', type: 'boolean', path: 'project.underfloorHeating', builtin: true },
    { key: 'heatingType', label: 'Art der Fußbodenheizung', type: 'select', path: 'project.heatingType', list: 'heatingType', builtin: true,
      showIf: 'underfloorHeating' },
    { key: 'waterOnSite', label: 'Wasser vor Ort', type: 'boolean', path: 'project.waterOnSite', builtin: true },
    { key: 'waterOnSiteLocation', label: 'Ort Wasseranschluss', type: 'text', path: 'project.waterOnSiteLocation', builtin: true, showIf: 'waterOnSite' },
  ] }],
};
const rows = (project: Record<string, unknown>) => viewGroups(schema, { project, plannedStart: null, plannedEnd: null } as never)
  .flatMap((g) => g.rows.map((r) => `${r.label}: ${r.value}`));

describe('Art der Fußbodenheizung', () => {
  it('steht direkt unter Fußbodenheizung und erscheint im Formular nur bei „ja“', () => {
    const fields = formFields(schema).filter((f) => f.type !== 'section');
    expect(fields.map((f) => f.key).slice(0, 2)).toEqual(['underfloorHeating', 'heatingType']);
    expect(fields.find((f) => f.key === 'heatingType')?.visibleWhen).toBe('underfloorHeating');
  });

  it('zeigt die Art in den Basisdaten und Wichtigsten Angaben nur bei „ja“', () => {
    expect(rows({ underfloorHeating: true, heatingType: 'water' })).toContain('Art der Fußbodenheizung: Warmwasser-Fußbodenheizung');
    expect(rows({ underfloorHeating: false, heatingType: 'water' }).join('|')).not.toContain('Art der Fußbodenheizung');
    expect(rows({ heatingType: 'water' }).join('|')).not.toContain('Art der Fußbodenheizung');
    const facts = (project: Record<string, unknown>) =>
      keyFacts({ ...schema, keyFields: ['underfloorHeating', 'heatingType'] }, { project, plannedStart: null, plannedEnd: null } as never).map((f) => f.key);
    expect(facts({ underfloorHeating: true, heatingType: 'dry' })).toEqual(['underfloorHeating', 'heatingType']);
    expect(facts({ underfloorHeating: false, heatingType: 'dry' })).toEqual(['underfloorHeating']);
  });

  it('behält die gespeicherte Art bei „nein“, leert aber den Ort des Wasseranschlusses', () => {
    const { project } = writeValues(schema,
      { underfloorHeating: false, heatingType: 'dry', waterOnSite: false, waterOnSiteLocation: 'Außenhahn' }, {});
    expect(project.heatingType).toBe('dry');
    expect(project.underfloorHeating).toBe(false);
    expect(project.waterOnSiteLocation).toBeNull();
  });
});
