import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, openMaterialRequest, openSection, signIn, toast } from './helpers';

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
  const request = await openMaterialRequest(page);

  // Freier Artikel ohne Katalog: Freitext, Menge, dazu Termin, Lieferart und Foto direkt im Fenster.
  const first = request.locator('tbody tr.sapMLIB').first();
  await request.locator('#matReqEntry input').fill('Fugenband 10 cm');
  await request.locator('#matReqEntry input').press('Enter');
  await expect(first.locator('input').first()).toHaveValue('Fugenband 10 cm');
  // Einheit lfm: Menge mit Nachkommastellen.
  await first.getByRole('combobox').fill('lfm');
  await first.getByRole('combobox').press('Tab');
  await expect(first.getByRole('spinbutton')).toHaveValue('1,00');
  await first.getByRole('spinbutton').fill('2,5');
  await request.locator('#matReqNeeded input').fill('22.12.2026');
  await request.locator('#matReqDelivery').click();
  await page.getByRole('option', { name: 'Abholung im Lager' }).click();
  const requestPhoto = page.waitForEvent('filechooser');
  await request.getByRole('button', { name: 'Foto hinzufügen' }).click();
  await (await requestPhoto).setFiles({ name: 'Fugenband.png', mimeType: 'image/png', buffer: pixel });
  await expect(request).toContainText('Fugenband.png');
  if (shots) await page.screenshot({ path: `${shots}/material-anfordern-foto.png` });
  await request.getByRole('button', { name: 'Anfordern', exact: true }).click();
  await expect(toast(page)).toContainText('1 Position angefordert');
  const requested = (await apiCall<{ lines: { deliveryMode: string; neededBy: string; photoFileId: string | null; quantity: number }[] }[]>(
    page, 'GET', `/api/v1/material-requests?bauakteId=${bauakteId}`)).json.flatMap((r) => r.lines);
  expect(requested).toHaveLength(1);
  expect(requested[0]).toMatchObject({ deliveryMode: 'pickup', neededBy: '2026-12-22', quantity: 2.5 });
  expect(requested[0]!.photoFileId).toBeTruthy();
  await openSection(page, 'Material');
  const shop = page.locator('[data-sap-ui$="--shoppingList"]');
  const row = shop.getByRole('row').filter({ has: page.locator('input[value="Fugenband 10 cm"]') });
  await expect(row).toHaveCount(1);
  await expect(row.getByRole('checkbox', { name: 'Bestellt' })).not.toBeChecked();

  // Lieferart in der Liste ändern.
  const saved = () => page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/material-requests/lines/'));
  for (const text of ['Lieferung auf die Baustelle', 'Abholung im Lager']) {
    const changed = saved();
    await row.locator('.eoShopDelivery').click();
    await page.getByRole('option', { name: text }).click();
    expect((await changed).status()).toBe(200);
    await expect(row.locator('.eoShopDelivery')).toContainText(text);
  }

  // Wunschtermin.
  const put = saved();
  // Neue Bauakte mit nur dieser Position; Spalten können je nach Breite unter die Zeile rutschen, daher in der ganzen Liste suchen.
  const needed = shop.getByPlaceholder('ohne Termin');
  await needed.fill('23.12.2026');
  await needed.press('Enter');
  expect((await put).status()).toBe(200);

  // Foto in der Liste entfernen und neu hinzufügen.
  await shop.locator('[title="Foto entfernen"]').first().click();
  await expect(toast(page)).toContainText('Foto entfernt');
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
  await expect(item.getByRole('link', { name: 'Foto ansehen' })).toBeVisible();
  await expect(item).toContainText(/Angefordert[\s\S]*\d{2}:\d{2}/);
});
