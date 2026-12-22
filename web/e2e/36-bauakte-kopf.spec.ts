import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, openSection, signIn, toast } from './helpers';

// Kopf der Bauakte: Statuszeile ohne Trocknung und Belegreif (vorerst deaktiviert) nur als Anzeige, darunter eine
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
  await expect(flow.getByRole('button')).toHaveCount(0);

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

test('Status: Trocknung und Belegreif nicht wählbar', async ({ page }) => {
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
  await expect(flow.getByRole('button')).toHaveCount(0);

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

test('Kopf: Angelegt und Geändert je eine Zeile, Chat-Symbol, gegliederte Aktionen, alle Knöpfe ohne Überlauf', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/chat/admin/settings', { enabled: true, retentionDays: 90 })).status).toBe(200);
  await page.reload();
  await page.goto(`/bauakten/${id}`);
  await expect(page.getByRole('heading', { name: title })).toBeVisible({ timeout: 30_000 });
  const dir = process.env['SCREENSHOT_DIR'];
  const header = page.locator('[id$="headerTitle"]').filter({ visible: true }).first();

  // „Angelegt …“ und „Zuletzt geändert …“: jede Angabe genau eine Zeile, nie umbrochen; der Tooltip trägt den vollen Text.
  const created = page.locator('[id$="akteCreated"]').filter({ visible: true }).first();
  await expect(created).toHaveText(/^Angelegt am \d{2}\.\d{2}\.\d{4} um \d{2}:\d{2} von \S/);
  await expect(created).toHaveAttribute('title', new RegExp(`^${(await created.textContent())!.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')} \\(`));
  for (const width of [1440, 1280, 1000]) {
    await page.setViewportSize({ width, height: 900 });
    await page.waitForTimeout(500);
    if (width === 1000) {
      if (dir) await page.screenshot({ path: `${dir}/kopf-${width}.png`, clip: { x: 0, y: 0, width, height: 420 } });
      continue;
    }
    for (const text of await page.locator('.eoAkteStamp > .sapMText').filter({ visible: true }).all()) {
      const box = await text.evaluate((el) => ({ nowrap: getComputedStyle(el).whiteSpace, height: el.getBoundingClientRect().height,
        line: parseFloat(getComputedStyle(el).lineHeight) || 16 }));
      expect(box.nowrap).toBe('nowrap');
      expect(box.height).toBeLessThan(box.line * 1.5);
    }
    // Ruhiger Kopf: Status, Bearbeiten und Aktionen sichtbar, kein Überlaufmenü, genau ein Chat-Symbol, kein Anrufen-Knopf.
    await expect(header.locator('[id$="-overflowButton"]').filter({ visible: true })).toHaveCount(0);
    await expect(page.locator('[id$="statusButton"]').filter({ visible: true })).toHaveCount(1);
    await expect(header.getByRole('button', { name: 'Bearbeiten' })).toBeVisible();
    await expect(header.getByRole('button', { name: 'Aktionen' })).toBeVisible();
    // „Per E-Mail senden“ als Symbol im Kopf, kein „Abschließen“ (Status nur über den Knopf „Status“).
    await expect(page.locator('[id$="customerMailButton"]').filter({ visible: true })).toHaveCount(1);
    await expect(header.getByRole('button', { name: 'Abschließen' })).toHaveCount(0);
    await expect(page.locator('[id$="chatGroupButton"]').filter({ visible: true })).toHaveCount(1);
    await expect(page.locator('[id$="teamsChatButton"]').filter({ visible: true })).toHaveCount(0);
    if (dir) await page.screenshot({ path: `${dir}/kopf-${width}.png`, clip: { x: 0, y: 0, width, height: 420 } });
  }
  await page.setViewportSize({ width: 1440, height: 900 });

  // Menü „Aktionen“: keine Funktion „Anrufen“; Teamchat nur mit Microsoft Teams (hier eingebauter Chat, daher nicht da).
  await header.getByRole('button', { name: 'Aktionen' }).click();
  await expect(page.getByRole('menuitem', { name: 'Letzte Aktivitäten …' })).toBeVisible();
  await expect(page.getByRole('menuitem', { name: /Anrufen/ })).toHaveCount(0);
  await expect(page.getByRole('menuitem', { name: /Per E-Mail senden/ })).toHaveCount(0);
  await expect(page.getByRole('menuitem', { name: 'Teamchat' })).toHaveCount(0);
  // Ausdrucke liegen gesammelt im Untermenü „Drucken und PDF“.
  await expect(page.getByRole('menuitem', { name: 'Bauaktenblatt' })).toHaveCount(0);
  if (dir) await page.screenshot({ path: `${dir}/aktionen-menue.png`, clip: { x: 640, y: 0, width: 800, height: 900 } });
  await page.getByRole('menuitem', { name: 'Drucken und PDF' }).click();
  for (const item of ['Bauakte als PDF (mit Fotos)', 'Bauaktenblatt', 'Baustellenbericht', 'Abnahme-Vordruck (leer)']) {
    await expect(page.getByRole('menuitem', { name: item })).toBeVisible();
  }
  if (dir) await page.screenshot({ path: `${dir}/aktionen-drucken.png`, clip: { x: 640, y: 0, width: 800, height: 900 } });
  await page.keyboard.press('Escape');
  await page.keyboard.press('Escape');

  // Übersicht, Karte „Termine“: keine Zeilen „Angelegt“ und „Geändert“ mehr (stehen im Kopf).
  const dates = page.locator('[id$="coreDates"]').filter({ visible: true }).first();
  await expect(dates).toContainText('Ausführung');
  await expect(dates).not.toContainText('Angelegt');
  await expect(dates).not.toContainText('Geändert');
  if (dir) await dates.screenshot({ path: `${dir}/termine-karte.png` });

  // Kontakte: kein Knopf „Anrufen“ an den Karten (Telefonnummern bleiben als Links).
  await openSection(page, 'Kontakte');
  await expect(page.getByRole('button', { name: /^Anrufen/ })).toHaveCount(0);
});
