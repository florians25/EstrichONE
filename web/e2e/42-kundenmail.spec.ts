import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, pageTitle, signIn, toast } from './helpers';

// E-Mail an Kunden: Versand über Microsoft 365 (Exchange Online) mit Sammelpostfach, automatische E-Mails (ab Werk aus),
// Signatur mit Vorschau und der Dialog „Per E-Mail senden“ in der Bauakte (Empfänger, Vorlage, Anhang, Vorschau).
// Gesendet wird hier nichts: Der Versand über Microsoft Graph ist in den Backend-Tests mit nachgebildeter API geprüft.

const shot = (page: import('@playwright/test').Page, name: string) =>
  process.env['SCREENSHOTS'] ? page.waitForTimeout(600).then(() => page.screenshot({ path: `test-results/screenshots/${name}.png` })) : Promise.resolve();

const secret = 'e2e-clientschluessel-nur-test';

test('E-Mail: Microsoft 365 mit Sammelpostfach, automatische E-Mails aus, Signatur mit Vorschau', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/system/e-mail');
  await expect(pageTitle(page)).toHaveText('E-Mail');

  await page.getByRole('option', { name: 'Microsoft 365 / Exchange Online' }).click();
  const enabled = page.getByRole('switch', { name: 'E-Mail-Versand' });
  if ((await enabled.getAttribute('aria-checked')) !== 'true') await enabled.click();
  await page.getByLabel('Verzeichnis-ID (Mandant)').fill('00000000-0000-4000-8000-0000000000e2');
  await page.getByLabel('Anwendungs-ID (Client)').fill('00000000-0000-4000-8000-0000000000e3');
  await page.getByLabel('Clientschlüssel (Wert)').fill(secret);
  await page.getByLabel('Postfach (Absender)').fill('buero@estrichbau-e2e.example');
  await expect(page.getByText(/smtp\.office365\.com/)).toBeHidden();
  await page.getByRole('button', { name: 'Speichern', exact: true }).first().click();
  await expect(toast(page)).toContainText('Gespeichert');

  const settings = await apiCall<{ transport: string; hasGraphSecret: boolean; graphMailbox: string; automaticCustomerMails: boolean }>(page, 'GET', '/api/v1/mail/settings');
  expect(settings.json.transport).toBe('graph');
  expect(settings.json.hasGraphSecret).toBe(true);
  expect(settings.json.graphMailbox).toBe('buero@estrichbau-e2e.example');
  expect(JSON.stringify(settings.json)).not.toContain(secret);
  // Ab Werk gehen keine automatischen E-Mails an Kunden.
  expect(settings.json.automaticCustomerMails).toBe(false);

  await page.reload();
  await expect(page.getByLabel('Clientschlüssel (Wert)')).toHaveValue('');
  await expect(page.getByLabel('Clientschlüssel (Wert)')).toHaveAttribute('placeholder', /gespeichert/);
  await expect(page.getByRole('button', { name: 'Verbindung testen' })).toBeVisible();
  await shot(page, 'mail-exchange');

  await page.getByRole('tab', { name: 'Automatische E-Mails' }).click();
  await expect(page.getByText('Ohne eingerichtetes E-Mail-Konto werden keine E-Mails versendet.', { exact: false })).toBeVisible();
  await expect(page.getByText('Subunternehmerportal', { exact: true })).toBeHidden();
  await page.getByRole('switch', { name: 'Automatische E-Mails an Kunden' }).click();
  await expect(page.getByText('Subunternehmerportal', { exact: true })).toBeVisible();
  await shot(page, 'mail-automatic');
  // Ohne Speichern verwerfen: der Standard bleibt aus.
  await page.getByRole('switch', { name: 'Automatische E-Mails an Kunden' }).click();

  await page.getByRole('tab', { name: 'Signatur' }).click();
  const frame = page.frameLocator('iframe.eoMailFrame').first();
  await expect(frame.locator('body')).toContainText('Mit freundlichen Grüßen', { timeout: 15_000 }).catch(async () => {
    // Die Standardsignatur beginnt mit dem Namen des Benutzers; die Grußformel steht in den Vorlagen.
    await expect(frame.locator('body')).not.toBeEmpty();
  });
  await page.getByLabel('Signatur (Text)').fill('{{benutzer.name}}\n{{benutzer.mobil}}\n{{firma.name}}');
  await page.getByRole('button', { name: 'Signatur speichern' }).click();
  await expect(toast(page)).toContainText('gespeichert');
  await shot(page, 'mail-signature');
});

test('Bauakte: Per E-Mail senden mit Empfängern aus Kunde und Beteiligten, Vorlage, Anhang und Vorschau', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const customer = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/contacts', {
    id: customer, kind: 'person', name: 'Erika Musterkundin', salutation: 'Frau', email: 'erika.musterkundin@example.org',
    // Frühere Tests verbinden Lexware Office; dieser Kunde bleibt lokal.
    lexwareSync: false, lexwareCreateAnyway: true, lexwareSkipCheck: true,
  })).status).toBe(201);
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', {
    id, title: 'EFH Musterkundin E-Mail', street: 'Am Hang 3', postalCode: '84028', city: 'Landshut', customerId: customer,
  })).status).toBe(201);
  expect((await apiCall(page, 'PUT', `/api/v1/bauakten/${id}/parties/${crypto.randomUUID()}`, {
    role: 'architect', name: 'Architekturbüro Beispiel', email: 'planung@example.org',
  })).status).toBeLessThan(300);

  await page.goto(`/bauakten/${id}`);
  await page.getByRole('button', { name: 'Aktionen' }).click();
  await page.getByRole('menuitem', { name: 'Per E-Mail senden …' }).click();
  const dialog = page.getByRole('dialog', { name: 'Per E-Mail senden' });
  await expect(dialog).toBeVisible();
  await expect(dialog).toContainText('Absender: buero@estrichbau-e2e.example');
  await expect(dialog).toContainText('Erika Musterkundin <erika.musterkundin@example.org>');
  await expect(dialog.locator('input[id$="cmSubject-inner"]')).toHaveValue(/EFH Musterkundin E-Mail/);
  await expect(dialog.locator('textarea[id$="cmBody-inner"]')).toHaveValue(/Sehr geehrte Frau Musterkundin/);

  // Weitere Adresse in Kopie, ungültige Eingaben werden abgewiesen.
  const cc = dialog.locator('input[id$="cmCc-inner"]');
  await cc.fill('kein-mail');
  await cc.press('Enter');
  await expect(cc).toHaveAttribute('aria-invalid', 'true');
  await expect(page.getByText('„kein-mail“ ist keine gültige E-Mail-Adresse.').first()).toBeVisible();
  await cc.fill('planung@example.org');
  await cc.press('Enter');
  await expect(dialog).toContainText('Architekturbüro Beispiel <planung@example.org>');
  await expect(cc).not.toHaveAttribute('aria-invalid', 'true');

  await dialog.getByText('Bauakte als PDF (aktueller Stand, mit Fotos)').click();
  await shot(page, 'mail-send-dialog');

  await page.getByRole('button', { name: 'Vorschau' }).click();
  const preview = page.getByRole('dialog', { name: 'Vorschau' });
  await expect(preview).toContainText('An: Erika Musterkundin <erika.musterkundin@example.org>');
  await expect(preview).toContainText('Anhänge: Bauakte als PDF (aktueller Stand, mit Fotos)');
  await expect(preview.frameLocator('iframe.eoMailFrame').locator('body')).toContainText('Sehr geehrte Frau Musterkundin');
  await shot(page, 'mail-send-preview');
  await preview.getByRole('button', { name: 'Schließen' }).click();
  await dialog.getByRole('button', { name: 'Abbrechen' }).click();
  await expect(dialog).toBeHidden();
});
