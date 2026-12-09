import { describe, expect, it } from 'vitest';
import { geocodable, siteLocationInfo } from '../webapp/util/siteLocation';

const address = { street: 'Ahornweg 3', postalCode: '84028', city: 'Landshut' };

describe('Standort der Baustelle', () => {
  it('erkennt ermittelbare Adressen wie der Server', () => {
    expect(geocodable(address)).toBe(true);
    expect(geocodable({ street: 'Ahornweg 3', postalCode: null, city: 'Landshut' })).toBe(true);
    expect(geocodable({ street: ' ', postalCode: '84028', city: 'Landshut' })).toBe(false);
    expect(geocodable({ street: 'Ahornweg 3', postalCode: '', city: null })).toBe(false);
  });

  it('zeigt die Herkunft und bietet bei Hand gesetztem Standort die Adresse an', () => {
    const fromAddress = siteLocationInfo({ ...address, latitude: 48.5, longitude: 12.1, locationSource: 'address', geocodeState: 'none' }, true);
    expect(fromAddress).toMatchObject({ text: 'Aus der Baustellenadresse ermittelt', fromAddress: null, strip: null, pending: false });
    const manual = siteLocationInfo({ ...address, latitude: 48.5, longitude: 12.1, locationSource: 'manual', geocodeState: 'none' }, true);
    expect(manual).toMatchObject({ text: 'Von Hand festgelegt', fromAddress: 'Standort aus Adresse übernehmen' });
    // Ohne Bearbeitungsrecht oder ohne vollständige Adresse kein Angebot.
    expect(siteLocationInfo({ ...address, latitude: 48.5, longitude: 12.1, locationSource: 'manual' }, false).fromAddress).toBeNull();
    expect(siteLocationInfo({ street: null, postalCode: null, city: 'Landshut', latitude: 48.5, longitude: 12.1, locationSource: 'manual' }, true).fromAddress).toBeNull();
  });

  it('meldet laufende, fehlgeschlagene und ausgeschaltete Ermittlung', () => {
    expect(siteLocationInfo({ ...address, latitude: null, longitude: null, geocodeState: 'pending' }, true))
      .toMatchObject({ pending: true, text: 'Standort wird aus der Adresse ermittelt.' });
    const failed = siteLocationInfo({ ...address, latitude: null, longitude: null, geocodeState: 'failed' }, true);
    expect(failed.strip?.type).toBe('Warning');
    expect(failed.strip?.text).toContain('später erneut');
    expect(failed.fromAddress).toBe('Erneut versuchen');
    expect(siteLocationInfo({ ...address, latitude: null, longitude: null, geocodeState: 'notFound' }, true).strip?.text).toContain('nicht gefunden');
    expect(siteLocationInfo({ ...address, latitude: null, longitude: null, geocodeState: 'disabled' }, true).strip?.type).toBe('Information');
  });

  it('ältere Server ohne Felder: vorhandener Standort gilt als von Hand gesetzt', () => {
    expect(siteLocationInfo({ ...address, latitude: 48.5, longitude: 12.1 }, true).text).toBe('Von Hand festgelegt');
    expect(siteLocationInfo({ ...address, latitude: null, longitude: null }, true)).toMatchObject({ text: '', strip: null, pending: false });
  });

  it('Texte ohne Gedankenstriche und Mittelpunkte', () => {
    for (const state of ['pending', 'failed', 'notFound', 'disabled'] as const) {
      const info = siteLocationInfo({ ...address, latitude: null, longitude: null, geocodeState: state }, true);
      expect(`${info.text}${info.strip?.text ?? ''}`).not.toMatch(/[–—·]/);
    }
  });
});
