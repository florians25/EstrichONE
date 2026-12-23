import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, choose, fieldLeadRole, openSection, pageTitle, signIn, toast } from './helpers';

test.describe.configure({ mode: 'serial' });

const worker = { login: 'b.kaiser', name: 'Bernd Kaiser', password: 'Estrich-Bernd-2026!' };
const title = 'Wohnhaus Lindenweg, Zementestrich';
let bauakteId = '';

test('Nicht zugeteilte Bauakte: alle sehen sie, nur ansehen; eintragen schaltet Bearbeiten frei, austragen sperrt wieder', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = await fieldLeadRole(page);
  const created = await apiCall<{ oneTimePassword: string }>(page, 'POST', '/api/v1/users', { displayName: worker.name, userName: worker.login, roleIds: [site.id] });
  expect(created.status).toBe(201);
  bauakteId = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: bauakteId, title })).status).toBe(201);
  await page.context().clearCookies();

  await signIn(page, worker.login, created.json.oneTimePassword);
  await page.getByLabel('Bisheriges Passwort').fill(created.json.oneTimePassword);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(worker.password);
  await page.getByLabel('Neues Passwort wiederholen').fill(worker.password);
  await page.getByRole('button', { name: 'Passwort ändern' }).click();
  await expect(pageTitle(page)).toContainText(worker.name);

  // Liste: auch nicht zugeteilte Bauakten; „Meine Baustellen“ blendet sie aus.
  await page.goto('/bauakten');
  await expect(page.getByRole('link', { name: title })).toBeVisible();
  await page.getByRole('option', { name: 'Meine Baustellen' }).click();
  await expect(page).toHaveURL(/meine=1/);
  await expect(page.getByRole('link', { name: title })).toHaveCount(0);
  await page.getByRole('option', { name: 'Alle Baustellen' }).click();
  await page.getByRole('link', { name: title }).click();
  await expect(page.getByRole('heading', { name: title })).toBeVisible();

  // Nur ansehen: Hinweis-Streifen, keine Bearbeiten-Knöpfe; der Server lehnt Änderungen ab.
  const strip = page.locator('[id$="readOnlyStrip"]');
  await expect(strip).toContainText('Nur ansehen: Tragen Sie sich als Beteiligter ein, um zu bearbeiten.');
  await expect(page.getByRole('button', { name: 'Bearbeiten', exact: true })).toHaveCount(0);
  const denied = await apiCall<{ code: string }>(page, 'POST', `/api/v1/bauakten/${bauakteId}/notes`, { id: crypto.randomUUID(), text: 'Darf ich?' });
  expect(denied.status).toBe(403);
  expect(denied.json.code).toBe('BAUAKTE_NOT_ASSIGNED');

  // Eintragen: Bearbeiten frei, Streifen weg.
  await page.locator('[id$="assignMeButton"]').click();
  await expect(toast(page)).toContainText('Als Beteiligter eingetragen');
  await expect(strip).toBeHidden();
  await expect(page.getByRole('button', { name: 'Bearbeiten', exact: true })).toBeVisible();
  const note = await apiCall(page, 'POST', `/api/v1/bauakten/${bauakteId}/notes`, { id: crypto.randomUUID(), text: 'Bin eingetragen' });
  expect(note.status).toBe(201);

  // Austragen: wieder nur ansehen.
  await page.getByRole('button', { name: 'Aktionen' }).click();
  await page.getByRole('menuitem', { name: 'Als Beteiligter austragen' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Als Beteiligter austragen' }).click();
  await expect(toast(page)).toContainText('Als Beteiligter ausgetragen');
  await expect(strip).toBeVisible();
});

test('Verlauf und Benachrichtigung: die Leitung sieht, wer sich eingetragen hat', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const history = await apiCall<{ action: string; text: string }[]>(page, 'GET', `/api/v1/bauakten/${bauakteId}/history`);
  expect(history.json.some((h) => h.action === 'bauakte.member_joined' && h.text.includes(worker.name))).toBe(true);
  expect(history.json.some((h) => h.action === 'bauakte.member_left')).toBe(true);
  const inbox = await apiCall<{ items: { title: string; objectId: string }[] }>(page, 'GET', '/api/v1/notifications');
  expect(inbox.json.items.some((n) => n.objectId === bauakteId && n.title.includes('eingetragen'))).toBe(true);
});

test('Kontakte: „Mitarbeiter zuweisen“ und „Bearbeiten“ auf den Karten öffnen die Dialoge der Bauakte und speichern', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/bauakten/${bauakteId}`);
  await openSection(page, 'Kontakte');
  const team = page.locator('[id$="teamGrid"]');
  await expect(team.getByText(worker.name, { exact: true })).toHaveCount(0);

  // Mitarbeiter zuweisen: Dialog „Bauakte zuweisen“, Auswahl speichern, Karte erscheint im Team.
  await page.locator('[id$="assignTeam"]').click();
  const dialog = page.getByRole('dialog', { name: 'Bauakte zuweisen' });
  await expect(dialog).toBeVisible();
  await choose(page, dialog.getByRole('combobox', { name: 'Zugewiesene Mitarbeiter' }), worker.name);
  await dialog.getByRole('button', { name: 'Zuweisen', exact: true }).click();
  await expect(toast(page)).toContainText('Zuweisung gespeichert');
  await expect(dialog).toBeHidden();
  await expect(team.getByText(worker.name, { exact: true })).toBeVisible();
  const members = await apiCall<{ displayName: string; role: string }[]>(page, 'GET', `/api/v1/bauakten/${bauakteId}/members`);
  expect(members.json.some((m) => m.displayName === worker.name && m.role === 'member')).toBe(true);

  // „Zuweisung ändern“ auf der Teamkarte zeigt die gespeicherte Auswahl.
  await team.locator('.sapFCard').filter({ hasText: worker.name }).getByRole('button', { name: 'Zuweisung ändern' }).click();
  await expect(dialog).toBeVisible();
  await expect(dialog.locator('.sapMMultiComboBox .sapMToken')).toContainText(worker.name);
  await dialog.getByRole('button', { name: 'Abbrechen' }).click();
  await expect(dialog).toBeHidden();

  // „Bearbeiten“ auf der Kundenkarte öffnet die Bearbeitung der Bauakte.
  await page.locator('[id$="contactGrid"] .sapFCard').first().getByRole('button', { name: 'Bearbeiten' }).click();
  const edit = page.getByRole('dialog', { name: 'Bauakte bearbeiten' });
  await expect(edit).toBeVisible();
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
  expect(errors).toEqual([]);
});

test('Kontakte: Hinweise und Zugang beim Ansprechpartner vor Ort als Fließtext mit Überschrift, Aktionen beider Karten auf einer Höhe', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const customer = await apiCall<{ id: string }>(page, 'POST', '/api/v1/contacts', { id: crypto.randomUUID(), kind: 'company', name: 'Muster Bau GmbH',
    street: 'Musterstraße 1', postalCode: '84028', city: 'Landshut', phone: '0871 123456', notes: 'Rechnungen bitte per E-Mail' });
  expect(customer.status).toBe(201);
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, title: 'Kontakte mit Hinweisen', customerId: customer.json.id,
    street: 'Musterstraße 1', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  // Ansprechpartner vor Ort und Hinweise wie aus „Bauakte bearbeiten“ (vollständiger Stand mit If-Match).
  const saved = await page.evaluate(async (bauakteId) => {
    const xsrf = decodeURIComponent(document.cookie.split('; ').find((c) => c.startsWith('XSRF-TOKEN='))?.split('=')[1] ?? '');
    const b = await (await fetch(`/api/v1/bauakten/${bauakteId}`)).json();
    const response = await fetch(`/api/v1/bauakten/${bauakteId}`, {
      method: 'PUT', headers: { 'Content-Type': 'application/json', 'X-XSRF-TOKEN': xsrf, 'If-Match': `"${b.version}"` },
      body: JSON.stringify({ ...b, siteContactName: 'Max Mustermann', siteContactPhone: '0171 2233445',
        siteNotes: 'Wasser im Keller\n- Strom vor Haus\n\nMischplatz vor Garage' }),
    });
    return response.status;
  }, id);
  expect(saved).toBe(200);
  await page.goto(`/bauakten/${id}`);
  await openSection(page, 'Kontakte');
  const grid = page.locator('[id$="contactGrid"]');
  const site = grid.locator('.sapFCard').filter({ hasText: 'Max Mustermann' });
  const hint = site.locator('.eoContactHint');
  await expect(hint.getByRole('heading', { name: 'Hinweise und Zugang' })).toBeVisible();
  // Fließtext ohne Aufzählungspunkte, jede Zeile für sich.
  await expect(hint.locator('li')).toHaveCount(0);
  expect(await hint.locator('.eoHintList').innerText()).toBe('Wasser im Keller\nStrom vor Haus\nMischplatz vor Garage');
  // Notiz zum Kunden: eine Zeile als Absatz im eigenen Block.
  const client = grid.locator('.sapFCard').filter({ hasText: 'Muster Bau GmbH' });
  await expect(client.locator('.eoContactHint').getByRole('heading', { name: 'Notiz zum Kunden' })).toBeVisible();
  await expect(client.locator('.eoContactHint .eoHintList')).toHaveText('Rechnungen bitte per E-Mail');
  // Beide Karten in einer Reihe gleich hoch, die Aktionen unten bündig.
  const a = (await client.boundingBox())!, b = (await site.boundingBox())!;
  expect(Math.abs(a.height - b.height)).toBeLessThan(2);
  const ya = (await client.locator('.eoContactActions').boundingBox())!.y, yb = (await site.locator('.eoContactActions').boundingBox())!.y;
  expect(Math.abs(ya - yb)).toBeLessThan(2);
  expect((await apiCall(page, 'DELETE', `/api/v1/bauakten/${id}`)).status).toBeLessThan(500);
});
