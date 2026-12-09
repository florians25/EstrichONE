import { expect, test } from '@playwright/test';
import { adminPassword, signIn } from './helpers';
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
    // „Drucken“ steht je nach Breite direkt in der Leiste oder unter „Zusätzliche Optionen“.
    const print = page.getByRole('button', { name: 'Drucken' });
    const entry = page.getByRole('menuitem', { name: item });
    await expect(async () => {
      if (!(await entry.isVisible())) {
        if (!(await print.isVisible())) await page.getByRole('toolbar', { name: 'Aktionen' }).getByRole('button', { name: 'Zusätzliche Optionen' }).click();
        await print.click({ timeout: 3000 });
      }
      await expect(entry).toBeVisible({ timeout: 3000 });
    }).toPass({ timeout: 45_000 });
    const download = page.waitForEvent('download');
    // Das Menü wird im Überlaufbereich laufend neu positioniert; das Klickereignis direkt am Eintrag auslösen.
    await entry.dispatchEvent('click');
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
