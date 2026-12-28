import { expect, test, type Page } from '@playwright/test';
import { adminPassword, signIn } from './helpers';

/**
 * Fehlerseiten und Störungszustände: Seite nicht gefunden, Serverfehler mit Fehlernummer und „Details kopieren“, Verbindung weg
 * und zurück, API beim Start nicht erreichbar (eigenständige Störungsseite), geplante Wartung und Schema-Update.
 * Die Bildschirmfotos landen in test-results/screenshots (Artefakt „web-bildschirmfotos“).
 */
test.describe.configure({ mode: 'serial' });

const shots = 'test-results/screenshots';
const trace = '00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01';
const unavailable = { status: 502, contentType: 'application/problem+json', body: '{"title":"Server nicht erreichbar","status":502,"code":"SERVER_UNAVAILABLE"}' };

async function shot(page: Page, name: string) {
  await page.waitForTimeout(300);
  await page.screenshot({ path: `${shots}/fehlerseiten-${name}.png` });
}

test('Unbekannte Adresse: „Seite nicht gefunden“ mit Weg zur Startseite', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/gibt-es-nicht/mehr');
  const message = page.locator('[id$="--statusMessage"]');
  await expect(message).toContainText('Seite nicht gefunden');
  await expect(page).toHaveURL(/\/gibt-es-nicht\/mehr$/);
  await expect(page).toHaveTitle(/Seite nicht gefunden/);
  await shot(page, '404');
  await page.locator('[id$="--statusHome"]').click();
  await expect(page).toHaveURL(/\/start$/);
});

test('Serverfehler: ruhige Meldung mit Fehlernummer und „Details kopieren“', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  await signIn(page, 'admin', adminPassword);
  await page.route((url) => url.pathname === '/api/v1/notifications', (route) => route.fulfill({
    status: 500, contentType: 'application/problem+json', headers: { 'X-Request-Id': trace },
    body: JSON.stringify({ title: 'Interner Fehler', status: 500, detail: 'Die Anfrage konnte nicht verarbeitet werden. Bitte später erneut versuchen.', code: 'INTERNAL_ERROR', traceId: trace }),
  }));
  await page.goto('/benachrichtigungen');
  const dialog = page.locator('.sapMMessageBox').filter({ hasText: 'Fehlernummer' });
  await expect(dialog).toBeVisible();
  await expect(dialog).toContainText('Fehlernummer: 4bf92f3577b34da6a3ce929d0e0e4736');
  await expect(dialog).not.toContainText(/Exception|stack/i);
  await shot(page, '5xx');
  await dialog.getByRole('button', { name: 'Details kopieren' }).click();
  // Zwischenablage verfügbar: Kurzmeldung; sonst erscheinen die Details zum Abschreiben.
  const copied = page.locator('.eoToast').filter({ hasText: 'Details kopiert' });
  const shown = page.locator('.sapMMessageBox').filter({ hasText: 'EstrichONE Fehlerbericht' });
  await expect(copied.or(shown)).toBeVisible();
  if (await copied.isVisible()) {
    const text = await page.evaluate(() => navigator.clipboard.readText());
    expect(text).toContain('Fehlernummer: 4bf92f3577b34da6a3ce929d0e0e4736');
    expect(text).toContain('Seite: /benachrichtigungen');
  }
  await page.unroute((url) => url.pathname === '/api/v1/notifications');
});

test('Verbindung weg: Hinweis „Keine Internetverbindung“, danach geht es von selbst weiter', async ({ page, context }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/start');
  await expect(page.getByText('Guten Tag', { exact: false }).first()).toBeVisible();
  await context.setOffline(true);
  const overlay = page.locator('[id$="--outageOverlay"]');
  await expect(overlay).toBeVisible({ timeout: 20_000 });
  await expect(overlay).toContainText('Keine Internetverbindung');
  await expect(overlay).toContainText(/Automatischer Neuversuch in \d+ s/);
  await shot(page, 'offline');
  await context.setOffline(false);
  await expect(overlay).toBeHidden({ timeout: 20_000 });
});

test('Systemfehler: Server antwortet, Datenbank gestört: Störungsseite über der App, danach geht es von selbst weiter', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  let healthy = false;
  await page.route('**/health/ready', (route) => route.fulfill(healthy ? { status: 200, contentType: 'text/plain', body: 'Healthy' }
    : { status: 503, contentType: 'text/plain', body: 'Unhealthy' }));
  await page.route((url) => url.pathname === '/api/v1/notifications', (route) => healthy ? route.continue() : route.fulfill({
    status: 500, contentType: 'application/problem+json', body: '{"title":"Interner Fehler","status":500,"code":"INTERNAL_ERROR"}',
  }));
  await page.goto('/benachrichtigungen');
  const overlay = page.locator('[id$="--outageOverlay"]');
  await expect(overlay).toBeVisible({ timeout: 20_000 });
  await expect(overlay).toContainText('Technische Störung');
  await expect(overlay).toContainText(/Automatischer Neuversuch in \d+ s/);
  await shot(page, 'systemfehler');
  healthy = true;
  await expect(overlay).toBeHidden({ timeout: 30_000 });
});

test('API beim Start nicht erreichbar: eigenständige Störungsseite, kehrt selbst zurück', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.route('**/api/v1/**', (route) => route.fulfill(unavailable));
  await page.route('**/health/ready', (route) => route.fulfill(unavailable));
  await page.goto('/bauakten');
  await expect(page).toHaveURL(/\/stoerung\.html\?zurueck=%2Fbauakten$/, { timeout: 30_000 });
  await expect(page.locator('#title')).toHaveText('EstrichONE ist gerade nicht erreichbar');
  await expect(page.locator('#next')).toContainText(/Automatischer Neuversuch in \d+ s/);
  await expect(page.locator('body')).not.toContainText(/Exception|SERVER_UNAVAILABLE|502/);
  await shot(page, 'stoerung');
  // Telefon, dunkel
  await page.setViewportSize({ width: 390, height: 844 });
  await page.emulateMedia({ colorScheme: 'dark' });
  await shot(page, 'stoerung-telefon-dunkel');
  await page.emulateMedia({ colorScheme: 'light' });
  await page.setViewportSize({ width: 1440, height: 900 });

  await page.unroute('**/api/v1/**');
  await page.unroute('**/health/ready');
  await page.getByRole('button', { name: 'Jetzt erneut versuchen' }).click();
  await expect(page).toHaveURL(/\/bauakten$/, { timeout: 30_000 });
});

test('Störungsseite: geplante Wartung, Update läuft und fehlgeschlagenes Update', async ({ page }) => {
  await page.route('**/health/ready', (route) => route.fulfill(unavailable));
  await page.route('**/api/v1/**', (route) => route.fulfill(unavailable));
  const until = new Date(Date.now() + 2 * 3600_000).toISOString();
  await page.route('**/wartung-status.json', (route) => route.fulfill({ json: { nachricht: 'Der Server wird auf neue Hardware umgezogen.', bis: until } }));
  await page.goto('/stoerung.html');
  await expect(page.locator('#title')).toHaveText('Wartungsarbeiten');
  await expect(page.locator('#text')).toHaveText('Der Server wird auf neue Hardware umgezogen.');
  await expect(page.locator('#details')).toContainText('Voraussichtlich bis');
  await shot(page, 'wartung');
  // Kunden sehen dieselbe Seite im Design des Portals, das Programm bleibt in seiner Oberfläche.
  await expect(page.locator('html')).not.toHaveAttribute('data-look', 'portal');
  await expect(page.locator('.brand')).toBeVisible();
  await page.goto('/stoerung.html?zurueck=%2Fportal%2Fanmelden');
  await expect(page.locator('html')).toHaveAttribute('data-look', 'portal');
  await expect(page.locator('.brand')).toBeHidden();
  await expect(page.locator('#title')).toHaveText('Wartungsarbeiten');
  await shot(page, 'wartung-kundenseite');
  await page.goto('/stoerung.html');
  await expect(page.locator('#title')).toHaveText('Wartungsarbeiten');
  await page.unroute('**/wartung-status.json');

  let migration = { phase: 'running', pending: 2, startedAt: new Date().toISOString() } as Record<string, unknown>;
  await page.route('**/migration-status.json', (route) => route.fulfill({ json: migration }));
  await page.getByRole('button', { name: 'Jetzt erneut versuchen' }).click();
  await expect(page.locator('#title')).toHaveText('Update wird eingespielt');
  await expect(page.locator('#text')).toContainText('Bitte einen Moment Geduld');
  await shot(page, 'update-laeuft');

  migration = { phase: 'failed', pending: 2, startedAt: new Date().toISOString(), failedAt: new Date().toISOString() };
  await page.getByRole('button', { name: 'Jetzt erneut versuchen' }).click();
  await expect(page.locator('#title')).toHaveText('Update konnte nicht abgeschlossen werden');
  await expect(page.locator('#hint')).toContainText('Administration');
  await shot(page, 'update-fehlgeschlagen');
});
