import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, nav, openSection, signIn, toast } from './helpers';

test.describe.configure({ mode: 'serial' });

type Item = { id: string; list: string; key: string; label: string; sortOrder: number; isActive: boolean };

const shots = process.env['E2E_SHOT_DIR'];
async function shot(page: Page, name: string) {
  if (shots) await page.waitForTimeout(600).then(() => page.screenshot({ path: `${shots}/${name}.png` }));
}

const insulation = async (page: Page) =>
  (await apiCall<Item[]>(page, 'GET', '/api/v1/value-lists')).json.filter((i) => i.list === 'insulation')
    .sort((a, b) => a.sortOrder - b.sortOrder || a.label.localeCompare(b.label));

test('Stammdaten: Suche, Inline-Bearbeiten mit Ungespeichert-Hinweis, Verwerfen, Sortieren und Aktiv/Inaktiv', async ({ page }) => {
  test.setTimeout(120_000);
  await signIn(page, 'admin', adminPassword);
  await page.goto('/verwaltung/stammdaten');
  const list = page.locator('.eoMdList');
  await expect(list.getByText('Auswahllisten', { exact: true })).toBeVisible();
  await expect(list.getByText('Formulare der Bauakte', { exact: true })).toBeVisible();
  await shot(page, 'web-stammdaten-einstieg');

  // Suche über alle Stammdaten, auch über die Einträge der Listen.
  await page.locator('[id$="mdSearch"] input').fill('zement');
  await expect(list.getByText('Estricharten', { exact: true })).toBeVisible();
  await expect(list.getByText('Dämmungen', { exact: true })).toHaveCount(0);
  await page.locator('[id$="mdSearch"] input').fill('');
  await expect(list.getByText('Dämmungen', { exact: true })).toBeVisible();

  const before = await insulation(page);
  expect(before.length).toBeGreaterThan(1);
  await list.getByText('Dämmungen', { exact: true }).click();
  await expect(page).toHaveURL(/bereich=liste-insulation/);
  const table = page.locator('[id$="valueTable"]');
  const rows = table.locator('tbody tr');
  await expect(rows).toHaveCount(before.length);
  const footer = page.locator('[id$="mdFooter"]');
  await expect(footer).toBeHidden();

  // Bezeichnung direkt in der Tabelle ändern: Hinweis erscheint, Verwerfen stellt den alten Stand her.
  const first = rows.first().getByRole('textbox').first();
  await first.fill(`${before[0]!.label} geändert`);
  await expect(footer).toContainText('Ungespeicherte Änderungen');
  await shot(page, 'web-stammdaten-ungespeichert');
  await page.locator('[id$="mdDiscard"]').click();
  await expect(toast(page)).toHaveText('Änderungen verworfen');
  await expect(first).toHaveValue(before[0]!.label);
  await expect(footer).toBeHidden();

  // Zweiten Eintrag mit dem Pfeil nach oben, letzten deaktivieren, speichern.
  await table.getByRole('button', { name: `${before[1]!.label} nach oben` }).click();
  await expect(rows.first().getByRole('textbox').first()).toHaveValue(before[1]!.label);
  await rows.last().getByRole('switch').click();
  await page.locator('[id$="mdSave"]').click();
  await expect(toast(page)).toHaveText('Dämmungen gespeichert');
  await expect(footer).toBeHidden();
  const after = await insulation(page);
  expect(after[0]!.id).toBe(before[1]!.id);
  expect(after.find((i) => i.id === before[before.length - 1]!.id)!.isActive).toBe(false);

  // Wieder zurück: Reihenfolge und Aktiv wie vorher.
  await table.getByRole('button', { name: `${before[0]!.label} nach oben` }).click();
  await rows.last().getByRole('switch').click();
  await page.locator('[id$="mdSave"]').click();
  await expect(toast(page)).toHaveText('Dämmungen gespeichert');
  const restored = await insulation(page);
  expect(restored.map((i) => i.id)).toEqual(before.map((i) => i.id));
  expect(restored.every((i) => i.isActive)).toBe(before.every((i) => i.isActive));

  // Ungespeicherte Änderung beim Wechsel: Rückfrage.
  await rows.first().getByRole('textbox').first().fill('Zwischenstand');
  await list.getByText('Prioritäten', { exact: true }).click();
  const ask = page.getByRole('alertdialog').or(page.getByRole('dialog')).filter({ hasText: 'ungespeicherte Änderungen' });
  await expect(ask).toBeVisible();
  await ask.getByRole('button', { name: /Abbrechen|Nein/ }).click();
  await expect(rows.first().getByRole('textbox').first()).toHaveValue('Zwischenstand');
  await page.locator('[id$="mdDiscard"]').click();
});

test('Module: Erstbegehung ausschalten blendet Hinweis, Reiter und Terminart aus, Einschalten bringt alles zurück', async ({ page }) => {
  test.setTimeout(150_000);
  await signIn(page, 'admin', adminPassword);
  const title = 'Modultest Erstbegehung';
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, title, street: 'Feldweg 3', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  const card = page.locator('.eoModuleCard[data-module="inspections"]');
  try {
    await page.goto('/system/firmendaten?bereich=module');
    await expect(card).toContainText('Erstbegehung');
    await expect(page.locator('.eoModuleCard[data-module="dryingPhases"]')).toContainText('Trocknung und Belegreife');
    await card.getByRole('switch').click();
    const dialog = page.getByRole('alertdialog', { name: 'Modul ausschalten' }).or(page.getByRole('dialog', { name: 'Modul ausschalten' }));
    await dialog.getByRole('button', { name: 'Ausschalten' }).click();
    await expect(toast(page)).toContainText('Erstbegehung ausgeschaltet');
    await shot(page, 'web-module-erstbegehung-aus');

    await page.goto(`/bauakten/${id}`);
    await expect(page.getByRole('heading', { name: title })).toBeVisible();
    await expect(page.locator('[id$="inspectionStatus"]').filter({ visible: true })).toHaveCount(0);
    await openSection(page, 'Dokumentation');
    await expect(page.getByRole('tab', { name: /Erstbegehung/ })).toHaveCount(0);

    await nav(page, 'Kolonnenplanung').click();
    await expect(page.locator('.eoPlanLegend')).toBeVisible();
    await expect(page.locator('.eoPlanLegend')).not.toContainText('Erstbegehung');
    const plan = await apiCall<{ code: string }>(page, 'PUT', `/api/v1/planning/assignments/${crypto.randomUUID()}`,
      { bauakteId: id, day: new Date().toISOString().slice(0, 10), activity: 'Termin', kind: 'initialInspection' });
    expect(plan.status).toBe(409);
    expect(plan.json.code).toBe('MODULE_DISABLED');
  } finally {
    expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { inspections: true } })).status).toBe(200);
  }

  await page.goto(`/bauakten/${id}`);
  await page.reload();
  await expect(page.locator('[id$="inspectionStatus"]').filter({ visible: true }).first()).toContainText('Offen');
  expect((await apiCall(page, 'DELETE', `/api/v1/bauakten/${id}`)).status).toBeLessThan(500);
});
