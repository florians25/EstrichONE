import { describe, expect, it } from 'vitest';
import { defaultGroups, entryNumber, groupEntries, parseEntries } from '../webapp/util/materialEntry';

// Gleiche Fälle wie MaterialEntryTests in den Apps.
const check = (text: string, ...expected: string[]) =>
  expect(parseEntries(text).map((e) => `${String(e.quantity).replace('.', ',')}|${e.unit ?? ''}|${e.name}`), text).toEqual(expected);

describe('Materialbedarf: Positionen aus freiem Text', () => {
  it('Mehrere Positionen in einem Satz', () => {
    check("10 Rollen Randdämmstreifen, 5 Sack Zement und 2 Paletten EPS 40 mm", "10|Rolle|Randdämmstreifen", "5|Sack|Zement", "2|Palette|EPS 40 mm")
    check("Wir brauchen noch zehn Rollen Randdämmstreifen fünf Sack Zement und eine Palette Kies", "10|Rolle|Randdämmstreifen", "5|Sack|Zement",
        "1|Palette|Kies")
    check("3 Eimer Haftgrund. 20 kg Quarzsand. Bitte noch 4 Kartuschen Silikon.", "3|Eimer|Haftgrund", "20|kg|Quarzsand", "4|Kartusche|Silikon")
    check("Folie\n- 2,5 m² Trittschall\n3x Kantenschutz; Kleber", "1||Folie", "2,5|m²|Trittschall", "3||Kantenschutz", "1||Kleber")
    check("Randdämmstreifen 10 Rollen Folie", "1||Randdämmstreifen", "10|Rolle|Folie")
    check("Randdämmstreifen 10 Rollen und Folie 2 Rollen", "10|Rolle|Randdämmstreifen", "2|Rolle|Folie")
  });

  it('Maße bleiben in der Bezeichnung', () => {
    check("Randdämmstreifen 8 mm", "1||Randdämmstreifen 8 mm")
    check("10 mm Randdämmstreifen", "1||10 mm Randdämmstreifen")
    check("2 Rollen Folie, 4 m breit", "2|Rolle|Folie, 4 m breit")
    check("2 Rollen Folie 4 m breit", "2|Rolle|Folie 4 m breit")
    check("5 Sack Zement 25 kg", "5|Sack|Zement 25 kg")
    check("1 Palette Estrich mit 40 Sack", "1|Palette|Estrich mit 40 Sack")
    check("Schrauben und Dübel", "1||Schrauben und Dübel")
    check("Schrauben und 8 mm Dübel", "1||Schrauben und 8 mm Dübel")
  });

  it('Mengen hinten, ohne Zahl und ohne Bezeichnung', () => {
    check("Randdämmstreifen 10 Rollen", "10|Rolle|Randdämmstreifen")
    check("Zement: 5 Sack", "5|Sack|Zement")
    check("Sack Zement", "1|Sack|Zement")
    check("5 Eimer", "5||Eimer")
    check("kantenschutz", "1||Kantenschutz")
    check("eine halbe Palette Kies", "0,5|Palette|Kies")
    check("1.000 Stück Dübel", "1000|Stk|Dübel")
    check("12 x Fugenprofil", "12||Fugenprofil")
    check(" , ; \n")
    check("bitte")
  });

  it('Zahlwörter', () => {
    for (const [word, value] of [['zwölf', 12], ['fünfundzwanzig', 25], ['hundert', 100], ['zweihundertfünfzig', 250], ['anderthalb', 1.5], ['zweieinhalb', 2.5],
      ['tausend', 1000], ['einundzwanzig', 21], ['½', 0.5]] as const) expect(entryNumber(word), word).toBe(value);
    for (const word of ['hund', 'bund', 'undzwanzig', 'Kies', '', '10er', '1.']) expect(entryNumber(word), word).toBeNull();
  });

  // Gleiche Fälle wie in den Apps (MaterialEntryTests).
  it('Gruppe ergänzt Bezeichnung und übliche Einheit', () => {
    const group = (key: string, text: string, ...expected: string[]) =>
      expect(groupEntries(text, defaultGroups.find((g) => g.key === key)).map((e) => `${String(e.quantity).replace('.', ',')}|${e.unit ?? ''}|${e.name}`), text).toEqual(expected);
    group('sand', '', '1|t|Sand');
    group('sand', '5 t', '5|t|Sand');
    group('sand', '5 t 0/8', '5|t|Sand 0/8');
    group('sand', '0/8 5 t', '5|t|Sand 0/8');
    group('sand', '2,5 m³ Quarzsand', '2,5|m³|Quarzsand');
    group('cement', '20', '20|Sack|Zement');
    group('cement', 'zwanzig Sack', '20|Sack|Zement');
    group('cement', '20 Sack CEM II', '20|Sack|Zement CEM II');
    group('insulation', '120 EPS 40 mm', '120|m²|Dämmung EPS 40 mm');
    group('insulation', '10 Rollen Randdämmstreifen', '10|Rolle|Randdämmstreifen');
    group('sand', '5 t Sand und 10 Rollen Folie', '5|t|Sand', '10|Rolle|Folie');
    group('other', '10 Rollen Folie', '10|Rolle|Folie');
    group('other', '');
  });
});
