import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, pageTitle, signIn, toast } from './helpers';

// Kolonnen ohne feste Personen: Tagesbesetzung je Einsatz, Einteilen im Cockpit, Übernahme vom Vortag, Heute.
test.describe.configure({ mode: 'serial' });

// Alle Tage im Kalender von Europe/Berlin wie Browser (timezoneId) und Server, unabhängig von der Zeitzone des Testrechners.
// Datumswerte als UTC-Mittag, damit Rechnen und Wochentag nicht von der lokalen Zone abhängen.
const iso = (d: Date) => d.toISOString().slice(0, 10);
const berlinToday = () => new Date(`${new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date())}T12:00:00Z`);
/** Wie onWeekday: am Wochenende der nächste Werktag. */
function workday(): Date {
  const d = berlinToday();
  if (d.getUTCDay() === 6) d.setUTCDate(d.getUTCDate() + 2);
  if (d.getUTCDay() === 0) d.setUTCDate(d.getUTCDate() + 1);
  return d;
}
function shift(d: Date, days: number, skipWeekend = false): Date {
  const r = new Date(d);
  r.setUTCDate(r.getUTCDate() + days);
  while (skipWeekend && (r.getUTCDay() === 0 || r.getUTCDay() === 6)) r.setUTCDate(r.getUTCDate() + (days < 0 ? -1 : 1));
  return r;
}

const base = workday();
const day = iso(base);
const previous = iso(shift(base, -1, true));
const next = iso(shift(base, 1, true));
/** Feste Uhr im Browser: 10 Uhr am Testtag, damit „heute“ auch kurz nach Mitternacht zu den Testdaten passt. */
const pinClock = (page: Page) => page.clock.setFixedTime(new Date(`${day}T09:00:00Z`));
const crewName = 'Sprinter Tagesbesetzung';
const rita = { login: 'r.tagwerk', name: 'Rita Tagwerk', password: 'Estrich-Rita-2026!' };
const ids = { rita: '', ritaPassword: '', paul: '', udo: '', crew: '', siteA: '', siteB: '', job: '', other: '' };
const shots = process.env['E2E_SHOTS'];

async function shot(page: Page, name: string) {
  if (!shots) return;
  await page.waitForTimeout(800);
  await page.screenshot({ path: `${shots}/${name}-hell.png` });
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.waitForTimeout(1200);
  await page.screenshot({ path: `${shots}/${name}-dunkel.png` });
  await page.emulateMedia({ colorScheme: 'light' });
  await page.waitForTimeout(600);
}

test('Planung: Kolonne ohne feste Personen, einteilen per Ziehen, Abwesenheit sichtbar, Besetzung vom Vortag, Konflikt doppelt', async ({ page }) => {
  await pinClock(page);
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = roles.json.find((r) => r.name === 'Baustelle')!;
  const user = async (displayName: string, userName: string) => {
    const created = await apiCall<{ user: { id: string }; oneTimePassword: string }>(page, 'POST', '/api/v1/users', { displayName, userName, roleIds: [site.id] });
    expect(created.status).toBe(201);
    return created.json;
  };
  const r = await user(rita.name, rita.login);
  ids.rita = r.user.id;
  ids.ritaPassword = r.oneTimePassword;
  ids.paul = (await user('Paul Plattner', 'p.plattner')).user.id;
  ids.udo = (await user('Udo Urlauber', 'u.urlauber')).user.id;
  // Kolonne als Fahrzeugteam ohne Stammbesetzung.
  ids.crew = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/planning/crews/${ids.crew}`, { name: crewName, memberUserIds: [], color: '#2F80ED' })).status).toBe(200);
  ids.siteA = crypto.randomUUID();
  ids.siteB = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: ids.siteA, title: 'Halle Tagwerk', street: 'Am Werkhof 4', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: ids.siteB, title: 'Wohnhaus Plattner', street: 'Gartenweg 9', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  expect((await apiCall(page, 'PUT', `/api/v1/planning/absences/${crypto.randomUUID()}`, { userId: ids.udo, from: day, to: day, kind: 'vacation' })).status).toBe(200);
  const save = (id: string, body: Record<string, unknown>) => apiCall<{ warnings: string[] }>(page, 'PUT', `/api/v1/planning/assignments/${id}`,
    { startTime: '07:00:00', activity: 'Estrich einbringen', kind: 'screed', userIds: [], resourceIds: [], ...body });
  // Vortag: Rita und Paul bei der Kolonne. Heute: Einsatz der Kolonne noch ohne Personen, Paul zusätzlich auf einer anderen Baustelle.
  expect((await save(crypto.randomUUID(), { bauakteId: ids.siteA, day: previous, crewId: ids.crew, staffUserIds: [ids.rita, ids.paul] })).status).toBe(200);
  ids.job = crypto.randomUUID();
  const empty = await save(ids.job, { bauakteId: ids.siteA, day, crewId: ids.crew, staffUserIds: [] });
  expect(empty.status).toBe(200);
  expect(empty.json.warnings).toContain('Noch niemand eingeteilt.');
  ids.other = crypto.randomUUID();
  expect((await save(ids.other, { bauakteId: ids.siteB, day, crewId: null, staffUserIds: [ids.paul], activity: 'Randdämmung' })).status).toBe(200);
  expect((await save(crypto.randomUUID(), { bauakteId: ids.siteB, day: next, crewId: null, staffUserIds: [ids.rita], activity: 'Abnahme vorbereiten', startTime: '08:30:00' })).status).toBe(200);

  await page.goto(`/planung/cockpit?ansicht=week&datum=${day}`);
  const row = page.locator('.eoCkRow').filter({ has: page.locator('.eoCkLaneName', { hasText: crewName }) });
  await expect(row).toBeVisible({ timeout: 60_000 });
  await expect(row).toContainText('ohne feste Besetzung');
  const cells = row.locator('.eoCkCell');
  const cell = cells.nth(base.getUTCDay() - 1);
  await expect(cell.locator('.eoCkStaffEmpty')).toContainText('niemand eingeteilt');

  // Personen mit Status des Tages: abwesend, eingeteilt, frei.
  await page.locator('[id$="ckPoolTab"]').getByText('Personen', { exact: true }).click();
  const person = (name: string) => page.locator('.eoCkPerson:not(.eoDragGhostCard)', { hasText: name });
  await expect(person('Rita Tagwerk')).toHaveClass(/eoCkPerson-free/);
  await expect(person('Udo Urlauber')).toHaveCount(0);
  await page.locator('.eoCkPeopleBox').getByText('Alle', { exact: true }).click();
  await expect(person('Udo Urlauber')).toHaveClass(/eoCkPerson-absent/);
  await expect(person('Udo Urlauber')).toContainText('Urlaub');
  await expect(person('Paul Plattner')).toHaveClass(/eoCkPerson-busy/);
  await expect(person('Rita Tagwerk')).toHaveClass(/eoCkPerson-free/);
  await shot(page, 'cockpit-personen');

  // Ziehen auf die Zelle der Kolonne teilt die Person in allen Einsätzen der Kolonne an dem Tag ein.
  await person('Rita Tagwerk').dragTo(cell, { targetPosition: { x: 30, y: 40 } });
  await expect(cell.locator('.eoCkStaff')).toContainText('Rita', { timeout: 30_000 });
  await expect(person('Rita Tagwerk')).toHaveClass(/eoCkPerson-busy/);

  // Besetzung vom Vortag: „Nur leere“ lässt den besetzten Einsatz, „Alle ersetzen“ übernimmt Rita und Paul.
  const copy = async (action: string) => {
    // Bei schmaler Werkzeugleiste steht die Aktion im Überlauf.
    const button = page.getByRole('button', { name: 'Besetzung übernehmen' });
    if (!(await button.isVisible())) await page.locator('.eoCkActions [id$="-overflowButton"]').click();
    await button.click();
    await page.getByRole('menuitem', { name: /Vom vorherigen Arbeitstag/ }).click();
    await page.locator('.sapMMessageBox').getByRole('button', { name: action }).click();
  };
  await copy('Nur leere');
  await expect(toast(page)).toContainText(/bereits besetzt|unverändert/, { timeout: 30_000 });
  await copy('Alle ersetzen');
  await expect(toast(page)).toContainText('besetzt', { timeout: 30_000 });
  await expect(cell.locator('.eoCkStaff')).toContainText('Paul', { timeout: 30_000 });

  // Paul ist jetzt zur gleichen Zeit bei der Kolonne und auf der anderen Baustelle: Konflikt „doppelt“.
  const range = await apiCall<{ assignments: { id: string; people: { id: string }[]; conflicts: { userId: string; kind: string }[] }[] }>(
    page, 'GET', `/api/v1/planning/range?from=${day}&to=${day}`);
  const job = range.json.assignments.find((a) => a.id === ids.job)!;
  expect(job.people.map((p) => p.id).sort()).toEqual([ids.rita, ids.paul].sort());
  expect(job.conflicts).toContainEqual(expect.objectContaining({ userId: ids.paul, kind: 'double' }));

  // Einsatz bearbeiten: Tagesbesetzung als eigenes Feld.
  await cell.locator('.eoCkCard').first().dblclick();
  const dialog = page.getByRole('dialog', { name: 'Einsatz bearbeiten' });
  await expect(dialog.getByRole('combobox', { name: /Eingeteilte Personen/ })).toBeVisible();
  await expect(dialog).toContainText('Rita Tagwerk');
  await expect(dialog).toContainText('Paul Plattner');
  await shot(page, 'einsatz-tagesbesetzung');
  await dialog.getByRole('button', { name: 'Abbrechen' }).click();

  // Kolonnenverwaltung: keine Pflicht-Mitglieder, Stammbesetzung nur als Vorschlag.
  await page.goto('/planung/kolonnen');
  await expect(page.getByRole('row', { name: new RegExp(crewName) })).toContainText('keine (Einteilung je Tag)');
  await page.getByRole('button', { name: 'Kolonne anlegen' }).click();
  const crew = page.getByRole('dialog', { name: 'Kolonne anlegen' });
  await expect(crew.getByRole('combobox', { name: /Stammbesetzung/ })).toBeVisible();
  await crew.getByLabel('Name der Kolonne').fill('Pumpe ohne Besetzung');
  await crew.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.getByRole('row', { name: /Pumpe ohne Besetzung/ })).toBeVisible();

  // Heute für die Planung: alle Einsätze mit Besetzung, Abwesende und Freie.
  await page.goto(`/tagesuebersicht?datum=${day}`);
  const overview = page.locator('[id$="overviewCard"]');
  await expect(overview).toContainText('Halle Tagwerk');
  await expect(overview).toContainText('Wohnhaus Plattner');
  await expect(overview).toContainText('Rita Tagwerk');
  await expect(overview).toContainText('Paul Plattner');
  await expect(overview).toContainText(/mit Konflikt/);
  await expect(page.getByRole('region', { name: 'Abwesend' })).toContainText('Udo Urlauber');
  await expect(page.locator('.eoDayKpis')).toHaveCount(0);
  await shot(page, 'heute-planung');
});

test('Heute für Mitarbeitende: meine Einsätze aus der Tagesbesetzung mit Kolleginnen, Route und nächsten Einsätzen', async ({ page }) => {
  await pinClock(page);
  await signIn(page, rita.login, ids.ritaPassword);
  await page.getByLabel('Bisheriges Passwort').fill(ids.ritaPassword);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(rita.password);
  await page.getByLabel('Neues Passwort wiederholen').fill(rita.password);
  await page.getByRole('button', { name: 'Passwort ändern' }).click();
  await expect(pageTitle(page)).toContainText(rita.name);

  const mine = await apiCall<{ mine: { assignmentId: string; people: { id: string }[] }[]; overview: unknown; canPlan: boolean }>(
    page, 'GET', `/api/v1/planning/today?day=${day}`);
  expect(mine.json.mine.map((a) => a.assignmentId)).toEqual([ids.job]);
  expect(mine.json.overview).toBeNull();
  expect(mine.json.canPlan).toBe(false);

  await page.goto(`/tagesuebersicht?datum=${day}`);
  const card = page.locator('[id$="mineCard"]');
  await expect(card).toContainText('Halle Tagwerk');
  await expect(card).toContainText('mit Paul Plattner');
  await expect(card).toContainText(crewName);
  await expect(card.getByRole('link', { name: 'Route' })).toHaveAttribute('href', /openstreetmap/);
  await expect(page.locator('[id$="upcomingCard"]')).toContainText('08:30');
  await expect(page.locator('[id$="upcomingCard"]')).toContainText('Wohnhaus Plattner');
  await expect(page.locator('[id$="overviewCard"]')).toBeHidden();
  await shot(page, 'heute-mitarbeiter');
});
