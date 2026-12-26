import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, cockpitMenu, nav, signIn, toast } from './helpers';

test.describe.configure({ mode: 'serial' });

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
function monday(): string {
  const d = new Date();
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7));
  return iso(d);
}

test('Disponenten-Cockpit: Raster, Verschieben per Ziehen mit Rückgängig, Schnellansicht, Tagesbesetzung, Konflikte, Freigabe, Legende', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  // Werktags entsteht der Konflikt durch die Krankmeldung aus 07 am heutigen Einsatztag. Am Wochenende liegt sie außerhalb
  // der Woche: dann Anna Admin am Montag abwesend eintragen (Einsatz „Randdämmung stellen“ aus 03).
  let absence = '';
  if ([0, 6].includes(new Date().getDay())) {
    const users = await apiCall<{ id: string; displayName: string }[]>(page, 'GET', '/api/v1/directory/users');
    absence = `/api/v1/planning/absences/${crypto.randomUUID()}`;
    const anna = users.json.find((u) => u.displayName === 'Anna Admin')!;
    expect((await apiCall(page, 'PUT', absence, { userId: anna.id, from: monday(), to: monday(), kind: 'other' })).status).toBe(200);
  }
  await nav(page, 'Planungs-Cockpit').click();
  await expect(page.locator('.eoCkPageTitle')).toHaveText('Planungs-Cockpit');
  // Das Cockpit öffnet mit der Zeitachse des Tages.
  await expect(page.locator('.eoCkTimeline')).toBeVisible();
  await page.goto(`/planung/cockpit?ansicht=week&datum=${monday()}`);
  const row = page.locator('.eoCkRow').filter({ has: page.locator('.eoCkLaneName', { hasText: 'Kolonne Admin' }) });
  const card = row.locator('.eoCkCard').first();
  await expect(card).toBeVisible();
  const title = (await card.locator('.eoCkTitle').textContent()) ?? '';
  const cells = row.locator('.eoCkCell');
  const from = await cells.evaluateAll((list, el) => list.findIndex((c) => c.contains(el as Node)), await card.elementHandle());
  const target = cells.nth(from === 0 ? 1 : 0);
  const source = cells.nth(from);
  const before = await source.locator('.eoCkCard').count();

  // Ziehen auf einen anderen Tag: optimistisch sofort dort, Strg+Z holt es zurück.
  await card.dragTo(target, { targetPosition: { x: 20, y: 60 } });
  await expect(toast(page)).toContainText('Kolonne Admin');
  await expect(target.locator('.eoCkCard', { hasText: title }).first()).toBeVisible();
  await expect(source.locator('.eoCkCard')).toHaveCount(before - 1);
  await page.evaluate(() => (document.activeElement as HTMLElement | null)?.blur());
  await page.keyboard.press('Control+z');
  await expect(source.locator('.eoCkCard')).toHaveCount(before);

  // Klick auf einen Einsatz: Schnellansicht mit Details und Aktionen.
  await source.locator('.eoCkCard', { hasText: title }).first().click();
  const quick = page.locator('.eoCkQv');
  await expect(quick).toBeVisible();
  await expect(quick.locator('.eoCkQvTitle')).toHaveText(title);
  await expect(quick).toContainText('Kontakt');
  await expect(page.locator('.eoCkQvPopover').getByRole('button', { name: 'Bearbeiten' })).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(quick).toBeHidden();
  const tueCell = cells.nth(1);

  // Kontextmenü der Zelle: Tagesbesetzung.
  await tueCell.click({ button: 'right', position: { x: 10, y: 10 } });
  await page.getByRole('menuitem', { name: /Tagesbesetzung bearbeiten/ }).click();
  const roster = page.getByRole('dialog', { name: /Tagesbesetzung Kolonne Admin/ });
  await expect(roster).toBeVisible();
  await roster.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Tagesbesetzung');

  // Konflikte im Zeitraum und Freigabe.
  await page.locator('.eoCkActions').getByRole('button', { name: /^\d+ Konflikte?$/ }).click();
  await expect(page.getByRole('dialog', { name: 'Konflikte im Zeitraum' })).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: 'Schließen' }).click();
  if (absence) expect((await apiCall(page, 'DELETE', absence)).status).toBeLessThan(300);
  await page.locator('.eoCkActions').getByRole('button', { name: /freigeben/ }).click();
  const release = page.getByRole('dialog', { name: 'Plan freigeben' });
  await release.getByRole('button', { name: 'Freigeben' }).click();
  await expect(toast(page)).toContainText('Plan freigegeben');

  // Legende und Bedienungshilfe (Taste ?).
  // Legende unter „Mehr“.
  await cockpitMenu(page, 'Legende');
  await expect(page.locator('.eoCkLegend')).toContainText('Terminarten');
  await page.keyboard.press('Escape');
  await page.evaluate(() => (document.activeElement as HTMLElement | null)?.blur());
  await page.keyboard.press('?');
  const help = page.getByRole('dialog', { name: 'Bedienung des Cockpits' });
  await expect(help).toContainText('Strg');
  await help.getByRole('button', { name: 'Schließen' }).click();

  // Wochenende: standardmäßig Mo–Fr, Umschalter unter „Mehr“, „Darstellung“ blendet Sa/So ein (Taste W ebenso).
  const heads = page.locator('.eoCkHead .eoCkDayHead');
  expect(await heads.count()).toBeLessThan(7);
  await expect(heads.first()).toContainText('Mo');
  await cockpitMenu(page, 'Darstellung');
  const weekend = page.locator('.eoCkOpt', { hasText: 'Wochenende anzeigen' }).locator('.sapMSwt');
  await weekend.click();
  await expect(heads).toHaveCount(7);

  // Kompakte Karten bleiben bedienbar.
  const compact = page.locator('.eoCkOpt', { hasText: 'Kompakte Karten' }).locator('.sapMSwt');
  await compact.click();
  await expect(page.locator('.eoCkCard.eoCkCompact').first()).toBeVisible();
  await compact.click();
  await expect(page.locator('.eoCkCard.eoCkCompact')).toHaveCount(0);
  await page.keyboard.press('Escape');
  await page.evaluate(() => (document.activeElement as HTMLElement | null)?.blur());
  await page.keyboard.press('w');
  await expect(async () => expect(await heads.count()).toBeLessThan(7)).toPass({ timeout: 10_000 });

  // Tagesansicht: Zeitachse, umschaltbar auf große Karten.
  await page.getByRole('option', { name: 'Tag', exact: true }).click();
  await expect(page).toHaveURL(/ansicht=day/);
  await expect(page.locator('.eoCkTimeline')).toBeVisible();
  await cockpitMenu(page, 'Darstellung');
  const big = page.locator('.eoCkOpt', { hasText: 'Große Karten' }).locator('.sapMSwt');
  await big.click();
  await expect(page.locator('.eoCkBoard')).toBeVisible();
  await big.click();
  await expect(page.locator('.eoCkTimeline')).toBeVisible();
});

test('Zeitachse: freien Bereich anklicken, Baustelle und Person aufnehmen und ablegen, auf einen anderen Wochentag ziehen, alles ohne waagerechten Bildlauf', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const crew = crypto.randomUUID();
  // Eigene Namen je Lauf, damit der Test auch auf vorhandenen Daten eindeutig ist.
  const mark = `Klick${crew.slice(0, 4)}`;
  expect((await apiCall(page, 'PUT', `/api/v1/planning/crews/${crew}`, { name: `Kolonne ${mark}`, memberUserIds: [], color: '#2F80ED' })).status).toBe(200);
  for (const title of [`Halle ${mark}`, `Wohnhaus ${mark}`]) {
    expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: crypto.randomUUID(), title, street: 'Werkstraße 7', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  }
  // Mittwoch der übernächsten Woche: noch leer.
  const d = new Date(`${monday()}T12:00:00`);
  d.setDate(d.getDate() + 16);
  const day = iso(d);
  await page.goto(`/planung/cockpit?ansicht=day&datum=${day}`);
  const track = page.locator(`.eoCkTrack[data-crew="${crew}"]`);
  await expect(track).toBeVisible({ timeout: 30_000 });
  expect(await page.locator('.eoCkScroll').evaluate((e) => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(1);

  // Klick in den freien Bereich: Baustelle aus der Liste, sofort zur Tagesarbeitszeit geplant.
  await track.click({ position: { x: 200, y: 20 } });
  const choose = page.getByRole('dialog', { name: 'Baustelle einplanen' });
  await choose.getByPlaceholder(/suchen/).fill(`Halle ${mark}`);
  await choose.getByText(`Halle ${mark}`, { exact: true }).click();
  const card = track.locator('.eoCkCard', { hasText: `Halle ${mark}` });
  await expect(card).toBeVisible({ timeout: 30_000 });
  await expect(card).toContainText('06:30 bis 15:00');

  // Person anklicken, dann den Einsatz: nur dort eingeteilt.
  await page.locator('.eoCkTimelineFree .eoCkChipFree').first().click();
  await expect(page.locator('.eoCkPickBar')).toBeVisible();
  await card.click({ position: { x: 150, y: 12 } });
  await expect(card.locator('.eoCkTeam .eoCkChip')).toHaveCount(1, { timeout: 30_000 });
  await expect(page.locator('.eoCkPickBar')).toHaveCount(0);

  // Escape legt eine aufgenommene Baustelle zurück.
  const site = page.locator('.eoCkBl:not(.eoDragGhostCard)', { hasText: `Wohnhaus ${mark}` });
  await site.click();
  await expect(site).toHaveClass(/eoCkPicked/);
  await page.keyboard.press('Escape');
  await expect(page.locator('.eoCkBl.eoCkPicked')).toHaveCount(0);

  // Einsatz auf den Donnerstag ziehen und zurückholen.
  const tab = page.locator('.eoCkDayTab').nth(3);
  await card.dragTo(tab, { sourcePosition: { x: 200, y: 12 } });
  await expect(card).toHaveCount(0, { timeout: 30_000 });
  await tab.click();
  await expect(track.locator('.eoCkCard', { hasText: `Halle ${mark}` })).toContainText('06:30 bis 15:00', { timeout: 30_000 });
  await page.keyboard.press('Control+z');
  await expect(track.locator('.eoCkCard')).toHaveCount(0, { timeout: 30_000 });
});
