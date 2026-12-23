import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, signIn, toast } from './helpers';

// Standard-Arbeitszeit, Standard-Arbeitsplan und einfaches Planen in der Tagesansicht („Tafel“) ohne Ziehen.
test.describe.configure({ mode: 'serial' });

const iso = (d: Date) => d.toISOString().slice(0, 10);
const berlinToday = () => new Date(`${new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date())}T12:00:00Z`);
function monday(): string {
  const d = berlinToday();
  d.setUTCDate(d.getUTCDate() - ((d.getUTCDay() + 6) % 7));
  return iso(d);
}
const plus = (day: string, n: number) => iso(new Date(new Date(`${day}T12:00:00Z`).getTime() + n * 86_400_000));

/** „Weitere Aktionen“ im Kopf des Cockpits (bei schmaler Leiste im Überlauf). */
async function moreActions(page: Page, item: string) {
  const more = page.locator('[id$="--ckMore-internalBtn"]');
  const entry = page.getByRole('menuitem', { name: item });
  // Lädt das Cockpit gerade nach, schließt sich das Menü wieder: Öffnen und Auswählen gemeinsam wiederholen.
  await expect(async () => {
    if (!(await entry.isVisible())) {
      if (!(await more.isVisible())) await page.locator('.eoCkActions [id$="-overflowButton"]').click({ timeout: 3000 });
      await more.click({ timeout: 3000 });
    }
    await expect(entry).toBeVisible({ timeout: 3000 });
    // Das Menü wird im Überlaufbereich laufend neu positioniert; das Klickereignis direkt am Eintrag auslösen.
    await entry.dispatchEvent('click', undefined, { timeout: 2000 });
  }).toPass({ timeout: 30_000 });
}

interface Internal { id: string; day: string; areaCode: string; standardRuleId?: string | null; people: { id: string }[] }
interface Range { assignments: { id: string; day: string; bauakteId: string; people: { id: string }[] }[]; internal?: Internal[] }

test('Standard-Arbeitszeit und Standard-Arbeitsplan: pflegen, automatisch im Plan, nur dieser Tag entplanen, Tafel mit Person hinzufügen und weiteren Tagen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);

  // Tagesarbeitszeit ab Werk 06:30 bis 15:00 Uhr, sichtbar unter Systemeinstellungen › Planung.
  const settings = await apiCall<{ settings: { planning: { dayStart: string; dayEnd: string } } }>(page, 'GET', '/api/v1/settings');
  expect(settings.json.settings.planning).toMatchObject({ dayStart: '06:30:00', dayEnd: '15:00:00' });
  await page.goto('/system/firmendaten?bereich=planung');
  await expect(page.locator('[id$="--setDayStart"] input')).toHaveValue('06:30', { timeout: 30_000 });
  await expect(page.locator('[id$="--setDayEnd"] input')).toHaveValue('15:00');
  await expect(page.getByText('Gesetzliches Minimum (§ 4 ArbZG)', { exact: false })).toBeVisible();

  // Testdaten: Svenja fürs Büro, eine Kolonne mit einer Baustelle.
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = roles.json.find((r) => r.name === 'Baustelle')!;
  const created = await apiCall<{ user: { id: string } }>(page, 'POST', '/api/v1/users', { displayName: 'Svenja Standard', userName: 's.standard', roleIds: [site.id] });
  expect(created.status).toBe(201);
  const svenja = created.json.user.id;
  const areas = await apiCall<{ id: string; code: string }[]>(page, 'GET', '/api/v1/planning/areas?all=true');
  const verw = areas.json.find((a) => a.code === 'VERW')!;

  // Regel im Cockpit anlegen: Weitere Aktionen › Standard-Arbeitsplan › Regel hinzufügen (Vorgabe Mo und Mi, Tagesarbeitszeit).
  await page.goto(`/planung/cockpit?ansicht=week&datum=${monday()}`);
  await expect(page.locator('.eoCkPageTitle')).toHaveText('Planungs-Cockpit');
  await moreActions(page, 'Standard-Arbeitsplan');
  const list = page.getByRole('dialog', { name: 'Standard-Arbeitsplan' });
  await list.getByRole('button', { name: 'Regel hinzufügen' }).click();
  const form = page.getByRole('dialog', { name: 'Regel hinzufügen' });
  await choose(page, form.getByLabel('Person', { exact: true }), 'Svenja Standard');
  await choose(page, form.getByLabel('Bereich', { exact: true }), /VERW/);
  await expect(form.getByLabel('Von', { exact: true })).toHaveValue('06:30');
  await form.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Standard-Arbeitsplan gespeichert');
  await expect(list).toContainText('Svenja Standard');
  await expect(list).toContainText('Mo, Mi 06:30 bis 15:00 Uhr, VERW');
  await list.getByRole('button', { name: 'Schließen' }).click();

  // Ohne weiteres Planen: Einträge an den Regeltagen (Feiertage ausgenommen).
  const rules = await apiCall<{ id: string; weekdays: number }[]>(page, 'GET', `/api/v1/planning/standard?userId=${svenja}`);
  expect(rules.json).toHaveLength(1);
  expect(rules.json[0].weekdays).toBe(1 | 4);
  const range = async () => (await apiCall<Range>(page, 'GET', `/api/v1/planning/range?from=${monday()}&to=${plus(monday(), 13)}`)).json;
  const mine = (r: Range) => (r.internal ?? []).filter((i) => i.people.some((p) => p.id === svenja));
  let plan = await range();
  const entries = mine(plan);
  expect(entries.length).toBeGreaterThan(0);
  expect(entries.every((e) => e.areaCode === 'VERW' && e.standardRuleId === rules.json[0].id)).toBe(true);
  const day = entries[0].day;

  // Tagesansicht als Tafel: Bereich mit Kennzeichnung „Standard“, Entplanen fragt „Nur dieser Tag“ oder „Regel beenden“.
  await page.goto(`/planung/cockpit?ansicht=day&datum=${day}`);
  const area = page.locator('.eoCkBoardArea').filter({ has: page.locator('.eoCkAreaCode', { hasText: 'VERW' }) });
  await expect(area.locator('.eoCkChip', { hasText: 'S. Standard' })).toBeVisible({ timeout: 30_000 });
  await expect(area.locator('.eoCkStdTag')).toBeVisible();
  await area.locator('.eoCkChip', { hasText: 'S. Standard' }).locator('.eoCkChipX').click();
  const box = page.locator('.sapMMessageBox');
  await expect(box).toContainText('Standard-Arbeitsplan');
  await box.getByRole('button', { name: 'Nur dieser Tag' }).click();
  await expect(toast(page)).toContainText('nur dieser Tag', { timeout: 30_000 });
  plan = await range();
  expect(mine(plan).some((e) => e.day === day)).toBe(false);
  expect(mine(plan).length).toBe(entries.length - 1);
  // Rückgängig hebt die Ausnahme wieder auf.
  await page.locator('.eoToast', { hasText: 'nur dieser Tag' }).locator('.eoToastAction').dispatchEvent('click');
  await expect(area.locator('.eoCkChip', { hasText: 'S. Standard' })).toBeVisible({ timeout: 30_000 });

  // Baustelle an dem Tag: „Person hinzufügen“ per Liste, Konflikt (schon auf VERW) wird vor dem Speichern genannt.
  const crew = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/planning/crews/${crew}`, { name: 'Kolonne Tafel', memberUserIds: [], color: '#2F80ED' })).status).toBe(200);
  const akte = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: akte, title: 'Halle Tafeltest', street: 'Werkstraße 4', postalCode: '51515', city: 'Kürten' })).status)
    .toBe(201);
  const job = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/planning/assignments/${job}`, {
    bauakteId: akte, day, crewId: crew, staffUserIds: [], startTime: '06:30:00', endTime: '15:00:00', activity: 'Estrich einbringen', kind: 'screed', userIds: [],
    resourceIds: [],
  })).status).toBe(200);
  await page.reload();
  const card = page.locator('.eoCkBCard', { hasText: 'Halle Tafeltest' });
  await expect(card).toBeVisible({ timeout: 30_000 });
  await expect(card).toContainText('06:30 bis 15:00 Uhr');
  await card.getByRole('button', { name: 'Person hinzufügen' }).click();
  const picker = page.getByRole('dialog', { name: 'Person hinzufügen' });
  await picker.getByPlaceholder('Name suchen').fill('Svenja');
  await picker.getByText('Svenja Standard', { exact: true }).click();
  await picker.getByRole('button', { name: 'Hinzufügen' }).click();
  await expect(picker).toContainText('bereits eingeteilt bei VERW');
  await picker.getByRole('button', { name: 'Trotzdem einplanen' }).click();
  await expect(toast(page)).toContainText('Svenja Standard eingeteilt', { timeout: 30_000 });
  await expect(card.locator('.eoCkChip', { hasText: 'Svenja Standard' })).toBeVisible({ timeout: 30_000 });
  // Baustelle geht vor: an dem Tag kein VERW-Eintrag aus dem Standard-Arbeitsplan, kein Konflikt.
  plan = await range();
  expect(plan.assignments.find((a) => a.id === job)!.people.map((p) => p.id)).toEqual([svenja]);
  expect(mine(plan).some((e) => e.day === day)).toBe(false);

  // „Weitere Tage“: Baustelle samt Personen auf die übrigen Tage der Woche kopieren.
  await card.getByRole('button', { name: 'Weitere Tage' }).click();
  const days = page.getByRole('dialog', { name: 'Auf weitere Tage kopieren' });
  await expect(days).toContainText('Halle Tafeltest');
  const copy = days.getByRole('button', { name: 'Kopieren' });
  await copy.click();
  // Bei Hinweisen (z. B. Person an einem Tag schon eingeteilt) erst nach „Trotzdem übernehmen“.
  const again = days.getByRole('button', { name: 'Trotzdem übernehmen' });
  await again.waitFor({ timeout: 1500 }).then(() => again.click()).catch(() => undefined);
  await expect(toast(page)).toContainText('kopiert', { timeout: 30_000 });
  plan = await range();
  const copies = plan.assignments.filter((a) => a.bauakteId === akte);
  expect(copies.length).toBeGreaterThan(1);
  expect(copies.every((a) => a.people.some((p) => p.id === svenja))).toBe(true);

  // Tafel und Zeitachse bleiben beide erreichbar.
  await page.getByRole('option', { name: 'Zeitachse', exact: true }).click();
  await expect(page.locator('.eoCkTimeline')).toBeVisible();
  await page.getByRole('option', { name: 'Tafel', exact: true }).click();
  await expect(page.locator('.eoCkBoard')).toBeVisible();

  // „Einsatz planen“ im Kopf: neuer Einsatz zur Tagesarbeitszeit, mehrere Tage wählbar.
  await page.locator('.eoCkToolbar').getByRole('button', { name: 'Einsatz planen', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Einsatz planen' });
  await expect(dialog.getByLabel('Beginn', { exact: true })).toHaveValue('06:30');
  await expect(dialog).toContainText('Auch an diesen Tagen');
  await dialog.getByRole('button', { name: 'Abbrechen' }).click();

  // Aufräumen: Regel löschen, danach keine Einträge mehr.
  expect((await apiCall(page, 'DELETE', `/api/v1/planning/standard/${rules.json[0].id}`)).status).toBe(204);
  expect(mine(await range())).toHaveLength(0);
});
