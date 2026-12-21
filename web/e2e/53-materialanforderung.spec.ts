import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, signIn, toast } from './helpers';

// Materialanforderung mit Lieferart, Wunschtermin, freiem Artikel und Foto in der Bauakte; die Disposition zeigt Abholung, Foto und Verlauf.
test.describe.configure({ mode: 'serial' });

const shots = process.env['E2E_SHOTS'];
const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=', 'base64');

test('Materialanforderung: freier Artikel mit Abholung, Wunschtermin und Foto, Verlauf in der Disposition', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { orders: true, materials: true } })).status).toBe(200);
  const bauakteId = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', {
    id: bauakteId, title: 'Reihenhaus Mühlbach', street: 'Mühlbachweg 7', postalCode: '84036', city: 'Landshut', status: 'planned',
  })).status).toBe(201);

  await page.goto(`/bauakten/${bauakteId}`);
  const orderMaterial = page.locator('[data-sap-ui$="--orderMaterialButton"]');
  const overflow = page.getByRole('toolbar', { name: 'Kopfbereichsaktionen' }).filter({ has: page.locator('[data-sap-ui$="--statusButton"]') })
    .getByRole('button', { name: 'Zusätzliche Optionen' });
  await expect(async () => {
    if (!(await orderMaterial.isVisible()) && (await overflow.count()) > 0) await overflow.click({ timeout: 2_000 });
    await orderMaterial.click({ timeout: 2_000 });
  }).toPass({ timeout: 20_000 });

  // Freier Artikel ohne Katalog: Freitext, Menge, Einheit.
  const add = page.locator('[data-sap-ui$="--shopAdd"] input');
  await expect(add).toBeFocused();
  await add.fill('Fugenband 10 cm');
  await page.locator('[data-sap-ui$="--shopAddQuantity"] input').fill('3');
  await add.press('Enter');
  await expect(toast(page)).toContainText('auf die Liste gesetzt');
  const shop = page.locator('[data-sap-ui$="--shoppingList"]');
  const row = shop.getByRole('row').filter({ has: page.locator('input[value="Fugenband 10 cm"]') });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText('Angefordert');

  // Lieferart: Abholung im Lager.
  const saved = () => page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/material-requests/lines/'));
  let put = saved();
  await row.locator('.eoShopDelivery').click();
  await page.getByRole('option', { name: 'Abholung im Lager' }).click();
  expect((await put).status()).toBe(200);
  await expect(row.locator('.eoShopDelivery')).toContainText('Abholung im Lager');

  // Wunschtermin.
  put = saved();
  // Neue Bauakte mit nur dieser Position; Spalten können je nach Breite unter die Zeile rutschen, daher in der ganzen Liste suchen.
  const needed = shop.getByPlaceholder('ohne Termin');
  await needed.fill('23.12.2026');
  await needed.press('Enter');
  expect((await put).status()).toBe(200);

  // Foto zur Position (z. B. vom fehlenden Material).
  const chooser = page.waitForEvent('filechooser');
  await shop.locator('button[title="Foto hinzufügen"], [title="Foto hinzufügen"]').first().click();
  await (await chooser).setFiles({ name: 'Fugenband fehlt.png', mimeType: 'image/png', buffer: pixel });
  await expect(toast(page)).toContainText('Foto zur Position gespeichert', { timeout: 15_000 });
  await expect(shop.getByRole('link', { name: 'Foto ansehen' })).toBeVisible();
  if (shots) await page.screenshot({ path: `${shots}/web-materialanforderung.png` });

  // Gespeichert: Lieferart, Termin, Foto und Verlauf kommen vom Server.
  const lines = (await apiCall<{ lines: { description: string; deliveryMode: string; neededBy: string; photoFileId: string | null; source: string; history: unknown[] }[] }[]>(
    page, 'GET', `/api/v1/material-requests?bauakteId=${bauakteId}`)).json.flatMap((r) => r.lines);
  const line = lines.find((l) => l.description === 'Fugenband 10 cm')!;
  expect(line.deliveryMode).toBe('pickup');
  expect(line.neededBy).toBe('2026-12-23');
  expect(line.photoFileId).toBeTruthy();
  expect(line.source).toBe('free');
  expect(line.history.length).toBeGreaterThanOrEqual(1);

  // Disposition: Abholung, Foto und Verlauf sichtbar.
  await page.goto('/materialanforderungen');
  const table = page.locator('[data-sap-ui$="--requestTable"]');
  const item = table.getByRole('row').filter({ hasText: 'Fugenband 10 cm' }).first();
  await expect(item).toContainText('Abholung im Lager');
  await expect(item).toContainText('Freier Artikel');
  await expect(item.getByRole('link', { name: 'Foto ansehen' })).toBeVisible();
  await expect(item).toContainText('Angefordert (');
});
