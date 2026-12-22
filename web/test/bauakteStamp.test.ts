import { describe, expect, it } from 'vitest';
import { bauakteStamp, stampAge } from '../webapp/util/bauakteStamp';

const names: Record<string, string> = { u1: 'Anna Admin', u2: 'Max Huber' };
const nameOf = (id: string | null | undefined) => (id ? names[id] ?? '–' : '–');
const now = new Date('2026-12-20T10:00:00Z');

describe('Bauakte: angelegt und zuletzt geändert', () => {
  it('mit Namen vom Server, Datum und Uhrzeit, voller Text mit relativer Angabe im Tooltip', () => {
    const stamp = bauakteStamp({ createdAt: '2026-12-18T08:41:00Z', createdByUserId: 'u1', createdByName: 'Anna Admin',
      updatedAt: '2026-12-19T07:12:00Z', updatedByUserId: 'u2', updatedByName: 'Max Huber' }, nameOf, now, 'Europe/Berlin');
    expect(stamp.createdText).toBe('Angelegt am 18.12.2026 um 09:41 von A.\u00a0Admin');
    expect(stamp.createdTooltip).toBe('Angelegt am 18.12.2026 um 09:41 von Anna Admin (vor 2 Tagen)');
    expect(stamp.updatedText).toBe('Zuletzt geändert am 19.12.2026 um 08:12 von M.\u00a0Huber');
    expect(stamp.updatedTooltip).toBe('Zuletzt geändert am 19.12.2026 um 08:12 von Max Huber (gestern)');
  });

  it('ohne Namen vom Server aus der Personenliste, unbekannt ohne „von“', () => {
    const fromList = bauakteStamp({ createdAt: '2026-12-18T08:41:00Z', createdByUserId: 'u1', updatedAt: '2026-12-18T08:41:00Z' }, nameOf, now, 'Europe/Berlin');
    expect(fromList.createdText).toBe('Angelegt am 18.12.2026 um 09:41 von A.\u00a0Admin');
    expect(fromList.updatedText).toBe('');
    expect(fromList.updatedTooltip).toBe('');
    const unknown = bauakteStamp({ createdAt: '2026-12-18T08:41:00Z', createdByUserId: 'x', updatedAt: '2026-12-19T07:12:00Z' }, nameOf, now, 'Europe/Berlin');
    expect(unknown.createdText).toBe('Angelegt am 18.12.2026 um 09:41');
    expect(unknown.updatedText).toBe('Zuletzt geändert am 19.12.2026 um 08:12');
  });

  it('relative Angaben', () => {
    expect(stampAge('2026-12-20T09:59:50Z', now)).toBe('gerade eben');
    expect(stampAge('2026-12-20T09:15:00Z', now)).toBe('vor 45 Minuten');
    expect(stampAge('2026-12-20T07:00:00Z', now)).toBe('vor 3 Stunden');
    expect(stampAge('2026-08-20T10:00:00Z', now)).toBe('vor 4 Monaten');
  });
});
