import { expect, test } from '@playwright/test';
import { adminNav, adminPassword, apiCall, signIn, toast } from './helpers';

test.describe.configure({ mode: 'serial' });

// Automatische Sperre nach Fehlversuchen: in der Benutzerverwaltung erkennbar, filterbar und sofort aufhebbar.
test('Gesperrten Benutzer erkennen und sofort entsperren', async ({ page, request }) => {
  await signIn(page, 'admin', adminPassword);
  const created = await apiCall<{ user: { id: string }; oneTimePassword: string }>(page, 'POST', '/api/v1/users',
    { displayName: 'Erika Sperrprobe', userName: 'e.sperrprobe', email: null, phone: null, roleIds: [] });
  expect(created.status).toBe(201);
  const userId = created.json.user.id;

  for (let i = 0; i < 5; i++) {
    const failed = await request.post('/api/v1/auth/login', { data: { login: 'e.sperrprobe', password: 'Falsches-Passwort-1', client: 'web', clientName: 'E2E' } });
    expect(failed.status()).toBe(401);
  }
  const blocked = await request.post('/api/v1/auth/login', { data: { login: 'e.sperrprobe', password: created.json.oneTimePassword, client: 'web', clientName: 'E2E' } });
  expect(blocked.status()).toBe(429);

  // Startseite der Verwaltung: Hinweis in der Statuszeile, keine Zählerkachel.
  await page.goto('/verwaltung');
  await expect(page.locator('.eoAdminStatus')).toContainText('1 Benutzer nach zu vielen Fehlversuchen gesperrt');

  await adminNav(page, 'Benutzer');
  const row = page.getByRole('row', { name: /Erika Sperrprobe/ });
  await expect(row.getByTestId('user-locked')).toContainText(/Gesperrt bis \d{2}:\d{2} Uhr/);
  await expect(row).toContainText('Zu viele Fehlversuche');
  await expect(page.locator('.eoAdminStatus')).toContainText('nach zu vielen Fehlversuchen gesperrt');

  // Filter: nur gesperrte bzw. nur aktive Benutzer.
  await page.getByRole('option', { name: 'Gesperrt', exact: true }).click();
  await expect(page.getByRole('row', { name: /Erika Sperrprobe/ })).toBeVisible();
  await expect(page.getByRole('row', { name: /Anna Admin/ })).toHaveCount(0);
  await page.getByRole('option', { name: 'Aktiv', exact: true }).click();
  await expect(page.getByRole('row', { name: /Erika Sperrprobe/ })).toHaveCount(0);
  await page.getByRole('option', { name: 'Alle', exact: true }).click();

  // Detail (Bearbeiten): Hinweis mit Grund und „Entsperren“; Abbrechen der Bestätigung ändert nichts.
  await row.getByRole('button', { name: 'Bearbeiten' }).click();
  const edit = page.getByRole('dialog', { name: 'Benutzer bearbeiten' });
  await expect(edit).toContainText('Grund: Zu viele Fehlversuche');
  await edit.getByRole('button', { name: 'Entsperren' }).click();
  const confirmFromDetail = page.getByRole('alertdialog', { name: /^Erika Sperrprobe entsperren\?/ });
  await confirmFromDetail.getByRole('button', { name: 'Abbrechen' }).click();
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
  await expect(row.getByTestId('user-locked')).toBeVisible();

  // Liste: Entsperren mit Bestätigung.
  await row.getByTestId('user-unlock').click();
  const confirm = page.getByRole('alertdialog', { name: /^Erika Sperrprobe entsperren\?/ });
  await expect(confirm).toContainText('Zähler der Fehlversuche');
  await confirm.getByRole('button', { name: 'Entsperren' }).click();
  await expect(toast(page)).toHaveText('Erika Sperrprobe entsperrt');
  await expect(row.getByTestId('user-locked')).toBeHidden();
  await expect(row).toContainText('Aktiv');

  const login = await request.post('/api/v1/auth/login', { data: { login: 'e.sperrprobe', password: created.json.oneTimePassword, client: 'web', clientName: 'E2E' } });
  expect(login.status()).toBe(200);

  const audit = await apiCall<{ items: { entityId: string; details: Record<string, string | null> }[] }>(page, 'GET', '/api/v1/audit?action=users.unlocked');
  expect(audit.json.items.map((i) => i.entityId)).toContain(userId);
  expect(audit.json.items.find((i) => i.entityId === userId)?.details['failedAttempts']).toBe('5');
});
