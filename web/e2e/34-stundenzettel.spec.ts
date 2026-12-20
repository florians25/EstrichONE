import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, fieldLeadRole, pageTitle, signIn, toast } from './helpers';

test.describe.configure({ mode: 'serial' });

// Mai 2027: feste Feiertage (NRW) Do 06.05., Mo 17.05., Do 27.05.
const month = '2027-05';
const worker = { login: 'p.estrich', name: 'Paul Estrich', password: 'Estrich-Paul-2027!' };
const piece = { login: 'a.akkord', name: 'Anke Akkord', password: 'Estrich-Anke-2027!' };
const office = { login: 'b.buero', name: 'Berta Büro', password: 'Estrich-Berta-2027!' };
const site = 'Halle Stundenzettel';
let timesheetId = '';
let paulUserId = '';

async function newUser(page: Page, user: { login: string; name: string }, roleName: string) {
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const role = roles.json.find((r) => r.name === roleName)!;
  const created = await apiCall<{ oneTimePassword: string; user: { id: string } }>(page, 'POST', '/api/v1/users',
    { displayName: user.name, userName: user.login, roleIds: [role.id] });
  expect(created.status).toBe(201);
  return created.json;
}

async function firstLogin(page: Page, user: { login: string; password: string }, oneTime: string) {
  await page.context().clearCookies();
  await signIn(page, user.login, oneTime);
  await page.getByLabel('Bisheriges Passwort').fill(oneTime);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(user.password);
  await page.getByLabel('Neues Passwort wiederholen').fill(user.password);
  await page.getByRole('button', { name: 'Passwort ändern' }).click();
  await expect(page).not.toHaveURL(/passwort/);
}

const dayRow = (page: Page, text: string) => page.locator('[id$="tsDays"] tr').filter({ hasText: text }).first();
const cell = (page: Page, text: string, col: string) => dayRow(page, text).locator(`[data-col="${col}"] input`).first();

let pieceOneTime = '';

test('Stundenzettel: Büro erfasst wie in Excel und übergibt an die Akkordpflege', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { timesheets: true } })).status).toBe(200);
  const paul = await newUser(page, worker, (await fieldLeadRole(page)).name);
  paulUserId = paul.user.id;
  pieceOneTime = (await newUser(page, piece, 'Akkordpflege')).oneTimePassword;
  const employee = await apiCall<{ id: string }>(page, 'PUT', `/api/v1/staff/employees/${crypto.randomUUID()}`, {
    firstName: 'Paul', lastName: 'Estrich', userId: paul.user.id, entryDate: '2027-01-01', weeklyHours: 40, vacationDaysPerYear: 30,
  });
  expect(employee.status).toBe(200);
  expect((await apiCall(page, 'PUT', `/api/v1/timesheets/rates/${crypto.randomUUID()}`,
    { employeeId: employee.json.id, validFrom: '2027-01-01', hourlyRate: 20, supplement: 0 })).status).toBe(200);
  expect((await apiCall(page, 'PUT', `/api/v1/planning/absences/${crypto.randomUUID()}`,
    { userId: paul.user.id, from: '2027-05-10', to: '2027-05-12', kind: 'vacation' })).status).toBe(200);
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: crypto.randomUUID(), title: site, city: 'Landshut' })).status).toBe(201);
  // Das Büro arbeitet mit der Standardrolle „Büro und Bauleitung“ (Erfassen und Abschließen, kein Akkord pflegen).
  await firstLogin(page, office, (await newUser(page, office, 'Büro und Bauleitung')).oneTimePassword);

  await page.goto(`/stundenzettel?monat=${month}`);
  await expect(pageTitle(page)).toContainText('Stundenzettel');
  const row = page.locator('[id$="tsTable"]').getByRole('row').filter({ hasText: 'Paul Estrich' });
  await expect(row).toContainText('Nicht angelegt');
  await row.getByText('Paul Estrich').click();
  await expect(pageTitle(page)).toContainText('Paul Estrich, Mai 2027');
  timesheetId = page.url().split('/').pop()!;

  // Vorbelegt: Feiertag und Urlaub aus den Abwesenheiten.
  await expect(dayRow(page, 'Do 06.05.')).toContainText('Christi Himmelfahrt');
  await expect(dayRow(page, 'Mo 10.05.').locator('[data-col="kind"]')).toContainText('Urlaub');

  // Tastatur wie in Excel: kurze Uhrzeiten, Tab zur nächsten Spalte, Enter zum nächsten Tag.
  await cell(page, 'Di 04.05.', 'start').click();
  await page.keyboard.type('7');
  await page.keyboard.press('Tab');
  await page.keyboard.type('1530');
  await page.keyboard.press('Tab');
  await page.keyboard.type('0:30');
  await page.keyboard.press('Enter');
  await expect(cell(page, 'Mi 05.05.', 'pause')).toBeFocused();
  await expect(dayRow(page, 'Di 04.05.')).toContainText('8:00');
  await expect(dayRow(page, 'Di 04.05.')).toContainText('160,00 €');
  await expect(cell(page, 'Di 04.05.', 'start')).toHaveValue('07:00');

  // Baustelle aus den Bauakten wählen, am Folgetag frei eintragen.
  await cell(page, 'Di 04.05.', 'site').fill('Halle Stunden');
  await page.locator('.sapMSuggestionsPopover li').filter({ hasText: site }).first().click();
  await cell(page, 'Mi 05.05.', 'start').fill('7');
  await cell(page, 'Mi 05.05.', 'end').fill('16');
  await cell(page, 'Mi 05.05.', 'pause').fill('30');
  await cell(page, 'Mi 05.05.', 'site').fill('Lager');
  await cell(page, 'Mi 05.05.', 'start').click();
  await page.keyboard.press('Control+s');
  await expect(toast(page)).toContainText('Stundenzettel gespeichert');
  await expect(dayRow(page, 'Mi 05.05.')).toContainText('8:30');
  const saved = await apiCall<{ days: { date: string; bauakteId: string | null; site: string }[]; totals: { hours: number } }>(page, 'GET',
    `/api/v1/timesheets/${timesheetId}`);
  expect(saved.json.totals.hours).toBe(16.5);
  expect(saved.json.days.find((d) => d.date === '2027-05-04')!.bauakteId).not.toBeNull();
  expect(saved.json.days.find((d) => d.date === '2027-05-05')!.site).toBe('Lager');

  // Übergabe an die Akkordpflege.
  await page.getByRole('button', { name: 'Zur Akkordpflege übergeben' }).click();
  const dialog = page.getByRole('dialog', { name: 'Zur Akkordpflege übergeben' });
  await choose(page, dialog.getByLabel('Akkordpflege durch'), piece.name);
  await dialog.getByLabel('Hinweis').fill('Bitte Akkord Halle eintragen');
  await dialog.getByRole('button', { name: 'Übergeben' }).click();
  await expect(page.locator('[id$="tsStatus"]')).toContainText('Zur Akkordpflege übergeben');
  await expect(page.getByText(/ist zur Akkordpflege bei Anke Akkord/)).toBeVisible();
  await expect(cell(page, 'Di 04.05.', 'start')).toHaveAttribute('readonly', /.*/);
});

test('Stundenzettel: Akkordpflege bearbeitet nur die Akkordspalten und gibt zurück', async ({ page }) => {
  await firstLogin(page, piece, pieceOneTime);
  await page.goto(`/stundenzettel?monat=${month}`);
  await expect(pageTitle(page)).toContainText('Akkordpflege');
  const row = page.locator('[id$="tsTable"]').getByRole('row').filter({ hasText: 'Paul Estrich' });
  await expect(row).toContainText('Zur Akkordpflege übergeben');
  await row.getByText('Paul Estrich').click();
  await expect(page.getByText(/Akkordpflege: Sie können die Spalten Akkord, Anzahl Arbeiter und m²/)).toBeVisible();

  // Zeiten und Baustelle gesperrt, Akkordspalten offen.
  await expect(cell(page, 'Di 04.05.', 'start')).toHaveAttribute('readonly', /.*/);
  await expect(cell(page, 'Di 04.05.', 'site')).toHaveAttribute('readonly', /.*/);
  // Kopieren und Wie Vortag nur für das Büro.
  await expect(page.locator('[id$="tsDays"] [data-action]')).toHaveCount(0);
  await cell(page, 'Di 04.05.', 'area').fill('60');
  await cell(page, 'Di 04.05.', 'workers').fill('2');
  await cell(page, 'Di 04.05.', 'piece').fill('150');
  await cell(page, 'Di 04.05.', 'area').click();
  await page.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Stundenzettel gespeichert');
  await expect(page.locator('[id$="tsDays"]')).toContainText('150,00 €');

  // Der Server lehnt Änderungen außerhalb der Akkordspalten ab.
  const sheet = await apiCall<{ header: unknown; days: Record<string, unknown>[]; version: number }>(page, 'GET', `/api/v1/timesheets/${timesheetId}`);
  const days = sheet.json.days.map((d) => (d.date === '2027-05-05' ? { ...d, end: '18:00:00' } : d));
  const denied = await apiCall<{ detail: string }>(page, 'PUT', `/api/v1/timesheets/${timesheetId}`, { header: sheet.json.header, days, version: sheet.json.version });
  expect(denied.status).toBe(403);
  expect(denied.json.detail).toContain('nur die Spalten Akkord, Anzahl Arbeiter und m²');

  await page.getByRole('button', { name: 'Akkord gepflegt, zurück an das Büro' }).click();
  await expect(page.locator('[id$="tsStatus"]')).toContainText('Akkord gepflegt');
  await expect(cell(page, 'Di 04.05.', 'piece')).toHaveAttribute('readonly', /.*/);
});

test('Stundenzettel: Büro schließt ab, PDF und Sammel-PDF für den Steuerberater', async ({ page }) => {
  await signIn(page, office.login, office.password);
  await page.goto(`/stundenzettel/${timesheetId}`);
  await expect(page.locator('[id$="tsStatus"]')).toContainText('Akkord gepflegt');
  await page.getByRole('tab', { name: /Verlauf/ }).click();
  await expect(page.getByText('Akkord gepflegt, zurück an das Büro')).toBeVisible();
  await expect(page.getByText('An Anke Akkord: Bitte Akkord Halle eintragen')).toBeVisible();
  await page.getByRole('tab', { name: 'Kopfdaten und Lohnarten' }).click();
  await expect(page.locator('[id$="tsWages"]')).toContainText('Akkordlohn');
  await expect(page.locator('[id$="tsWages"]')).toContainText('Feiertag');

  await page.getByRole('button', { name: 'Abschließen' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Abschließen' }).click();
  await expect(page.locator('[id$="tsStatus"]')).toContainText('Abgeschlossen');
  await expect(page.locator('[id$="tsDays"] [data-action]')).toHaveCount(0);

  const files = await page.evaluate(async ([id, m]) => {
    const pdf = await fetch(`/api/v1/timesheets/${id}/pdf`);
    const advisor = await fetch(`/api/v1/timesheets/advisor.pdf?year=${m.slice(0, 4)}&month=${Number(m.slice(5))}`);
    const xlsx = await fetch(`/api/v1/timesheets/${id}/xlsx`);
    return [pdf.status, pdf.headers.get('content-type'), advisor.status, xlsx.status, xlsx.headers.get('content-type')];
  }, [timesheetId, month] as const);
  expect(files).toEqual([200, 'application/pdf', 200, 200, 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet']);

  await page.goto(`/stundenzettel?monat=${month}`);
  await expect(page.locator('[id$="tsTable"]').getByRole('row').filter({ hasText: 'Paul Estrich' })).toContainText('Abgeschlossen');
});

test('Stundenzettel: Krank mit AU aus den Abwesenheiten, von Hand und nach Aktualisieren', async ({ page }) => {
  const sickCertified = '01a10000-0000-7000-8000-00000000000b';
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', `/api/v1/hr/sick-notes/${crypto.randomUUID()}`,
    { userId: paulUserId, from: '2027-06-07', to: '2027-06-08', typeId: sickCertified })).status).toBe(200);
  await page.goto('/stundenzettel?monat=2027-06');
  const row = page.locator('[id$="tsTable"]').getByRole('row').filter({ hasText: 'Paul Estrich' });
  await expect(row).toContainText('Nicht angelegt');
  await row.getByText('Paul Estrich').click();
  await expect(pageTitle(page)).toContainText('Paul Estrich, Juni 2027');

  // Beim Anlegen aus den Abwesenheiten übernommen und gekennzeichnet.
  await expect(dayRow(page, 'Mo 07.06.').locator('[data-col="kind"]')).toContainText('Krank mit AU');
  await expect(dayRow(page, 'Mo 07.06.')).toContainText('Aus Abwesenheiten');

  // Von Hand: Mi 09.06. Krank mit AU.
  await choose(page, dayRow(page, 'Mi 09.06.').locator('[data-col="kind"]'), 'Krank mit AU');
  await page.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Stundenzettel gespeichert');

  // Später gepflegte Abwesenheit: Aktualisieren übernimmt sie, die Eingabe von Hand bleibt.
  expect((await apiCall(page, 'PUT', `/api/v1/hr/sick-notes/${crypto.randomUUID()}`,
    { userId: paulUserId, from: '2027-06-10', to: '2027-06-11', typeId: sickCertified })).status).toBe(200);
  await page.getByRole('button', { name: 'Aktualisieren' }).click();
  await expect(toast(page)).toContainText('aktualisiert');
  await expect(dayRow(page, 'Do 10.06.').locator('[data-col="kind"]')).toContainText('Krank mit AU');
  await expect(dayRow(page, 'Do 10.06.')).toContainText('Aus Abwesenheiten');
  await expect(dayRow(page, 'Mi 09.06.').locator('[data-col="kind"]')).toContainText('Krank mit AU');
  await expect(dayRow(page, 'Mi 09.06.')).not.toContainText('Aus Abwesenheiten');
  // Krank und Krank mit AU orange, Feiertage rot (data-day steuert die Farbe).
  await expect(dayRow(page, 'Mo 07.06.')).toHaveAttribute('data-day', 'sick');
  await expect(dayRow(page, 'Mi 09.06.')).toHaveAttribute('data-day', 'sick');
  const shots = process.env['E2E_SHOTS'];
  if (shots) {
    await dayRow(page, 'Mo 07.06.').scrollIntoViewIfNeeded();
    await page.screenshot({ path: `${shots}/stundenzettel-farben.png` });
    const id = page.url().split('/').pop();
    const pdf = await page.evaluate(async (sheet) => Array.from(new Uint8Array(await (await fetch(`/api/v1/timesheets/${sheet}/pdf`)).arrayBuffer())), id);
    (await import('node:fs')).writeFileSync(`${shots}/stundenzettel-farben.pdf`, Buffer.from(pdf));
  }

  // Krankentage des Jahres: ein Zeitraum mit AU, Summe in der Liste.
  await page.getByRole('tab', { name: /Urlaub, Krankheit/ }).click();
  await expect(page.getByText('07.06. bis 11.06.2027 mit AU')).toBeVisible();
  await expect(page.locator('[id$="tsSickCertified"]')).toContainText('davon mit AU 5 Tage');
  const sheet = await apiCall<{ totals: { sickDays: number; sickCertifiedDays: number } }>(page, 'GET', `/api/v1/timesheets/${page.url().split('/').pop()}`);
  expect(sheet.json.totals).toMatchObject({ sickDays: 5, sickCertifiedDays: 5 });
  await page.goto('/stundenzettel?monat=2027-06');
  await expect(row).toContainText('0 / 5 Tage');
});

test('Stundenzettel: Zeiten auf folgende Tage übernehmen und wie Vortag', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/stundenzettel?monat=2027-06');
  await page.locator('[id$="tsTable"]').getByRole('row').filter({ hasText: 'Paul Estrich' }).getByText('Paul Estrich').click();
  await expect(pageTitle(page)).toContainText('Paul Estrich, Juni 2027');
  const sheetId = page.url().split('/').pop()!;

  // Di 01.06. erfassen, dann über das Symbol Kopieren auf den Rest der Woche übernehmen (Do 03.06. ist ein Werktag).
  await cell(page, 'Di 01.06.', 'start').fill('7');
  await cell(page, 'Di 01.06.', 'end').fill('1530');
  await cell(page, 'Di 01.06.', 'pause').fill('30');
  await cell(page, 'Di 01.06.', 'site').fill('Halle Juni');
  await cell(page, 'Di 01.06.', 'start').click();
  await expect(dayRow(page, 'Mi 02.06.').getByRole('button', { name: 'Wie Vortag' })).toBeVisible();
  await expect(dayRow(page, 'Sa 05.06.').getByRole('button', { name: 'Wie Vortag' })).toHaveCount(0);
  await dayRow(page, 'Di 01.06.').locator('[data-action="copy"]').click();
  const popover = page.locator('[id$="tsCopy-popover"]');
  await expect(popover).toContainText('Auf folgende Tage übernehmen');
  await expect(popover).toContainText('Von Di 01.06.: 07:00 bis 15:30, Pause 0:30, Halle Juni');
  await expect(popover.locator('input[id$="tsCopyUntil-inner"]')).toHaveValue('04.06.2027');
  await expect(popover.getByRole('checkbox', { name: 'Vorhandene Einträge überschreiben' })).not.toBeChecked();
  await expect(popover.getByRole('checkbox', { name: 'Akkord, Anzahl Arbeiter und m²' })).not.toBeChecked();
  const shots = process.env['E2E_SHOTS'];
  if (shots) await page.screenshot({ path: `${shots}/stundenzettel-uebernehmen.png` });
  await popover.getByRole('button', { name: 'Rest der Woche' }).click();
  await popover.getByRole('button', { name: 'Übernehmen', exact: true }).click();
  await expect(toast(page)).toContainText('Zeiten auf 3 Tage übernommen');
  for (const d of ['Mi 02.06.', 'Do 03.06.', 'Fr 04.06.']) {
    await expect(cell(page, d, 'start')).toHaveValue('07:00');
    await expect(cell(page, d, 'site')).toHaveValue('Halle Juni');
    await expect(dayRow(page, d)).toContainText('8:00');
  }
  await expect(cell(page, 'Sa 05.06.', 'start')).toHaveValue('');
  await expect(cell(page, 'So 06.06.', 'start')).toHaveValue('');

  // Vom Freitag aus: Wochenende und die Krankheitswoche werden übersprungen.
  await dayRow(page, 'Fr 04.06.').locator('[data-action="copy"]').click();
  await expect(popover.locator('input[id$="tsCopyUntil-inner"]')).toHaveValue('11.06.2027');
  await popover.getByRole('button', { name: 'Übernehmen', exact: true }).click();
  await expect(toast(page)).toContainText('Keine passenden Tage');
  await expect(cell(page, 'Mo 07.06.', 'start')).toHaveValue('');

  // Wie Vortag: per Strg+D und per Schaltfläche in leeren Tagen.
  await cell(page, 'Mo 14.06.', 'start').click();
  await page.keyboard.press('Control+d');
  await expect(cell(page, 'Mo 14.06.', 'end')).toHaveValue('15:30');
  await expect(cell(page, 'Mo 14.06.', 'site')).toHaveValue('Halle Juni');
  await dayRow(page, 'Di 15.06.').getByRole('button', { name: 'Wie Vortag' }).click();
  await expect(cell(page, 'Di 15.06.', 'start')).toHaveValue('07:00');
  await expect(dayRow(page, 'Di 15.06.')).toContainText('8:00');

  await page.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Stundenzettel gespeichert');
  const saved = await apiCall<{ days: { date: string; start: string | null; site: string | null }[]; totals: { hours: number } }>(page, 'GET',
    `/api/v1/timesheets/${sheetId}`);
  expect(saved.json.totals.hours).toBe(48);
  expect(saved.json.days.filter((d) => d.start === '07:00:00').map((d) => d.date))
    .toEqual(['2027-06-01', '2027-06-02', '2027-06-03', '2027-06-04', '2027-06-14', '2027-06-15']);
  expect(saved.json.days.find((d) => d.date === '2027-06-15')!.site).toBe('Halle Juni');
});
