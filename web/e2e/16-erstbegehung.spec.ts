import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, openSection, signIn, toast } from './helpers';

const title = 'Garage Erstbegehung entfällt';
const shots = process.env['E2E_SHOT_DIR'];

async function shot(page: Page, name: string) {
  if (shots) await page.waitForTimeout(600).then(() => page.screenshot({ path: `${shots}/${name}.png` }));
}

async function openAkte(page: Page) {
  await page.goto('/bauakten');
  const list = await apiCall<{ items: { title: string }[] }>(page, 'GET', `/api/v1/bauakten?search=${encodeURIComponent(title)}`);
  if (!list.json?.items?.some((b) => b.title === title)) {
    expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: crypto.randomUUID(), title, street: 'Hofweg 2', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
    await page.reload();
  }
  await page.getByRole('link', { name: title }).click();
  await expect(page.getByRole('heading', { name: title })).toBeVisible();
}

test('Erstbegehung nicht erforderlich: am Hinweis vermerken, im Reiter „Erstbegehung“ anzeigen und rückgängig machen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  const hint = page.locator('[id$="inspectionStatus"]').filter({ visible: true });
  await expect(hint.first()).toContainText('Offen');
  await openSection(page, 'Dokumentation');
  await page.getByRole('tab', { name: /Erstbegehung/ }).click();
  const status = page.locator('[id$="initialStatus"]');
  await expect(status).toContainText('Offen');
  const waive = page.locator('[id$="waiveInitialButton"]');
  await expect(waive).toBeVisible();
  await shot(page, 'web-bauakte-erstbegehung-vorher');

  // Am Hinweis im Kopf (Menü an „Erstbegehung: Offen“): kurze Bestätigung mit optionaler Begründung.
  await hint.first().click();
  await expect(page.getByRole('menuitem', { name: 'Erstbegehung erfassen …' })).toBeVisible();
  await page.getByRole('menuitem', { name: 'Nicht erforderlich …' }).click();
  const dialog = page.getByRole('dialog', { name: 'Erstbegehung nicht erforderlich' });
  await expect(dialog).toContainText('jederzeit rückgängig');
  await dialog.getByRole('textbox').fill('Bestandsgebäude, Untergrund bekannt');
  await dialog.getByRole('button', { name: 'Bestätigen' }).click();
  await expect(toast(page)).toContainText('Keine Erstbegehung erforderlich');

  await expect(hint).toHaveCount(0);
  const strip = page.locator('[id$="waiverStatus"]');
  await expect(strip).toContainText(/Keine Erstbegehung erforderlich \(.+, \d{2}\.\d{2}\.\d{4}, Bestandsgebäude, Untergrund bekannt\)/);
  await expect(waive.filter({ visible: true })).toHaveCount(0);
  await expect(status).toContainText('Nicht erforderlich');
  await expect(page.locator('[id$="startInitialButton"]').filter({ visible: true })).toHaveCount(0);
  await shot(page, 'web-bauakte-erstbegehung-nachher');

  // Rückgängig: wieder offen, Schaltfläche wird erneut angeboten.
  await page.locator('[id$="undoWaiverButton"]').click();
  await expect(toast(page)).toContainText('Vermerk aufgehoben');
  await expect(hint.first()).toBeVisible();
  await expect(waive).toBeVisible();
  await expect(strip.filter({ visible: true })).toHaveCount(0);
  await expect(status).toContainText('Offen');
});

test('Erstbegehung planen: Einsatz mit Terminart Erstbegehung, Status „Geplant“ mit Termin', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  await openSection(page, 'Dokumentation');
  await page.getByRole('tab', { name: /Erstbegehung/ }).click();
  await expect(page.locator('[id$="initialAppointment"]')).toHaveText('nicht geplant');
  await page.locator('[id$="planInitialButton"]').click();
  const dialog = page.getByRole('dialog', { name: 'Einsatz planen' });
  await expect(dialog.getByLabel('Tätigkeit')).toHaveValue('Erstbegehung');
  await dialog.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.locator('[id$="initialStatus"]')).toContainText('Geplant');
  await expect(page.locator('[id$="initialAppointment"]')).toContainText(/\d{2}\.\d{2}\.\d{4}, 08:00/);
  await expect(page.locator('[id$="planInitialButton"]')).toHaveText('Termin ändern');
  await shot(page, 'web-bauakte-erstbegehung-geplant');
});
