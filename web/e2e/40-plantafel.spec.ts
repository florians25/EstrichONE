import { expect, test } from '@playwright/test';
import { adminPassword, cockpitMenu, signIn } from './helpers';
import { fetchPdfText } from './pdfText';

// Planungsausdrucke als Plantafel: Drucken im Cockpit (Woche A4 und A3, Mitarbeiteransicht, Tageseinteilung).
test.describe.configure({ mode: 'serial' });

const iso = (d: Date) => d.toISOString().slice(0, 10);
function monday(): string {
  const d = new Date(`${new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date())}T12:00:00Z`);
  d.setUTCDate(d.getUTCDate() - ((d.getUTCDay() + 6) % 7));
  return iso(d);
}

test('Plantafel: Drucken im Cockpit als Woche A4 und A3, Mitarbeiteransicht und Tageseinteilung', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/planung/cockpit?ansicht=week&datum=${monday()}`);
  await expect(page.locator('.eoCkPageTitle')).toHaveText('Planungs-Cockpit');

  for (const [item, file] of [['Plantafel Woche A3 (PDF)', /^Kolonnenplan \d{4}-\d{2}-\d{2}\.pdf$/], ['Tageseinteilung (PDF)', /^Tageseinteilung \d{4}-\d{2}-\d{2}\.pdf$/]] as const) {
    const download = page.waitForEvent('download');
    await cockpitMenu(page, 'Drucken', item);
    expect((await download).suggestedFilename()).toMatch(file);
  }

  const week = await fetchPdfText(page, `/api/v1/planning/print.pdf?mode=week&from=${monday()}&rows=crews&format=a3`);
  for (const expected of ['Plantafel KW', 'Kolonne', 'Mo', 'Fr', 'Stand', 'Legende', 'EST', 'Estrich', 'Abwesend']) {
    expect(week).toContain(expected);
  }

  const people = await fetchPdfText(page, `/api/v1/planning/print.pdf?mode=week&from=${monday()}&rows=people`);
  expect(people).toContain('Mitarbeiter');
  expect(people).toContain('Legende');
});
