import { createServer, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, signIn, toast } from './helpers';

// Standort aus der Baustellenadresse: Herkunft in der Übersicht, „Standort aus Adresse übernehmen“ über einen
// nachgebildeten Nominatim-Dienst (kein externer Aufruf), Hinweise bei unbekannter Adresse und laufender Ermittlung.
test.describe.configure({ mode: 'serial' });

const shotDir = process.env['SCREENSHOT_DIR'] ?? 'test-results';
const suffix = Date.now().toString(36).slice(-4);
let server: Server;
let serviceUrl = '';
const queries: string[] = [];

interface Settings { settings: { map: Record<string, unknown> } & Record<string, unknown>; version: number }

test.beforeAll(async () => {
  server = createServer((request, response) => {
    const url = new URL(request.url ?? '/', 'http://127.0.0.1');
    const street = url.searchParams.get('street') ?? '';
    queries.push(street);
    response.setHeader('Content-Type', 'application/json');
    response.end(JSON.stringify(url.pathname === '/search' && street.startsWith('Ahornweg')
      ? [{ lat: '48.53720', lon: '12.15210', display_name: 'Ahornweg 3, 84028 Landshut' }] : []));
  });
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
  serviceUrl = `http://127.0.0.1:${(server.address() as AddressInfo).port}`;
});

test.afterAll(async () => {
  await new Promise<void>((resolve) => server.close(() => resolve()));
});

async function useStub(page: Page, map: Record<string, unknown>) {
  const current = (await apiCall<Settings>(page, 'GET', '/api/v1/settings')).json;
  const saved = await apiCall(page, 'PUT', '/api/v1/settings',
    { settings: { ...current.settings, map: { ...current.settings.map, ...map } }, version: current.version });
  expect(saved.status).toBe(200);
}

async function create(page: Page, body: Record<string, unknown>): Promise<string> {
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, ...body })).status).toBe(201);
  return id;
}

const strip = (page: Page) => page.locator('[id$="locationInfo"]').locator('xpath=ancestor::*[contains(@class,"eoSiteStrip")]');

async function shot(page: Page, name: string) {
  // Hohes Fenster, damit die Standortzeile am Ende der Übersicht ganz sichtbar ist; Ausschnitt um den Standort.
  await page.setViewportSize({ width: 1440, height: 2200 });
  await page.waitForTimeout(800);
  const box = await strip(page).boundingBox();
  const y = Math.max(0, (box?.y ?? 0) - 160);
  await page.screenshot({ path: `${shotDir}/${name}.png`, clip: { x: 0, y, width: 1440, height: 300 } });
  await page.setViewportSize({ width: 1440, height: 900 });
}

test('Von Hand gesetzter Standort: „Standort aus Adresse übernehmen“ nutzt den eingestellten Dienst', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await useStub(page, { geocodingEnabled: true, geocoderUrl: serviceUrl, geocoderCountries: 'de' });
  const id = await create(page, { title: `EFH Ahornweg ${suffix}`, street: 'Ahornweg 3', postalCode: '84028', city: 'Landshut', latitude: 48.4, longitude: 12.0 });

  await page.goto(`/bauakten/${id}`);
  await expect(page.locator('[id$="locationInfo"]')).toHaveText('Von Hand festgelegt', { timeout: 30_000 });
  const fromAddress = page.getByRole('button', { name: 'Standort aus Adresse übernehmen' });
  await expect(fromAddress).toBeVisible();
  await shot(page, 'web-standort-hand-hell');

  await fromAddress.click();
  await expect(toast(page)).toContainText('Standort aus der Adresse übernommen');
  await expect(page.locator('[id$="locationInfo"]')).toHaveText('Aus der Baustellenadresse ermittelt');
  await expect(fromAddress).toHaveCount(0);
  expect(queries).toContain('Ahornweg 3');
  const detail = (await apiCall<{ latitude: number; longitude: number; locationSource: string }>(page, 'GET', `/api/v1/bauakten/${id}`)).json;
  expect(detail).toMatchObject({ latitude: 48.5372, longitude: 12.1521, locationSource: 'address' });
  await shot(page, 'web-standort-adresse-hell');
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.reload();
  await expect(page.locator('[id$="locationInfo"]')).toHaveText('Aus der Baustellenadresse ermittelt', { timeout: 30_000 });
  await shot(page, 'web-standort-adresse-dunkel');
  await page.emulateMedia({ colorScheme: 'light' });
});

test('Unbekannte Adresse und laufende Ermittlung: verständliche Hinweise', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await useStub(page, { geocodingEnabled: true, geocoderUrl: serviceUrl, geocoderCountries: 'de' });
  const unknown = await create(page, { title: `Halle Nirgendwo ${suffix}`, street: 'Nirgendwo 1', postalCode: '84028', city: 'Landshut', latitude: 48.41, longitude: 12.01 });
  await page.goto(`/bauakten/${unknown}`);
  await page.getByRole('button', { name: 'Standort aus Adresse übernehmen' }).click();
  const box = page.getByRole('alertdialog');
  await expect(box).toContainText('Der Kartendienst hat die Adresse nicht gefunden');
  await box.getByRole('button', { name: 'OK' }).click();
  await expect(page.locator('[id$="locationInfo"]')).toHaveText('Von Hand festgelegt');

  // Ohne Standort: Die Ermittlung läuft im Hintergrund (in der Testumgebung ohne Hintergrundauftrag, bleibt also offen).
  const pending = await create(page, { title: `Anbau Ahornweg ${suffix}`, street: 'Ahornweg 5', postalCode: '84028', city: 'Landshut' });
  await page.goto(`/bauakten/${pending}`);
  await expect(page.locator('[id$="locationInfo"]')).toHaveText('Standort wird aus der Adresse ermittelt.', { timeout: 30_000 });
  await shot(page, 'web-standort-ermittlung-hell');
});

test('Einstellungen: Dienst, Länder und Schalter unter „Darstellung und Karte“', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await useStub(page, { geocodingEnabled: true, geocoderUrl: 'https://nominatim.openstreetmap.org', geocoderCountries: 'de,at,ch' });
  const settings = (await apiCall<Settings>(page, 'GET', '/api/v1/settings')).json;
  expect(settings.settings.map).toMatchObject({ geocodingEnabled: true, geocoderUrl: 'https://nominatim.openstreetmap.org', geocoderCountries: 'de,at,ch' });
  // Ungültige Angaben ersetzt der Server durch die Vorgabe.
  await useStub(page, { geocoderUrl: 'ftp://falsch', geocoderCountries: 'Deutschland, AT' });
  const normalized = (await apiCall<Settings>(page, 'GET', '/api/v1/settings')).json;
  expect(normalized.settings.map).toMatchObject({ geocoderUrl: 'https://nominatim.openstreetmap.org', geocoderCountries: 'at' });
  await useStub(page, { geocoderCountries: 'de,at,ch' });
});
