import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, fieldLeadRole, openSection, signIn, toast } from './helpers';
import { fetchPdfText } from './pdfText';

// Tagesbericht für die Baustelle: drei Texte (gemacht, noch zu tun, Anmerkungen) mit Fotos, darunter höchstens drei Kurzfragen aus den
// Stammdaten. Frühere ausführliche Einträge (Personal, Leistungen, Wetter …) bleiben lesbar und stehen im Bericht. „Noch zu tun“ steht
// gut sichtbar im Abschnitt Bautagebuch. Druckdialog mit Auswahl der Elemente und Behinderungsprotokoll.
test.describe.configure({ mode: 'serial' });

const day = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Berlin' }).format(new Date());
const earlier = new Date(Date.now() - 2 * 86_400_000).toISOString().slice(0, 10);
const ids = { akte: crypto.randomUUID(), worker: '' };
const title = 'Wohnhaus Tagebuch E2E';

async function shot(page: Page, name: string) {
  if (!process.env['SCREENSHOTS']) return;
  await page.waitForTimeout(800);
  await page.screenshot({ path: `test-results/screenshots/${name}.png` });
}

test('Stammdaten: Kurzfragen im Tagesbericht (höchstens drei) und eigene Felder des Bautagebuchs', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const schema = await apiCall<{ keyFields: string[]; groups: { key: string; fields: { key: string; type: string; showIf?: string | null }[] }[] }>(
    page, 'GET', '/api/v1/forms/bautagebuch');
  expect(schema.status).toBe(200);
  expect(schema.json.keyFields).toEqual(['besenrein', 'behinderung']);
  const fields = schema.json.groups.flatMap((g) => g.fields);
  expect(fields.find((f) => f.key === 'behinderungText')?.showIf).toBe('behinderung');

  await page.goto('/verwaltung/stammdaten?bereich=kurzfragen-tagesbericht');
  const table = page.locator('[id$=keyFieldTable]');
  await expect(table).toContainText('Baustelle besenrein hinterlassen?');
  await expect(table).toContainText('Behinderungen?');
  await expect(table).toContainText('2 von 3 Feldern');
  await shot(page, 'bautagebuch-kurzfragen-stammdaten');

  // Designer: eigene Felder, keine Standardabschnitte der früheren Erfassung mehr.
  await page.goto('/verwaltung/stammdaten?bereich=formular-bautagebuch');
  const form = page.locator('[id$=formTable]');
  await expect(form.locator('input').and(page.locator('[value="Estrichtemperatur bei Einbau"]'))).toBeVisible();
  await expect(form.locator('input').and(page.locator('[value="Personal vor Ort"]'))).toHaveCount(0);
  await expect(form).toContainText('nur bei Ja: Behinderungen?');
});

test('Tagesbericht: schnell erfasst mit drei Texten und Kurzfragen, Noch zu tun in der Bauakte', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = await fieldLeadRole(page);
  const user = await apiCall<{ user: { id: string } }>(page, 'POST', '/api/v1/users', { displayName: 'Bernd Tagebuch', userName: 'b.tagebuch', roleIds: [site.id] });
  expect(user.status).toBe(201);
  ids.worker = user.json.user.id;
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: ids.akte, title, street: 'Lindenweg 12', postalCode: '84028', city: 'Landshut' })).status).toBe(201);
  // Früherer ausführlicher Eintrag (Personal, Wetter, Lieferung, Behinderung): bleibt erhalten und lesbar.
  const pushed = await apiCall<{ results: { status: string }[] }>(page, 'POST', '/api/v1/sync/push', { operations: [{
    opId: crypto.randomUUID(), type: 'diary.create', entityId: crypto.randomUUID(), baseVersion: null, payload: {
      bauakteId: ids.akte, day: earlier, text: 'Dämmung und Folie im EG verlegt.', weather: 'cloudy', temperatureCelsius: 4, temperatureNoonCelsius: 8,
      precipitation: 'none', startTime: '07:00:00', endTime: '16:00:00', staff: [{ name: 'Bernd Tagebuch', hours: 8.5 }],
      deliveries: [{ material: 'Zement CEM II 32,5', quantity: 2, unit: 't', deliveryNote: 'LS 44817' }],
      hindrances: 'Fenster im OG noch offen, Estricharbeiten im OG nicht möglich.', hindranceNotice: true,
      values: { estrichTemperatur: 12 },
    },
  }] });
  expect(pushed.json.results.map((r) => r.status)).toEqual(['applied']);

  await page.goto(`/bauakten/${ids.akte}`);
  await expect(page.getByRole('heading', { name: title })).toBeVisible();
  await openSection(page, 'Bautagebuch');
  // Übersicht als Tabelle, Angaben des Tages im Fenster.
  const rows = page.locator('[id$=diaryTable]').getByRole('row');
  const old = rows.filter({ hasText: 'Dämmung und Folie im EG verlegt' });
  await expect(old).toContainText('B. Tagebuch');
  await expect(old).toContainText('Behinderungsanzeige');
  const detail = page.locator('[id$=diaryDetail]');
  await old.click();
  await expect(detail).toContainText('1 Person, zusammen 8,5 Std.');
  await expect(detail).toContainText('Estrichtemperatur bei Einbau: 12 °C');
  await detail.locator('[id$=diaryDetailClose]').click();
  await expect(page.locator('[id$=diaryOpenTasks]')).toBeHidden();

  const started = Date.now();
  await page.getByRole('button', { name: 'Tagesbericht erfassen' }).click();
  const diary = page.getByRole('dialog', { name: 'Tagesbericht erfassen' });
  // Nur noch die drei Texte, Fotos und Videos und die Kurzfragen: kein Wetter, kein Personal, kein Materialeingang.
  await expect(diary.locator('#diaryDlgText textarea')).toBeVisible();
  for (const legacy of ['#diaryDlgWeatherPanel', '#diaryDlgStaff', '#diaryDlgWork', '#diaryDlgDeliveriesPanel', '#diaryDlgHindrances', '#diaryDlgStart']) {
    await expect(diary.locator(legacy)).toHaveCount(0);
  }
  await expect(diary.getByText('Was wurde gemacht?')).toBeVisible();
  await expect(diary.getByText('Was ist noch zu tun?')).toBeVisible();
  await expect(diary.locator('#diaryDlgOpenTasks textarea')).toHaveAttribute('placeholder', 'Für den nächsten Tag oder Einsatz');
  await expect(diary.getByText('Sonstige Anmerkungen')).toBeVisible();
  await expect(diary.getByRole('button', { name: 'Foto oder Video hinzufügen' })).toBeVisible();

  // Wer gleich nach dem Öffnen in ein anderes Feld wechselt, behält dort den Cursor.
  await diary.locator('#diaryDlgOpenTasks textarea').click();
  await page.waitForTimeout(700);
  await expect(diary.locator('#diaryDlgOpenTasks textarea')).toBeFocused();

  // Ohne „Was wurde gemacht?“ kein Speichern.
  await diary.locator('#diaryDlgSave').click();
  await expect(diary.getByText('Bitte ausfüllen: Was wurde gemacht?')).toBeVisible();

  await diary.locator('#diaryDlgText textarea').fill('Zementestrich im EG eingebracht und abgezogen.');
  await diary.locator('#diaryDlgOpenTasks textarea').fill('OG: Randstreifen setzen, Fenster schließen lassen.');
  await diary.locator('#diaryDlgRemarks textarea').fill('Bauherr war vor Ort.');
  await diary.locator('.eoDiaryValue-besenrein').getByRole('option', { name: 'Ja', exact: true }).click();
  const followUp = diary.locator('.eoDiaryValue-behinderungText input');
  await expect(followUp).toBeHidden();
  await diary.locator('.eoDiaryValue-behinderung').getByRole('option', { name: 'Ja', exact: true }).click();
  await expect(followUp).toBeVisible();
  await followUp.fill('Zufahrt bis 9 Uhr gesperrt');
  await shot(page, 'bautagebuch-tagesbericht');
  await diary.locator('#diaryDlgSave').click();
  await expect(toast(page)).toContainText('Tagesbericht erfasst');
  // Unter einer Minute: hier ohnehin, der Test prüft nur, dass nichts Zusätzliches gefragt wird.
  expect(Date.now() - started).toBeLessThan(60_000);

  const entry = rows.filter({ hasText: 'Zementestrich im EG eingebracht' });
  await expect(entry).toContainText('OG: Randstreifen setzen, Fenster schließen lassen.');
  await entry.click();
  await expect(detail).toContainText('Bauherr war vor Ort.');
  await expect(detail).toContainText('Baustelle besenrein hinterlassen? ja');
  await expect(detail).toContainText('Behinderungen? ja');
  await expect(detail).toContainText('Welche Behinderung? Zufahrt bis 9 Uhr gesperrt');
  // „Noch zu tun“ des neuesten Berichts steht für die nächste Kolonne über den Reitern.
  const open = page.locator('[id$=diaryOpenTasks]');
  await expect(open).toBeVisible();
  await expect(open).toContainText('Noch zu tun');
  await expect(open).toContainText('OG: Randstreifen setzen, Fenster schließen lassen.');
  await detail.locator('[id$=diaryDetailClose]').click();
  await expect(detail).toBeHidden();
  await shot(page, 'bautagebuch-noch-zu-tun');

  // Früherer Eintrag bearbeiten: Hinweis, dass die übrigen Angaben erhalten bleiben; danach ist alles noch da.
  await page.locator('[id$=diaryHindranceFilter]').click();
  await expect(old).toBeVisible();
  await expect(rows.filter({ hasText: 'Zementestrich im EG eingebracht' })).toHaveCount(0);
  await page.locator('[id$=diaryHindranceFilter]').click();
  await old.click();
  await detail.locator('[id$=diaryEditButton]').click();
  const edit = page.getByRole('dialog', { name: 'Tagesbericht bearbeiten' });
  await expect(edit.locator('#diaryDlgLegacy')).toContainText('bleiben unverändert erhalten');
  await edit.locator('#diaryDlgRemarks textarea').fill('Nachgetragen im Büro.');
  await edit.locator('#diaryDlgSave').click();
  await expect(toast(page)).toContainText('Tagesbericht gespeichert');
  await expect(detail).toContainText('Nachgetragen im Büro.');
  await expect(detail).toContainText('1 Person, zusammen 8,5 Std.');
  await expect(detail).toContainText('Estrichtemperatur bei Einbau: 12 °C');
});

test('Bautagebuch drucken: Elemente wählen, Behinderungsprotokoll, Ablage in der Bauakte', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/bauakten/${ids.akte}`);
  await openSection(page, 'Bautagebuch');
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
  expect(text).toContain('Was wurde gemacht?');
  expect(text).toContain('Was ist noch zu tun?');
  expect(text).toContain('OG: Randstreifen setzen');
  expect(text).toContain('Sonstige Anmerkungen');
  expect(text).toContain('Kurzfragen');
  expect(text).toContain('ja: Zufahrt bis 9 Uhr gesperrt');
  expect(text).not.toContain('Personal vor Ort');
  // Frühere Einträge: ausführliche Angaben weiter im Bericht, Wetter und Materialeingang kompakt am Ende.
  const older = await fetchPdfText(page, `/api/v1/bauakten/${ids.akte}/diary/report.pdf?from=${earlier}&to=${earlier}`);
  expect(older).toContain('Personal vor Ort');
  expect(older).toContain('Bernd Tagebuch');
  expect(older).toContain('Estrichtemperatur bei Einbau');
  expect(older).toContain('Nachgetragen im Büro.');
  expect(older).toContain('Wetter: bewölkt, morgens 4 °C, mittags 8 °C, kein Niederschlag');
  expect(older.indexOf('Wetter: bewölkt')).toBeGreaterThan(older.indexOf('Fenster im OG noch offen'));
  expect(older).toContain('Materialeingang: 2 t Zement CEM II 32,5, Lieferschein LS 44817');
  expect(older.indexOf('Materialeingang:')).toBeLessThan(older.indexOf('Wetter: bewölkt'));
  const hindrances = await fetchPdfText(page, `/api/v1/bauakten/${ids.akte}/diary/report.pdf?kind=behinderungen`);
  expect(hindrances).toContain('Behinderungsprotokoll');
  expect(hindrances).toContain('Fenster im OG noch offen');

  const files = await apiCall<{ caption: string | null; originalName: string }[]>(page, 'GET', `/api/v1/bauakten/${ids.akte}/files`);
  expect(files.json.some((f) => /^Bautagebuch /.test(f.originalName))).toBe(true);
});
