import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, nav, onWeekday, signIn, toast } from './helpers';

async function dialog(page: Page, name: string | RegExp) {
  const d = page.getByRole('dialog', { name });
  await expect(d).toBeVisible();
  return d;
}

const shots = process.env['E2E_SHOT_DIR'];
async function shot(page: Page, name: string) {
  if (shots) await page.waitForTimeout(700).then(() => page.screenshot({ path: `${shots}/${name}.png` }));
  else if (process.env['SCREENSHOTS']) await page.waitForTimeout(700).then(() => page.screenshot({ path: `test-results/screenshots/${name}.png` }));
}

const pad = (n: number) => String(n).padStart(2, '0');
const iso = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;

/** Mittwoch der laufenden Woche (Wochenansicht) als JJJJ-MM-TT. */
function wednesday(): string {
  const d = new Date();
  const offset = (d.getDay() + 6) % 7; // Montag = 0
  d.setDate(d.getDate() - offset + 2);
  return iso(d);
}

test('Kalender: fünf gleichzeitige Termine nebeneinander, Monat mit „weitere“, Baustellenplanung ein- und ausblenden, Suche, Zusage', async ({ page }) => {
  await onWeekday(page);
  await signIn(page, 'admin', adminPassword);
  const day = wednesday();
  const calendars = await apiCall<{ id: string; name: string; kind: string }[]>(page, 'GET', '/api/v1/calendar/calendars');
  const firm = calendars.json.find((c) => c.name === 'Firmenkalender')!;
  const customers = calendars.json.find((c) => c.name === 'Kundentermine') ?? firm;
  const me = await apiCall<{ id: string }>(page, 'GET', '/api/v1/auth/me');

  // Fünf Termine zur selben Zeit (Mittwoch 9 bis 11 Uhr, leicht versetzt) und weitere ganztägige im Monat.
  const titles = ['Aufmaß Hallenboden', 'Baubesprechung Rohbau', 'Kundentermin Musterhaus', 'Lieferung Zement', 'Werkstatt Pumpe'];
  for (const [i, title] of titles.entries()) {
    const start = `${day}T${pad(9 + (i % 2))}:${i % 2 ? '00' : '30'}:00`;
    const end = `${day}T${pad(11 + (i % 2))}:00:00`;
    const r = await apiCall(page, 'PUT', `/api/v1/calendar/events/${crypto.randomUUID()}`, {
      calendarId: i % 2 ? customers.id : firm.id, title, location: i === 2 ? 'Musterstraße 1, Landshut' : null, description: null,
      kind: i === 2 ? 'customerAppointment' : 'appointment', color: null, allDay: false, start, end,
      participantUserIds: i === 1 ? [me.json.id] : [], crewIds: [], reminderMinutes: [15],
    });
    expect(r.status).toBe(200);
  }
  for (const title of ['Betriebsversammlung', 'Messe Baufach', 'Inventur Lager']) {
    const next = new Date(`${day}T00:00:00`);
    next.setDate(next.getDate() + 1);
    expect((await apiCall(page, 'PUT', `/api/v1/calendar/events/${crypto.randomUUID()}`, {
      calendarId: firm.id, title, location: null, description: null, kind: 'other', color: null, allDay: true,
      start: `${day}T00:00:00`, end: `${iso(next)}T00:00:00`,
    })).status).toBe(200);
  }

  // Beide Kalender eingeblendet (frühere Tests blenden Kalender aus und wieder ein).
  for (const id of new Set([firm.id, customers.id])) expect((await apiCall(page, 'PUT', `/api/v1/calendar/preferences/${id}`, { hidden: false })).status).toBe(204);

  // Woche: alle fünf sichtbar (nebeneinander), Navigation „Kalender“ oben.
  await nav(page, 'Kalender').click();
  await expect(page).toHaveURL(/\/kalender/);
  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  for (const title of titles) await expect(page.locator('.sapMSinglePCAppointment').filter({ hasText: title }).first()).toBeVisible();
  await shot(page, 'web-kalender-woche');

  // 3 Tage ab Mittwoch.
  await page.getByRole('option', { name: '3 Tage', exact: true }).first().click();
  await expect(page).toHaveURL(/ansicht=dreitage/);
  await expect(page.locator('.sapMSinglePCAppointment').filter({ hasText: titles[0] }).first()).toBeVisible();

  // Monat: zu viele Einträge am Mittwoch, „weitere“ öffnet die Liste des Tages.
  await page.goto(`/kalender?ansicht=monat&datum=${day}`);
  const more = page.locator('.sapMSPCMonthDay .sapMLnk, .sapMSinglePCGrid .sapMLnk').filter({ hasText: /weitere|mehr|More/i }).first();
  await expect(more).toBeVisible();
  await shot(page, 'web-kalender-monat');
  await more.click();
  const popover = page.locator('.sapMPopover, .sapMDialog').filter({ hasText: 'Tagesansicht öffnen' }).last();
  for (const title of titles) await expect(popover.getByText(title, { exact: true })).toBeVisible();
  await shot(page, 'web-kalender-monat-weitere');
  await page.keyboard.press('Escape');

  // Ebenen: Baustellenplanung ein- und ausblenden (gilt auf allen Geräten).
  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  const layer = page.getByRole('checkbox', { name: 'Baustellenplanung' });
  await expect(layer).toBeVisible();
  await expect(page.getByRole('combobox', { name: /Welche Einsätze/ }).or(page.locator('.eoCalendarLayers .sapMSlt')).first()).toBeVisible();
  if (!(await layer.isChecked())) await layer.click();
  await shot(page, 'web-kalender-ebenen');
  await layer.click();
  await expect.poll(async () => (await apiCall<{ key: string; hidden: boolean }[]>(page, 'GET', '/api/v1/calendar/layers')).json
    .find((l) => l.key === 'planning')?.hidden).toBe(true);
  await layer.click();
  await expect.poll(async () => (await apiCall<{ key: string; hidden: boolean }[]>(page, 'GET', '/api/v1/calendar/layers')).json
    .find((l) => l.key === 'planning')?.hidden).toBe(false);

  // Suche.
  await page.getByPlaceholder('Termine suchen').fill('Musterhaus');
  await page.getByPlaceholder('Termine suchen').press('Enter');
  await expect(page.getByText(/Suchergebnisse für/)).toBeVisible();
  await expect(page.locator('.eoAgenda').getByText('Kundentermin Musterhaus', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Suche beenden' }).click();

  // Einladung: zusagen.
  await page.goto(`/kalender?ansicht=agenda&datum=${day}`);
  await page.locator('.eoAgenda').getByText('Baubesprechung Rohbau', { exact: true }).click();
  const edit = await dialog(page, 'Termin bearbeiten');
  await edit.getByRole('option', { name: /Zugesagt/ }).or(edit.getByRole('button', { name: /Zugesagt/ })).first().click();
  await expect(toast(page)).toContainText('Antwort gespeichert');
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
});
