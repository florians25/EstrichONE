import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, openSection, signIn, toast } from './helpers';

// Rolle „Baustelle“ (Bauarbeiter, strenge Vorgabe): nur eingeplante Bauakten lesen, keine Stammdaten ändern, keine Kunden, Planung,
// Dokumente oder Verwaltung. Schreiben nur Tagesbericht (Bautagebuch) und Materialanforderung. Der Server lehnt alles andere mit 403 ab.
test.describe.configure({ mode: 'serial' });

const day = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date());
const worker = { login: 'k.bauarbeiter', name: 'Karl Bauarbeiter', password: 'Bauarbeiter-2026!' };
const ids = { planned: crypto.randomUUID(), other: crypto.randomUUID(), user: '' };
const plannedTitle = 'Reihenhaus Bauarbeiter E2E';
const otherTitle = 'Bürogebäude ohne Einsatz E2E';

async function shot(page: Page, name: string) {
  const dir = process.env['RECHTE_SHOTS'];
  if (!dir) return;
  await page.waitForTimeout(800);
  await page.screenshot({ path: `${dir}/${name}.png` });
}

test('Einrichten: Bauarbeiter mit Rolle „Baustelle“, eingeplant auf eine von zwei Bauakten', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string; permissions: string[] }[]>(page, 'GET', '/api/v1/access/roles');
  const site = roles.json.find((r) => r.name === 'Baustelle')!;
  expect(site.permissions.sort()).toEqual(['bauakten.read', 'chat.use', 'devices.self_enroll', 'diary.write', 'files.upload', 'materials.request', 'planning.own']);
  const created = await apiCall<{ oneTimePassword: string; user: { id: string } }>(page, 'POST', '/api/v1/users',
    { displayName: worker.name, userName: worker.login, roleIds: [site.id] });
  expect(created.status).toBe(201);
  ids.user = created.json.user.id;
  for (const [id, title] of [[ids.planned, plannedTitle], [ids.other, otherTitle]]) {
    expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, title, street: 'Gartenstraße 4', postalCode: '84028', city: 'Landshut',
      siteNotes: 'Zufahrt über den Hof, Schlüssel beim Hausmeister.' })).status).toBe(201);
  }
  expect((await apiCall(page, 'PUT', `/api/v1/planning/assignments/${crypto.randomUUID()}`, {
    bauakteId: ids.planned, day, startTime: '06:30:00', endTime: '15:00:00', activity: 'Zementestrich EG', kind: 'screed', userIds: [], resourceIds: [],
    staffUserIds: [ids.user],
  })).status).toBe(200);

  // Rechte in der Verwaltung: Rolle „Baustelle“ mit der strengen Vorgabe, neue Rechte sichtbar.
  await page.goto('/verwaltung/rollen');
  await page.getByText('Baustelle', { exact: true }).first().click();
  await expect(page.getByText('Alle Bauakten sehen').first()).toBeVisible();
  await expect(page.getByText('Dokumente sehen').first()).toBeVisible();
  await expect(page.getByText('Eigene Einsätze sehen').first()).toBeVisible();
  await shot(page, 'web-rechte-verwaltung');

  // Erste Anmeldung des Bauarbeiters mit Einmalpasswort.
  await page.context().clearCookies();
  await signIn(page, worker.login, created.json.oneTimePassword);
  await page.getByLabel('Bisheriges Passwort').fill(created.json.oneTimePassword);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(worker.password);
  await page.getByLabel('Neues Passwort wiederholen').fill(worker.password);
  await page.getByRole('button', { name: 'Passwort ändern' }).click();
  await expect(page).not.toHaveURL(/passwort/);
});

test('Bauarbeiter: nur die eingeplante Bauakte, ohne Bearbeiten, Kunden, Planung, Dokumente und Verwaltung', async ({ page }) => {
  await signIn(page, worker.login, worker.password);
  // Navigation nur Übersicht, Tagesübersicht und Bauakten.
  const navigation = page.locator('.sapTntSideNavigation');
  await expect(navigation.getByText('Bauakten', { exact: true })).toBeVisible({ timeout: 30_000 });
  for (const hidden of ['Kunden', 'Dokumente', 'Baustellenkarte', 'Kolonnenplanung', 'Cockpit', 'Materialanforderungen', 'Verwaltung', 'Kalender']) {
    await expect(navigation.getByText(hidden, { exact: true })).toHaveCount(0);
  }
  await expect(page.getByText('Meine Einsätze heute')).toBeVisible();
  await shot(page, 'web-start-bauarbeiter');

  await page.goto('/bauakten');
  await expect(page.getByRole('link', { name: plannedTitle })).toBeVisible({ timeout: 30_000 });
  await expect(page.getByText(otherTitle)).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Neue Bauakte' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Karte' })).toHaveCount(0);

  await page.goto(`/bauakten/${ids.planned}`);
  await expect(page.getByRole('heading', { name: plannedTitle })).toBeVisible({ timeout: 30_000 });
  await expect(page.getByText('Zufahrt über den Hof, Schlüssel beim Hausmeister.').first()).toBeVisible();
  // Keine Stammdaten ändern: kein Bearbeiten, Status gesperrt, kein Kunde, keine Dokumente.
  await expect(page.getByRole('button', { name: 'Bearbeiten', exact: true })).toHaveCount(0);
  await expect(page.locator('[id$=statusButton]')).toBeDisabled();
  await expect(page.getByRole('tab', { name: 'Dokumente' })).toHaveCount(0);
  await page.locator('[id$=actionsButton]').click();
  for (const hidden of ['Stornieren', 'Löschen', 'Abnahmeprotokoll erstellen …', 'Archivnachweis …']) {
    await expect(page.getByRole('menuitem', { name: hidden })).toHaveCount(0);
  }
  await page.keyboard.press('Escape');
  await shot(page, 'web-bauakte-bauarbeiter');

  // Nicht eingeplante Bauakte: nicht sichtbar (404), auch nicht über die Adresse.
  expect((await apiCall(page, 'GET', `/api/v1/bauakten/${ids.other}`)).status).toBe(404);
  // Der Server lehnt Änderungen an Stammdaten, Anlegen, Kunden und Planung mit 403 ab.
  const detail = await apiCall<{ version: number; title: string }>(page, 'GET', `/api/v1/bauakten/${ids.planned}`);
  expect(detail.status).toBe(200);
  expect((await apiCall(page, 'PUT', `/api/v1/bauakten/${ids.planned}`, { title: 'Geändert', status: 'planned' })).status).toBe(403);
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: crypto.randomUUID(), title: 'Neu vom Bauarbeiter' })).status).toBe(403);
  expect((await apiCall(page, 'GET', '/api/v1/contacts')).status).toBe(403);
  expect((await apiCall(page, 'GET', `/api/v1/planning/range?from=${day}&to=${day}`)).status).toBe(403);
  expect((await apiCall(page, 'GET', '/api/v1/documents')).status).toBe(403);
  expect((await apiCall(page, 'GET', '/api/v1/access/roles')).status).toBe(403);
  const mine = await apiCall<{ assignments: { bauakteId: string }[] }>(page, 'GET', `/api/v1/planning/mine?from=${day}&to=${day}`);
  expect(mine.status).toBe(200);
  expect(mine.json.assignments.map((a) => a.bauakteId)).toEqual([ids.planned]);
});

test('Bauarbeiter: Tagesbericht und Materialanforderung funktionieren', async ({ page }) => {
  await signIn(page, worker.login, worker.password);
  await page.goto(`/bauakten/${ids.planned}`);
  await expect(page.getByRole('heading', { name: plannedTitle })).toBeVisible({ timeout: 30_000 });

  await openSection(page, 'Bautagebuch');
  await page.getByRole('button', { name: 'Tagesbericht erfassen' }).click();
  const diary = page.getByRole('dialog', { name: 'Tagesbericht erfassen' });
  await diary.locator('#diaryDlgText textarea').fill('Randdämmstreifen gesetzt und Folie verlegt.');
  await diary.locator('#diaryDlgSave').click();
  await expect(toast(page)).toContainText('Tagesbericht erfasst');
  await expect(page.locator('[id$=diaryTable]')).toContainText('Randdämmstreifen gesetzt');

  await openSection(page, 'Material');
  await page.locator('[id$="materialRequestButton"]').click();
  const request = page.getByRole('dialog', { name: /^Material anfordern/ });
  await request.locator('tbody tr.sapMLIB input').first().fill('Randdämmstreifen 8 mm');
  await request.getByRole('button', { name: 'Anfordern', exact: true }).click();
  await expect(toast(page)).toContainText('1 Position angefordert');
  const shop = page.locator('[data-sap-ui$="--shoppingList"]');
  await expect(shop.getByRole('row').filter({ has: page.locator('input[value="Randdämmstreifen 8 mm"]') })).toHaveCount(1);
  await shot(page, 'web-materialanforderung-bauarbeiter');
});
