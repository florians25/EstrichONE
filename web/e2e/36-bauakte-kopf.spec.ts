import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, signIn, toast } from './helpers';

// Kopf der Bauakte: Statuszeile ohne Trocknung und Belegreif (vorerst deaktiviert), darunter „Nächster Schritt“ und eine
// ausgerichtete Attributzeile. Keine Chip-Zeile mit Merkmalen; Priorität nur, wenn hoch; Erstbegehung als ein ruhiger Hinweis
// mit Menü.
test.describe.configure({ mode: 'serial' });

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png`, clip: { x: 0, y: 0, width: 1440, height: 560 } });
};

const title = `EFH Lindenweg ${Date.now().toString(36).slice(-4)}`;
let id = '';

test('Kopf: Statuszeile ohne Trocknung und Belegreif, keine Chip-Zeile, Priorität und Erstbegehung ruhig', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  id = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', {
    id, title, street: 'Lindenweg 4', postalCode: '84028', city: 'Landshut',
    project: { objectType: 'efh', priority: 'high', screedType: 'ct', nominalThicknessMm: 65, underfloorHeating: true, totalArea: 142 },
  })).status).toBe(201);
  await page.goto(`/bauakten/${id}`);
  // Erster Aufruf der Objektseite im Lauf: etwas mehr Zeit zum Laden.
  await expect(page.getByRole('button', { name: /Status: Beauftragt/ })).toBeVisible({ timeout: 30_000 });

  const flow = page.locator('[id$="phaseFlow"]');
  const steps = flow.getByRole('list', { name: 'Statusverlauf der Bauakte' }).getByRole('listitem');
  await expect(steps).toHaveCount(9);
  await expect(flow).not.toContainText('Trocknung');
  await expect(flow).not.toContainText('Belegreif');
  await expect(flow.getByRole('button', { name: 'Geplant' })).toBeVisible();

  // Keine Chip-Zeile: Estrichart, Dicke, Objektart und Fußbodenheizung stehen in den Basisdaten, nicht im Kopf.
  const header = page.locator('.sapUxAPObjectPageHeaderContent').first();
  await expect(page.locator('.eoBadgeRow')).toHaveCount(0);
  await expect(header.getByText('65 mm', { exact: true })).toHaveCount(0);
  await expect(header.getByText('CT', { exact: true })).toHaveCount(0);
  await expect(header.getByText('Fußbodenheizung', { exact: true })).toHaveCount(0);
  await expect(header.locator('.sapMObjStatusInverted')).toHaveCount(0);

  // Priorität (hoch) und Erstbegehung als Angaben der Attributzeile, ausgerichtet mit Kunde, Baustelle und Zuständig.
  await expect(page.locator('[id$="priorityStatus"] .sapMObjStatusText')).toHaveText('Hoch');
  const inspection = page.locator('[id$="inspectionStatus"]');
  await expect(inspection).toContainText('Offen');
  const fields = page.locator('.eoHeadFields .eoHeadField:visible');
  const tops = await fields.evaluateAll((els) => els.map((e) => Math.round(e.getBoundingClientRect().top)));
  // Eine kompakte Zeile bei üblicher Breite (1440 px): keine leeren Spalten, kein Umbruch.
  expect(new Set(tops).size).toBe(1);
  const gaps = await fields.evaluateAll((els) => {
    const rects = els.map((e) => e.getBoundingClientRect()).sort((a, b) => a.left - b.left);
    return rects.slice(1).map((r, i) => r.left - rects[i].right);
  });
  expect(Math.max(...gaps)).toBeLessThan(64);
  await shot(page, 'web-bauakte-kopf-hell');
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.reload();
  await expect(page.locator('[id$="inspectionStatus"]')).toContainText('Offen');
  await shot(page, 'web-bauakte-kopf-dunkel');
  await page.emulateMedia({ colorScheme: 'light' });

  // Menü am Hinweis: erfassen oder nicht erforderlich.
  await page.locator('[id$="inspectionStatus"]').click();
  await expect(page.getByRole('menuitem', { name: 'Erstbegehung erfassen …' })).toBeVisible();
  await page.getByRole('menuitem', { name: 'Nicht erforderlich …' }).click();
  const dialog = page.getByRole('dialog', { name: 'Erstbegehung nicht erforderlich' });
  await dialog.getByRole('button', { name: 'Bestätigen' }).click();
  await expect(toast(page)).toContainText('Keine Erstbegehung erforderlich');
  await expect(page.locator('[id$="inspectionStatus"]').filter({ visible: true })).toHaveCount(0);
});

test('Status: Trocknung und Belegreif nicht wählbar, In Ausführung führt zu Abgenommen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const settings = (await apiCall<{ settings: { bauakte: { enabledPhases: string[]; unavailablePhases: string[] } } }>(page, 'GET', '/api/v1/settings')).json;
  expect(settings.settings.bauakte.enabledPhases).not.toContain('drying');
  expect(settings.settings.bauakte.enabledPhases).not.toContain('readyForCovering');
  expect(settings.settings.bauakte.unavailablePhases).toEqual(['drying', 'readyForCovering']);

  await page.goto(`/bauakten/${id}`);
  const flow = page.locator('[id$="phaseFlow"]');
  await page.locator('[id$="statusButton"]').click();
  const dialog = page.getByRole('dialog', { name: 'Status der Bauakte' });
  await expect(dialog.getByText('Trocknung', { exact: true })).toHaveCount(0);
  await expect(dialog.getByText('Belegreif', { exact: true })).toHaveCount(0);
  await dialog.getByText('In Ausführung', { exact: true }).click();
  await dialog.getByRole('button', { name: 'Übernehmen' }).click();
  await expect(page.getByRole('button', { name: /Status: In Ausführung/ })).toBeVisible();
  await expect(flow.getByRole('button', { name: 'Abgenommen' })).toBeVisible();

  // Der Server lehnt den deaktivierten Status ab.
  const current = (await apiCall<{ version: number; title: string; status: string }>(page, 'GET', `/api/v1/bauakten/${id}`)).json;
  const refused = await page.evaluate(async ({ id, current }) => {
    const xsrf = decodeURIComponent(document.cookie.split('; ').find((c) => c.startsWith('XSRF-TOKEN='))?.split('=')[1] ?? '');
    const response = await fetch(`/api/v1/bauakten/${id}`, {
      method: 'PUT', headers: { 'Content-Type': 'application/json', 'If-Match': `"${current.version}"`, 'X-XSRF-TOKEN': xsrf },
      body: JSON.stringify({ title: current.title, status: current.status, phase: 'drying' }),
    });
    return { status: response.status, body: await response.json() as { code?: string } };
  }, { id, current });
  expect(refused.status).toBe(422);
  expect(refused.body.code).toBe('STATUS_UNAVAILABLE');

  await page.goto('/bauakten');
  await expect(page.locator('[id$="statusTabs"]')).not.toContainText('Trocknung');
  await expect(page.locator('[id$="statusTabs"]')).not.toContainText('Belegreif');
});
