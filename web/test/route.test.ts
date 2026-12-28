import { describe, expect, it } from 'vitest';
import { mapsAppUrl, routeTarget, routeTo } from '../webapp/util/route';

const site = { latitude: 48.1, longitude: 11.5, address: 'Musterweg 1, 12345 Musterstadt' };
const byAddress = { latitude: null, longitude: null, address: site.address };
const iphone = { userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)', maxTouchPoints: 5 };
const ipad = { userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', maxTouchPoints: 5 };
const mac = { userAgent: ipad.userAgent, maxTouchPoints: 0 };
const android = { userAgent: 'Mozilla/5.0 (Linux; Android 14)', maxTouchPoints: 5 };

describe('Route in der Karten-App', () => {
  it('öffnet auf iPhone und iPad Apple Karten, auf Android die Karten-App', () => {
    expect(mapsAppUrl(site, iphone)).toBe('maps://?daddr=48.1%2C11.5');
    expect(mapsAppUrl(site, ipad)).toBe('maps://?daddr=48.1%2C11.5');
    expect(mapsAppUrl(byAddress, android)).toBe('geo:0,0?q=Musterweg%201%2C%2012345%20Musterstadt');
  });

  it('nutzt am PC den Kartendienst im Browser', () => {
    expect(mapsAppUrl(site, mac)).toBeNull();
    expect(routeTo(site, 'https://karte.example/route', mac)).toBe('https://karte.example/route');
    expect(routeTo(site, 'https://karte.example/route', iphone)).toMatch(/^maps:/);
    expect(routeTo(byAddress, null, mac)).toMatch(/^https:\/\/www\.google\.com\/maps\/dir\//);
    expect(routeTo({ address: ' ' }, null, iphone)).toBeNull();
  });

  it('öffnet nur Webseiten im neuen Tab', () => {
    expect(routeTarget('https://karte.example')).toBe('_blank');
    expect(routeTarget('maps://?daddr=1')).toBe('');
    expect(routeTarget(null)).toBe('');
  });
});
