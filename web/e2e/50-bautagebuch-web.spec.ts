import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, openSection, signIn, toast } from './helpers';
import { fetchPdfText } from './pdfText';

// Web-Bautagebuch als eigener Abschnitt der Bauakte: Übersicht als Tabelle mit Filtern, Tag im Fenster mit allen Angaben,
// Ergänzen durch Büro und Bauleitung im selben Fenster (Personal mit Stunden, Leistungen, Anordnungen), Prüfvermerk, Bericht. Dazu die Einstellungen
// des Tagesberichts unter Verwaltung › Stammdaten (Felder der App-Erfassung, Textbausteine, Zusatzangaben im Web).
test.describe.configure({ mode: 'serial' });

const ids = { akte: crypto.randomUUID() };
const title = 'Reihenhaus Bautagebuch Web E2E';
const day = new Date(Date.now() - 86_400_000).toISOString().slice(0, 10);
const earlier = new Date(Date.now() - 3 * 86_400_000).toISOString().slice(0, 10);

async function shot(page: Page, name: string, file?: string) {
  if (file && process.env['SHOT_DIR']) await page.screenshot({ path: `${process.env['SHOT_DIR']}/${file}` });
  if (!process.env['SCREENSHOTS']) return;
  await page.waitForTimeout(800);
  await page.screenshot({ path: `test-results/screenshots/${name}.png` });
}

test('Stammdaten › Tagesbericht: Felder, Bezeichnungen, Textbausteine und Zusatzangaben im Web', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/forms/bautagebuch/daily-report', {})).status).toBe(200);
  const initial = await apiCall<{ isDefault: boolean; phrases: string[] }>(page, 'GET', '/api/v1/forms/bautagebuch/daily-report');
  expect(initial.json.isDefault).toBe(true);
  expect(initial.json.phrases).toContain('Folie verlegt');

  await page.goto('/verwaltung/stammdaten?bereich=tagesbericht');
  const fields = page.locator('[id$=dailyReportFields]');
  await expect(fields).toContainText('Was wurde gemacht?');
  await expect(fields).toContainText('Personal und Stunden');
  // Behinderungen in der App abfragen, als Pflicht, mit eigener Bezeichnung.
  const hindrances = fields.getByRole('row').filter({ hasText: 'Behinderungen' }).first();
  await hindrances.getByRole('checkbox').nth(0).click();
  await hindrances.getByRole('checkbox').nth(1).click();
  await hindrances.locator('input[type=text], input:not([type])').first().fill('Gab es Behinderungen?');
  // Textbaustein anlegen und nach oben schieben.
  await page.locator('[id$=dailyPhraseAdd]').click();
  const add = page.getByRole('dialog', { name: 'Textbaustein hinzufügen' });
  await add.locator('input').first().fill('Fugen geschnitten');
  await add.getByRole('button', { name: 'Hinzufügen' }).click();
  const phrases = page.locator('[id$=dailyReportPhrases]');
  const added = phrases.getByRole('row').filter({ has: page.locator('input[value="Fugen geschnitten"]') });
  await expect(added).toHaveCount(1);
  await added.getByRole('button', { name: 'Fugen geschnitten nach oben' }).click();
  await shot(page, 'tagesbericht-stammdaten', 'tagesbericht-stammdaten.png');
  await page.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Tagesbericht gespeichert');

  const saved = await apiCall<{ isDefault: boolean; phrases: string[]; fields: { key: string; visible: boolean; required: boolean; label: string }[] }>(
    page, 'GET', '/api/v1/forms/bautagebuch/daily-report');
  expect(saved.json.isDefault).toBe(false);
  expect(saved.json.phrases.indexOf('Fugen geschnitten')).toBe(saved.json.phrases.length - 2);
  expect(saved.json.fields.find((f) => f.key === 'hindrances')).toMatchObject({ visible: true, required: true, label: 'Gab es Behinderungen?' });
  // Die Apps erhalten die Einstellung mit dem Formular „Bautagebuch“.
  const schema = await apiCall<{ dailyReport: { phrases: string[] } }>(page, 'GET', '/api/v1/forms/bautagebuch');
  expect(schema.json.dailyReport.phrases).toContain('Fugen geschnitten');
});

test('Bautagebuch: eigener Abschnitt mit Übersicht, Filtern und Tagesbericht nach den Stammdaten', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: ids.akte, title, street: 'Am Anger 3', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  const pushed = await apiCall<{ results: { status: string }[] }>(page, 'POST', '/api/v1/sync/push', { operations: [
    { opId: crypto.randomUUID(), type: 'diary.create', entityId: crypto.randomUUID(), baseVersion: null, payload: {
      bauakteId: ids.akte, day: earlier, text: 'Dämmung und Randstreifen im EG verlegt.', openTasks: 'Folie im OG.',
      staff: [{ name: 'Lena Beispiel', hours: 7.5 }] } },
    { opId: crypto.randomUUID(), type: 'diary.create', entityId: crypto.randomUUID(), baseVersion: null, payload: {
      bauakteId: ids.akte, day, text: 'Zementestrich im EG eingebracht, 65 mm.', openTasks: 'OG vorbereiten, Fenster schließen lassen.',
      hindrances: 'Zufahrt bis 9 Uhr gesperrt.', values: { besenrein: true } } },
  ] });
  expect(pushed.json.results.map((r) => r.status)).toEqual(['applied', 'applied']);

  await page.goto(`/bauakten/${ids.akte}`);
  await expect(page.getByRole('heading', { name: title })).toBeVisible();
  await openSection(page, 'Bautagebuch');
  // Dokumentation enthält das Bautagebuch nicht mehr.
  await expect(page.locator('[id$=docuTabs]').getByRole('tab', { name: /Bautagebuch/ })).toHaveCount(0);
  const table = page.locator('[id$=diaryTable]');
  await expect(table.getByRole('row')).toHaveCount(3);
  // Neueste oben, Status „Bitte prüfen“ bei Behinderung.
  const latest = table.getByRole('row').nth(1);
  await expect(latest).toContainText('Zementestrich im EG eingebracht');
  await expect(latest).toContainText('Bitte prüfen');
  await expect(table.getByRole('row').nth(2)).toContainText('Lena Beispiel');
  await expect(page.locator('[id$=diaryOpenTasks]')).toContainText('OG vorbereiten');
  await expect(page.locator('[id$=diaryReviewCount]')).toContainText('1 bitte prüfen');

  // Filter nach Person und Suche.
  await page.locator('[id$=diaryPerson]').click();
  await page.getByRole('option', { name: 'Lena Beispiel' }).click();
  await expect(table.getByRole('row')).toHaveCount(2);
  await expect(table).toContainText('Dämmung und Randstreifen');
  await page.locator('[id$=diaryFilterReset]').click();
  await page.locator('[id$=diarySearch] input').fill('zufahrt');
  await expect(table.getByRole('row')).toHaveCount(2);
  await page.locator('[id$=diaryFilterReset]').click();
  await expect(table.getByRole('row')).toHaveCount(3);
  await shot(page, 'bautagebuch-web', 'bautagebuch-web.png');

  // Tagesbericht erfassen: Textbausteine und das eingeschaltete Feld „Gab es Behinderungen?“ (Pflicht) aus den Stammdaten.
  await page.locator('[id$=diaryAddButton]').click();
  const dialog = page.getByRole('dialog', { name: 'Tagesbericht erfassen' });
  await dialog.locator('#diaryDlgPhrases').getByRole('button', { name: 'Fugen geschnitten' }).click();
  await expect(dialog.locator('#diaryDlgText textarea')).toHaveValue('Fugen geschnitten');
  await expect(dialog.locator('#diaryDlgHindrances textarea')).toBeVisible();
  await dialog.locator('#diaryDlgSave').click();
  await expect(dialog.getByText('Bitte ausfüllen: Gab es Behinderungen?')).toBeVisible();
  await dialog.getByRole('button', { name: 'Abbrechen' }).click();

  // Einstellung zurück auf die Vorgabe (übrige Tests erwarten den einfachen Tagesbericht).
  expect((await apiCall(page, 'PUT', '/api/v1/forms/bautagebuch/daily-report', {})).status).toBe(200);
});

test('Bautagebuch: Tag im Fenster, Büro ergänzt Personal und Leistungen, prüft und druckt', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/bauakten/${ids.akte}?abschnitt=bautagebuch`);
  const table = page.locator('[id$=diaryTable]');
  await expect(table.getByRole('row')).toHaveCount(3);
  // Die Tabelle nutzt die volle Breite des Abschnitts.
  const tableBox = await table.boundingBox();
  const sectionBox = await page.locator('[id$=diaryOpenTasks]').boundingBox();
  expect(tableBox!.width).toBeGreaterThan(sectionBox!.width - 2);
  await table.getByRole('row').filter({ hasText: 'Zementestrich im EG' }).click();
  const detail = page.getByRole('dialog').filter({ has: page.locator('[id$=diaryDetailTitle]') });
  await expect(detail).toBeVisible();
  await expect(detail).toHaveAttribute('id', /diaryDetail$/);
  await expect(page).toHaveURL(new RegExp(`tag=${day}`));
  await expect(detail).toContainText('Was wurde gemacht?');
  await expect(detail).toContainText('Zufahrt bis 9 Uhr gesperrt.');
  await expect(detail).toContainText('Baustelle besenrein hinterlassen? ja');
  await expect(detail.locator('[id$=diaryDetailStatus]')).toContainText('Bitte prüfen');
  // Fußleiste: Drucken, Als geprüft markieren, Bearbeiten und Schließen sichtbar.
  for (const name of ['Drucken', 'Als geprüft markieren', 'Bearbeiten', 'Schließen']) {
    await expect(detail.getByRole('button', { name, exact: true })).toBeVisible();
  }
  const box = await detail.boundingBox();
  expect(box!.width).toBeGreaterThan(900);
  expect(box!.height).toBeLessThanOrEqual(900 * 0.9 + 1);

  // Vor und zurück zum benachbarten Tag (neuester Tag: kein nächster).
  await expect(detail.locator('[id$=diaryDetailNext]')).toBeDisabled();
  await detail.locator('[id$=diaryDetailPrev]').click();
  await expect(detail).toContainText('Dämmung und Randstreifen im EG verlegt.');
  await expect(page).toHaveURL(new RegExp(`tag=${earlier}`));
  await expect(detail.locator('[id$=diaryDetailPrev]')).toBeDisabled();
  await detail.locator('[id$=diaryDetailNext]').click();
  await expect(detail).toContainText('Zementestrich im EG eingebracht');

  // Escape schließt, die Adresse mit &tag= öffnet den Tag wieder.
  await page.keyboard.press('Escape');
  await expect(detail).toBeHidden();
  await expect(page).not.toHaveURL(/tag=/);
  await page.goto(`/bauakten/${ids.akte}?abschnitt=bautagebuch&tag=${day}`);
  await expect(detail).toBeVisible();
  await expect(detail).toContainText('Zementestrich im EG eingebracht');

  // Bearbeiten im Fenster: Ungespeicherte Änderungen werden beim Abbrechen und bei Escape angesprochen.
  await detail.locator('[id$=diaryCompleteButton]').click();
  const office = detail.locator('#diaryOfficeEditor');
  await expect(office).toBeVisible();
  await expect(detail.getByRole('button', { name: 'Speichern', exact: true })).toBeVisible();
  await expect(detail.getByRole('button', { name: 'Schließen', exact: true })).toBeHidden();
  await office.locator('#diaryOfficeRemarks textarea').fill('Nur ein Versuch.');
  await office.locator('#diaryOfficeRemarks textarea').press('Tab');
  await page.keyboard.press('Escape');
  const discard = page.getByRole('alertdialog').filter({ hasText: 'noch nicht gespeichert' });
  await expect(discard).toBeVisible();
  await discard.getByRole('button', { name: 'Abbrechen' }).click();
  await expect(office.locator('#diaryOfficeRemarks textarea')).toHaveValue('Nur ein Versuch.');
  await detail.locator('[id$=diaryOfficeCancel]').click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Verwerfen' }).click();
  await expect(office).toHaveCount(0);
  await expect(detail).not.toContainText('Nur ein Versuch.');

  await detail.locator('[id$=diaryCompleteButton]').click();
  await expect(office).toBeVisible();
  // Wetter und Materialeingang stehen eingeklappt.
  await expect(office.locator('#diaryOffice-weather')).toBeVisible();
  await expect(office.locator('#diaryOfficeWeather')).toBeHidden();
  await office.locator('#diaryOfficeStaffAdd').click();
  await office.locator('#diaryOfficeStaff input').nth(0).fill('Tom Muster');
  await office.locator('#diaryOfficeStaff input').nth(1).fill('Kolonnenführer');
  await office.locator('#diaryOfficeStaff input').nth(2).fill('8,5');
  await office.locator('#diaryOfficeStaff input').nth(2).press('Tab');
  await office.locator('#diaryOfficeStaffAdd').click();
  await office.locator('#diaryOfficeStaff tbody tr').nth(1).locator('input').nth(0).fill('Aushilfe Fremdfirma');
  await office.locator('#diaryOfficeStaff tbody tr').nth(1).locator('input').nth(2).fill('4');
  await office.locator('#diaryOfficeStaff tbody tr').nth(1).locator('input').nth(2).press('Tab');
  await office.locator('#diaryOfficeWorkAdd').click();
  await office.locator('#diaryOfficeWork input').nth(0).fill('Wohnen EG');
  await office.locator('#diaryOfficeWork input').nth(3).fill('42,5');
  await office.locator('#diaryOfficeWork input').nth(3).press('Tab');
  await office.locator('#diaryOfficeInstructions textarea').fill('Bauherr wünscht Bewegungsfuge im Flur.');
  await office.locator('#diaryOfficeConcerns textarea').fill('Randdämmstreifen im Bad beschädigt.');
  await detail.locator('[id$=diaryOfficeSave]').click();
  await expect(toast(page)).toContainText('Tagesbericht ergänzt');
  await expect(office).toHaveCount(0);

  await expect(detail.locator('[id$=diaryDetailStaff]')).toContainText('Tom Muster');
  await expect(detail).toContainText('2 Personen, zusammen 12,5 Std.');
  await expect(detail.locator('[id$=diaryDetailWork]')).toContainText('42,5 m²');
  await expect(detail).toContainText('Bauherr wünscht Bewegungsfuge im Flur.');
  await expect(detail).toContainText('Ergänzt');
  await detail.locator('[id$=diaryReviewButton]').click();
  await expect(toast(page)).toContainText('Als geprüft markiert');
  await expect(detail.locator('[id$=diaryDetailStatus]')).toContainText('Geprüft');
  await expect(page.locator('[id$=diaryReviewCount]')).toBeHidden();
  await page.waitForTimeout(600);
  await shot(page, 'bautagebuch-web-detail', 'bautagebuch-web-detail.png');
  await detail.locator('[id$=diaryDetailClose]').click();
  await expect(detail).toBeHidden();

  const text = await fetchPdfText(page, `/api/v1/bauakten/${ids.akte}/diary/report.pdf?from=${day}&to=${day}`);
  expect(text).toContain('Tom Muster');
  expect(text).toContain('Wohnen EG');
  expect(text).toContain('Bauherr wünscht Bewegungsfuge im Flur.');
  expect(text).toContain('Geprüft');
  const hindrances = await fetchPdfText(page, `/api/v1/bauakten/${ids.akte}/diary/report.pdf?kind=behinderungen`);
  expect(hindrances).toContain('Behinderungsprotokoll');
  expect(hindrances).toContain('Zufahrt bis 9 Uhr gesperrt.');
});
