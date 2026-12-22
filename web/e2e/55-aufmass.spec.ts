import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, openSection, signIn, toast } from './helpers';

// Digitales Aufmaß: aus den Räumen anlegen, Zeilen eingeben, Übermessungsregeln sehen, in Räume übernehmen, abschließen und sperren;
// Normenverzeichnis mit Entwurf und gültiger Ausgabe.
test.describe.configure({ mode: 'serial' });

test('Aufmaß anlegen, rechnen, in Räume übernehmen und abschließen', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await signIn(page, 'admin', adminPassword);
  const id = crypto.randomUUID();
  const room = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, title: `Aufmaß ${Date.now().toString(36)}`, street: 'Lindenweg 4', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  expect((await apiCall(page, 'PUT', `/api/v1/bauakten/${id}/rooms/${room}`, { id: room, name: 'Wohnen', floor: 'EG', areaSquareMeters: 42.5, thicknessMillimeters: 65,
    underfloorHeating: true, status: 'planned' })).status).toBe(200);
  await page.goto(`/bauakten/${id}`);
  await openSection(page, 'Aufmaß');
  await page.getByRole('button', { name: 'Aufmaß anlegen' }).click();
  const dialog = page.getByRole('dialog', { name: 'Aufmaß anlegen' });
  await expect(dialog.getByText('1 Raum mit Fläche und Aufbau')).toBeVisible();
  await dialog.getByRole('button', { name: 'Anlegen' }).click();
  const sheet = page.locator('[id$="measureSheet"]');
  await expect(sheet.getByRole('heading', { name: 'EG, Wohnen' })).toBeVisible();
  await expect(sheet).toContainText('Gerechnet nach ATV DIN 18353:2023-09');

  const expressions = sheet.getByRole('textbox', { name: 'Rechenansatz' });
  await expressions.first().fill('8,00 * 5,00 + 2');
  await sheet.getByRole('button', { name: 'Aussparung' }).click();
  await expressions.nth(1).fill('0,30 * 0,30');
  await sheet.getByRole('button', { name: 'Aussparung' }).click();
  await expressions.nth(2).fill('1,00 * 0,50');
  await expressions.nth(2).press('Tab');
  await expect(sheet).toContainText('0,09 m² übermessen');
  await expect(sheet).toContainText('Abzug, Anarbeiten 3,00 m');
  await expect(sheet.locator('.eoMeasureFigure').first()).toContainText('41,50');
  await expect(sheet).toContainText('Gespeichert');
  await page.waitForTimeout(400);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/web-aufmass.png` });

  await expressions.nth(2).fill('1,00 *');
  await expressions.nth(2).press('Tab');
  await expect(expressions.nth(2)).toHaveAttribute('aria-invalid', 'true');
  await expressions.nth(2).fill('1,00 * 0,50');
  await expressions.nth(2).press('Tab');
  await expect(expressions.nth(2)).not.toHaveAttribute('aria-invalid', 'true');

  await sheet.getByRole('button', { name: 'In Räume übernehmen' }).click();
  await page.getByRole('button', { name: 'Übernehmen', exact: true }).click();
  await expect(toast(page)).toContainText('übernommen');
  const rooms = await apiCall(page, 'GET', `/api/v1/bauakten/${id}/rooms`);
  expect(JSON.stringify(rooms.json)).toContain('41.5');

  await sheet.getByRole('button', { name: 'Abschließen' }).click();
  await page.getByRole('dialog').or(page.getByRole('alertdialog')).getByRole('button', { name: 'Abschließen' }).click();
  await expect(sheet).toContainText('Abgeschlossen');
  await expect(sheet.getByRole('button', { name: 'Aussparung' })).toHaveCount(0);
  await sheet.getByRole('button', { name: 'Zurück zur Liste der Aufmaße' }).click();
  await expect(page.locator('[id$="measureTable"]')).toContainText('41,5');
});

test('Normenverzeichnis: Entwurf und gültige Ausgabe getrennt', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/verwaltung/normen');
  const table = page.locator('[id$="normTable"]');
  await expect(table.getByRole('row').filter({ hasText: '2026-08' })).toContainText('Entwurf');
  await expect(table.getByRole('row').filter({ hasText: /^2019-07/ }).first()).toContainText('Gültig');
  await expect(table.getByRole('row').filter({ hasText: '2023-09' })).toContainText('0,10 m²');
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/web-normen.png` });
});
