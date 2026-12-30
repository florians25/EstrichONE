import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, fieldLeadRole, pageTitle, signIn } from './helpers';
import { fetchPdfText } from './pdfText';

// Datenschutz bei Abwesenheiten: Die Art (Urlaub, Sonderurlaub, Krankheit …) und die Bemerkung sieht nur, wer „Abwesenheitsgründe sehen“
// hat (Administrator, Personalverantwortliche). Das Büro ohne dieses Recht sieht in Plantafel und Teamkalender nur einen grauen Eintrag
// „Abwesend“, auch im Ausdruck. Alle Namen und Daten sind erfunden.
test.describe.configure({ mode: 'serial' });

const office = { login: 'b.ostler', name: 'Berta Ostler', password: 'Estrich-Berta-2026!' };
const worker = { login: 'l.sommer', name: 'Lena Sommer' };
const note = 'Hochzeit am Chiemsee';

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png` });
};

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

/** Montag in etwa 18 Wochen (Abstand zu den Daten anderer Tests). */
function monday(): Date {
  const d = new Date();
  d.setDate(d.getDate() + 18 * 7);
  while (d.getDay() !== 1) d.setDate(d.getDate() + 1);
  return d;
}

const start = monday();
const month = `${start.getFullYear()}-${String(start.getMonth() + 1).padStart(2, '0')}`;
let officePassword = '';

test('Einrichten: Sonderurlaub mit Bemerkung, Büro ohne Recht „Abwesenheitsgründe sehen“', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = (await apiCall<{ id: string; name: string; permissions: string[] }[]>(page, 'GET', '/api/v1/access/roles')).json;
  const officeRole = roles.find((r) => r.name === 'Büro und Bauleitung')!;
  expect(officeRole.permissions).not.toContain('absence.reasons');
  expect(roles.find((r) => r.name === 'Administrator')!.permissions).toContain('absence.reasons');
  const site = await fieldLeadRole(page);

  const created = await apiCall<{ oneTimePassword: string }>(page, 'POST', '/api/v1/users', { displayName: office.name, userName: office.login, roleIds: [officeRole.id] });
  expect(created.status).toBe(201);
  officePassword = created.json.oneTimePassword;
  const lena = await apiCall<{ user: { id: string } }>(page, 'POST', '/api/v1/users', { displayName: worker.name, userName: worker.login, roleIds: [site.id] });
  expect(lena.status).toBe(201);
  const lenaId = lena.json.user.id;

  const to = new Date(start);
  to.setDate(to.getDate() + 3);
  expect((await apiCall(page, 'PUT', `/api/v1/planning/absences/${crypto.randomUUID()}`, {
    userId: lenaId, from: iso(start), to: iso(to), kind: 'specialLeave', typeId: '01a10000-0000-7000-8000-000000000006', note,
  })).status).toBe(200);
});

test('Berechtigt: Administrator sieht Sonderurlaub in Teamkalender und Plantafel', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/personal/urlaub?reiter=plan&monat=${month}`);
  const row = page.locator('.eoVacTable tr').filter({ hasText: worker.name });
  await expect(row.locator('td.eoVac-specialLeave').first()).toBeVisible();
  await expect(row.locator('td.eoVac-specialLeave').first()).toHaveAttribute('title', new RegExp(`Sonderurlaub.*${note}`));
  await shot(page, 'abwesend-teamkalender-berechtigt');

  await page.goto(`/planung?ansicht=woche&datum=${iso(start)}`);
  await expect(page.locator('.eoPlanAbsences')).toContainText(`${worker.name}, Sonderurlaub`);
  await shot(page, 'abwesend-plantafel-berechtigt');
});

test('Unberechtigt: Büro sieht nur „Abwesend“ (grau), auch im Ausdruck und in der API', async ({ page }) => {
  await signIn(page, office.login, officePassword);
  await page.getByLabel('Bisheriges Passwort').fill(officePassword);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(office.password);
  await page.getByLabel('Neues Passwort wiederholen').fill(office.password);
  await page.getByRole('button', { name: 'Passwort ändern' }).click();
  await expect(pageTitle(page)).toContainText(office.name);

  await page.goto(`/personal/urlaub?reiter=plan&monat=${month}`);
  const row = page.locator('.eoVacTable tr').filter({ hasText: worker.name });
  const cell = row.locator('td.eoVac-other').first();
  await expect(cell).toBeVisible();
  await expect(cell).toHaveText('A');
  await expect(cell).toHaveAttribute('title', `${worker.name}: Abwesend`);
  await expect(row.locator('td.eoVac-specialLeave')).toHaveCount(0);
  await shot(page, 'abwesend-teamkalender-unberechtigt');

  await page.goto(`/planung?ansicht=woche&datum=${iso(start)}`);
  const absences = page.locator('.eoPlanAbsences');
  await expect(absences.locator('.eoAbs-masked').filter({ hasText: worker.name }).first()).toHaveText(`${worker.name}, Abwesend`);
  await expect(absences).not.toContainText('Sonderurlaub');
  await shot(page, 'abwesend-plantafel-unberechtigt');

  const range = await apiCall<{ absences: { userName: string; kind: string; note: string | null; typeId: string | null; masked: boolean }[] }>(
    page, 'GET', `/api/v1/planning/range?from=${iso(start)}&to=${iso(start)}`);
  const lena = range.json.absences.find((a) => a.userName === worker.name)!;
  expect(lena).toMatchObject({ kind: 'other', note: null, typeId: null, masked: true });

  const pdf = await fetchPdfText(page, `/api/v1/planning/print.pdf?mode=week&from=${iso(start)}&rows=people`);
  expect(pdf).not.toContain('Sonderurlaub');
  expect(pdf).not.toContain(note);
});
