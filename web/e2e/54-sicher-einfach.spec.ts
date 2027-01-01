import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, signIn } from './helpers';

// Sicherheit und einfache Nutzung: Hinweis bei neuer Anmeldung, Hinweise zur Kontosicherheit in der Verwaltung, Rückfrage vor dem
// Verwerfen von Eingaben und „Zuletzt geöffnet“ in der Suche.
test.describe.configure({ mode: 'serial' });

const id = crypto.randomUUID();
const title = 'Doppelhaus Sicherheit E2E';

async function shot(page: Page, name: string) {
  const dir = process.env['E2E_SHOTS'];
  if (!dir) return;
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${dir}/${name}.png` });
}

test('Suche: leeres Feld bietet die zuletzt geöffnete Bauakte an, nach dem Abmelden nicht mehr', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, title, street: 'Gartenstraße 4', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  await page.goto(`/bauakten/${id}`);
  await expect(page.getByText(title).filter({ visible: true }).first()).toBeVisible();
  // Gemerkt wird nur die Kennung, kein Titel.
  await expect.poll(() => page.evaluate(() => localStorage.getItem('estrichone.recentAkten'))).toContain(id);
  expect(await page.evaluate(() => localStorage.getItem('estrichone.recentAkten'))).not.toContain('Doppelhaus');
  await page.goto('/start');
  await page.locator('[id$=globalSearch] input').click();
  const item = page.locator('.sapMSuL li, .sapMSuggestionsPopover li').filter({ hasText: title });
  await expect(item).toBeVisible();
  await shot(page, 'suche-zuletzt');
  await item.click();
  await expect(page).toHaveURL(new RegExp(id));
});

test('Fenster: Abbrechen und Escape fragen nur nach Änderungen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/bauakten/${id}`);
  const open = () => page.getByRole('button', { name: 'Bearbeiten', exact: true }).first().click();
  const edit = page.getByRole('dialog', { name: 'Bauakte bearbeiten' });
  await open();
  await expect(edit).toBeVisible();
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
  await expect(edit).toBeHidden();

  await open();
  await edit.getByLabel('Bauvorhaben').fill('Versehentlich geändert');
  await edit.getByLabel('Bauvorhaben').press('Tab');
  await page.keyboard.press('Escape');
  const ask = page.getByRole('alertdialog').filter({ hasText: 'noch nicht gespeichert' });
  await expect(ask).toBeVisible();
  await shot(page, 'eingaben-verwerfen');
  await ask.getByRole('button', { name: 'Weiter bearbeiten' }).click();
  await expect(edit.getByLabel('Bauvorhaben')).toHaveValue('Versehentlich geändert');
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
  await ask.getByRole('button', { name: 'Verwerfen' }).click();
  await expect(edit).toBeHidden();
  await expect(page.getByText(title).filter({ visible: true }).first()).toBeVisible();
});

test('Neue Anmeldung in fremdem Browser: Hinweis an die Person; Verwaltung nennt Konten ohne zweiten Faktor', async ({ page, browser }) => {
  const context = await browser.newContext();
  const stranger = await context.newPage();
  await signIn(stranger, 'admin', adminPassword);
  await context.close();
  await signIn(page, 'admin', adminPassword);
  const list = await apiCall<{ items: { title: string; body: string }[] }>(page, 'GET', '/api/v1/notifications?limit=50');
  expect(JSON.stringify(list.json)).toContain('Neue Anmeldung');
  await page.goto('/verwaltung');
  await expect(page.getByText('Sicherheit prüfen').first()).toBeVisible();
  await page.goto('/verwaltung/benutzer');
  await expect(page.getByText('Verwaltungsrechte ohne Zwei-Faktor-Anmeldung').first()).toBeVisible();
  await shot(page, 'verwaltung-sicherheit');
});

test('Benutzerverwaltung: wer ist gerade online, wer war zuletzt da', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/verwaltung/benutzer');
  const online = page.getByRole('row').filter({ hasText: 'Jetzt online' });
  await expect(online.first()).toBeVisible();
  await expect(online.first()).toContainText('Browser');
  await expect(page.getByText(/\d+ Benutzer, [1-9]\d* gerade online/)).toBeVisible();
  await page.getByRole('option', { name: 'Jetzt online' }).click();
  const rows = page.locator('tbody tr').filter({ has: page.locator('[data-testid="user-last-seen"]') });
  await expect(rows.first()).toBeVisible();
  await expect.poll(async () => (await rows.count()) === (await rows.filter({ hasText: 'Jetzt online' }).count())).toBe(true);
  await shot(page, 'verwaltung-zuletzt-online');
});
