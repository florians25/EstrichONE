import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, fieldLeadRole, signIn, toast } from './helpers';
import { fetchPdfText } from './pdfText';

// Interne Planbereiche (VERW für Bürozeit) und Entplanen im Planungs-Cockpit mit „Rückgängig“.
test.describe.configure({ mode: 'serial' });

const iso = (d: Date) => d.toISOString().slice(0, 10);
const berlinToday = () => new Date(`${new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date())}T12:00:00Z`);
function workday(): Date {
  const d = berlinToday();
  // Montag bis Donnerstag, damit der Folgetag in derselben Woche liegt.
  while (d.getUTCDay() === 0 || d.getUTCDay() >= 5) d.setUTCDate(d.getUTCDate() + 1);
  return d;
}
const base = workday();
const day = iso(base);
const next = iso(new Date(base.getTime() + 86_400_000));
const pinClock = (page: Page) => page.clock.setFixedTime(new Date(`${day}T09:00:00Z`));
const crewName = 'Kolonne Bürotest';
const shots = process.env['E2E_SHOTS'];

async function shot(page: Page, name: string) {
  if (!shots) return;
  // Hinweis auf ein Update gehört nicht ins Bildschirmfoto.
  const update = page.locator('[id$="updateHint"] .sapMMsgStripCloseButton');
  if (await update.isVisible()) await update.click();
  await page.waitForTimeout(800);
  await page.screenshot({ path: `${shots}/${name}-hell.png` });
}

interface Internal { id: string; areaCode: string; day: string; people: { id: string; name: string }[] }
interface Range { assignments: { id: string; day: string; people: { id: string }[] }[]; internal?: Internal[] }

test('Interne Bereiche: VERW einplanen per Ziehen, im Wochenplan sichtbar, Entplanen mit Rückgängig', async ({ page }) => {
  await pinClock(page);
  await signIn(page, 'admin', adminPassword);

  // Stammdaten: VERW ist ab Werk da, weitere Bereiche legt die Firma selbst an.
  const areas = await apiCall<{ id: string; code: string; name: string }[]>(page, 'GET', '/api/v1/planning/areas?all=true');
  const verw = areas.json.find((a) => a.code === 'VERW');
  expect(verw?.name).toBe('Verwaltung');
  const lager = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/planning/areas/${lager}`, { code: 'LAGER', name: 'Lager', color: '#8D6E63', isActive: true, sortOrder: 1 })).status)
    .toBe(200);
  await page.goto('/verwaltung/stammdaten?bereich=interne-bereiche');
  const table = page.locator('[id$="areaTable"]');
  await expect(table).toContainText('VERW', { timeout: 60_000 });
  await expect(table).toContainText('Verwaltung');
  await expect(table).toContainText('LAGER');
  await shot(page, 'stammdaten-bereiche');

  // Testdaten: Vera fürs Büro, Emil an zwei Tagen in einer Kolonne.
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = await fieldLeadRole(page);
  const user = async (displayName: string, userName: string) => {
    const created = await apiCall<{ user: { id: string } }>(page, 'POST', '/api/v1/users', { displayName, userName, roleIds: [site.id] });
    expect(created.status).toBe(201);
    return created.json.user.id;
  };
  const vera = await user('Vera Verwaltung', 'v.verwaltung');
  const emil = await user('Emil Entplan', 'e.entplan');
  const otto = await user('Otto Ortmann', 'o.ortmann');
  const crew = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/planning/crews/${crew}`, { name: crewName, memberUserIds: [], color: '#2F80ED' })).status).toBe(200);
  const akte = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: akte, title: 'Halle Bürotest', street: 'Werkstraße 2', postalCode: '51515', city: 'Kürten' })).status)
    .toBe(201);
  const jobs = [crypto.randomUUID(), crypto.randomUUID()];
  for (const [i, d] of [day, next].entries()) {
    expect((await apiCall(page, 'PUT', `/api/v1/planning/assignments/${jobs[i]}`, {
      bauakteId: akte, day: d, crewId: crew, staffUserIds: [emil, otto], startTime: '07:00:00', activity: 'Estrich einbringen', kind: 'screed', userIds: [], resourceIds: [],
    })).status).toBe(200);
  }

  await page.goto(`/planung/cockpit?ansicht=week&datum=${day}`);
  const areaRow = page.locator('.eoCkAreaRow').filter({ has: page.locator('.eoCkAreaCode', { hasText: 'VERW' }) });
  await expect(areaRow).toBeVisible({ timeout: 60_000 });
  const areaCell = areaRow.locator('.eoCkCell').nth(base.getUTCDay() - 1);

  // Person aus der Liste auf VERW ziehen: ganztägig an diesem Tag.
  await page.locator('[id$="ckPoolTab"]').getByText('Personen', { exact: true }).click();
  const person = (name: string) => page.locator('.eoCkPerson:not(.eoDragGhostCard)', { hasText: name });
  await expect(person('Vera Verwaltung')).toHaveClass(/eoCkPerson-free/);
  await person('Vera Verwaltung').dragTo(areaCell, { targetPosition: { x: 30, y: 30 } });
  await expect(areaCell.locator('.eoCkAreaEntry')).toContainText('V. Verwaltung', { timeout: 30_000 });
  await page.locator('.eoCkPeopleBox').getByText('Alle', { exact: true }).click();
  await expect(person('Vera Verwaltung')).toHaveClass(/eoCkPerson-busy/);
  await expect(person('Vera Verwaltung')).toContainText('VERW');
  await shot(page, 'planung-web-verw');

  // Wochenplan-PDF: eigene Zeile mit VERW und Uhrzeit bzw. ganztags, Abwesenheiten neutral.
  const pdf = await fetchPdfText(page, `/api/v1/planning/timeline.pdf?from=${day}`);
  expect(pdf).toContain('Verwaltung,Vera');
  expect(pdf).toContain('VERW Verwaltung');

  // Entplanen in der Kolonne: x am Namen, mehrtägig: „Nur dieser Tag“, dann „Rückgängig“.
  const crewRow = page.locator('.eoCkRow').filter({ has: page.locator('.eoCkLaneName', { hasText: crewName }) });
  const crewCell = crewRow.locator('.eoCkCell').nth(base.getUTCDay() - 1);
  const chip = crewCell.locator('.eoCkChip', { hasText: 'E. Entplan' });
  await expect(chip).toBeVisible({ timeout: 30_000 });
  await chip.hover();
  await chip.locator('.eoCkChipX').click();
  const box = page.locator('.sapMMessageBox');
  await expect(box).toContainText('2 Tagen');
  await box.getByRole('button', { name: 'Nur dieser Tag' }).click();
  await expect(toast(page)).toContainText('Emil Entplan entplant', { timeout: 30_000 });
  const undo = page.locator('.eoToast', { hasText: 'Emil Entplan entplant' }).locator('.eoToastAction');
  await expect(undo).toHaveText('Rückgängig');
  const range = async () => (await apiCall<Range>(page, 'GET', `/api/v1/planning/range?from=${day}&to=${next}`)).json;
  let plan = await range();
  expect(plan.assignments.find((a) => a.id === jobs[0])!.people.map((p) => p.id)).toEqual([otto]);
  expect(plan.assignments.find((a) => a.id === jobs[1])!.people.map((p) => p.id).sort()).toEqual([emil, otto].sort());
  await expect(crewCell.locator('.eoCkChip', { hasText: 'E. Entplan' })).toHaveCount(0);
  await shot(page, 'cockpit-entplanen');

  // Unter Testautomatik lassen Meldungen Klicks durch (eoToastsPassive): die Schaltfläche direkt auslösen.
  await undo.dispatchEvent('click');
  await expect(crewCell.locator('.eoCkChip', { hasText: 'E. Entplan' })).toBeVisible({ timeout: 30_000 });
  plan = await range();
  expect(plan.assignments.find((a) => a.id === jobs[0])!.people.map((p) => p.id).sort()).toEqual([emil, otto].sort());

  // Entplanen per Entf-Taste aus dem Bereich: der Eintrag verschwindet, Vera ist wieder frei.
  const veraChip = areaCell.locator('.eoCkChip', { hasText: 'V. Verwaltung' });
  await veraChip.focus();
  await page.keyboard.press('Delete');
  await expect(toast(page)).toContainText('Vera Verwaltung entplant', { timeout: 30_000 });
  await expect(areaCell.locator('.eoCkAreaEntry')).toHaveCount(0, { timeout: 30_000 });
  plan = await range();
  expect((plan.internal ?? []).filter((i) => i.people.some((p) => p.id === vera))).toHaveLength(0);
  await expect(person('Vera Verwaltung')).toHaveClass(/eoCkPerson-free/);
});
