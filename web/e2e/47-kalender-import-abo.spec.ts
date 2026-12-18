import { createServer, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { expect, test, type Page } from '@playwright/test';
import { adminPassword, signIn } from './helpers';

// Externe Kalender: nur noch einmaliger Import (.ics-Datei oder einmal abgerufene Adresse) und die eigene Abo-Adresse (iCal)
// für andere Kalender-Apps. Eine laufende Verbindung zu einem externen Kalender gibt es nicht mehr.
test.describe.configure({ mode: 'serial' });

const pad = (n: number) => String(n).padStart(2, '0');
const stamp = (d: Date) => `${d.getFullYear()}${pad(d.getMonth() + 1)}${pad(d.getDate())}`;
const run = Date.now().toString(36).slice(-4);
/** Termine in drei Wochen (im Zeitraum des Abonnements). */
const day = (() => {
  const d = new Date();
  d.setDate(d.getDate() + 21);
  return d;
})();
const next = new Date(day);
next.setDate(day.getDate() + 1);

const ics = (uid: string, title: string) => [
  'BEGIN:VCALENDAR', 'VERSION:2.0', 'PRODID:-//Beispiel//Kalender//DE', 'X-WR-CALNAME:Kalender Beispiel',
  'BEGIN:VEVENT', `UID:${uid}-1@example.org`, `DTSTART;TZID=Europe/Berlin:${stamp(day)}T080000`, `DTEND;TZID=Europe/Berlin:${stamp(day)}T093000`,
  `SUMMARY:${title}`, 'LOCATION:Musterstraße 1\\, 84028 Landshut', 'END:VEVENT',
  'BEGIN:VEVENT', `UID:${uid}-2@example.org`, `DTSTART;VALUE=DATE:${stamp(day)}`, `DTEND;VALUE=DATE:${stamp(next)}`,
  `SUMMARY:Lieferung Zement ${run}`, 'END:VEVENT', 'END:VCALENDAR', '',
].join('\r\n');

const shots = process.env['E2E_SHOT_DIR'];
async function shot(page: Page, name: string) {
  if (!shots) return;
  await page.locator('.sapMMsgStrip', { hasText: 'Update verfügbar' })
    .evaluateAll((strips) => strips.forEach((s) => ((s as HTMLElement).style.display = 'none')));
  await page.locator('.eoToast').evaluateAll((toasts) => toasts.forEach((t) => ((t as HTMLElement).style.display = 'none')));
  await page.waitForTimeout(700);
  await page.screenshot({ path: `${shots}/${name}.png` });
}

let source: Server;
let sourceUrl = '';
let sourceCalls = 0;

test.beforeAll(async () => {
  source = createServer((request, response) => {
    if (request.url !== '/abo.ics') {
      response.writeHead(404).end();
      return;
    }
    sourceCalls++;
    response.writeHead(200, { 'Content-Type': 'text/calendar; charset=utf-8' }).end(ics(`url-${run}`, `Abnahme Rohbau ${run}`));
  });
  await new Promise<void>((resolve) => source.listen(0, '127.0.0.1', resolve));
  sourceUrl = `http://127.0.0.1:${(source.address() as AddressInfo).port}/abo.ics`;
});

test.afterAll(async () => {
  await new Promise<void>((resolve) => source.close(() => resolve()));
});

async function openCalendar(page: Page) {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/kalender?ansicht=woche');
  await expect(page.getByRole('button', { name: 'Kalender hinzufügen' }).first()).toBeVisible({ timeout: 30_000 });
}

/** „+“ bei den Kalendern: Neuer Kalender, Termine importieren, Kalender abonnieren. */
async function addMenu(page: Page, item: string) {
  await page.getByRole('button', { name: 'Kalender hinzufügen' }).first().click();
  await page.getByRole('menuitem', { name: item }).click();
}

test('Kalender: .ics-Datei einmalig importieren, Dubletten erkennen, Adresse einmalig abrufen', async ({ page }) => {
  await openCalendar(page);
  // Keine Verbindung zu externen Kalendern mehr in der Oberfläche.
  await expect(page.getByRole('button', { name: /Google/ })).toHaveCount(0);

  const file = { name: 'export.ics', mimeType: 'text/calendar', buffer: Buffer.from(ics(`datei-${run}`, `Aufmaß Musterhaus ${run}`)) };
  const importOnce = async () => {
    await addMenu(page, 'Termine importieren');
    const dialog = page.getByRole('dialog', { name: 'Termine importieren' });
    await expect(dialog).toBeVisible();
    const chooser = page.waitForEvent('filechooser');
    await dialog.getByRole('button', { name: 'Datei wählen' }).click();
    await (await chooser).setFiles(file);
    return dialog;
  };

  let dialog = await importOnce();
  await expect(dialog.getByText(/Kalender „Kalender Beispiel“: 2 Termine, davon 2 neu/)).toBeVisible();
  await expect(dialog.getByText(`Aufmaß Musterhaus ${run}`)).toBeVisible();
  await expect(dialog.getByText(/ganztägig/)).toBeVisible();
  await shot(page, 'web-kalender-import');
  await dialog.getByRole('button', { name: '2 Termine importieren' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.locator('.eoToast', { hasText: '2 Termine importiert' })).toBeVisible();

  // Dieselbe Datei noch einmal: nichts doppelt.
  dialog = await importOnce();
  await expect(dialog.getByText(/davon 0 neu, 0 zu aktualisieren, 2 schon vorhanden/)).toBeVisible();
  await expect(dialog.getByRole('button', { name: 'Importieren' })).toBeDisabled();

  // Adresse einmalig abrufen (kein Abonnement): Inhalt wie eine Datei.
  await dialog.getByPlaceholder(/webcal/).fill(sourceUrl);
  await dialog.getByRole('button', { name: 'Einmal abrufen' }).click();
  await expect(dialog.getByText(/Abgerufen: 2 Termine aus „Kalender Beispiel“/)).toBeVisible();
  await expect(dialog.getByText(/davon 2 neu/)).toBeVisible();
  await dialog.getByRole('button', { name: '2 Termine importieren' }).click();
  await expect(dialog).toBeHidden();
  expect(sourceCalls).toBe(1);
});

test('Kalender: Abo-Adresse erzeugen, abrufen, neu erzeugen und widerrufen', async ({ page }) => {
  await openCalendar(page);
  await addMenu(page, 'Kalender abonnieren');
  const dialog = page.getByRole('dialog', { name: 'Kalender abonnieren' });
  await expect(dialog).toBeVisible();
  // Vorauswahl: der eigene Kalender (als Token in der Auswahl).
  await expect(dialog.locator('.sapMMultiComboBox .sapMToken').first()).toBeVisible();
  await dialog.getByPlaceholder(/Handy/).fill(`Handy ${run}`);
  await dialog.getByRole('button', { name: 'Adresse erzeugen' }).click();
  await expect(dialog.locator('.sapMMsgStripError')).toBeHidden();
  const address = dialog.locator('.eoFeedUrl input');
  await expect(address).toHaveValue(/\/api\/v1\/public\/calendar-feeds\/[A-Za-z0-9_-]{43}\.ics$/);
  await expect(dialog.getByText(`Handy ${run}`, { exact: true })).toBeVisible();
  await shot(page, 'web-kalender-abo');
  const url = new URL(await address.inputValue());

  const feed = await page.request.get(url.pathname);
  expect(feed.status()).toBe(200);
  expect(feed.headers()['content-type']).toContain('text/calendar');
  const text = await feed.text();
  expect(text.startsWith('BEGIN:VCALENDAR\r\n')).toBe(true);
  expect(text).toContain('BEGIN:VTIMEZONE\r\nTZID:Europe/Berlin');
  expect(text).toContain(`SUMMARY:Aufmaß Musterhaus ${run}`);

  // Neue Adresse: die alte gilt nicht mehr.
  const row = dialog.locator('.sapMLIB', { hasText: `Handy ${run}` });
  await row.getByRole('button', { name: 'Neue Adresse' }).click();
  await page.locator('.sapMDialog').filter({ hasText: 'Neue Adresse für' }).getByRole('button', { name: 'Neu erzeugen' }).click();
  await expect(address).not.toHaveValue(url.href);
  const rotated = new URL(await address.inputValue());
  expect((await page.request.get(url.pathname)).status()).toBe(404);
  expect((await page.request.get(rotated.pathname)).status()).toBe(200);

  // Widerrufen: auch die neue Adresse liefert nichts mehr.
  await row.getByRole('button', { name: 'Widerrufen' }).click();
  await page.locator('.sapMDialog').filter({ hasText: 'widerrufen?' }).getByRole('button', { name: 'Widerrufen' }).click();
  await expect(dialog.getByText(`Handy ${run}`, { exact: true })).toHaveCount(0);
  expect((await page.request.get(rotated.pathname)).status()).toBe(404);
});
