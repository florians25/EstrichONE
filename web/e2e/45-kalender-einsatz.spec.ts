import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, dialogReady, signIn, toast } from './helpers';

// Einsatz direkt im Kalender planen: echter Einsatz der Baustellenplanung (Bauakte, Wochenplan, Kalender), Farben je Bauakte,
// Verschieben im Kalender ändert den Einsatz.
test.describe.configure({ mode: 'serial' });

const iso = (d: Date) => d.toISOString().slice(0, 10);
const berlinToday = () => new Date(`${new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date())}T12:00:00Z`);
/** Dienstag in drei Wochen: frei von Einsätzen anderer Tests, immer ein Werktag, Wochenansicht von Montag bis Sonntag. */
function tuesdayAhead(): Date {
  const d = berlinToday();
  const offset = (d.getUTCDay() + 6) % 7;
  d.setUTCDate(d.getUTCDate() - offset + 22);
  return d;
}
const tuesday = tuesdayAhead();
const day = iso(tuesday);
const wednesday = iso(new Date(tuesday.getTime() + 86400_000));
const ids = { worker: '', siteA: '', siteB: '', assignment: '' };

/** Index der Kalenderfarbe wie CalendarPalette.For auf dem Server (FNV-1a über Guid.ToByteArray, 12 Farben). */
function paletteIndex(id: string): number {
  const hex = id.replace(/-/g, '');
  const bytes = Array.from({ length: 16 }, (_, i) => parseInt(hex.slice(i * 2, i * 2 + 2), 16));
  // Guid.ToByteArray: die ersten drei Gruppen in umgekehrter Bytefolge.
  const ordered = [3, 2, 1, 0, 5, 4, 7, 6, ...Array.from({ length: 8 }, (_, i) => 8 + i)].map((i) => bytes[i]);
  let hash = 2166136261;
  for (const b of ordered) hash = Math.imul(hash ^ b, 16777619) >>> 0;
  return hash % 12;
}

const shots = process.env['E2E_SHOT_DIR'];
async function shot(page: Page, name: string) {
  if (!shots) return;
  // Hinweis auf ein Server-Update gehört nicht ins Handbuchbild.
  // Auch hinter einem offenen Dialog: nur ausblenden, nicht klicken.
  await page.locator('.sapMMsgStrip', { hasText: 'Update verfügbar' })
    .evaluateAll((strips) => strips.forEach((s) => ((s as HTMLElement).style.display = 'none')));
  await page.locator('.eoToast').evaluateAll((toasts) => toasts.forEach((t) => ((t as HTMLElement).style.display = 'none')));
  await page.waitForTimeout(700);
  await page.screenshot({ path: `${shots}/${name}.png` });
}

test('Kalender: Einsatz (Baustelle) anlegen, steht in Bauakte und Wochenplan, Verschieben ändert den Einsatz', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = roles.json.find((r) => r.name === 'Baustelle')!;
  const worker = await apiCall<{ user: { id: string } }>(page, 'POST', '/api/v1/users', { displayName: 'Karla Kalender', userName: 'k.kalender', roleIds: [site.id] });
  // Bei wiederholtem Lauf gegen dieselbe Datenbank gibt es die Mitarbeiterin schon.
  if (worker.status === 409) {
    const users = await apiCall<{ id: string; userName: string }[]>(page, 'GET', '/api/v1/users');
    ids.worker = users.json.find((u) => u.userName === 'k.kalender')!.id;
  } else {
    expect(worker.status).toBe(201);
    ids.worker = worker.json.user.id;
  }
  ids.siteA = crypto.randomUUID();
  // Die Farbe je Bauakte folgt aus der ID (12 Farben): zweite Bauakte mit sicher anderer Farbe, sonst schlägt die Farbprüfung zufällig fehl.
  do ids.siteB = crypto.randomUUID(); while (paletteIndex(ids.siteB) === paletteIndex(ids.siteA));
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: ids.siteA, title: 'Kita Sonnenhang', street: 'Sonnenhang 3', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: ids.siteB, title: 'Praxis Am Ring', street: 'Ringstraße 12', postalCode: '84030', city: 'Ergolding' })).status).toBe(201);
  // Zweite Baustelle per API, damit die Woche zwei Bauakten in zwei Farben zeigt.
  expect((await apiCall(page, 'PUT', `/api/v1/planning/assignments/${crypto.randomUUID()}`, {
    bauakteId: ids.siteB, day, startTime: '07:00:00', endTime: '12:00:00', activity: 'Randdämmung setzen', kind: 'screed', userIds: [], resourceIds: [],
    staffUserIds: [ids.worker],
  })).status).toBe(200);
  // Ebene Baustellenplanung eingeblendet, alle Einsätze, Farbe je Bauakte (Vorgabe).
  expect((await apiCall(page, 'PUT', '/api/v1/calendar/preferences/layer:planning', { hidden: false, filter: 'all', colorBy: 'bauakte' })).status).toBe(204);

  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  const plan = page.getByRole('button', { name: 'Einsatz planen' });
  await expect(plan).toBeVisible({ timeout: 30_000 });
  await expect(page.locator('.eoTg [aria-label*="Praxis Am Ring"]').filter({ visible: true }).first()).toBeVisible();

  // Neuer Eintrag über „Neuer Termin“, Art „Einsatz (Baustelle)“.
  await page.getByRole('button', { name: 'Neuer Termin' }).click();
  // Der Termin-Dialog selbst (Auswahllisten öffnen eigene Popover mit Rolle „dialog“).
  const dialog = page.locator('.sapMDialog').filter({ hasText: 'Art' }).filter({ visible: true }).first();
  await expect(dialog).toBeVisible();
  await dialogReady(dialog);
  await choose(page, dialog.getByLabel('Art', { exact: true }), 'Einsatz (Baustelle)');
  await expect(dialog.getByText('Bauakte (BV)')).toBeVisible();
  await expect(dialog.getByLabel('Titel', { exact: true })).toBeHidden();
  const akte = dialog.getByPlaceholder('Nummer oder Bauvorhaben eingeben');
  await akte.fill('Kita');
  await page.locator('.sapMSuggestionsPopover li, .sapMPopover li[role=option]').filter({ hasText: 'Kita Sonnenhang' }).filter({ visible: true }).first().click();
  const startDay = dialog.locator('[id$="-startday-inner"]');
  await startDay.fill(new Date(`${day}T12:00:00Z`).toLocaleDateString('de-DE', { day: '2-digit', month: '2-digit', year: 'numeric' }));
  await startDay.press('Enter');
  const startTime = dialog.locator('[id$="-starttime-inner"]');
  await startTime.fill('07:30');
  await startTime.press('Tab');
  const endTime = dialog.locator('[id$="-endtime-inner"]');
  await endTime.fill('15:00');
  await endTime.press('Tab');
  await dialog.getByPlaceholder('z. B. Estrich einbringen EG').fill('Estrich einbringen Gruppenräume');
  await choose(page, dialog.getByPlaceholder('Mitarbeiter einteilen'), 'Karla Kalender', 'Karla');
  await expect(dialog.getByText('Wird als Einsatz der Baustellenplanung gespeichert')).toBeVisible();
  await shot(page, 'web-kalender-einsatz-anlegen');
  await dialog.getByRole('button', { name: 'Speichern' }).click();
  // Gespeichert, aber mit Hinweis wie in der Plantafel: Karla ist am Tag schon auf der Praxis eingeplant. Der Dialog bleibt dafür offen.
  await expect(dialog.getByText('mehrfach eingeplant')).toBeVisible();
  await dialog.getByRole('button', { name: 'Schließen' }).click();
  await expect(dialog).toBeHidden();

  // Echter Einsatz: im Kalender, im Wochenplan (planning/range) und in der Bauakte.
  const range = await apiCall<{ assignments: { id: string; bauakteId: string; day: string; startTime: string | null; endTime: string | null; activity: string; people: { id: string }[] }[] }>(
    page, 'GET', `/api/v1/planning/range?from=${day}&to=${wednesday}`);
  const created = range.json.assignments.find((a) => a.bauakteId === ids.siteA)!;
  expect(created).toBeTruthy();
  ids.assignment = created.id;
  expect(created.day).toBe(day);
  expect(created.startTime).toBe('07:30:00');
  expect(created.endTime).toBe('15:00:00');
  expect(created.activity).toBe('Estrich einbringen Gruppenräume');
  expect(created.people.map((p) => p.id)).toContain(ids.worker);
  const tile = page.locator(`.eoTg .eoTgTile[data-key^="o:planning:${ids.assignment}:"]`);
  await expect(tile).toBeVisible({ timeout: 15_000 });
  await expect(tile).toHaveClass(/eoTgEditable/);

  // Zwei Bauakten, zwei Farben; Legende in der Seitenleiste.
  const colors = await page.locator('.eoTg .eoTgTile[aria-label*="Kita Sonnenhang"], .eoTg .eoTgTile[aria-label*="Praxis Am Ring"]')
    .evaluateAll((els) => [...new Set(els.map((e) => getComputedStyle(e).backgroundColor))]);
  expect(colors.length).toBeGreaterThanOrEqual(2);
  await expect(page.locator('.eoCalendarLegend')).toContainText('Kita Sonnenhang');
  await shot(page, 'web-kalender-woche-farben');

  // Verschieben im Kalender: einen Tag nach rechts ändert den Einsatz selbst.
  await tile.scrollIntoViewIfNeeded();
  const box = (await tile.boundingBox())!;
  const column = await page.locator('.eoTgCol').first().boundingBox();
  const width = column?.width ?? 150;
  await page.mouse.move(box.x + box.width / 2, box.y + 12);
  await page.mouse.down();
  await page.mouse.move(box.x + box.width / 2 + width / 2, box.y + 12, { steps: 5 });
  await page.mouse.move(box.x + box.width / 2 + width, box.y + 12, { steps: 5 });
  await page.mouse.up();
  await expect(toast(page)).toContainText('verschoben');
  await expect.poll(async () => (await apiCall<{ assignments: { id: string; day: string; startTime: string | null }[] }>(
    page, 'GET', `/api/v1/planning/range?from=${day}&to=${wednesday}`)).json.assignments.find((a) => a.id === ids.assignment)?.day).toBe(wednesday);

  // Bauakte: Abschnitt Einsätze zeigt den Einsatz mit dem neuen Tag.
  await page.goto(`/bauakten/${ids.siteA}?abschnitt=einsaetze`);
  const section = page.locator('.sapUiXMLView[id$="secAssignments"]');
  await expect(section.getByText('Estrich einbringen Gruppenräume').first()).toBeVisible({ timeout: 30_000 });
  await section.scrollIntoViewIfNeeded();
  await shot(page, 'web-bauakte-einsatz-aus-kalender');
});

test('Kalender: Farbe der Einsätze je Kolonne oder eine Farbe, eigene Kalenderfarbe per Farbpunkt', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  await expect(page.getByRole('button', { name: 'Einsatz planen' })).toBeVisible({ timeout: 30_000 });
  await choose(page, page.locator('[id$="planningColorBy"]'), 'Farbe: Eine Farbe');
  const dots = page.locator('[id$="planningColor"]');
  await expect(dots).toBeVisible();
  await dots.getByRole('radio', { name: 'Petrol' }).click();
  await expect.poll(async () => (await apiCall<{ key: string; color: string; colorBy: string }[]>(page, 'GET', '/api/v1/calendar/layers')).json
    .find((l) => l.key === 'planning')).toMatchObject({ color: '#00838F', colorBy: 'layer' });
  await expect(page.locator('.eoTg .eoTgTile[aria-label*="Kita Sonnenhang"]').first()).toHaveCSS('background-color', 'rgb(0, 131, 143)');
  // Zurück auf je Bauakte (Vorgabe für spätere Tests).
  expect((await apiCall(page, 'PUT', '/api/v1/calendar/preferences/layer:planning', { colorBy: 'bauakte' })).status).toBe(204);

  // Eigene Farbe eines Kalenders: Farbpunkte im Popover, gilt nur für den Benutzer.
  const firstCalendar = page.locator('[id$="calendarList"] .sapMLIB').first();
  await firstCalendar.getByRole('button', { name: /Optionen für/ }).click();
  await page.getByRole('menuitem', { name: 'Farbe', exact: true }).click();
  const popover = page.locator('.sapMPopover, .sapMDialog').filter({ hasText: 'Gilt nur für Sie' }).filter({ visible: true });
  await expect(popover.getByRole('radio')).toHaveCount(13);
  await popover.getByRole('radio', { name: 'Magenta' }).click();
  await expect.poll(async () => (await apiCall<{ displayColor: string | null }[]>(page, 'GET', '/api/v1/calendar/calendars')).json
    .some((c) => c.displayColor?.toUpperCase() === '#C0399F')).toBe(true);
});
