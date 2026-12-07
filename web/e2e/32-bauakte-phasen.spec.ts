import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, nav, signIn, toast } from './helpers';

// Phasen der Bauakte: Statusauswahl mit allen Phasen, Statusfluss in der Bauakte, Reiter je Phase in der Liste, Einstellungen der
// automatischen Statuswechsel und Materialstamm neben Lexware Office.
test.describe.configure({ mode: 'serial' });

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(500);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png` });
};

let bauakte = '';
// Eindeutig je Lauf (lokal mehrfach ausführbar).
const title = `Phasen Doppelhaus Ahornweg ${Date.now().toString(36).slice(-4)}`;

test('Statusauswahl mit allen Phasen, Statusfluss und nächster Schritt', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  bauakte = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: bauakte, title, status: 'inquiry', city: 'Landshut' })).status)
    .toBe(201);
  await page.goto(`/bauakten/${bauakte}`);
  await expect(page.getByRole('button', { name: /Status: Anfrage/ })).toBeVisible();

  const flow = page.locator('[id$="phaseFlow"]');
  // Stepper: geordnete Liste mit neun Schritten (Trocknung und Belegreif vorerst deaktiviert), aktueller Schritt mit
  // aria-current, Tooltip mit Bezeichnung und Bedeutung.
  const steps = flow.getByRole('list', { name: 'Statusverlauf der Bauakte' }).getByRole('listitem');
  await expect(steps).toHaveCount(9);
  await expect(flow.locator('li[title^="Trocknung:"], li[title^="Belegreif:"]')).toHaveCount(0);
  await expect(flow).toContainText('Angebot erstellt');
  await expect(flow.locator('li[title^="Zur Abschlussprüfung:"]')).toHaveCount(1);
  await expect(flow.locator('[aria-current="step"]')).toContainText('Anfrage');
  await expect(flow.locator('[aria-current="step"]')).toContainText('aktueller Status');
  await expect(flow).toContainText('Nächster Schritt:');
  await flow.getByRole('button', { name: 'Angebot erstellt' }).click();
  await expect(toast(page)).toContainText('Status: Angebot erstellt');
  await expect(flow.locator('[data-state="current"]')).toContainText('Angebot erstellt');
  await expect(flow.locator('[data-state="done"]')).toContainText('Anfrage');
  await shot(page, 'web-bauakte-statusfluss');

  await page.locator('[id$="statusButton"]').click();
  const dialog = page.getByRole('dialog', { name: 'Status der Bauakte' });
  await expect(dialog).toContainText('Vor dem Auftrag');
  await expect(dialog).toContainText('Ausführung');
  await expect(dialog).toContainText('Sonderstatus');
  await expect(dialog).toContainText('Viele Wechsel macht EstrichONE automatisch');
  await expect(dialog).toContainText('Die Arbeiten auf der Baustelle laufen');
  await expect(dialog.getByText('Trocknung', { exact: true })).toHaveCount(0);
  await expect(dialog.getByText('Belegreif', { exact: true })).toHaveCount(0);
  await shot(page, 'web-statusauswahl');
  await dialog.getByText('Pausiert', { exact: true }).click();
  await dialog.getByRole('button', { name: 'Übernehmen' }).click();
  await expect(page.getByRole('button', { name: /Status: Pausiert/ })).toBeVisible();
  const detail = (await apiCall<{ phase: string; status: string }>(page, 'GET', `/api/v1/bauakten/${bauakte}`)).json;
  expect(detail.phase).toBe('paused');
  expect(detail.status).toBe('planned'); // ältere Apps: „Geplant“
  // Sonderstatus als eigener, abgesetzter Schritt am Ende; „Pausieren“ steht nicht mehr unter „Nächster Schritt“.
  const special = page.locator('[id$="phaseFlow"] [data-state="special"]');
  await expect(special).toContainText('Pausiert');
  await expect(special).toHaveAttribute('aria-current', 'step');
  await expect(page.locator('[id$="phaseFlow"]').getByRole('button', { name: 'In Ausführung' })).toBeVisible();
});

test('Statuskonfiguration: Status deaktivieren, Pflichtstatus fest, Kette, Auswahl und Reiter zeigen nur aktivierte', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/system/firmendaten?bereich=statuswechsel');
  const config = page.locator('[id$="phaseConfig"]');
  await expect(config).toContainText('Status der Bauakte');
  // Pflichtstatus ohne Schalter zum Abschalten.
  await expect(config.getByRole('listitem').filter({ hasText: 'Beauftragt' }).getByRole('switch')).toBeDisabled();
  // Trocknung und Belegreif sind auf dem Server vorerst deaktiviert: weder Schalter noch Regel.
  for (const name of ['Trocknung', 'Belegreif']) {
    await expect(config.getByRole('heading', { name, exact: true })).toHaveCount(0);
  }
  await expect(page.locator('[id$="autoPhaseRules"]')).not.toContainText('In „Räume und Flächen“ sind alle Räume eingebracht.');
  for (const name of ['Angebot erstellt', 'Zur Abschlussprüfung']) {
    await config.getByRole('listitem').filter({ has: page.getByRole('heading', { name, exact: true }) }).getByRole('switch').click();
  }
  const rules = page.locator('[id$="autoPhaseRules"]');
  await expect(rules.getByRole('listitem').filter({ hasText: 'Alle Rechnungen sind bezahlt' })).toContainText('Nicht wirksam');
  await shot(page, 'web-statuskonfiguration');
  await page.locator('[id$="settingsSaveFooter"]').click();
  await expect(toast(page)).toContainText('Einstellungen gespeichert');
  const saved = (await apiCall<{ settings: { bauakte: { disabledPhases: string[]; enabledPhases: string[] } } }>(page, 'GET', '/api/v1/settings')).json;
  expect(saved.settings.bauakte.disabledPhases).toEqual(['quoted', 'review']);
  expect(saved.settings.bauakte.enabledPhases).not.toContain('quoted');
  expect(saved.settings.bauakte.enabledPhases).not.toContain('drying');

  // Bauakte: Auswahl und Kette ohne die deaktivierten Status; „In Ausführung“ führt direkt zu „Abgenommen“.
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, title: 'E2E Statuskonfiguration', city: 'Landshut' })).status).toBe(201);
  await page.goto(`/bauakten/${id}`);
  const flow = page.locator('[id$="phaseFlow"]');
  await expect(flow.getByRole('list', { name: 'Statusverlauf der Bauakte' }).getByRole('listitem')).toHaveCount(7);
  await expect(flow.locator('li[title^="Angebot erstellt:"]')).toHaveCount(0);
  await page.locator('[id$="statusButton"]').click();
  const dialog = page.getByRole('dialog', { name: 'Status der Bauakte' });
  await expect(dialog).toContainText('Abgenommen');
  await expect(dialog.getByText('Angebot erstellt', { exact: true })).toHaveCount(0);
  await dialog.getByText('In Ausführung', { exact: true }).click();
  await dialog.getByRole('button', { name: 'Übernehmen' }).click();
  await expect(page.getByRole('button', { name: /Status: In Ausführung/ })).toBeVisible();
  await expect(flow.getByRole('button', { name: 'Abgenommen' })).toBeVisible();
  await shot(page, 'web-statusfluss-konfiguriert');
  await page.goto('/bauakten');
  await expect(page.locator('[id$="statusTabs"]')).not.toContainText('Trocknung');
  await expect(page.locator('[id$="statusTabs"]')).not.toContainText('Angebot erstellt');

  // Zurück auf die Vorgabe (alle aktiviert).
  const current = (await apiCall<{ settings: { bauakte: Record<string, unknown> }; version: number }>(page, 'GET', '/api/v1/settings')).json;
  expect((await apiCall(page, 'PUT', '/api/v1/settings', {
    settings: { ...current.settings, bauakte: { ...current.settings.bauakte, disabledPhases: [] } }, version: current.version,
  })).status).toBe(200);
});

test('Bauaktenliste mit Reitern je Phase, ohne Zählerkarten', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/bauakten');
  const tabs = page.locator('[id$="statusTabs"]');
  await expect(tabs).toContainText('Laufend');
  await expect(tabs).toContainText('Beauftragt');
  // Reiter je Phase; was nicht in die Breite passt, steht im Überlauf. Direkt per Adresse:
  await page.goto('/bauakten?status=paused');
  await expect(tabs.getByRole('tab', { selected: true })).toContainText('Pausiert');
  const row = page.getByRole('row').filter({ hasText: title });
  await expect(row).toContainText('Pausiert');
  await shot(page, 'web-bauaktenliste-phasen');
  await tabs.getByText('Beauftragt', { exact: true }).click();
  await expect(page).toHaveURL(/status=ordered/);
  await expect(page.getByRole('row').filter({ hasText: title })).toHaveCount(0);
});

test('Einstellungen: Regeln der automatischen Statuswechsel einzeln schaltbar', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/system/firmendaten?bereich=statuswechsel');
  const rules = page.locator('[id$="autoPhaseRules"]');
  await expect(rules).toContainText('Angebot erstellt');
  await expect(rules).toContainText('Zur Abschlussprüfung');
  await expect(rules).toContainText('Lexware Office');
  await expect(page.locator('[id$="autoPhaseInfo"]')).toContainText('nie zurückgesetzt');
  await shot(page, 'web-statuswechsel-einstellungen');
  const site = rules.getByRole('listitem').filter({ hasText: 'In Ausführung bei Fotos und Erstbegehung' }).getByRole('switch');
  await expect(site).toHaveAttribute('aria-checked', 'false');
  await site.click();
  await page.locator('[id$="settingsSaveFooter"]').click();
  await expect(toast(page)).toContainText('Einstellungen gespeichert');
  const saved = (await apiCall<{ settings: { bauakte: { autoPhase: Record<string, boolean> } } }>(page, 'GET', '/api/v1/settings')).json;
  expect(saved.settings.bauakte.autoPhase['siteActivity']).toBe(true);
  // Zurück auf die Vorgabe.
  await page.reload();
  await rules.getByRole('listitem').filter({ hasText: 'In Ausführung bei Fotos und Erstbegehung' }).getByRole('switch').click();
  await page.locator('[id$="settingsSaveFooter"]').click();
  await expect(toast(page)).toContainText('Einstellungen gespeichert');
});

test('Materialstamm ausgeblendet mit Lexware Office und Verkauf, Einstellung blendet ihn wieder ein', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  try {
    expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { lexware: true, sales: true } })).status).toBe(200);
    await page.goto('/start');
    await expect(nav(page, 'Bestellungen')).toHaveCount(1);
    await expect(nav(page, 'Materialstamm')).toHaveCount(0);
    // Die Seite bleibt erreichbar, die Daten bleiben.
    await page.goto('/material');
    await expect(page.locator('.sapFDynamicPageTitle .sapMTitle').first()).toContainText('Material');

    const settings = (await apiCall<{ settings: Record<string, unknown>; version: number }>(page, 'GET', '/api/v1/settings')).json;
    expect((await apiCall(page, 'PUT', '/api/v1/settings', {
      settings: { ...settings.settings, materials: { showMaterialMasterWithLexware: true } }, version: settings.version,
    })).status).toBe(200);
    await page.goto('/start');
    await expect(nav(page, 'Materialstamm')).toHaveCount(1);
    const back = (await apiCall<{ settings: Record<string, unknown>; version: number }>(page, 'GET', '/api/v1/settings')).json;
    expect((await apiCall(page, 'PUT', '/api/v1/settings', {
      settings: { ...back.settings, materials: { showMaterialMasterWithLexware: false } }, version: back.version,
    })).status).toBe(200);
  } finally {
    await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { lexware: false, sales: false, quotations: false } });
  }
});
