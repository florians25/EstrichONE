import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, dialogFitIssues, signIn } from './helpers';
import { LexwareStub, STUB_KEY } from './lexwareStub';

// Kundenabgleich mit Lexware Office als Grundeinstellung: „Alle übernehmen“ mit Kopfzeilen-Häkchen in der Vorschau, danach
// Auswahl „Alle 2 Stunden“, neue Kontakte übernehmen und „Jetzt abgleichen“ mit „Letzter Abgleich …“. Alle Daten sind erfunden.
test.describe.configure({ mode: 'serial' });

const stub = new LexwareStub();

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png` });
};

const names = async (page: Page) => (await apiCall<{ name: string }[]>(page, 'GET', '/api/v1/contacts?limit=1000')).json.map((c) => c.name);

test.beforeAll(async () => {
  await stub.start();
  for (const [name, street, zip, city] of [
    ['Estrichwerk Hollerer GmbH', 'Industriestr. 4', '84030', 'Ergolding'], ['Bauunternehmung Rieder', 'Lindenweg 12', '84034', 'Landshut'],
    ['Malerbetrieb Gruber', 'Kirchplatz 1', '84036', 'Kumhausen'], ['Wohnbau Isartal eG', 'Uferstr. 7', '84028', 'Landshut'],
  ]) stub.addContact({ name, street, zip, city });
  stub.addContact({ name: 'Heizung Brandstetter GmbH', email: 'info@brandstetter.example', street: 'Mühlenweg 3', zip: '84051', city: 'Essenbach' });
});

test.afterAll(async () => {
  await stub.stop();
});

test('Einrichten: Lexware Office an, ein ähnlicher Kunde schon in EstrichONE', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/integrations/lexware', {
    apiKey: STUB_KEY, baseUrl: stub.url, autoCreate: false, newCustomersSync: false, customerSync: 'immediate', importNewContacts: false,
  })).status).toBe(200);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { lexware: true } })).status).toBe(200);
  expect((await apiCall(page, 'POST', '/api/v1/contacts', {
    id: crypto.randomUUID(), kind: 'company', name: 'Heizung Brandstetter GmbH', email: 'info@brandstetter.example', street: 'Mühlenweg 3', postalCode: '84051',
    city: 'Essenbach', lexwareSync: false, lexwareCreateAnyway: true,
  })).status).toBe(201);
});

test('Alle übernehmen: alle neuen mit einem Klick, Kopfzeilen-Häkchen wählt alles, Dublette bleibt stehen', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 768 });
  await signIn(page, 'admin', adminPassword);
  await page.goto('/kunden');
  await page.locator('[id$="lexwareImport"]').click();
  const dialog = page.getByRole('dialog', { name: 'Kunden aus Lexware übernehmen' });
  await expect(dialog).toContainText('5 Kunden in Lexware Office: 4 neu, 0 bereits verknüpft, 1 mögliche Dublette');
  const all = dialog.getByRole('button', { name: 'Alle übernehmen (4)' });
  await expect(all).toBeEnabled();

  // Kopfzeilen-Häkchen: einmal alles (auch die Dublette) auswählen, einmal alles abwählen.
  const header = dialog.locator('.sapMListTblHeader .sapMCb').first();
  await header.click();
  await expect(dialog.getByRole('button', { name: '5 Kunden übernehmen' })).toBeEnabled();
  await header.click();
  await expect(dialog.getByRole('button', { name: 'Ausgewählte übernehmen' })).toBeDisabled();
  await expect(all).toBeEnabled(); // unabhängig von der Auswahl
  expect(await dialogFitIssues(page)).toEqual([]);
  await shot(page, 'web-lexware-alle-uebernehmen-1366-hell');

  await all.click();
  await expect(dialog).toContainText('Übernahme abgeschlossen', { timeout: 30_000 });
  await expect(dialog).toContainText('4 Kunden angelegt, 0 verknüpft, 0 übersprungen.');
  const list = await names(page);
  expect(list.filter((n) => n === 'Heizung Brandstetter GmbH')).toHaveLength(1);
  expect(list).toContain('Estrichwerk Hollerer GmbH');
  await dialog.getByRole('button', { name: 'Vorschau neu laden' }).click();
  await expect(dialog).toContainText('5 Kunden in Lexware Office: 0 neu, 4 bereits verknüpft, 1 mögliche Dublette');
  await expect(dialog.getByRole('button', { name: 'Alle übernehmen', exact: true })).toBeDisabled();
  await dialog.getByRole('button', { name: 'Schließen' }).click();
});

test('Einstellungen: Kundenabgleich alle 2 Stunden, neue Kontakte übernehmen, Jetzt abgleichen', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  stub.addContact({ name: 'Zimmerei Aigner KG', street: 'Waldstr. 18', zip: '84079', city: 'Bruckberg' });
  stub.addContact({ name: 'Fliesenhaus Ostler', street: 'Bahnhofstr. 2', zip: '84088', city: 'Neufahrn' });
  await signIn(page, 'admin', adminPassword);
  await page.goto('/system/lexware-office');
  const select = page.locator('[id$="lxCustomerSync"]');
  await expect(select).toBeVisible();
  await choose(page, select, 'Alle 2 Stunden');
  await expect(page.locator('[id$="lxCustomerSyncHelp"]')).toContainText('Alle 2 Stunden gleicht EstrichONE');
  await page.locator('[id$="lxImportNew"]').click();
  await page.locator('[id$="lxCustomerSyncRun"]').click();
  const stand = page.locator('[id$="lxCustomerSyncStand"]');
  await expect(stand).toContainText('Letzter Abgleich', { timeout: 30_000 });
  await expect(stand).toContainText('1 mögliche Dublette offen');
  await expect(page.locator('[id$="lxCustomerSyncNext"]')).toContainText('Nächster vollständiger Abgleich');

  const settings = await apiCall<{ customerSync: string; importNewContacts: boolean; customerSyncStatus: { lastError: string | null } }>(page, 'GET',
    '/api/v1/settings/integrations/lexware');
  expect(settings.json).toMatchObject({ customerSync: 'interval', importNewContacts: true, customerSyncStatus: { lastError: null } });
  const list = await names(page);
  expect(list).toContain('Zimmerei Aigner KG');
  expect(list).toContain('Fliesenhaus Ostler');
  expect(list.filter((n) => n === 'Heizung Brandstetter GmbH')).toHaveLength(1);

  // Ein zweiter Abgleich legt nichts doppelt an.
  expect((await apiCall(page, 'POST', '/api/v1/settings/integrations/lexware/customer-sync/run')).status).toBe(202);
  await expect.poll(async () => (await apiCall<{ running: boolean }>(page, 'GET', '/api/v1/settings/integrations/lexware/customer-sync')).json.running).toBe(false);
  expect((await names(page)).length).toBe(list.length);

  await page.reload();
  await expect(page.locator('[id$="lxCustomerSyncStand"]')).toContainText('0 Kunden übernommen');
  await page.locator('[id$="lxCustomerSyncRun"]').evaluate((e) => e.scrollIntoView({ block: 'center' }));
  await shot(page, 'web-lexware-kundenabgleich-1440-hell');
});
