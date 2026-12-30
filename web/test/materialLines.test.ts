import { describe, expect, it } from 'vitest';
import { decisionLines, deliveryModeText, historyLines, photoUrl } from '../webapp/util/materialLines';

describe('Materialanforderung: Lieferart, Verlauf, Foto', () => {
  it('nennt die Lieferart, Standard ist die Lieferung auf die Baustelle', () => {
    expect(deliveryModeText('pickup')).toBe('Abholung im Lager');
    expect(deliveryModeText('site')).toBe('Lieferung auf die Baustelle');
    expect(deliveryModeText(undefined)).toBe('Lieferung auf die Baustelle');
  });

  it('zeigt den Verlauf mit Zeitpunkt, Stand, Person und Vermerk', () => {
    const lines = historyLines({ history: [
      { status: 'requested', statusText: 'Angefordert', at: '2026-12-21T06:42:00Z', byName: 'Lukas Bauer', note: null },
      { status: 'ordered', statusText: 'Bestellt', at: '2026-12-21T09:15:00Z', byName: null, note: 'Bestellung B-2026-0012' },
    ] });
    expect(lines).toHaveLength(2);
    expect(lines[0]).toMatch(/^21\.12\.2026, \d{2}:42: Angefordert \(Lukas Bauer\)$/);
    expect(lines[1]).toMatch(/Bestellt, Bestellung B-2026-0012$/);
    expect(historyLines({ history: null })).toEqual([]);
    expect(decisionLines({ history: null })).toEqual([]);
  });

  it('liefert die Vorschau des Fotos nur mit Foto', () => {
    expect(photoUrl({ photoFileId: 'abc' })).toBe('/api/v1/files/abc/content?variant=display');
    expect(photoUrl({ photoFileId: null })).toBe('');
  });
});
