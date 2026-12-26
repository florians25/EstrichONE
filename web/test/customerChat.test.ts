import { describe, expect, it } from 'vitest';
import { chatRows, dayTitle } from '../webapp/util/customerChat';

const now = new Date(2026, 11, 25, 12, 0);
const at = (day: number, hour: number) => new Date(2026, 11, day, hour, 5).toISOString();

describe('Nachrichten mit Kunden', () => {
  it('ordnet nach Zeit, trennt Tage und nennt den Absender nur einmal je Folge', () => {
    const rows = chatRows([
      { fromOffice: true, author: 'Anna Admin', text: 'Ja, gerne.', at: at(25, 9), readAt: at(25, 10) },
      { fromOffice: false, author: 'Markus Huber', text: 'Montag ins Haus?', at: at(24, 8), readAt: at(24, 9) },
      { fromOffice: false, author: 'Markus Huber', text: 'Gegen 8 Uhr.', at: at(24, 9), readAt: null },
    ], now);
    expect(rows.map((r) => r.text)).toEqual(['Montag ins Haus?', 'Gegen 8 Uhr.', 'Ja, gerne.']);
    expect(rows.map((r) => r.day)).toEqual(['Gestern', '', 'Heute']);
    expect(rows.map((r) => r.author)).toEqual(['Markus Huber', '', 'Anna Admin']);
    expect(rows.map((r) => r.side)).toEqual(['customer', 'customer', 'office']);
    expect(rows.map((r) => r.isNew)).toEqual([false, true, false]);
    expect(rows[2].meta).toBe('09:05 Uhr, gelesen');
  });

  it('zeigt ohne Angabe keinen Lesestand', () => {
    expect(chatRows([{ fromOffice: false, author: 'A', text: 'x', at: at(25, 9) }], now)[0]).toMatchObject({ isNew: false, meta: '09:05 Uhr' });
  });

  it('nennt ältere Tage mit Datum', () => {
    expect(dayTitle(at(1, 9), now)).toBe('Dienstag, 1. Dezember');
    expect(dayTitle(new Date(2025, 11, 1, 9).toISOString(), now)).toContain('2025');
  });
});
