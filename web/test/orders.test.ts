import { describe, expect, it } from 'vitest';
import { deliveryTargets, orderStatus } from '../webapp/util/labels';
import { sourceText } from '../webapp/util/orders';

const dash = /[–—·]/;

describe('Bestellungen', () => {
  it('alle Status einschließlich „Teilweise geliefert“, ohne Gedankenstriche', () => {
    expect(Object.keys(orderStatus)).toEqual(['draft', 'ordered', 'confirmed', 'partiallyDelivered', 'delivered', 'cancelled']);
    expect(orderStatus.partiallyDelivered.text).toBe('Teilweise geliefert');
    expect(orderStatus.partiallyDelivered.tone).toBe('Warning');
    for (const s of Object.values(orderStatus)) expect(s.text).not.toMatch(dash);
  });

  it('Lieferziele und Hinweise zur Artikelquelle', () => {
    expect(deliveryTargets).toEqual({ site: 'Baustelle', warehouse: 'Lager', other: 'Andere Adresse' });
    expect(sourceText.lexware).toContain('ausschließlich aus Lexware Office');
    for (const text of Object.values(sourceText)) expect(text).not.toMatch(dash);
  });
});

describe('Materialanforderungen', () => {
  it('Stand je Position ohne Gedankenstriche', async () => {
    const { requestStatus } = await import('../webapp/util/labels');
    expect(Object.keys(requestStatus)).toEqual(['requested', 'fromStock', 'ordered', 'delivered', 'done', 'rejected']);
    expect(requestStatus.fromStock.text).toBe('Aus Lager bereitgestellt');
    for (const s of Object.values(requestStatus)) expect(s.text).not.toMatch(/[–—·]/);
  });
});
