import { afterEach, describe, expect, it } from 'vitest';
import { registerPersonNames, shortPeople, shortPersonName, shortPersonNames } from '../webapp/util/personName';

const plain = (s: string) => s.replace(/\u00a0/g, ' ');
afterEach(() => registerPersonNames([]));

describe('Kurzform von Personennamen', () => {
  it.each([
    ['Florian Scheibel', 'F. Scheibel'],
    ['  Florian   Scheibel ', 'F. Scheibel'],
    ['Karl-Heinz Müller', 'K.-H. Müller'],
    ['Anna Maria Huber-Lang', 'A. Huber-Lang'],
    ['Anna von der Heide', 'A. von der Heide'],
    ['Dr. Eva Berg', 'E. Berg'],
    ['Scheibel, Florian', 'F. Scheibel'],
    ['Max Huber (Leitung)', 'M. Huber (Leitung)'],
    ['özlem Kaya', 'Ö. Kaya'],
    ['F. Scheibel', 'F. Scheibel'],
    ['Lager', 'Lager'],
    ['–', '–'],
    ['', ''],
  ])('%s wird %s', (full, short) => expect(plain(shortPersonName(full))).toBe(short));

  it('hält Initiale und Nachnamen in einer Zeile', () => expect(shortPersonName('Max Huber')).toBe('M.\u00a0Huber'));

  it('schreibt gleiche Kurzformen aus', () => {
    expect(shortPersonNames(['Max Huber', 'Maria Huber', 'Lukas Brandl']).map(plain)).toEqual(['Max Huber', 'Maria Huber', 'L. Brandl']);
    registerPersonNames(['Max Huber', 'Maria Huber', 'Lukas Brandl', 'Lukas Brandl']);
    expect(shortPersonName('Max Huber')).toBe('Max Huber');
    expect(plain(shortPersonName('Lukas Brandl'))).toBe('L. Brandl');
  });

  it('zählt Personen auf', () => expect(plain(shortPeople([{ name: 'Max Huber' }, { name: 'Lukas Brandl' }]))).toBe('M. Huber, L. Brandl'));
});
