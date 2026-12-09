import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, dialogFitIssues, signIn } from './helpers';
import { LexwareStub, STUB_KEY } from './lexwareStub';

// Materialstamm mit Lexware Office abgleichen: „Material aus Lexware übernehmen“ mit Kopfzeilen-Häkchen und „Alle übernehmen“,
// Grundeinstellung „Alle 2 Stunden“ mit „Jetzt abgleichen“ und die Entscheidung einer Abweichung am Material. Alle Daten sind erfunden.
test.describe.configure({ mode: 'serial' });

const stub = new LexwareStub();
let linkedArticle = '';
// Eigene Bezeichnungen je Lauf: Andere Specs legen ähnliche Materialien an.
const tag = `M${Date.now().toString(36).slice(-4).toUpperCase()}`;
const t = (name: string) => `${name} ${tag}`;

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png` });
};

interface Material { id: string; name: string; number: string | null; unit: string; salesPrice: number | null; price: number | null }
const materials = async (page: Page) => (await apiCall<Material[]>(page, 'GET', '/api/v1/materials')).json;

test.beforeAll(async () => {
  await stub.start();
  stub.addArticle({ title: t('Randdämmstreifen 8 mm'), type: 'PRODUCT', number: 'RD-8', net: 0.85, unit: 'm', description: 'Rolle 50 m' });
  stub.addArticle({ title: t('Trittschalldämmung EPS 30 mm'), type: 'PRODUCT', number: 'TS-30', net: 4.6, unit: 'm²' });
  stub.addArticle({ title: t('Haftbrücke Grundierung'), type: 'PRODUCT', net: 5.2, unit: 'Eimer' });
  stub.addArticle({ title: t('Zementestrich CT-C25 Sackware'), type: 'PRODUCT', number: 'ZE-25', net: 7.9, unit: 'Sack' });
  stub.addArticle({ title: t('Estrich verlegen'), type: 'SERVICE', number: 'L-1', net: 18 });
});

test.afterAll(async () => {
  await stub.stop();
});

test('Einrichten: Lexware Office an, Material schon im Materialstamm', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/integrations/lexware', {
    apiKey: STUB_KEY, baseUrl: stub.url, customerSync: 'off', materialSync: 'off',
  })).status).toBe(200);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { lexware: true, materials: true } })).status).toBe(200);
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/materials/${id}`, {
    id, name: t('Zementestrich CT-C25 Sackware'), category: 'screed', unit: 'Sack', price: 4.1, sales: { salesPrice: 7.9, taxRate: 19 },
  })).status).toBe(200);
});

test('Alle übernehmen: neue Waren mit einem Klick, Kopfzeilen-Häkchen, Dublette bleibt stehen', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 768 });
  await signIn(page, 'admin', adminPassword);
  await page.goto('/material');
  await page.locator('[id$="lexwareImport"]').click();
  const dialog = page.getByRole('dialog', { name: 'Material aus Lexware übernehmen' });
  await expect(dialog).toContainText('4 Waren in Lexware Office, 3 neu, 1 mögliche Dublette, 0 bereits verknüpft. 1 Leistung wird nicht angeboten');
  const all = dialog.getByRole('button', { name: 'Alle übernehmen (3)' });
  await expect(all).toBeEnabled();

  const header = dialog.locator('.sapMListTblHeader .sapMCb').first();
  await header.click();
  await expect(dialog.getByRole('button', { name: 'Ausgewählte übernehmen (4)' })).toBeEnabled();
  await header.click();
  await expect(dialog.getByRole('button', { name: 'Ausgewählte übernehmen (0)' })).toBeDisabled();
  await expect(all).toBeEnabled();
  expect(await dialogFitIssues(page)).toEqual([]);
  await shot(page, 'web-lexware-material-uebernehmen-1366-hell');

  await all.click();
  await expect(dialog).toContainText('3 Materialien angelegt');
  const list = await materials(page);
  expect(list.filter((m) => m.name === t('Zementestrich CT-C25 Sackware'))).toHaveLength(1);
  const rd = list.find((m) => m.name === t('Randdämmstreifen 8 mm'));
  expect(rd).toMatchObject({ unit: 'm', salesPrice: 0.85, price: null });
  expect(rd?.number).toBeTruthy();

  // Die Dublette einzeln verknüpfen.
  await dialog.getByRole('button', { name: 'Vorschau neu laden' }).click();
  await expect(dialog).toContainText('4 Waren in Lexware Office, 0 neu, 1 mögliche Dublette, 3 bereits verknüpft');
  await expect(dialog.getByRole('button', { name: 'Alle übernehmen (0)' })).toBeDisabled();
  await dialog.locator('.sapMListTblHeader .sapMCb').first().click();
  await dialog.getByRole('button', { name: 'Ausgewählte übernehmen (1)' }).click();
  await expect(dialog).toContainText('0 Materialien angelegt, 1 verknüpft');
  await dialog.getByRole('button', { name: 'Schließen' }).click();
  expect((await materials(page)).filter((m) => m.name.endsWith(tag)).length).toBe(4);
  const states = (await apiCall<{ materialId: string; lexwareArticleId: string; state: string }[]>(page, 'GET', '/api/v1/lexware/materials/states')).json;
  expect(states.every((s) => s.state === 'synced')).toBe(true);
  linkedArticle = states.find((s) => s.materialId === list.find((m) => m.name === t('Zementestrich CT-C25 Sackware'))?.id)?.lexwareArticleId ?? '';
  expect(linkedArticle).toBeTruthy();
});

test('Einstellungen: Materialabgleich alle 2 Stunden, Jetzt abgleichen, Abweichung am Material entscheiden', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await signIn(page, 'admin', adminPassword);
  const cement = (await materials(page)).find((m) => m.name === t('Zementestrich CT-C25 Sackware'))!;
  // Beide Seiten ändern den Verkaufspreis: Abweichung. Nur EstrichONE ändert die Bezeichnung: geht nach Lexware Office.
  expect((await apiCall(page, 'PUT', `/api/v1/materials/${cement.id}`, {
    id: cement.id, name: t('Zementestrich CT-C25 Sackware 40 kg'), category: 'screed', unit: 'Sack', price: 4.1, sales: { salesPrice: 8.4, taxRate: 19 },
  })).status).toBe(200);
  const article = stub.articles.get(linkedArticle)!;
  stub.articles.set(linkedArticle, { ...article, price: { ...(article.price as object), netPrice: 8.1 }, version: Number(article.version) + 1 });

  await page.goto('/system/lexware-office');
  const select = page.locator('[id$="lxMaterialSync"]');
  await select.evaluate((e) => e.scrollIntoView({ block: 'center' }));
  await choose(page, select, 'Alle 2 Stunden');
  await expect(page.locator('[id$="lxMaterialSyncHelp"]')).toContainText('Alle 2 Stunden gleicht EstrichONE verknüpfte Materialien');
  await page.locator('[id$="lxMaterialSyncRun"]').click();
  const stand = page.locator('[id$="lxMaterialSyncStand"]');
  await expect(stand).toContainText('Letzter Abgleich', { timeout: 30_000 });
  await expect(stand).toContainText('1 Abweichung offen');
  await expect(page.locator('[id$="lxMaterialSyncNext"]')).toContainText('4 Materialien verknüpft, 1 mit Abweichungen. Nächster vollständiger Abgleich');
  expect(stub.articles.get(linkedArticle)?.title).toBe(t('Zementestrich CT-C25 Sackware 40 kg'));
  await page.locator('[id$="lxMaterialSyncRun"]').evaluate((e) => e.scrollIntoView({ block: 'center' }));
  await shot(page, 'web-lexware-materialabgleich-1440-hell');

  await page.goto('/material');
  // Bei schmalerer Tabelle steht der Abgleichstand unter der Zeile.
  await page.locator('.sapMObjStatus', { hasText: 'Abweichungen' }).click();
  const dialog = page.getByRole('dialog', { name: new RegExp(`Lexware Office: Zementestrich CT-C25 Sackware 40 kg ${tag}`) });
  await expect(dialog).toContainText('Eine Abweichung zu Lexware Office');
  await expect(dialog).toContainText('Preis netto');
  await shot(page, 'web-lexware-material-abweichung-1440-hell');
  await dialog.getByRole('button', { name: 'EstrichONE' }).click();
  await expect(dialog).toContainText('Mit Lexware Office abgeglichen');
  expect((stub.articles.get(linkedArticle)?.price as { netPrice: number }).netPrice).toBe(8.4);
  await dialog.getByRole('button', { name: 'Schließen' }).click();
  await expect(page.locator('.sapMObjStatus', { hasText: 'Abgeglichen' })).toHaveCount(4);
});
