import { describe, expect, it } from 'vitest';
import { NOT_RECORDED, SITE_CONDITION_FIELDS, siteConditions } from '../webapp/util/siteConditions';

const lines = (p: Parameters<typeof siteConditions>[0], label?: (k: string) => string | undefined) =>
  siteConditions(p, label).map((c) => `${c.label}: ${c.value}`);

describe('Baustellenbedingungen', () => {
  it('liest alle Angaben in fester Reihenfolge wie Server und Apps', () => {
    expect(lines({
      buildingAccess: ' Schlüssel beim Nachbarn ', semiTrailerAccess: false, semiTrailerNote: 'Zufahrt nur bis 7,5 t', mixingSite: 'Hofeinfahrt links',
      waterOnSite: true, waterOnSiteLocation: 'Außenhahn Garage', powerOnSite: true, powerOnSiteLocation: 'Baustromverteiler Einfahrt', residualSand: 'bigPack',
    })).toEqual([
      'Zugang zum Gebäude: Schlüssel beim Nachbarn', 'Anlieferung: kein Sattelzug, Zufahrt nur bis 7,5 t', 'Mischplatz: Hofeinfahrt links',
      'Wasser vor Ort: ja, Außenhahn Garage', 'Strom vor Ort: ja, Baustromverteiler Einfahrt', 'Restsand: BigPack',
    ]);
  });

  it('nimmt die Bezeichnung der Werteliste, zählt Fotos ohne Text und markiert fehlendes Wasser oder Strom nur, wenn sonst etwas erfasst ist', () => {
    expect(lines({ semiTrailerAccess: true, mixingSitePhotoIds: ['a', 'b'], residualSand: 'silo' }, (k) => (k === 'silo' ? 'Silo' : undefined))).toEqual([
      'Anlieferung: Sattelzug möglich', 'Mischplatz: 2 Fotos', `Wasser vor Ort: ${NOT_RECORDED}`, `Strom vor Ort: ${NOT_RECORDED}`, 'Restsand: Silo',
    ]);
    expect(lines({ powerOnSite: false })).toEqual([`Wasser vor Ort: ${NOT_RECORDED}`, 'Strom vor Ort: nein']);
    expect(lines({ screedType: 'ct', waterOnSiteLocation: '   ' })).toEqual([]);
    expect(lines(null)).toEqual([]);
  });

  it('trennt kurze Antwort und Hinweis', () => {
    const parts = (p: Parameters<typeof siteConditions>[0]) => siteConditions(p).map((c) => [c.key, c.status, c.note, c.state]);
    expect(parts({ buildingAccess: 'Bauherr öffnet, ja', semiTrailerAccess: false, semiTrailerNote: 'enge Zufahrt', waterOnSite: true, waterOnSiteLocation: 'Garage', powerOnSite: false, powerOnSiteLocation: 'alt' })).toEqual([
      ['buildingAccess', '', 'Bauherr öffnet, ja', 'None'], ['delivery', 'Kein Sattelzug', 'enge Zufahrt', 'Warning'], ['water', 'Ja', 'Garage', 'None'], ['power', 'Nein', '', 'Warning'],
    ]);
    expect(parts({ semiTrailerNote: 'nur vormittags', powerOnSite: true })).toEqual([
      ['delivery', '', 'nur vormittags', 'None'], ['water', 'Nicht erfasst', '', 'None'], ['power', 'Ja', '', 'None'],
    ]);
  });

  it('nennt die Formularfelder, die nicht noch einmal unter „Alle Basisdaten“ stehen', () => {
    expect(SITE_CONDITION_FIELDS).toContain('semiTrailerNote');
    expect(SITE_CONDITION_FIELDS).not.toContain('desiredDate');
  });
});
