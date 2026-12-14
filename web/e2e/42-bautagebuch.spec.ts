import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, openSection, signIn, toast } from './helpers';
import { fetchPdfText } from './pdfText';

// Bautagebuch nach VOB/B-Praxis: Formular aus den Stammdaten (eigene Baustellenwerte), Personal aus der Tagesbesetzung,
// Leistungen, Behinderungen mit Kennzeichen, Filter, Druckdialog mit Auswahl der Elemente und Behinderungsprotokoll.
test.describe.configure({ mode: 'serial' });

const day = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date());
const ids = { akte: crypto.randomUUID(), worker: '' };
const title = 'Wohnhaus Tagebuch E2E';

async function shot(page: Page, name: string) {
  if (!process.env['SCREENSHOTS']) return;
  await page.waitForTimeout(800);
  await page.screenshot({ path: `test-results/screenshots/${name}.png` });
}

test('Stammdaten: Formular Bautagebuch mit Standardabschnitten und eigenen Baustellenwerten', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const schema = await apiCall<{ groups: { key: string; fields: { key: string; type: string; builtin?: boolean }[] }[] }>(page, 'GET', '/api/v1/forms/bautagebuch');
  expect(schema.status).toBe(200);
  const keys = schema.json.groups.flatMap((g) => g.fields.map((f) => f.key));
  expect(keys).toEqual(expect.arrayContaining(['weather', 'staff', 'work', 'hindrances', 'estrichTemperatur', 'raumluftfeuchte', 'fensterEingebaut']));
  await page.goto('/verwaltung/stammdaten?bereich=formular-bautagebuch');
  // Beschriftungen stehen in Eingabefeldern (im Designer änderbar), Standardabschnitte sind gekennzeichnet.
  const table = page.locator('[id$=formTable]');
  await expect(table.locator('input').and(page.locator('[value="Estrichtemperatur bei Einbau"]'))).toBeVisible();
  await expect(table.locator('input').and(page.locator('[value="Personal vor Ort"]'))).toBeVisible();
  await expect(table.getByText('Standardabschnitt').first()).toBeVisible();
  await shot(page, 'bautagebuch-stammdaten');
});

test('Tagesbericht: Personal aus der Tagesbesetzung, Leistung, Baustellenwerte, Behinderung', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = roles.json.find((r) => r.name === 'Baustelle')!;
  const user = await apiCall<{ user: { id: string } }>(page, 'POST', '/api/v1/users', { displayName: 'Bernd Tagebuch', userName: 'b.tagebuch', roleIds: [site.id] });
  expect(user.status).toBe(201);
  ids.worker = user.json.user.id;
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: ids.akte, title, street: 'Lindenweg 12', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  expect((await apiCall(page, 'PUT', `/api/v1/planning/assignments/${crypto.randomUUID()}`, {
    bauakteId: ids.akte, day, startTime: '07:00:00', endTime: '16:00:00', activity: 'Estrich einbringen', kind: 'screed', crewId: null,
    userIds: [], resourceIds: [], staffUserIds: [ids.worker],
  })).status).toBe(200);

  await page.goto(`/bauakten/${ids.akte}`);
  await expect(page.getByRole('heading', { name: title })).toBeVisible();
  await openSection(page, 'Dokumentation');
  await page.getByRole('button', { name: 'Tagesbericht erfassen' }).click();
  const diary = page.getByRole('dialog', { name: 'Tagesbericht erfassen' });
  await expect(diary.getByText('Aus der Einsatzplanung übernommen')).toBeVisible();
  await expect(diary.locator('#diaryDlgStaff input[placeholder="Name"]').first()).toHaveValue('Bernd Tagebuch');
  await diary.locator('#diaryDlgWork').getByRole('button', { name: 'Fläche' }).click();
  await diary.locator('#diaryDlgWork input[placeholder="z. B. Wohnen EG"]').fill('Wohnen EG');
  await diary.locator('#diaryDlgWork input').nth(1).fill('CT-C25-F4');
  await diary.locator('.eoDiaryValue-estrichTemperatur input').fill('12');
  await diary.locator('.eoDiaryValue-fensterEingebaut').getByRole('option', { name: 'Nein', exact: true }).click();
  await diary.locator('#diaryDlgText textarea').fill('Zementestrich im EG eingebracht und abgezogen.');
  await diary.locator('#diaryDlgHindrances textarea').fill('Fenster im OG noch offen, Estricharbeiten im OG nicht möglich.');
  await diary.locator('#diaryDlgNotice').click();
  // Wetter steht am Ende, eingeklappt; leere Zahlenfelder zeigen keine 0.
  const weather = diary.locator('#diaryDlgWeatherPanel');
  await expect(weather).toContainText('Keine Angabe, zum Erfassen aufklappen');
  await expect(diary.locator('#diaryDlgWeather')).toBeHidden();
  await expect(diary.locator('.eoDiaryValue-raumluftfeuchte input')).toHaveValue('');
  await shot(page, 'bautagebuch-tagesbericht');
  // Materialeingang steht ebenfalls am Ende, eingeklappt.
  const deliveries = diary.locator('#diaryDlgDeliveriesPanel');
  await expect(deliveries).toContainText('Keine Angabe, zum Erfassen aufklappen');
  await expect(diary.locator('#diaryDlgDeliveries')).toBeHidden();
  await deliveries.getByRole('button', { name: /Keine Angabe/ }).click();
  await diary.locator('#diaryDlgDeliveries').getByRole('button', { name: 'Lieferung' }).click();
  await diary.locator('#diaryDlgDeliveries input[placeholder="z. B. Zement CEM II"]').fill('Zement CEM II 32,5');
  await diary.locator('#diaryDlgDeliveries input[placeholder="Nr."]').fill('LS 44817');
  await expect(deliveries).toContainText('1 Lieferung: Zement CEM II 32,5');
  await weather.getByRole('button', { name: /Keine Angabe/ }).click();
  await diary.locator('#diaryDlgWeather').getByRole('option', { name: 'bewölkt', exact: true }).click();
  await diary.locator('#diaryDlgTempMorning input').fill('4');
  await diary.locator('#diaryDlgTempNoon input').fill('8');
  await diary.locator('#diaryDlgPrecipitation').getByRole('option', { name: 'kein', exact: true }).click();
  await expect(weather).toContainText('bewölkt, 4 °C');
  await weather.scrollIntoViewIfNeeded();
  await shot(page, 'bautagebuch-wetter');
  await diary.locator('#diaryDlgSave').click();
  await expect(toast(page)).toContainText('Tagesbericht erfasst');

  const entry = page.locator('[id$=diaryList]').getByRole('listitem').filter({ hasText: 'Zementestrich im EG eingebracht' });
  await expect(entry).toContainText('1 Person, 8,5 Std.');
  await expect(entry).toContainText('Behinderungsanzeige');
  await expect(entry).toContainText('Estrichtemperatur bei Einbau: 12 °C');
  await expect(entry).toContainText('Fenster eingebaut: nein');
  await expect(entry).not.toContainText('bewölkt');
  await expect(entry).not.toContainText('Lieferung');
  await page.locator('[id$=diaryHindranceFilter]').click();
  await expect(entry).toBeVisible();
  await shot(page, 'bautagebuch-liste');
});

test('Bautagebuch drucken: Elemente wählen, Behinderungsprotokoll, Ablage in der Bauakte', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/bauakten/${ids.akte}`);
  await openSection(page, 'Dokumentation');
  await page.locator('[id$=diaryPrintButton]').click();
  const dialog = page.getByRole('dialog', { name: 'Bautagebuch drucken' });
  await expect(dialog).toBeVisible();
  await dialog.getByRole('option', { name: 'Bautagebuch', exact: true }).click();
  await dialog.getByRole('option', { name: 'Nur Personal und Leistungen' }).click();
  await shot(page, 'bautagebuch-druckdialog');
  const download = page.waitForEvent('download');
  await dialog.getByRole('button', { name: 'PDF erstellen' }).click();
  expect((await download).suggestedFilename()).toMatch(/^Bautagebuch .*\.pdf$/);

  const text = await fetchPdfText(page, `/api/v1/bauakten/${ids.akte}/diary/report.pdf?from=${day}&to=${day}`);
  expect(text).toContain('Bautagebuch');
  expect(text).toContain('Personal vor Ort');
  expect(text).toContain('Bernd Tagebuch');
  expect(text).toContain('Estrichtemperatur bei Einbau');
  // Wetter kompakt in einer Zeile als letzter Punkt des Tages.
  expect(text).toContain('Wetter: bewölkt, morgens 4 °C, mittags 8 °C, kein Niederschlag');
  expect(text.indexOf('Wetter: bewölkt')).toBeGreaterThan(text.indexOf('Fenster im OG noch offen'));
  expect(text).toContain('Materialeingang: Zement CEM II 32,5, Lieferschein LS 44817');
  expect(text.indexOf('Materialeingang:')).toBeLessThan(text.indexOf('Wetter: bewölkt'));
  const hindrances = await fetchPdfText(page, `/api/v1/bauakten/${ids.akte}/diary/report.pdf?kind=behinderungen`);
  expect(hindrances).toContain('Behinderungsprotokoll');
  expect(hindrances).toContain('Fenster im OG noch offen');

  const files = await apiCall<{ caption: string | null; originalName: string }[]>(page, 'GET', `/api/v1/bauakten/${ids.akte}/files`);
  expect(files.json.some((f) => /^Bautagebuch /.test(f.originalName))).toBe(true);
});
