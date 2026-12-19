import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, nav, onWeekday, setCalendarInvitations, signIn, toast } from './helpers';

async function dialog(page: Page, name: string | RegExp) {
  const d = page.getByRole('dialog', { name });
  await expect(d).toBeVisible();
  return d;
}

const shots = process.env['E2E_SHOT_DIR'];
async function shot(page: Page, name: string) {
  if (shots) await page.waitForTimeout(700).then(() => page.screenshot({ path: `${shots}/${name}.png` }));
  else if (process.env['SCREENSHOTS']) {
    await page.waitForTimeout(700);
    await page.screenshot({ path: `test-results/screenshots/${name}.png` });
    // Zusätzlich ins Protokoll (JPEG in Stücken), damit die Kalenderbilder ohne Artefakt-Download geprüft werden können.
    const data = (await page.screenshot({ type: 'jpeg', quality: 70 })).toString('base64');
    const parts = data.match(/.{1,60000}/g) ?? [];
    parts.forEach((part, i) => console.log(`SHOT|${name}|jpg|${i + 1}/${parts.length}|${part}`));
  }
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
  // Jeder Titel ist erreichbar: als Kachel oder in der Sammelkachel „+N“ (zu viele parallele Termine), immer mit vollem Text.
  for (const title of titles) await expect(page.locator(`.eoTg [aria-label*="${title}"]:visible`).first()).toBeVisible();
  // Kein Titel wird mitten im Wort umbrochen: jedes Wort steht in einem eigenen, nicht umbrechenden Block.
  const words = page.locator('.eoTgTile:not(.eoTgSingle):visible .eoTgWord');
  await expect(words.first()).toBeVisible();
  expect(await words.evaluateAll((els) => els.every((e) => getComputedStyle(e).whiteSpace === 'nowrap'))).toBe(true);
  await shot(page, 'web-kalender-woche');
  const moreTile = page.locator('.eoTgMore').first();
  if (await moreTile.count()) {
    await moreTile.click();
    await expect(page.locator('.sapMPopover, .sapMDialog').filter({ hasText: 'Tagesansicht öffnen' }).last()).toBeVisible();
    await page.keyboard.press('Escape');
  }

  // 3 Tage ab Mittwoch.
  await page.getByRole('option', { name: '3 Tage', exact: true }).first().click();
  await expect(page).toHaveURL(/ansicht=dreitage/);
  await expect(page.locator(`.eoTg [aria-label*="${titles[0]}"]:visible`).first()).toBeVisible();

  // Verschachtelung wie im Google Kalender (Donnerstag): lange Fahrt, darin kürzere Termine eingerückt darüber.
  const thursday = iso(new Date(new Date(`${day}T00:00:00`).getTime() + 86400_000));
  const nested: [string, string, string, string | null][] = [
    ['Fahrt Baustelle Nordring mit Materialanhänger', '08:09', '13:46', null],
    ['Estrichabnahme Bürogebäude Nordring', '09:00', '09:50', 'Nordring 8, Landshut'],
    ['Rückruf Statiker', '10:30', '10:45', null],
    ['Materialbestellung Fließestrich Bauabschnitt Nord', '11:00', '12:30', 'Lager Ergolding'],
  ];
  for (const [title, from, to, location] of nested) {
    expect((await apiCall(page, 'PUT', `/api/v1/calendar/events/${crypto.randomUUID()}`, {
      calendarId: firm.id, title, location, description: null, kind: 'appointment', color: null, allDay: false,
      start: `${thursday}T${from}:00`, end: `${thursday}T${to}:00`, participantUserIds: [], crewIds: [], reminderMinutes: [],
    })).status).toBe(200);
  }
  // Nur die eigenen Termine prüfen: Einsätze anderer Tests (z. B. Tagesbesetzung mit 08:30 am Folgetag, wenn der Lauf nach
  // Mitternacht deutscher Zeit startet) würden sonst zu Recht nebeneinander statt eingerückt stehen.
  const planningLayer = (hidden: boolean) => apiCall(page, 'PUT', '/api/v1/calendar/preferences/layer:planning', { hidden });
  expect((await planningLayer(true)).status).toBe(204);
  await page.goto(`/kalender?ansicht=dreitage&datum=${day}`);
  const fahrt = page.locator('.eoTgTile[aria-label^="Fahrt Baustelle Nordring"]');
  const abnahme = page.locator('.eoTgTile[aria-label^="Estrichabnahme Bürogebäude Nordring"]');
  await expect(fahrt).toBeVisible();
  await expect(abnahme).toHaveClass(/eoTgCascade/);
  const [outer, inner] = [await fahrt.boundingBox(), await abnahme.boundingBox()];
  expect(inner!.x).toBeGreaterThan(outer!.x + 6);
  expect(inner!.x + inner!.width).toBeGreaterThan(outer!.x + outer!.width - 4);
  // Kurzer Termin einzeilig „Titel, 10:30“.
  await expect(page.locator('.eoTgTile.eoTgSingle[aria-label^="Rückruf Statiker"] .eoTgOne')).toContainText('Rückruf Statiker, 10:30');
  await page.locator('.eoTgScroll').evaluate((el) => { el.scrollTop = 7 * 48; });
  await shot(page, 'web-kalender-verschachtelt-hell');
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.reload();
  await expect(fahrt).toBeVisible();
  await page.locator('.eoTgScroll').evaluate((el) => { el.scrollTop = 7 * 48; });
  await shot(page, 'web-kalender-verschachtelt-dunkel');
  await page.emulateMedia({ colorScheme: 'light' });
  expect((await planningLayer(false)).status).toBe(204);

  // Monat: zu viele Einträge am Mittwoch, „weitere“ öffnet die Liste des Tages.
  await page.goto(`/kalender?ansicht=monat&datum=${day}`);
  const links = page.locator('.sapMSPCMonthDay .sapMLnk, .sapMSinglePCGrid .sapMLnk').filter({ hasText: /weitere|mehr|More/i });
  await expect(links.first()).toBeVisible();
  await shot(page, 'web-kalender-monat');
  // Andere Tests legen an anderen Tagen ebenfalls Termine an: den „weitere“-Link des Mittwochs suchen.
  const popover = page.locator('.sapMPopover, .sapMDialog').filter({ hasText: 'Tagesansicht öffnen' }).last();
  let found = false;
  for (let i = 0; i < await links.count() && !found; i++) {
    await links.nth(i).click();
    await expect(popover).toBeVisible();
    found = await popover.getByText(titles[0], { exact: true }).isVisible();
    if (!found) { await page.keyboard.press('Escape'); await expect(popover).toBeHidden(); }
  }
  expect(found).toBe(true);
  for (const title of titles) await expect(popover.getByText(title, { exact: true })).toBeVisible();
  await shot(page, 'web-kalender-monat-weitere');
  await page.keyboard.press('Escape');

  // Planung: Baustellenplanung per Schalter ein- und ausblenden (gilt auf allen Geräten), Optionen nur bei eingeschalteter Ebene.
  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  const layer = page.getByRole('switch', { name: 'Baustellenplanung' });
  await expect(layer).toBeVisible();
  if (!(await layer.isChecked())) await layer.click();
  await expect(page.getByRole('combobox', { name: /Welche Einsätze/ }).or(page.locator('.eoCalendarLayers .sapMSlt')).first()).toBeVisible();
  await shot(page, 'web-kalender-ebenen');
  await layer.click();
  await expect.poll(async () => (await apiCall<{ key: string; hidden: boolean }[]>(page, 'GET', '/api/v1/calendar/layers')).json
    .find((l) => l.key === 'planning')?.hidden).toBe(true);
  await expect(page.locator('.eoCalendarLayers .sapMSlt')).toHaveCount(0);
  await layer.click();
  await expect.poll(async () => (await apiCall<{ key: string; hidden: boolean }[]>(page, 'GET', '/api/v1/calendar/layers')).json
    .find((l) => l.key === 'planning')?.hidden).toBe(false);

  // Suche.
  await page.getByPlaceholder('Termine suchen').fill('Musterhaus');
  await page.getByPlaceholder('Termine suchen').press('Enter');
  await expect(page.getByText(/Suchergebnisse für/)).toBeVisible();
  await expect(page.locator('.eoAgenda').getByText('Kundentermin Musterhaus', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Suche beenden' }).click();

  // Einladung: zusagen (nur mit eingeschalteten Einladungen und Zusagen; ab Werk aus).
  await setCalendarInvitations(page, true);
  await page.goto(`/kalender?ansicht=agenda&datum=${day}`);
  await page.locator('.eoAgenda').getByText('Baubesprechung Rohbau', { exact: true }).click();
  await page.locator('.eoEventPopover').getByRole('button', { name: 'Bearbeiten' }).click();
  const edit = await dialog(page, 'Termin bearbeiten');
  // Wer den Termin selbst angelegt hat, ist bereits zugesagt: erst „Vielleicht“, dann wieder „Zugesagt“.
  for (const answer of [/Vielleicht/, /Zugesagt/]) {
    await edit.getByRole('option', { name: answer }).or(edit.getByRole('button', { name: answer })).first().click();
    await expect(toast(page)).toContainText('Antwort gespeichert');
  }
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
  await setCalendarInvitations(page, false);
});

test('Kalender: gleichzeitige Termine überlappen wie bei Google, rechte Kachel oben, Zeigen holt nach vorn, Klick trifft die sichtbare', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  // Freitag in drei Wochen: frei von Terminen anderer Tests.
  const friday = new Date();
  friday.setDate(friday.getDate() - ((friday.getDay() + 6) % 7) + 21 + 4);
  const day = iso(friday);
  const calendars = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/calendar/calendars');
  const firm = calendars.json.find((c) => c.name === 'Firmenkalender')!;
  expect((await apiCall(page, 'PUT', `/api/v1/calendar/preferences/${firm.id}`, { hidden: false })).status).toBe(204);
  // Reste früherer Läufe gegen dieselbe Datenbank entfernen.
  const old = await apiCall<{ eventId: string; title: string }[]>(page, 'GET', `/api/v1/calendar/events?from=${day}&to=${day}`);
  for (const e of old.json.filter((x) => x.title.startsWith('Überlappung'))) await apiCall(page, 'DELETE', `/api/v1/calendar/events/${e.eventId}`);
  // Eindeutig je Lauf (wiederholte Läufe gegen dieselbe Datenbank).
  const run = Date.now().toString(36).slice(-4);
  const titles = ['Baubesprechung', 'Aufmaß', 'Lieferung'].map((t) => `Überlappung ${t} ${run}`);
  for (const [i, title] of titles.entries()) {
    expect((await apiCall(page, 'PUT', `/api/v1/calendar/events/${crypto.randomUUID()}`, {
      calendarId: firm.id, title, location: null, description: null, kind: 'appointment', color: null, allDay: false,
      start: `${day}T08:${pad(i * 10)}:00`, end: `${day}T10:00:00`, participantUserIds: [], crewIds: [], reminderMinutes: [],
    })).status).toBe(200);
  }
  await page.goto(`/kalender?ansicht=woche&datum=${day}`);
  const tiles = titles.map((t) => page.locator(`.eoTgTile[aria-label^="${t}"]`));
  for (const tile of tiles) await expect(tile).toBeVisible({ timeout: 30_000 });
  await expect(page.locator('.eoTgMore:visible')).toHaveCount(0);
  const boxes = await Promise.all(tiles.map((t) => t.boundingBox()));
  const column = (await page.locator('.eoTgCol').nth(4).boundingBox())!;
  // Nebeneinander versetzt, aber breiter als ein Drittel der Spalte: die linke reicht unter die rechte.
  expect(boxes[1]!.x).toBeGreaterThan(boxes[0]!.x + 10);
  expect(boxes[2]!.x).toBeGreaterThan(boxes[1]!.x + 10);
  expect(boxes[0]!.width).toBeGreaterThan(column.width / 3 + 8);
  expect(boxes[0]!.x + boxes[0]!.width).toBeGreaterThan(boxes[1]!.x + 8);
  expect(boxes[2]!.x + boxes[2]!.width).toBeLessThanOrEqual(column.x + column.width + 1);
  // Weiter rechts liegt oben, heller Rand zur Abgrenzung.
  const z = await Promise.all(tiles.map((t) => t.evaluate((el) => Number(getComputedStyle(el).zIndex))));
  expect(z[0]).toBeLessThan(z[1]);
  expect(z[1]).toBeLessThan(z[2]);
  await expect(tiles[1]).toHaveClass(/eoTgOverlap/);
  // Ein Klick in den sichtbaren Teil trifft die sichtbare Kachel (hier die linke, nicht die darüberliegende).
  const hit = await page.evaluate(([x, y]) => document.elementFromPoint(x, y)?.closest('.eoTgTile')?.getAttribute('aria-label') ?? '',
    [boxes[0]!.x + 6, boxes[0]!.y + 20]);
  expect(hit).toContain(titles[0]);
  // Zeigen holt die Kachel nach vorn.
  await page.mouse.move(boxes[0]!.x + 6, boxes[0]!.y + 20);
  await expect.poll(() => tiles[0].evaluate((el) => Number(getComputedStyle(el).zIndex))).toBeGreaterThan(z[2]);
  await page.mouse.click(boxes[0]!.x + 6, boxes[0]!.y + 20);
  await page.locator('.eoEventPopover').getByRole('button', { name: 'Bearbeiten' }).click();
  const edit = await dialog(page, 'Termin bearbeiten');
  await expect(edit.getByRole('textbox', { name: 'Titel' })).toHaveValue(titles[0]);
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
  // Tagesansicht: dieselbe Überlappung.
  await page.goto(`/kalender?ansicht=tag&datum=${day}`);
  await expect(tiles[2]).toBeVisible({ timeout: 30_000 });
  const wide = await Promise.all(tiles.map((t) => t.boundingBox()));
  expect(wide[0]!.x + wide[0]!.width).toBeGreaterThan(wide[1]!.x + 8);
});

test('Kalender: Seitenleiste einklappen (bleibt gemerkt), Telefonbreite mit Terminübersicht, Overlay, Knopf „+“ und Vollbild', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const calendars = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/calendar/calendars');
  const firm = calendars.json.find((c) => c.name === 'Firmenkalender')!;
  expect((await apiCall(page, 'PUT', `/api/v1/calendar/preferences/${firm.id}`, { hidden: false })).status).toBe(204);
  const tomorrow = new Date();
  tomorrow.setDate(tomorrow.getDate() + 1);
  const title = `Aufmaß Telefon ${Date.now().toString(36).slice(-4)}`;
  expect((await apiCall(page, 'PUT', `/api/v1/calendar/events/${crypto.randomUUID()}`, {
    calendarId: firm.id, title, location: 'Musterweg 3, Landshut', description: null, kind: 'appointment', color: null, allDay: false,
    start: `${iso(tomorrow)}T10:00:00`, end: `${iso(tomorrow)}T11:00:00`, participantUserIds: [], crewIds: [], reminderMinutes: [],
  })).status).toBe(200);

  // Desktop: Seitenleiste mit großem Knopf, kleinem Monat (KW, heute markiert) und schlichten Abschnitten, etwa 256 px breit.
  await page.goto('/kalender?ansicht=woche');
  const side = page.locator('.eoCalendarSide');
  await expect(side).toBeVisible({ timeout: 30_000 });
  await expect(side.getByRole('button', { name: 'Neuer Termin' })).toBeVisible();
  await expect(side.locator('.eoMiniCalendar .sapUiCalWeekNum').first()).toBeVisible();
  await expect(side.locator('.eoMiniCalendar .sapUiCalItemNow')).toBeVisible();
  for (const name of ['Meine Kalender', 'Weitere Kalender', 'Kategorien', 'Planung']) await expect(side.getByRole('heading', { name, exact: true })).toHaveCount(1);
  const width = (await side.boundingBox())!.width;
  expect(width).toBeGreaterThanOrEqual(248);
  expect(width).toBeLessThanOrEqual(264);
  await shot(page, 'web-kalender-seitenleiste');

  // Einklappen über den Knopf im Kopf; der Zustand bleibt nach dem Neuladen erhalten.
  await page.getByRole('button', { name: 'Seitenleiste einklappen' }).click();
  await expect(side).toBeHidden();
  await page.reload();
  await expect(page.locator('.eoTg')).toBeVisible({ timeout: 30_000 });
  await expect(side).toBeHidden();
  await page.getByRole('button', { name: 'Seitenleiste ausklappen' }).click();
  await expect(side).toBeVisible();
  await page.reload();
  await expect(side).toBeVisible({ timeout: 30_000 });

  // Telefon: Terminübersicht als Start, Seitenleiste eingeklappt, kein waagerechter Bildlauf, Knopf „+“.
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/kalender');
  const agenda = page.locator('.eoAgenda');
  await expect(agenda.getByText(title, { exact: true })).toBeVisible({ timeout: 30_000 });
  await expect(side).toBeHidden();
  await expect(page.locator('.eoTg')).toBeHidden();
  await expect(page.locator('[id$="modeSelectPhone"]')).toBeVisible();
  await expect(page.locator('[id$="modeButtons"]')).toBeHidden();
  const fab = page.locator('.eoCalFab');
  await expect(fab).toBeVisible();
  expect(await page.evaluate(() => document.scrollingElement!.scrollWidth)).toBeLessThanOrEqual(390);
  await shot(page, 'web-kalender-telefon');

  // Seitenleiste als Overlay: Tippen daneben schließt sie.
  await page.getByRole('button', { name: 'Seitenleiste ausklappen' }).click();
  await expect(side).toBeVisible();
  const scrim = page.locator('.eoCalScrim');
  await expect(scrim).toBeVisible();
  const area = (await scrim.boundingBox())!;
  await page.mouse.click(area.x + area.width - 8, area.y + area.height / 2);
  await expect(side).toBeHidden();

  // Termin antippen: Einzelheiten im Vollbild.
  await agenda.getByText(title, { exact: true }).click();
  const sheet = page.locator('.eoEventSheet');
  await expect(sheet).toBeVisible();
  await expect(sheet.getByText('Musterweg 3, Landshut')).toBeVisible();
  expect(Math.round((await sheet.boundingBox())!.width)).toBe(390);
  await shot(page, 'web-kalender-telefon-termin');
  await sheet.getByRole('button', { name: 'Schließen' }).click();
  await expect(sheet).toBeHidden();

  // „+“ öffnet den neuen Termin.
  await fab.click();
  const form = await dialog(page, 'Neuer Termin');
  await form.getByRole('button', { name: 'Abbrechen' }).click();
  await expect(form).toBeHidden();

  // Woche nur, wenn ausdrücklich gewählt (Auswahl im Kopf).
  await page.locator('[id$="modeSelectPhone"]').click();
  await page.getByRole('option', { name: 'Woche', exact: true }).filter({ visible: true }).click();
  await expect(page).toHaveURL(/ansicht=woche/);
  await expect(page.locator('.eoTg')).toBeVisible();
  expect(await page.evaluate(() => document.scrollingElement!.scrollWidth)).toBeLessThanOrEqual(390);
});
