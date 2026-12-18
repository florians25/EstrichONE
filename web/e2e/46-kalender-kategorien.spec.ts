import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, dialogReady, signIn } from './helpers';

// Kategorien mit Farbe (firmenweit, pflegt „Kalender verwalten“) und Sichtbarkeit: Kalender sind für alle sichtbar, nur
// ausdrücklich private sieht allein der Besitzer.
test.describe.configure({ mode: 'serial' });

const pad = (n: number) => String(n).padStart(2, '0');
const iso = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
/** Donnerstag in vier Wochen: frei von Terminen anderer Tests. */
function thursdayAhead(): string {
  const d = new Date();
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7) + 28 + 3);
  return iso(d);
}
const day = thursdayAhead();
const run = Date.now().toString(36).slice(-4);

const shots = process.env['E2E_SHOT_DIR'];
async function shot(page: Page, name: string) {
  if (!shots) return;
  await page.locator('.sapMMsgStrip', { hasText: 'Update verfügbar' })
    .evaluateAll((strips) => strips.forEach((s) => ((s as HTMLElement).style.display = 'none')));
  await page.locator('.eoToast').evaluateAll((toasts) => toasts.forEach((t) => ((t as HTMLElement).style.display = 'none')));
  await page.waitForTimeout(700);
  await page.screenshot({ path: `${shots}/${name}.png` });
}

test('Kalender: Kategorien mit Farbe pflegen, Termin mit Kategorie, Filter in der Seitenleiste', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  const categories = page.locator('[id$="categoryList"]');
  await expect(categories.getByText('Baustelle', { exact: true })).toBeVisible({ timeout: 30_000 });
  for (const name of ['Besprechung', 'Büro', 'Kundentermin', 'Urlaub', 'Privat']) await expect(categories.getByText(name, { exact: true })).toBeVisible();

  // Neue Kategorie „Messe …“ in Magenta.
  const name = `Messe ${run}`;
  await page.getByRole('button', { name: 'Kategorien verwalten' }).click();
  const manage = page.locator('.sapMDialog').filter({ hasText: 'Kategorien verwalten' }).filter({ visible: true });
  await expect(manage.getByText('Kundentermin', { exact: true })).toBeVisible();
  await manage.getByRole('button', { name: 'Neue Kategorie' }).click();
  const form = page.locator('.sapMDialog').filter({ hasText: 'Neue Kategorie' }).filter({ visible: true }).last();
  await dialogReady(form);
  await form.getByLabel('Name', { exact: true }).fill(name);
  await form.getByRole('radio', { name: 'Magenta' }).click();
  await form.getByRole('button', { name: 'Speichern' }).click();
  await expect(manage.getByText(name, { exact: true })).toBeVisible();
  await shot(page, 'web-kalender-kategorien');
  await manage.getByRole('button', { name: 'Schließen' }).click();
  await expect(categories.getByText(name, { exact: true })).toBeVisible();

  // Termin mit Kategorie: Kachel in der Kategoriefarbe.
  const list = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/calendar/categories');
  const messe = list.json.find((c) => c.name === name)!;
  await page.getByRole('button', { name: 'Neuer Termin' }).click();
  const dialog = page.locator('.sapMDialog').filter({ hasText: 'Kategorie' }).filter({ visible: true }).first();
  await expect(dialog).toBeVisible();
  await dialogReady(dialog);
  const title = `Fachmesse Boden ${run}`;
  await dialog.getByLabel('Titel', { exact: true }).fill(title);
  await page.locator('[id$="-startday"]').filter({ visible: true }).locator('input').fill(day.split('-').reverse().join('.'));
  await page.locator('[id$="-startday"]').filter({ visible: true }).locator('input').press('Enter');
  await page.locator('[id$="-starttime"]').filter({ visible: true }).locator('input').fill('09:00');
  await page.locator('[id$="-endday"]').filter({ visible: true }).locator('input').fill(day.split('-').reverse().join('.'));
  await page.locator('[id$="-endtime"]').filter({ visible: true }).locator('input').fill('11:00');
  await page.locator('[id$="-endtime"]').filter({ visible: true }).locator('input').press('Tab');
  await choose(page, page.locator('[id$="-category"]').filter({ visible: true }), name);
  await expect(dialog.getByRole('radiogroup').getByRole('radio').first()).toHaveAccessibleName(/Farbe der Kategorie/);
  await shot(page, 'web-kalender-termin-kategorie');
  await dialog.getByRole('button', { name: 'Speichern' }).click();
  await expect(dialog).toBeHidden({ timeout: 15_000 });
  const tile = page.locator(`.eoTg .eoTgTile[aria-label^="${title}"]`);
  await expect(tile).toBeVisible({ timeout: 15_000 });
  await expect(tile).toHaveCSS('background-color', 'rgb(192, 57, 159)');
  const saved = await apiCall<{ title: string; categoryId: string | null }[]>(page, 'GET', `/api/v1/calendar/events?from=${day}&to=${day}`);
  expect(saved.json.find((e) => e.title === title)?.categoryId).toBe(messe.id);

  // Filter: Kategorie ausblenden blendet den Termin aus (gilt auf allen Geräten), wieder einblenden.
  const toggle = categories.locator('.sapMLIB').filter({ hasText: name }).getByRole('checkbox');
  await toggle.click();
  await expect(tile).toBeHidden();
  await expect.poll(async () => (await apiCall<{ id: string; hidden: boolean }[]>(page, 'GET', '/api/v1/calendar/categories')).json
    .find((c) => c.id === messe.id)?.hidden).toBe(true);
  await toggle.click();
  await expect(tile).toBeVisible();
  await expect.poll(async () => (await apiCall<{ id: string; hidden: boolean }[]>(page, 'GET', '/api/v1/calendar/categories')).json
    .find((c) => c.id === messe.id)?.hidden).toBe(false);
});

test('Kalender: neuer Kalender ist für alle sichtbar, nur „Privat“ sieht allein der Besitzer', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  await expect(page.getByRole('button', { name: 'Kalender hinzufügen' }).first()).toBeVisible({ timeout: 30_000 });

  const name = `Privat Anna ${run}`;
  await page.getByRole('button', { name: 'Kalender hinzufügen' }).first().click();
  await page.getByRole('menuitem', { name: 'Neuer Kalender' }).click();
  const form = page.locator('.sapMDialog').filter({ hasText: 'Kalender hinzufügen' }).filter({ visible: true }).last();
  await dialogReady(form);
  await form.getByLabel('Name', { exact: true }).fill(name);
  await form.locator('.sapMSwt').nth(0).click();
  await expect(form.getByText('Privat sehen nur Sie')).toBeVisible();
  await shot(page, 'web-kalender-privat-anlegen');
  await form.getByRole('button', { name: 'Speichern' }).click();
  await expect(form).toBeHidden({ timeout: 15_000 });

  const mine = await apiCall<{ id: string; name: string; isPrivate: boolean }[]>(page, 'GET', '/api/v1/calendar/calendars');
  const secret = mine.json.find((c) => c.name === name)!;
  expect(secret.isPrivate).toBe(true);
  const row = page.locator('[id$="calendarList"] .sapMLIB').filter({ hasText: name });
  await expect(row.locator('.sapUiIcon[data-sap-ui-icon-content]').filter({ visible: true }).first()).toBeVisible();

  // Dass andere Benutzer private Kalender und deren Termine über keine Schnittstelle sehen (Liste, Termine, Suche, Abonnement,
  // Echtzeit), prüfen die Servertests (CalendarPrivacyCategoryTests). Hier: ein neuer Kalender ohne „Privat“ ist für alle.
  const shared = `Montage ${run}`;
  expect((await apiCall(page, 'PUT', `/api/v1/calendar/calendars/${crypto.randomUUID()}`, { name: shared, color: '#188918', kind: 'personal' })).status).toBe(200);
  const after = await apiCall<{ name: string; isPrivate: boolean }[]>(page, 'GET', '/api/v1/calendar/calendars');
  expect(after.json.find((c) => c.name === shared)?.isPrivate).toBe(false);
});
