import { describe, expect, it } from 'vitest';
import { appointmentSpan, partyBody, splitSchema } from '../webapp/util/bauakteDraft';
import type { FormSchema, SchemaField } from '../webapp/util/formSchema';

const field = (key: string, required = false): SchemaField => ({ key, label: key, type: 'text', path: `project.${key}`, required });

describe('Anlage-Assistent: Formular-Schema aufteilen', () => {
  const schema: FormSchema = {
    id: 's', key: 'bauakte', version: 1, lists: {},
    groups: [
      { key: 'bauvorhaben', label: 'Bauvorhaben', fields: [field('objectType'), field('floors'), field('totalArea'), field('desiredDate'), field('plannedStart'), field('plannedEnd'), field('priority')] },
      { key: 'estrich', label: 'Estrich', fields: [field('screedType'), field('construction'), field('nominalThicknessMm'), field('strengthClass')] },
      { key: 'baustelle', label: 'Baustelle', fields: [field('buildingAccess'), field('mixingSite'), { ...field('waterOnSite'), type: 'boolean' }, field('residualSand')] },
      { key: 'eigene', label: 'Eigene Felder', fields: [field('bauherrNummer', true), field('farbe'), { ...field('anfahrt'), type: 'textarea' }, { ...field('kranstellplatz'), builtin: false }] },
      { key: 'bemerkungen', label: 'Bemerkungen', fields: [{ ...field('hinweise'), type: 'textarea' }, { ...field('semiTrailerAccess'), type: 'boolean', builtin: true }] },
    ],
  };

  it('Objekt und Estrich, Baustellenbedingungen, Termine ohne Ausführung von/bis, Freitexte zuletzt', () => {
    const { object, conditions, schedule, texts } = splitSchema(schema);
    expect(object.groups.map((g) => [g.label, g.fields.map((f) => f.key)])).toEqual([
      ['Bauvorhaben', ['objectType', 'floors', 'totalArea']],
      ['Estrich', ['screedType', 'construction', 'nominalThicknessMm', 'strengthClass']],
      ['Eigene Felder', ['bauherrNummer', 'farbe', 'kranstellplatz']],
    ]);
    expect(conditions.groups.map((g) => g.fields.map((f) => f.key))).toEqual([['buildingAccess', 'mixingSite', 'waterOnSite', 'residualSand', 'semiTrailerAccess']]);
    expect(schedule.groups.map((g) => g.fields.map((f) => f.key))).toEqual([['desiredDate', 'priority']]);
    expect(texts.groups.map((g) => [g.label, g.fields.map((f) => f.key)])).toEqual([['Eigene Felder', ['anfahrt']], ['Bemerkungen', ['hinweise']]]);
    // Kein Feld doppelt, Ausführung von/bis bei der Anlage nicht gefragt.
    const keys = [object, conditions, schedule, texts].flatMap((p) => p.groups.flatMap((g) => g.fields.map((f) => f.key)));
    expect(new Set(keys).size).toBe(keys.length);
    expect(keys).not.toContain('plannedStart');
    expect(keys).not.toContain('plannedEnd');
  });

  it('leere Bereiche entfallen', () => {
    const { conditions, schedule, texts } = splitSchema({ ...schema, groups: [{ key: 'x', label: 'X', fields: [field('objectType')] }] });
    expect(schedule.groups).toEqual([]);
    expect(conditions.groups).toEqual([]);
    expect(texts.groups).toEqual([]);
  });
});

describe('Anlage-Assistent: Beteiligte und Termin', () => {
  it('Beteiligter nur mit Name oder Firma; ohne Namen gilt die Firma', () => {
    expect(partyBody('siteManager', { name: ' ', company: '', phone: '0871 1', email: '' })).toBeNull();
    expect(partyBody('architect', { name: '', company: 'Architekturbüro Lehner', phone: ' 0871 12345 ', email: '' })).toEqual({
      role: 'architect', contactId: null, name: 'Architekturbüro Lehner', company: 'Architekturbüro Lehner', phone: '0871 12345', email: null, note: null, version: null,
    });
    expect(partyBody('siteManager', { name: 'Thomas Berger', company: 'Wohnbau Süd GmbH', phone: '', email: 't.berger@example.de' })?.name).toBe('Thomas Berger');
  });

  it('Termin aus Datum, Uhrzeit und Dauer (lokale Zeit, auch über Mitternacht)', () => {
    expect(appointmentSpan('2026-11-12', '09:00', 60)).toEqual({ start: '2026-11-12T09:00:00', end: '2026-11-12T10:00:00' });
    expect(appointmentSpan('2026-11-12', '23:30', 90)).toEqual({ start: '2026-11-12T23:30:00', end: '2026-11-13T01:00:00' });
    expect(appointmentSpan('', '09:00', 60)).toBeNull();
    expect(appointmentSpan('2026-11-12', '', 60)).toBeNull();
  });
});
