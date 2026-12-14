import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, signIn } from './helpers';

// Materialstamm: mehrere Artikel auf einmal löschen. „Alle auswählen“, Bestätigung mit Anzahl, verwendete Artikel werden
// inaktiv gesetzt statt gelöscht. Alle Daten sind erfunden.
const tag = `X${Date.now().toString(36).slice(-4).toUpperCase()}`;
const t = (name: string) => `${name} ${tag}`;

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(500);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png` });
};

const material = async (page: Page, name: string) => {
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/materials/${id}`, { id, name, category: 'screed', unit: 'Sack', price: 6.45 })).status).toBe(200);
  return id;
};

test('Mehrere Artikel löschen: Alle auswählen, Bestätigung mit Anzahl, verwendeter Artikel wird inaktiv', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { materials: true } })).status).toBe(200);
  await material(page, t('Haftbrücke Eimer'));
  await material(page, t('Folie PE 0,2 mm'));
  const ordered = await material(page, t('Zementestrich CT-C25 Sackware'));
  const supplierId = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/suppliers/${supplierId}`, { id: supplierId, name: t('Baustoffhandel Muster KG') })).status).toBe(200);
  const orderId = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/material-orders/${orderId}`, {
    id: orderId, supplierId, lines: [{ id: crypto.randomUUID(), materialId: ordered, description: t('Zementestrich CT-C25 Sackware'), quantity: 10, unit: 'Sack' }],
  })).status).toBe(200);

  await page.goto('/material');
  await page.getByPlaceholder('Nr., Bezeichnung, Art.-Nr., Lieferant').fill(tag);
  const rows = page.locator('[id$="materialTable"] tbody tr.sapMListTblRow');
  await expect(rows).toHaveCount(3);

  const remove = page.locator('[id$="materialBulkDelete"]');
  await expect(remove).toBeDisabled();
  await page.locator('[id$="materialSelectAll"]').click();
  await expect(remove).toContainText('Löschen (3)');
  await expect(page.locator('[id$="materialSelectAll"]')).toContainText('Auswahl aufheben');
  await shot(page, 'web-material-mehrfach-auswahl');

  await remove.click();
  const confirm = page.getByRole('alertdialog', { name: 'Artikel löschen' });
  await expect(confirm).toContainText('Alle 3 Artikel der Liste löschen?');
  await shot(page, 'web-material-mehrfach-bestaetigung');
  await confirm.getByRole('button', { name: 'Löschen', exact: true }).click();

  const result = page.getByRole('alertdialog').filter({ hasText: '2 Artikel gelöscht, 1 Artikel inaktiv gesetzt (in Verwendung)' });
  await expect(result).toBeVisible();
  await expect(result).toContainText(t('Zementestrich CT-C25 Sackware'));
  await shot(page, 'web-material-mehrfach-ergebnis');
  await result.getByRole('button', { name: 'OK', exact: true }).click();

  // Die leere Tabelle zeigt nur noch die Zeile „Noch keine Artikel“ (auch sie ist eine Tabellenzeile).
  await expect(rows.filter({ hasText: tag })).toHaveCount(0);
  const all = (await apiCall<{ id: string; isActive: boolean }[]>(page, 'GET', '/api/v1/materials?includeInactive=true')).json;
  expect(all.find((m) => m.id === ordered)?.isActive).toBe(false);
});
