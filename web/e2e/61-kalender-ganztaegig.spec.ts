import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, layoutIssues, signIn } from './helpers';

/** Ganztägige Leiste der Wochenansicht: durchlaufende Balken, aufklappen, ziehen, Klick in eine freie Stelle. */
const monday = '2027-03-01';
const add = (day: string, n: number) => {
  const [y, m, d] = day.split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, d + n)).toISOString().slice(0, 10);
};

test('Kalender: ganztägige Termine in der Woche aufklappen, verschieben und per Klick anlegen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const calendars = await apiCall<{ id: string; kind: string; canEdit: boolean }[]>(page, 'GET', '/api/v1/calendar/calendars');
  const calendar = calendars.json.find((c) => c.canEdit && c.kind === 'company') ?? calendars.json.find((c) => c.canEdit)!;
  expect((await apiCall(page, 'PUT', `/api/v1/calendar/preferences/${calendar.id}`, { hidden: false })).status).toBe(204);
  const create = async (title: string, from: number, to: number) => {
    const id = crypto.randomUUID();
    const r = await apiCall(page, 'PUT', `/api/v1/calendar/events/${id}`, {
      calendarId: calendar.id, title, location: null, description: null, kind: 'other', color: null, allDay: true,
      start: `${add(monday, from)}T00:00:00`, end: `${add(monday, to + 1)}T00:00:00`, participantUserIds: [], crewIds: [], reminderMinutes: [],
    });
    expect(r.status).toBe(200);
    return id;
  };
  await create('Messe Ganztag', -3, 2);
  const moved = await create('Inventur Ganztag', 1, 1);
  for (const title of ['Schulung Ganztag', 'Urlaub Ganztag', 'Prüfung Ganztag']) await create(title, 1, 1);

  await page.goto(`/kalender?ansicht=woche&datum=${monday}`);
  const band = page.locator('.eoTgAllDay:visible');
  await expect(band.getByText('Ganztägig', { exact: true })).toBeVisible();
  const fair = band.locator('.eoTgBar[aria-label^="Messe Ganztag"]');
  await expect(fair).toHaveClass(/eoTgBefore/);
  await expect(fair).not.toHaveClass(/eoTgAfter/);
  await expect(fair).toHaveAttribute('aria-label', /26\.02\. bis .*03\.03\., ganztägig/);

  // Zugeklappt: „+N“ am vollen Tag, aufgeklappt stehen alle Termine da; die Wahl bleibt nach dem Neuladen.
  await expect(band.locator('.eoTgBandMore')).toHaveText('+3 weitere');
  await band.getByRole('button', { name: 'Alle ganztägigen Termine zeigen' }).click();
  await expect(band.locator('.eoTgBandMore')).toHaveCount(0);
  await expect(band.locator('.eoTgBar[aria-label*="Ganztag"]')).toHaveCount(5);
  await page.reload();
  await expect(band.locator('.eoTgBar[aria-label*="Ganztag"]')).toHaveCount(5);

  // Leiste und Raster liegen genau übereinander, auch mit Rollbalken.
  const edges = (selector: string) => page.locator(selector).evaluateAll((els) => els.map((e) => Math.round(e.getBoundingClientRect().left)));
  const [cells, columns] = [await edges('.eoTgBandDay:visible'), await edges('.eoTgCol:visible')];
  expect(cells).toHaveLength(7);
  cells.forEach((left, i) => expect(Math.abs(left - columns[i])).toBeLessThanOrEqual(1));

  // Ziehen um zwei Tage; Escape bricht ab und setzt den Balken zurück.
  const bar = band.locator('.eoTgBar[aria-label^="Inventur Ganztag"]');
  const width = (await page.locator('.eoTgBandDay:visible').first().boundingBox())!.width;
  const drag = async () => {
    const box = (await bar.boundingBox())!;
    await page.mouse.move(box.x + 20, box.y + 8);
    await page.mouse.down();
    await page.mouse.move(box.x + 20 + width, box.y + 8, { steps: 4 });
    await page.mouse.move(box.x + 20 + 2 * width, box.y + 8, { steps: 4 });
    return box.x;
  };
  const before = await drag();
  await page.keyboard.press('Escape');
  await page.mouse.up();
  await expect.poll(async () => Math.abs((await bar.boundingBox())!.x - before)).toBeLessThan(2);
  await drag();
  await page.mouse.up();
  await expect(page.locator('.eoToast').filter({ hasText: 'verschoben' })).toBeVisible();
  const event = await apiCall<{ start: string; end: string; allDay: boolean }>(page, 'GET', `/api/v1/calendar/events/${moved}`);
  expect(event.json.allDay).toBe(true);
  expect(event.json.start.slice(0, 10)).toBe(add(monday, 3));
  expect(event.json.end.slice(0, 10)).toBe(add(monday, 4));

  // Klick in eine freie Stelle: ganztägiger Termin an diesem Tag.
  await page.locator('.eoTgBandDay:visible').nth(5).click();
  await expect(page.getByRole('checkbox', { name: 'Ganztägig' })).toBeChecked();
  await expect(page.locator('.eoTgBandDraft')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.locator('.eoTgBandDraft')).toHaveCount(0);

  // Schmales Fenster (1280 px bei 150 %): lange Titel werden gekürzt, nichts ist abgeschnitten.
  await page.setViewportSize({ width: 853, height: 480 });
  await page.goto(`/kalender?ansicht=woche&datum=${monday}`);
  await expect(band.locator('.eoTgBar').first()).toBeVisible();
  expect(await layoutIssues(page)).toEqual([]);
});
