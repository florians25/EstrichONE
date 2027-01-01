import { writeFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, openMaterialRequest, openSection, signIn, toast } from './helpers';
import { fetchPdfText } from './pdfText';

// Bestellmodul: Materialanforderung aus der Bauakte mit Artikelsuche (Materialstamm und Lexware Office), Materialliste als PDF,
// Disposition (Lager oder Bestellung), Bestellung mit PDF-Vorschau und E-Mail mit PDF im Anhang, Wareneingang, Einstellung
// „Material ausschließlich aus Lexware Office“.
test.describe.configure({ mode: 'serial' });

const shots = process.env['E2E_SHOTS'];

/** PDF vom Server holen und für die Prüfung ablegen (nur mit E2E_SHOTS). */
async function savePdf(page: Page, url: string, name: string) {
  if (!shots) return;
  const base64 = await page.evaluate(async (u) => {
    const bytes = new Uint8Array(await (await fetch(u)).arrayBuffer());
    let text = '';
    for (const b of bytes) text += String.fromCharCode(b);
    return btoa(text);
  }, url);
  writeFileSync(`${shots}/${name}`, Buffer.from(base64, 'base64'));
}

test('Material anfordern, disponieren, bestellen mit Vorschau und E-Mail, Wareneingang', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { lexware: true, lexwareArticles: true, orders: true, materials: true } })).status).toBe(200);
  // E-Mail-Konto (Versand läuft im Hintergrund; hier zählt, dass die Mail mit Anhang im Versandprotokoll steht).
  expect((await apiCall(page, 'PUT', '/api/v1/mail/settings', {
    enabled: true, host: '127.0.0.1', port: 2599, security: 'none', userName: null, password: null, clearPassword: false,
    fromAddress: 'buero@estrichbau.example', fromName: 'Estrichbau E2E', replyTo: null,
  })).status).toBe(200);

  const supplierId = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/suppliers/${supplierId}`, {
    id: supplierId, name: 'Baustoffhandel Isartal KG', customerNumber: 'K-2040', contactName: 'Frau Berger', email: 'bestellung@isartal.example', phone: '0871 4455',
  })).status).toBe(200);
  const materialId = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/materials/${materialId}`, {
    id: materialId, name: 'Randdämmstreifen 10 mm', articleNumber: 'RD-10', category: 'edgeStrip', unit: 'Rolle', supplierId, price: 4.1,
  })).status).toBe(200);
  const articleId = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/lexware/articles/${articleId}`, {
    id: articleId, title: 'Zementestrich CT-C25-F4 Sackware 40 kg', kind: 'product', articleNumber: 'ZE-2540', unit: 'Sack', netPrice: 8.9, taxRate: 19,
  })).status).toBe(200);
  const bauakteId = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', {
    id: bauakteId, title: 'Wohnanlage Isarauen', street: 'Auenweg 12', postalCode: '84034', city: 'Landshut', status: 'planned',
  })).status).toBe(201);

  // Bauakte: Material anfordern im eigenen Fenster, ohne Lieferant und Lager; Enter setzt den Text auf die Liste.
  await page.goto(`/bauakten/${bauakteId}`);
  const request = await openMaterialRequest(page);
  const entry = request.locator('#matReqEntry input');
  const group = (name: string) => request.locator('#matReqGroup').getByText(name, { exact: true }).click();
  const material = (row: number) => request.locator('tbody tr.sapMLIB').nth(row).locator('input').first();
  const amount = (row: number) => request.locator('tbody tr.sapMLIB').nth(row).getByRole('spinbutton');
  await request.getByRole('button', { name: 'Anfordern', exact: true }).click();
  await expect(request).toContainText('Bitte mindestens eine Position eintragen.');
  // Freie Eingabe: Menge und Einheit werden erkannt, zwei Positionen in einem Satz werden zwei Zeilen.
  await entry.fill('10 Rollen Folie, 2 Eimer Haftgrund');
  await entry.press('Enter');
  await expect(request).not.toContainText('Bitte mindestens eine Position eintragen.');
  await expect(entry).toBeFocused();
  await expect(entry).toHaveValue('');
  await expect(material(0)).toHaveValue('Folie');
  await expect(amount(0)).toHaveValue('10');
  await expect(material(1)).toHaveValue('Haftgrund');
  // Reiter für das Übliche: Sand und Dämmung ergänzen Bezeichnung und Einheit.
  await group('Sand');
  await entry.fill('5 t 0/8');
  await entry.press('Enter');
  await expect(material(2)).toHaveValue('Sand 0/8');
  await group('Dämmung');
  await entry.fill('120 EPS 40 mm');
  await request.getByRole('button', { name: 'Auf die Liste' }).click();
  await expect(material(3)).toHaveValue('Dämmung EPS 40 mm');
  await expect(request.locator('tbody tr.sapMLIB').nth(3).getByRole('combobox').first()).toHaveValue('m²');
  await group('Sonstiges');
  // Büro: gleich als bestellt vermerken, mit Händler.
  await request.locator('tbody tr.sapMLIB').nth(2).getByRole('checkbox', { name: 'Bestellt' }).click();
  await request.locator('tbody tr.sapMLIB').nth(2).getByPlaceholder('Bestellt bei (optional)').fill('Baustoffhandel Muster');
  if (shots) await page.screenshot({ path: `${shots}/material-freie-eingabe.png` });
  for (let left = 3; left >= 0; left--) {
    await request.getByRole('button', { name: 'Position entfernen' }).first().click();
    await expect(request.getByRole('button', { name: 'Position entfernen' })).toHaveCount(left);
  }
  // Artikel nachrangig über den Knopf unter dem Textfeld.
  const pick = async (row: number, search: string, name: RegExp) => {
    await request.getByRole('button', { name: 'Aus Artikeln wählen' }).click();
    const picker = page.getByRole('dialog', { name: 'Artikel wählen' });
    await picker.getByRole('searchbox').fill(search);
    await picker.getByRole('listitem').or(picker.getByRole('option')).filter({ hasText: name }).filter({ hasText: search }).first().click();
    await expect(picker).toBeHidden();
    await expect(material(row)).toHaveValue(name);
  };
  await pick(0, 'ZE-25', /Zementestrich CT-C25-F4/);
  await amount(0).fill('60');
  // Suche über die Artikelnummer: gleichnamige Artikel (z. B. aus Lexware Office) bleiben außen vor.
  await pick(1, 'RD-10', /Randdämmstreifen 10 mm/);
  await amount(1).fill('8');
  // Was noch im Textfeld steht, wird mit angefordert.
  await entry.fill('Kantenschutz');
  if (shots) await page.screenshot({ path: `${shots}/material-anfordern-fenster.png` });
  await request.getByRole('button', { name: 'Anfordern', exact: true }).click();
  await expect(toast(page)).toContainText('3 Positionen angefordert');
  await expect(request).toBeHidden();
  await openSection(page, 'Material');
  await expect(page.locator('[data-sap-ui$="--needsTable"]')).toBeVisible();
  const shop = page.locator('[data-sap-ui$="--shoppingList"]');
  await expect(shop.getByRole('heading', { name: 'Materialbedarf' })).toBeVisible();
  await expect(shop.getByRole('row').filter({ has: page.locator('input[value="Kantenschutz"]') })).toHaveCount(1);
  // Menge in der Liste ändern und abhaken.
  const edge = shop.getByRole('row').filter({ has: page.locator('input[value="Kantenschutz"]') });
  await edge.getByRole('spinbutton').fill('5');
  // Gespeichert, bevor abgehakt wird (sonst baut die gespeicherte Zeile die Knöpfe neu auf).
  const quantitySaved = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/material-requests/lines/'));
  await edge.getByRole('spinbutton').press('Tab');
  expect((await quantitySaved).status()).toBe(200);
  // „Bestellt“ mit Händler, die Zeile bleibt dabei stehen; dann doch aus dem Lager.
  await edge.getByRole('checkbox', { name: 'Bestellt' }).click();
  await expect(toast(page)).toContainText('Kantenschutz: Bestellt');
  const merchantSaved = page.waitForResponse((r) => r.request().method() === 'PUT' && r.url().includes('/material-requests/lines/'));
  await edge.getByPlaceholder('Bestellt bei (optional)').fill('Baustoffhandel Muster');
  await edge.getByPlaceholder('Bestellt bei (optional)').press('Tab');
  expect(((await (await merchantSaved).json()) as { orderedFrom: string }).orderedFrom).toBe('Baustoffhandel Muster');
  if (shots) await page.screenshot({ path: `${shots}/materialbedarf-bestellt.png` });
  await edge.getByRole('checkbox', { name: 'Bestellt' }).click();
  await expect(edge.getByPlaceholder('Bestellt bei (optional)')).toBeHidden();
  await edge.getByRole('button', { name: 'Aus Lager' }).click();
  await expect(toast(page)).toContainText('Kantenschutz: Aus Lager');
  await expect(shop).toContainText('Aus Lager');
  if (shots) await page.screenshot({ path: `${shots}/einkaufsliste-web.png` });

  // Materialliste als PDF: enthält alle eingetragenen Positionen, auch eine eben geänderte Bemerkung (Speichern wird abgewartet).
  await edge.getByRole('textbox', { name: 'Bemerkung' }).fill('Ecken im Treppenhaus');
  await page.locator('[data-sap-ui$="--materialListPdf"]').click();
  const preview = page.getByRole('dialog', { name: 'Materialliste' });
  const frame = preview.locator('iframe.eoOrderPdf');
  await expect(frame).toBeVisible();
  const src = (await frame.getAttribute('src'))!;
  expect(src).toContain(`bauakteId=${bauakteId}`);
  const text = await fetchPdfText(page, src);
  for (const expected of ['Zementestrich CT-C25-F4', 'ZE-2540', '60', 'Sack', 'Randdämmstreifen 10 mm', 'RD-10', 'Rolle', 'Kantenschutz', 'Stk',
    'Aus Lager bereitgestellt', 'Ecken im Treppenhaus', 'MATERIALLISTE', 'BEZEICHNUNG', 'ART.-NR.', 'BESTELLT', 'GELIEFERT', 'LIEFERTERMIN',
    'HINWEISE', 'Blatt 1 von 1']) {
    expect(text).toContain(expected);
  }
  expect(text).not.toContain('Keine Positionen');
  if (shots) await page.screenshot({ path: `${shots}/materialliste-vorschau.png` });
  await preview.getByRole('button', { name: 'Schließen' }).click();
  const list = await page.evaluate(async (id) => {
    const r = await fetch(`/api/v1/material-requests/list.pdf?bauakteId=${id}`);
    return { status: r.status, type: r.headers.get('content-type'), start: new TextDecoder().decode((await r.arrayBuffer()).slice(0, 5)) };
  }, bauakteId);
  expect(list).toEqual({ status: 200, type: 'application/pdf', start: '%PDF-' });
  await savePdf(page, `/api/v1/material-requests/list.pdf?bauakteId=${bauakteId}`, 'materialliste.pdf');

  // Disposition: Randdämmstreifen aus dem Lager, Zementestrich bestellen.
  await page.goto('/materialanforderungen');
  const table = page.locator('[data-sap-ui$="--requestTable"]');
  await expect(table).toContainText('Wohnanlage Isarauen');
  if (shots) await page.screenshot({ path: `${shots}/disposition.png` });
  await table.getByRole('row').filter({ hasText: 'Randdämmstreifen 10 mm' }).locator('.sapMListTblSelCol').click();
  await page.locator('[data-sap-ui$="--requestStock"]').click();
  const stock = page.getByRole('dialog', { name: /Aus dem Lager bereitstellen/ });
  await stock.locator('textarea').fill('Lager Regal 4');
  await stock.getByRole('button', { name: 'Bereitstellen' }).click();
  await expect(toast(page)).toContainText('aus dem Lager bereitgestellt');
  // Ansicht „offen“: die bereitgestellte Position verschwindet nach dem Neuladen.
  await expect(table).not.toContainText('Randdämmstreifen 10 mm');
  await page.waitForTimeout(500);
  // „Bestellt“ erledigt mit einem Klick und lässt sich zurücknehmen.
  const status = async (name: string) => {
    await page.locator('[data-sap-ui$="--requestStatus"]').click();
    await page.getByRole('option', { name, exact: true }).click();
  };
  const cement = table.getByRole('row').filter({ hasText: 'Zementestrich' });
  await cement.getByRole('checkbox', { name: 'Bestellt' }).click();
  await expect(toast(page)).toContainText('bestellt');
  // Die Zeile bleibt für den Händler stehen und verschwindet erst mit dem nächsten Laden aus „Offen“.
  await cement.getByPlaceholder('Bestellt bei (optional)').fill('Baustoffhandel Muster');
  await cement.getByPlaceholder('Bestellt bei (optional)').press('Tab');
  await expect(toast(page)).toContainText('Händler gespeichert');
  await status('Bestellt');
  await expect(cement).toHaveCount(1);
  if (shots) await page.screenshot({ path: `${shots}/disposition-bestellt.png` });
  await expect(cement.getByPlaceholder('Bestellt bei (optional)')).toHaveValue('Baustoffhandel Muster');
  await cement.getByRole('checkbox', { name: 'Bestellt' }).click();
  await expect(toast(page)).toContainText('wieder offen');
  await status('Offen');
  await expect(cement).toHaveCount(1);
  await cement.locator('.sapMListTblSelCol').click();
  await page.locator('[data-sap-ui$="--requestMore"]').getByRole('button').or(page.locator('button[data-sap-ui*="requestMore"]')).first().click();
  await page.getByRole('menuitem', { name: 'Bestellung beim Lieferanten anlegen' }).click();
  const convert = page.getByRole('dialog', { name: /In Bestellung umwandeln/ });
  await convert.locator('.sapMSlt').first().click();
  await page.getByRole('option', { name: 'Baustoffhandel Isartal KG' }).click();
  await convert.getByRole('button', { name: 'Bestellung anlegen' }).click();
  await expect(page).toHaveURL(/\/bestellungen\/[0-9a-f-]{36}/);
  await expect(page.locator('[data-sap-ui$="--orderLines"]')).toContainText('angefordert für');

  // Objektseite: Vorschau mit echtem PDF, E-Mail mit Anhang.
  await page.locator('[data-sap-ui$="--orderSend"]').click();
  const send = page.getByRole('dialog', { name: /Vorschau und bestellen/ });
  await expect(send.locator('iframe.eoOrderPdf')).toBeVisible();
  await expect(send.getByRole('textbox', { name: 'An', exact: true })).toHaveValue('bestellung@isartal.example');
  await expect(send.getByRole('textbox', { name: 'Text', exact: true })).toHaveValue(/Guten Tag Frau Berger,/);
  await expect(send).toContainText(/Bestellung B-\d{4}-\d{4} Baustoffhandel Isartal KG\.pdf/);
  await page.waitForTimeout(1500);
  if (shots) await page.screenshot({ path: `${shots}/pdf-vorschau.png` });
  await savePdf(page, page.url().replace(/.*\/bestellungen\//, '/api/v1/material-orders/') + '/pdf?preview=true', 'bestellung.pdf');
  await send.getByRole('button', { name: 'Bestellen und senden' }).click();
  await expect(toast(page)).toContainText('an bestellung@isartal.example gesendet');
  const log = await apiCall<{ attachmentNames: string | null }[]>(page, 'GET', '/api/v1/mail/log');
  expect(log.json.some((m) => (m.attachmentNames ?? '').includes('Baustoffhandel Isartal KG.pdf'))).toBe(true);

  // Wareneingang: teilweise geliefert.
  await expect(page.locator('[data-sap-ui$="--orderStatusField"]')).toContainText('Bestellt');
  await page.locator('[data-sap-ui$="--orderReceive"]').click();
  const receipt = page.getByRole('dialog', { name: /Wareneingang/ });
  await receipt.getByLabel('Jetzt geliefert Position 1').fill('40');
  await receipt.locator('textarea').fill('Rest folgt am Freitag');
  await receipt.getByRole('button', { name: 'Wareneingang buchen' }).click();
  await expect(toast(page)).toContainText('teilweise geliefert');
  await expect(page.locator('[data-sap-ui$="--orderStatusField"]')).toContainText('Teilweise geliefert');
  await expect(page.locator('[data-sap-ui$="--orderHistory"]')).toContainText('Rest folgt am Freitag');
  await expect(page.locator('[data-sap-ui$="--orderHistory"]')).toContainText('Per E-Mail bestellt an bestellung@isartal.example');
  if (shots) await page.screenshot({ path: `${shots}/objektseite.png` });

  // List Report je Lieferant ohne Kennzahlenkacheln.
  await page.goto('/bestellungen');
  await expect(page.locator('[data-sap-ui$="--orderTable"]')).toContainText('Baustoffhandel Isartal KG');
  await expect(page.locator('.eoKpiBar')).toHaveCount(0);
  if (shots) await page.screenshot({ path: `${shots}/bestellliste.png` });

  // Bauakte: Stand je Position und Verlauf.
  await page.goto(`/bauakten/${bauakteId}?abschnitt=material`);
  await expect(shop.getByRole('row').filter({ has: page.locator('input[value^="Zementestrich"]') })).toContainText('In Bestellung B-');
  await expect(shop.getByRole('row').filter({ has: page.locator('input[value^="Randdämmstreifen"]') })).toContainText('Aus Lager');
  if (shots) await page.screenshot({ path: `${shots}/bauakte-material.png` });
  const history = await apiCall<{ action: string }[]>(page, 'GET', `/api/v1/bauakten/${bauakteId}/history`);
  for (const action of ['bauakte.material_requested', 'bauakte.material_decided', 'bauakte.material_ordered', 'bauakte.order_sent']) {
    expect(history.json.some((h) => h.action === action)).toBe(true);
  }
});

test('Einstellungen: Material ausschließlich aus Lexware Office', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/system/firmendaten?bereich=module');
  const lexwareOnly = page.locator('[data-sap-ui$="--setOrdersLexwareOnly"]');
  await lexwareOnly.scrollIntoViewIfNeeded();
  await expect(page.locator('[data-sap-ui$="--setFreeOrderLines"]')).toHaveAttribute('aria-disabled', 'true');
  await lexwareOnly.click();
  if (shots) await page.screenshot({ path: `${shots}/einstellungen.png` });
  await page.locator('[data-sap-ui$="--settingsSaveFooter"]').click();
  await expect(toast(page)).toBeVisible();
  const settings = await apiCall<{ settings: { materials: { ordersFromLexwareOnly: boolean } } }>(page, 'GET', '/api/v1/settings');
  expect(settings.json.settings.materials.ordersFromLexwareOnly).toBe(true);

  // Nur abgeglichene Artikel aus Lexware Office; der lokale Eintrag ohne Verknüpfung und der Materialstamm stehen nicht zur Wahl.
  const catalog = await apiCall<{ source: string; articles: { source: string }[] }>(page, 'GET', '/api/v1/material-orders/catalog');
  expect(catalog.json.source).toBe('lexware');
  expect(catalog.json.articles.every((a) => a.source === 'lexware')).toBe(true);

  // Zurück auf den Ausgangsstand für die folgenden Tests.
  const current = await apiCall<{ settings: Record<string, Record<string, unknown>>; version: number }>(page, 'GET', '/api/v1/settings');
  current.json.settings['materials']['ordersFromLexwareOnly'] = false;
  expect((await apiCall(page, 'PUT', '/api/v1/settings', { settings: current.json.settings, version: current.json.version })).status).toBe(200);
});
