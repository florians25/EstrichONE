import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, layoutIssues, signIn, toast } from './helpers';

// Webformular anlegen, als Kunde absenden (Datei, Statusseite, Nachricht), Anfrage im Büro bearbeiten und in eine Bauakte umwandeln.
const shots = process.env['SCREENSHOT_DIR'] ?? 'test-results';

test('Webformular: anlegen, absenden, beantworten, umwandeln', async ({ page, browser }) => {
  test.setTimeout(150_000);
  page.setDefaultTimeout(15_000);
  await page.setViewportSize({ width: 1440, height: 1000 });
  await signIn(page, 'admin', adminPassword);
  const mark = Date.now().toString(36);

  // Formular aus Vorlage mit eigener Frage
  await page.goto('/anfragen/formulare');
  await page.getByRole('button', { name: 'Verwenden' }).first().click();
  await page.getByRole('textbox', { name: 'Name im Büro' }).fill(`Website ${mark}`);
  await page.getByRole('button', { name: 'Eigene Frage' }).click();
  await expect(page.locator('.eoFormField')).toHaveCount(15);
  await page.locator('.eoFormField').last().getByRole('textbox').first().fill('Etage');
  await page.locator('[id$="formNotify-inner"]').fill('buero@example.com');
  await page.getByRole('button', { name: 'Speichern', exact: true }).click();
  const use = page.getByRole('dialog', { name: 'Formular verwenden' });
  await expect(use.getByRole('textbox').first()).toHaveValue(/<iframe[\s\S]*\/formular\/[0-9a-f]{24}/);
  await page.screenshot({ path: `${shots}/web-formular-einbetten.png` });
  await use.getByRole('button', { name: 'Schließen' }).click();
  await expect(use).toHaveCount(0);
  await expect(page.frameLocator('.eoFormPreviewFrame').getByRole('heading', { name: 'Anfrage Estricharbeiten' })).toBeVisible();
  await expect(page.frameLocator('.eoFormPreviewFrame').getByText('Schritt 1 von 3')).toBeVisible();
  await page.screenshot({ path: `${shots}/web-formular-bearbeiten.png` });
  // Fußleiste bündig am unteren Rand; das Ende des Formulars bleibt darüber sichtbar.
  const steps = page.getByRole('checkbox', { name: /Längere Formulare in Schritten/ });
  await page.locator('.sapFDynamicPageContentWrapper').filter({ visible: true }).evaluate((e) => { e.scrollTop = e.scrollHeight; });
  const footer = (await page.locator('.sapFDynamicPageActualFooterControl').filter({ visible: true }).boundingBox())!;
  const last = (await steps.boundingBox())!;
  expect(last.y + last.height).toBeLessThan(footer.y);
  expect(await layoutIssues(page)).toEqual([]);
  const form = (await apiCall<{ name: string; key: string }[]>(page, 'GET', '/api/v1/inquiries/forms')).json.find((f) => f.name === `Website ${mark}`)!;

  // Kunde: ohne Anmeldung, eigenes Fenster
  const guest = await browser.newContext({ viewport: { width: 900, height: 1300 } });
  const site = await guest.newPage();
  await site.goto(`/formular/${form.key}`);
  const next = site.getByRole('button', { name: 'Weiter' });
  const radio = site.getByRole('radio', { name: 'Neubau' });
  await radio.click();
  await radio.click(); // freiwillige Auswahl wieder aufheben
  await expect(radio).not.toBeChecked();
  await radio.click();
  await site.getByLabel('Estrichart').selectOption('Zementestrich');
  await site.getByLabel('Ungefähre Fläche (m²)').fill('viel');
  await next.click();
  await expect(site.getByText('Bitte eine Zahl angeben, zum Beispiel 120,5.')).toBeVisible();
  await site.getByLabel('Ungefähre Fläche (m²)').fill('120');
  await next.click();
  await expect(site.getByText('Schritt 2 von 3')).toBeVisible();
  await next.click();
  await expect(site.getByText('Bitte ausfüllen.')).toHaveCount(6); // Vor- und Nachname, E-Mail, Adresse
  await site.getByLabel('Vorname').fill('Petra');
  await site.getByLabel('Nachname').fill(`Beispiel ${mark}`);
  await site.getByLabel('E-Mail').fill(`${mark}@example.org`);
  await site.getByLabel('Straße und Hausnummer der Baustelle').fill('Musterweg 4');
  await site.getByLabel('PLZ').fill('99999');
  await site.getByLabel('Ort', { exact: false }).last().fill('Musterstadt');
  await expect(site.getByText('Bitte ausfüllen.')).toHaveCount(0);
  await next.click();
  await expect(site.getByText('Schritt 3 von 3')).toBeVisible();
  await site.getByRole('button', { name: 'Zurück' }).click();
  await expect(site.getByLabel('PLZ')).toHaveValue('99999');
  await next.click();
  await site.getByLabel('Ihre Nachricht').fill('Neubau, Heizestrich im ganzen Haus.');
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
  await site.locator('input[type=file]').setInputFiles({ name: 'Grundriss.png', mimeType: 'image/png', buffer: png });
  await site.locator('input[type=file]').setInputFiles({ name: 'Falsch.png', mimeType: 'image/png', buffer: Buffer.concat([png, png]) });
  await expect(site.locator('.dateien li')).toHaveCount(2); // zweite Auswahl kommt dazu
  await site.getByRole('button', { name: 'Falsch.png entfernen' }).click();
  await site.locator('input[type=file]').setInputFiles({ name: 'Liste.txt', mimeType: 'text/plain', buffer: Buffer.from('x') });
  await expect(site.getByText(/Bitte nur Fotos/)).toBeVisible();
  await expect(site.locator('.dateien li')).toHaveCount(1);
  await site.screenshot({ path: `${shots}/web-formular-kunde.png`, fullPage: true });
  await site.getByLabel('Etage').fill('Erdgeschoss');
  await site.getByRole('button', { name: 'Anfrage senden' }).click();
  await expect(site.getByText('Bitte bestätigen, damit wir')).toBeVisible();
  await site.locator('input[name="_einwilligung"]').check();
  await site.waitForTimeout(2200); // Sperre gegen Programme: zwei Sekunden Mindestzeit
  await site.getByRole('button', { name: 'Anfrage senden' }).click();
  await expect(site.locator('body')).toContainText('eingegangen');
  await site.goto((await site.locator('a[href*="/anfrage/"]').first().getAttribute('href'))!); // öffnet sonst einen neuen Tab
  await expect(site).toHaveURL(/\/anfrage\//);

  // Büro: Anfrage in der Liste, Seite, Notiz und Antwort
  await page.goto('/anfragen');
  await page.getByText(`Petra Beispiel ${mark}`).first().click();
  await expect(page.getByRole('heading', { name: `Petra Beispiel ${mark}` })).toBeVisible();
  await expect(page.locator('.eoInquiryMain')).toContainText('Erdgeschoss');
  await expect(page.getByRole('button', { name: 'Grundriss.png' }).last()).toBeVisible();
  // Notizen stehen als eigene Karte oben, ohne Rollen sichtbar.
  await page.getByRole('button', { name: 'Notiz', exact: true }).click();
  const noteDialog = page.getByRole('dialog', { name: 'Interne Notiz' });
  await noteDialog.getByRole('textbox').fill('Preis erst nach Besichtigung.');
  await noteDialog.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Notiz gespeichert');
  const notes = page.locator('[id$="inquiryNotes"]');
  await expect(notes).toContainText('Preis erst nach Besichtigung.');
  expect((await notes.boundingBox())!.y).toBeLessThan(400);
  await page.getByRole('tab', { name: /Nachrichten/ }).click();
  await page.locator('[id$="inquiryText-inner"]').fill('Passt Ihnen ein Termin am Montag?');
  await page.getByRole('button', { name: 'Senden', exact: true }).click();
  await expect(toast(page)).toContainText('Nachricht gesendet');
  // Mit der Antwort ist die Anfrage in Bearbeitung.
  await expect(page.getByRole('button', { name: 'In Bearbeitung nehmen' })).toBeHidden();
  await page.getByRole('tab', { name: 'Verlauf' }).click();
  await expect(page.locator('[id$="inquiryLog"]')).toContainText('Status: In Bearbeitung');
  await expect(page.locator('[id$="inquiryLog"]')).not.toContainText('Preis erst nach Besichtigung.');
  await page.screenshot({ path: `${shots}/web-anfrage.png` });
  expect(await layoutIssues(page)).toEqual([]);

  // Kunde sieht Antwort und Stand, aber keine Notiz, und antwortet
  await site.reload();
  await expect(site.locator('body')).toContainText('Passt Ihnen ein Termin am Montag?');
  await expect(site.locator('body')).not.toContainText('Besichtigung');
  await site.locator('textarea').fill('Ja, ab 9 Uhr.');
  await site.getByRole('button', { name: /senden/i }).click();
  await expect(site.locator('body')).toContainText('Ja, ab 9 Uhr.');
  await site.screenshot({ path: `${shots}/web-anfrage-status.png`, fullPage: true });

  await page.reload();
  await expect(page.locator('[id$="--customerChat"]')).toContainText('Ja, ab 9 Uhr.');
  await expect(page.getByText('Kunde wartet auf Antwort')).toBeVisible();

  // Umwandeln mit geprüften Angaben
  await page.getByRole('button', { name: 'In Bauakte umwandeln' }).click();
  const convert = page.getByRole('dialog', { name: 'In Bauakte umwandeln' });
  await convert.getByRole('textbox', { name: 'Bauvorhaben' }).fill(`Neubau ${mark}`);
  await expect(convert.getByRole('textbox', { name: 'Straße' })).toHaveValue('Musterweg 4');
  await expect(convert.getByRole('combobox', { name: 'Projektart' })).toContainText(/Neubau|Sanierung/); // aus dem Webformular
  await page.screenshot({ path: `${shots}/web-anfrage-umwandeln.png` });
  await convert.getByRole('button', { name: 'Bauakte anlegen' }).click();
  await expect(page).toHaveURL(/\/bauakten\/[0-9a-f-]{36}/);
  await expect(page.getByRole('heading', { name: new RegExp(`Neubau ${mark}`) }).first()).toBeVisible();
  await expect(page.locator('.eoKeyFact', { hasText: 'Projektart' })).toContainText(/Neubau|Sanierung/);
  await page.screenshot({ path: `${shots}/web-anfrage-bauakte.png` });
  // Fester Hinweis bei den Bemerkungen: bleibt stehen, auch wenn der Text geleert wird.
  const origin = page.locator('.eoFreeText', { hasText: /aus der Anfrage \S+ vom \d\d\.\d\d\.\d{4} übernommen/ });
  await expect(origin).toBeVisible();
  await origin.getByRole('button', { name: 'Bemerkungen bearbeiten' }).click();
  const remarks = page.getByRole('dialog', { name: 'Bemerkungen bearbeiten' });
  await remarks.getByRole('textbox').fill('');
  await remarks.getByRole('button', { name: 'Speichern' }).click();
  await expect(remarks).toBeHidden();
  await expect(origin).toBeVisible();
  await expect(origin).not.toContainText('Neubau, Heizestrich im ganzen Haus.');
  await site.reload();
  await expect(site.locator('body')).toContainText('Neubau, Heizestrich im ganzen Haus.'); // eigene Angaben des Kunden
  await expect(site.locator('body')).not.toContainText(`Neubau ${mark}`); // interner Titel bleibt intern
  await guest.close();

  await page.goto('/anfragen/formulare');
  await expect(page.locator('[id$="formTable"]')).toContainText(`Website ${mark}`);
  await page.screenshot({ path: `${shots}/web-formulare.png` });
  expect(await layoutIssues(page)).toEqual([]);

  // Spam: Zahl im Menü, Absender sperren, Anfrage löschen, Sperre aufheben
  const spam = await browser.newContext();
  const bot = await spam.newPage();
  await bot.goto(`/formular/${form.key}`);
  const ticket = await bot.locator('input[name="_kennung"]').inputValue();
  await bot.waitForTimeout(2200); // Mindestzeit des Formulars
  const sent = await bot.request.post(`/formular/${form.key}`, { multipart: { _kennung: ticket, _einwilligung: 'ja', _webseite: '', projectType: 'Neubau', screedType: 'Zementestrich', areaSquareMeters: '1',
    name: 'Werbung', firstName: 'Max', email: `spam-${mark}@example.org`, phone: '0871 999999', siteStreet: 'Weg 1', sitePostalCode: '99999', siteCity: 'Musterstadt', message: 'Angebot' } });
  expect(sent.ok()).toBe(true);
  await spam.close();
  await page.goto('/anfragen');
  // Zahl am Menüeintrag bleibt auch mit Fokus ein kleiner Kreis (nicht im Fokusrahmen von UI5).
  const menu = page.locator('[id$="--navigationList"] a', { hasText: 'Anfragen' }).first();
  await menu.focus();
  expect((await menu.locator('.eoNavCount').boundingBox())!.width).toBeLessThan(40);
  await expect(menu.locator('.eoNavCount')).toBeVisible();
  // Der Eintrag darf seine eigene Trennlinie nicht überdecken.
  await expect(menu).toHaveCSS('position', 'static');
  await page.getByText('Max Werbung').first().click();
  await page.getByRole('button', { name: 'Weitere' }).click();
  await page.getByRole('menuitem', { name: 'Als Spam melden' }).click();
  await page.getByRole('button', { name: 'Sperren und löschen' }).click();
  await expect(toast(page)).toContainText('Absender gesperrt');
  await expect(page).toHaveURL(/\/anfragen$/);
  await expect(page.getByText('Max Werbung').filter({ visible: true })).toHaveCount(0);
  await page.goto('/anfragen/formulare');
  const blocked = page.locator('[id$="blockedTable"] tbody tr').filter({ hasText: 'sp***@example.org' });
  await blocked.first().getByRole('button', { name: 'Sperre aufheben' }).click();
  await page.getByRole('button', { name: 'Aufheben', exact: true }).click();
  await expect(toast(page)).toContainText('Sperre aufgehoben');
});
