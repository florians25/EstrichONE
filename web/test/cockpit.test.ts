import { describe, expect, it } from 'vitest';
import { cockpitDays, dayHours, freeSlot, hours, isWeekend, stepDay, visibleDays, minutes, personDay, toSave, toTime, urgencyOf, withPerson, type PlanAssignment } from '../webapp/util/cockpitModels';

describe('Disponenten-Cockpit', () => {
  it('Tage je Ansicht', () => {
    expect(cockpitDays('day', '2026-10-27')).toEqual(['2026-10-27']);
    const week = cockpitDays('week', '2026-10-28');
    expect(week[0]).toBe('2026-10-26');
    expect(week).toHaveLength(7);
    expect(cockpitDays('twoWeeks', '2026-10-27')).toHaveLength(14);
    const month = cockpitDays('month', '2026-02-10');
    expect(month[0]).toBe('2026-02-01');
    expect(month).toHaveLength(28);
  });

  it('Dauer wie der Server: ganztägig 8 h, ohne Ende bis 16 Uhr', () => {
    expect(minutes(null, null)).toBe(480);
    expect(minutes('07:00:00', null)).toBe(480);
    expect(minutes('13:00:00', null)).toBe(180);
    expect(minutes('07:00:00', '11:30:00')).toBe(270);
    expect(toTime(390)).toBe('06:30:00');
    expect(hours(330)).toBe('5,5');
    expect(hours(480)).toBe('8');
    expect(hours(20)).toBe('0,3');
  });

  it('Dringlichkeit im Vorrat', () => {
    expect(urgencyOf({ plannedStart: '2026-10-20' }, '2026-10-27')).toBe('overdue');
    expect(urgencyOf({ plannedStart: '2026-11-02' }, '2026-10-27')).toBe('soon');
    expect(urgencyOf({ plannedStart: '2026-12-01' }, '2026-10-27')).toBe('later');
    expect(urgencyOf({ plannedStart: null }, '2026-10-27')).toBe('none');
  });

  it('Speicherform: die Tagesbesetzung wird vollständig gespeichert, unabhängig von der Kolonne', () => {
    const a = {
      id: '1', day: '2026-10-27', startTime: '07:00:00', endTime: null, activity: 'Estrich', bauakteId: 'b', bauakteNumber: null, bauakteTitle: 'EFH',
      bauakteAddress: null, crewId: 'c', crewName: 'Nord', crewColor: null, people: [{ id: 'u1', name: 'A' }, { id: 'u2', name: 'B' }],
      resources: [{ id: 'r', name: 'Sprinter', kind: 'vehicle' }], notes: null, warnings: [], version: 1, kind: 'screed', bauakteStatus: null,
    } as PlanAssignment;
    const save = toSave(a);
    expect(save.staffUserIds).toEqual(['u1', 'u2']);
    expect(save.userIds).toEqual([]);
    expect(save.resourceIds).toEqual(['r']);
    expect(toSave({ ...a, crewId: null }).staffUserIds).toEqual(['u1', 'u2']);
  });

  it('Einteilen: Person hinzufügen oder entfernen, Status am Tag', () => {
    expect(withPerson(['u1'], 'u2', true)).toEqual(['u1', 'u2']);
    expect(withPerson(['u1', 'u2'], 'u2', true)).toEqual(['u1', 'u2']);
    expect(withPerson(['u1', 'u2'], 'u1', false)).toEqual(['u2']);
    const job = { id: '1', day: '2026-10-27', bauakteTitle: 'EFH', crewName: null, people: [{ id: 'u1', name: 'A' }] } as unknown as PlanAssignment;
    const absence = { userId: 'u3', from: '2026-10-26', to: '2026-10-30', kind: 'vacation' } as never;
    const text = () => 'Urlaub';
    expect(personDay({ id: 'u1', name: 'A' }, '2026-10-27', [], [job], text)).toMatchObject({ state: 'busy', text: 'eingeteilt: EFH' });
    expect(personDay({ id: 'u2', name: 'B' }, '2026-10-27', [], [job], text)).toMatchObject({ state: 'free' });
    expect(personDay({ id: 'u3', name: 'C' }, '2026-10-27', [absence], [job], text)).toMatchObject({ state: 'absent', text: 'Urlaub' });
  });

  it('Wochenende: standardmäßig ausgeblendet, Sa/So mit Einsätzen bleiben sichtbar', () => {
    const week = cockpitDays('week', '2026-10-28').map((day) => ({ day }));
    expect(isWeekend('2026-10-31')).toBe(true);
    expect(isWeekend('2026-10-30')).toBe(false);
    expect(visibleDays(week, [], false).map((d) => d.day)).toEqual(['2026-10-26', '2026-10-27', '2026-10-28', '2026-10-29', '2026-10-30']);
    expect(visibleDays(week, [{ day: '2026-10-31' }], false).map((d) => d.day).at(-1)).toBe('2026-10-31');
    expect(visibleDays(week, [{ day: '2026-10-31' }], false)).toHaveLength(6);
    expect(visibleDays(week, [], true)).toHaveLength(7);
    expect(visibleDays([{ day: '2026-11-01' }], [], false)).toHaveLength(1);
    const month = cockpitDays('month', '2026-10-10').map((day) => ({ day }));
    expect(visibleDays(month, [], false)).toHaveLength(22);
  });

  it('Tagesansicht blättert ohne Wochenende von Freitag auf Montag', () => {
    expect(stepDay('2026-10-30', 1, false)).toBe('2026-11-02');
    expect(stepDay('2026-11-02', -1, false)).toBe('2026-10-30');
    expect(stepDay('2026-10-30', 1, true)).toBe('2026-10-31');
  });

  it('Zeitachse: Klick füllt die freie Lücke der Kolonne', () => {
    const work = { start: 390, end: 900 };
    expect(freeSlot([], 600, work, 1020)).toEqual({ start: 390, end: 900 });
    expect(freeSlot([], 360, work, 1020)).toEqual({ start: 390, end: 900 });
    expect(freeSlot([{ start: 480, end: 600 }], 700, work, 1020)).toEqual({ start: 600, end: 900 });
    expect(freeSlot([{ start: 480, end: 600 }], 420, work, 1020)).toEqual({ start: 390, end: 480 });
    // Nach Feierabend und über einem vorhandenen Einsatz: zwei Stunden ab der Stelle.
    expect(freeSlot([], 915, work, 1020)).toEqual({ start: 900, end: 1020 });
    expect(freeSlot([{ start: 390, end: 900 }], 610, work, 1020)).toEqual({ start: 600, end: 720 });
  });

  it('Zeitachse: Stunden passen zum Arbeitstag und zu früheren und späteren Einsätzen', () => {
    const work = { start: 390, end: 900 };
    expect(dayHours([], work)).toEqual([6, 17]);
    expect(dayHours([{ start: 300, end: 1080 }], work)).toEqual([5, 19]);
    expect(dayHours([{ start: 1200, end: 1435 }], work)).toEqual([6, 24]);
  });
});
