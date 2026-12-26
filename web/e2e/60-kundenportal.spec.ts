import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, pdf, signIn } from './helpers';

const shot = async (page: Page, name: string) => {
  if (!process.env['SCREENSHOTS']) return;
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results/screenshots'}/${name}.png` });
};

async function call<T>(page: Page, method: string, path: string, body?: unknown): Promise<T> {
  const r = await apiCall<T>(page, method, path, body);
  expect(r.status, `${method} ${path}: ${JSON.stringify(r.json)}`).toBeLessThan(300);
  return r.json;
}

/** Zugang beim Kunden anlegen, Bauakte freigeben, Kunde richtet sein Passwort ein, liest, schreibt; das Büro antwortet und beendet. */
test('Kundenportal mit Anmeldung: vom Zugang bis zur Antwort', async ({ page, browser }) => {
  test.setTimeout(180_000);
  const email = `huber.${Date.now()}@example.org`;
  const password = 'Regen Tisch Lampe 48';
  await signIn(page, 'admin', adminPassword);
  await call(page, 'PUT', '/api/v1/settings/modules', { modules: { customerPortal: true } });
  const customerId = crypto.randomUUID();
  await call(page, 'POST', '/api/v1/contacts', {
    // Frühere Tests verbinden Lexware Office; dieser Kunde bleibt lokal.
    id: customerId, kind: 'person', name: 'Familie Huber Portal', lexwareSync: false, lexwareCreateAnyway: true, lexwareSkipCheck: true,
  });
  const { id: bauakteId } = await call<{ id: string }>(page, 'POST', '/api/v1/bauakten', {
    id: crypto.randomUUID(), title: 'Neubau Kundenportal', customerId, street: 'Am Hang 3', postalCode: '84028', city: 'Landshut',
  });

  // Ohne Zugang weist die Bauakte darauf hin.
  await page.goto(`/bauakten/${bauakteId}?abschnitt=kundenportal`);
  await expect(page.getByText('Der Kunde hat noch keinen Zugang zum Kundenportal.')).toBeVisible();

  await page.goto(`/kunden/${customerId}?abschnitt=kundenportal`);
  await page.getByRole('button', { name: 'Zugang anlegen' }).click();
  const form = page.getByRole('dialog', { name: 'Zugang zum Kundenportal anlegen' });
  await form.getByLabel('Name').fill('Markus Huber');
  await form.getByLabel('E-Mail', { exact: true }).fill(email);
  await form.getByRole('checkbox').click();
  await shot(page, 'kundenportal-zugang');
  await form.getByRole('button', { name: 'Zugang anlegen' }).click();
  const invite = page.getByRole('dialog', { name: 'Link für den Kunden' });
  const link = new URL(await invite.getByLabel('Persönlicher Link').inputValue());
  await invite.getByRole('button', { name: 'Schließen' }).click();
  await expect(page.locator('[id$="--customerAccounts"]')).toContainText('Eingeladen');

  // Freigabe mit Hinweis und Termin.
  await page.goto(`/bauakten/${bauakteId}?abschnitt=kundenportal`);
  await page.getByRole('button', { name: 'Für den Kunden freigeben' }).click();
  const share = page.getByRole('dialog', { name: 'Für den Kunden freigeben' });
  await share.getByLabel('Hinweise für den Kunden').fill('Bitte halten Sie die Fenster drei Tage geschlossen.');
  await share.getByRole('button', { name: 'Termin hinzufügen' }).click();
  const appointment = page.getByRole('dialog', { name: 'Termin hinzufügen' });
  await appointment.getByLabel('Bezeichnung').fill('Estrich verlegen');
  await appointment.getByLabel('Datum').fill('14.06.2032');
  await appointment.getByLabel('Datum').press('Tab');
  await appointment.getByRole('button', { name: 'Übernehmen' }).click();
  await expect(share).toContainText('Estrich verlegen');
  await shot(page, 'kundenportal-freigabe');
  await expect(share.getByRole('checkbox', { name: 'Kunden bei Neuem automatisch per E-Mail informieren' })).toBeChecked();
  await share.getByRole('button', { name: 'Freigeben' }).click();
  await expect(page.locator('[id$="--portalShareState"]')).toHaveText(/Freigegeben/);

  // Kunde: Passwort wählen, Übersicht, Baustelle, Nachricht mit Datei.
  const guest = await (await browser.newContext({ locale: 'de-DE' })).newPage();
  await guest.goto(link.pathname + link.search);
  await guest.getByLabel('Neues Passwort', { exact: true }).fill(password);
  await guest.getByLabel('Neues Passwort wiederholen').fill(password);
  await guest.getByRole('button', { name: 'Passwort speichern' }).click();
  await expect(guest.getByRole('heading', { name: 'Guten Tag, Markus Huber' })).toBeVisible();
  await shot(guest, 'kundenportal-uebersicht');
  await guest.getByRole('link', { name: /Neubau Kundenportal/ }).click();
  await expect(guest.getByText('Bitte halten Sie die Fenster drei Tage geschlossen.')).toBeVisible();
  await expect(guest.locator('.neues')).toContainText('Neuer Termin: Estrich verlegen');
  await expect(guest.locator('.fakten')).toContainText('14.06.2032');
  await guest.getByLabel('Nachricht an uns').fill('Können wir am Montag noch einmal ins Haus?');
  await guest.locator('input[type="file"]').setInputFiles({ name: 'Grundriss.pdf', mimeType: 'application/pdf', buffer: pdf });
  await guest.getByRole('button', { name: 'Nachricht senden' }).click();
  await expect(guest.getByText('Ihre Nachricht ist angekommen.')).toBeVisible();
  await shot(guest, 'kundenportal-baustelle');

  // Büro antwortet, der Kunde sieht die Antwort.
  await page.reload();
  await expect(page.locator('[id$="--customerChat"]')).toContainText('Können wir am Montag noch einmal ins Haus?');
  await expect(page.locator('[id$="--customerChat"]')).toContainText('Grundriss.pdf');
  await page.getByLabel('Antwort an den Kunden').fill('Ja, bis 10 Uhr gerne.');
  await shot(page, 'kundenportal-bauakte');
  await page.getByRole('button', { name: 'Senden', exact: true }).click();
  await expect(page.locator('[id$="--customerChat"]')).toContainText('Ja, bis 10 Uhr gerne.');
  await guest.goto('/kunde');
  await expect(guest.getByText('1 neue Nachricht')).toBeVisible();

  // Benachrichtigungen abbestellen.
  await guest.getByRole('link', { name: 'Konto' }).click();
  await expect(guest.getByLabel('Informieren Sie mich per E-Mail')).toBeChecked();
  await guest.getByText('Informieren Sie mich per E-Mail').click();
  await guest.getByRole('button', { name: 'Speichern', exact: true }).click();
  await expect(guest.getByText('Ihre Einstellung ist gespeichert.')).toBeVisible();
  await expect(guest.getByLabel('Informieren Sie mich per E-Mail')).not.toBeChecked();

  // Abmelden und wieder anmelden; ohne Sitzung führt jede Seite zur Anmeldung.
  await guest.getByRole('button', { name: 'Abmelden' }).click();
  await expect(guest.getByText('Sie sind abgemeldet.')).toBeVisible();
  await shot(guest, 'kundenportal-anmeldung');
  await guest.goto(`/kunde/baustelle/${bauakteId}`);
  await expect(guest).toHaveURL(/\/kunde\/anmelden$/);
  await guest.getByLabel('E-Mail-Adresse').fill(email);
  await guest.getByLabel('Passwort', { exact: true }).fill(password);
  await guest.getByRole('button', { name: 'Anmelden' }).click();
  await expect(guest.getByRole('heading', { name: 'Guten Tag, Markus Huber' })).toBeVisible();

  // Freigabe beenden: Die Baustelle ist sofort weg.
  await page.getByRole('button', { name: 'Freigabe beenden' }).click();
  await page.getByRole('button', { name: 'Beenden', exact: true }).click();
  await expect(page.locator('[id$="--portalShareState"]')).toHaveText(/Nicht freigegeben/);
  await guest.goto(`/kunde/baustelle/${bauakteId}`);
  await expect(guest.getByRole('heading', { name: 'Nicht gefunden' })).toBeVisible();
  await guest.context().close();
  await call(page, 'PUT', '/api/v1/settings/modules', { modules: { customerPortal: false } });
});

test('Versandprotokoll: suchen, Einzelheiten, löschen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/system/versandprotokoll');
  const table = page.locator('[id$="mailLogTable"]');
  await expect(table).toBeVisible();
  await expect(page.getByRole('option', { name: /^Alle \(/ })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Erneut senden' })).toBeDisabled();
  await page.getByPlaceholder('Empfänger, Betreff oder Anhang').fill('gibt es bestimmt nicht');
  await page.keyboard.press('Enter');
  await expect(page.getByText('Keine E-Mails für diese Auswahl.')).toBeVisible();
  await page.getByRole('button', { name: 'Aufräumen' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Löschen' }).click();
  await expect(page.getByText(/E-Mails? gelöscht/)).toBeVisible();
});
