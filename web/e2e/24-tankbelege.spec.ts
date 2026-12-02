import { expect, test } from '@playwright/test';
import { fileURLToPath } from 'node:url';
import { adminPassword, apiCall, choose, nav, pageTitle, signIn, toast } from './helpers';

const fixture = fileURLToPath(new URL('./fixtures/tankliste-beispiel.xlsx', import.meta.url));

test.describe.configure({ mode: 'serial' });

const day = (offset: number) => {
  const d = new Date();
  d.setDate(d.getDate() + offset);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

test('Tankbelege: Hinweise zur Plausibilität, prüfen, freigeben, erstatten, Auswertung je Fahrzeug, Export', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const vehicleId = crypto.randomUUID();
  expect((await apiCall(page, 'PUT', `/api/v1/planning/resources/${vehicleId}`, {
    kind: 'vehicle', name: 'Sprinter 7', identifier: 'LA-EB 707', tankCapacityLiters: 75,
  })).status).toBe(200);
  const save = (body: Record<string, unknown>) => apiCall<{ number: string; id: string }>(page, 'PUT', `/api/v1/fuel-receipts/${crypto.randomUUID()}`,
    { vehicleId, fuelType: 'diesel', paymentMethod: 'fuelCard', ...body });
  expect((await save({ date: day(-6), odometerKm: 81_200, liters: 58.4, amountGross: 99.22 })).status).toBe(200);
  const refund = await save({ date: day(-3), odometerKm: 81_710, liters: 55.1, amountGross: 93.6, paymentMethod: 'private', station: 'Aral Landshut Nord' });
  expect(refund.status).toBe(200);
  expect(refund.json.number).toMatch(/^TB-\d{4}-\d{4}$/);
  const tooMuch = await save({ date: day(-1), odometerKm: 82_300, liters: 90, amountGross: 152.1 });

  await nav(page, 'Tankbelege').click();
  await expect(pageTitle(page)).toContainText('Tankbelege');
  const table = page.locator('[id$="receipts"]');
  const flagged = table.getByRole('row').filter({ hasText: tooMuch.json.number });
  await expect(flagged).toContainText('1 Hinweis');
  await expect(flagged).toContainText('Neu');

  // Beleg öffnen: Hinweis zur Tankgröße, freigeben.
  await flagged.getByText(tooMuch.json.number).click();
  const detail = page.getByRole('dialog', { name: `Tankbeleg ${tooMuch.json.number}` });
  await expect(detail.getByText(/mehr, als in den Tank passt/)).toBeVisible();
  await expect(detail.getByText('Kein Belegfoto vorhanden.')).toBeVisible();
  await detail.getByRole('button', { name: 'Freigeben' }).click();
  await expect(toast(page)).toContainText('freigegeben');
  await expect(flagged).toContainText('Geprüft');

  // Private Auslage: freigeben und als erstattet markieren (Mehrfachauswahl).
  const privateRow = table.getByRole('row').filter({ hasText: refund.json.number });
  await expect(privateRow).toContainText('Privat ausgelegt');
  await privateRow.getByRole('checkbox').click();
  await page.getByRole('button', { name: 'Freigeben', exact: true }).click();
  await expect(privateRow).toContainText('Geprüft');
  await privateRow.getByRole('checkbox').click();
  await page.getByRole('button', { name: 'Erstattet/Gebucht' }).click();
  await expect(privateRow).toContainText('Erstattet');

  // Filter: nur private Auslagen.
  await choose(page, page.getByLabel('Zahlart'), 'Privat ausgelegt');
  await expect(table.getByRole('row').filter({ hasText: tooMuch.json.number })).toHaveCount(0);
  await expect(privateRow).toBeVisible();
  await choose(page, page.getByLabel('Zahlart'), 'Alle Zahlarten');

  // Neuen Beleg im Büro erfassen: Nummer wird automatisch vergeben.
  await page.getByRole('button', { name: 'Beleg erfassen' }).click();
  const form = page.getByRole('dialog', { name: 'Tankbeleg erfassen' });
  await expect(form.getByLabel('Belegnummer')).toHaveAttribute('placeholder', 'wird automatisch vergeben');
  await choose(page, form.getByLabel('Fahrzeug', { exact: true }), 'Sprinter 7');
  await expect(form.getByLabel('Kilometerstand')).toHaveAttribute('placeholder', 'zuletzt 82.300 km');
  await form.getByLabel('Kilometerstand').fill('82300');
  await form.getByLabel('Menge in Litern').first().fill('12,5');
  await form.getByLabel('Betrag brutto').first().fill('6,30');
  await expect(form.getByText(/ungewöhnlich/)).toBeVisible();
  await form.getByLabel('Betrag brutto').first().fill('25,30');
  // Zweite Position: Kanister für die Estrichpumpe.
  await form.getByRole('button', { name: 'Position hinzufügen' }).click();
  await form.getByLabel('Menge in Litern').nth(1).fill('20');
  await form.getByLabel('Betrag brutto').nth(1).fill('40,40');
  await expect(form.getByText('65,70 €')).toBeVisible();
  await form.getByLabel('Tankstelle').fill('Aral');
  await form.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText(/Beleg TB-\d{4}-\d{4} erfasst/);
  await expect(table.getByRole('row').filter({ hasText: '20 l Diesel (Kanister)' })).toContainText('65,70');

  // Auswertung je Fahrzeug.
  await page.getByRole('tab', { name: /Auswertung je Fahrzeug/ }).click();
  const stats = page.locator('[id$="statistics"]').getByRole('row').filter({ hasText: 'Sprinter 7' });
  await expect(stats).toContainText('l/100 km');

  // CSV-Export für die Buchhaltung.
  const csv = await page.evaluate(async () => {
    const response = await fetch('/api/v1/fuel-receipts/export.csv');
    return { status: response.status, type: response.headers.get('content-type'), text: await response.text() };
  });
  expect(csv.status).toBe(200);
  expect(csv.type).toContain('text/csv');
  expect(csv.text).toContain('Umsatz (brutto);Soll/Haben-Kennzeichen');
  expect(csv.text).toContain(refund.json.number);

  // Geräte & Fahrzeuge: Tankbelege und Verbrauch des Fahrzeugs.
  await nav(page, 'Geräte & Fahrzeuge').click();
  await page.getByRole('row', { name: /Sprinter 7/ }).getByRole('button', { name: 'Tankbelege und Verbrauch' }).click();
  const vehicle = page.getByRole('dialog', { name: 'Tankbelege: Sprinter 7 (LA-EB 707)' });
  await expect(vehicle.getByText('Letzte Belege')).toBeVisible();
  await expect(vehicle.getByText(refund.json.number, { exact: false })).toBeVisible();
  await vehicle.getByRole('button', { name: 'Schließen' }).click();
});

test('Tankliste: Excel übernehmen mit Namenszuordnung, Summen je Mitarbeiter und Monat, Ausgabe wie die Liste', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = roles.json.find((r) => r.name === 'Baustelle')!;
  for (const [displayName, userName] of [['Anton Beispiel', 'anton.beispiel'], ['Berta Muster', 'berta.muster']]) {
    expect([201, 409]).toContain((await apiCall(page, 'POST', '/api/v1/users', { displayName, userName, roleIds: [site.id] })).status);
  }
  await nav(page, 'Tankbelege').click();
  await page.getByRole('button', { name: 'Excel-Tankliste übernehmen' }).click();
  const dialog = page.getByRole('dialog', { name: 'Excel-Tankliste übernehmen' });
  const chooser = page.waitForEvent('filechooser');
  await dialog.getByRole('button', { name: 'Datei wählen' }).click();
  await (await chooser).setFiles(`${fixture}`);
  await expect(dialog.getByText(/9 Belege gelesen, 8 übernehmbar, 1 mit Fehlern/)).toBeVisible();
  await expect(dialog.getByText('Datum „30.02.20266“ ist nicht lesbar.')).toBeVisible();

  // Namen zuordnen: Anton und Berta werden vorgeschlagen, Claus bleibt ohne Benutzer (nicht übernehmen).
  await dialog.getByRole('tab', { name: /Namen zuordnen/ }).click();
  const anton = dialog.getByRole('row').filter({ hasText: 'Anton' }).first();
  await expect(anton).toContainText('Anton Beispiel');
  await expect(dialog.getByRole('row').filter({ hasText: 'Claus' })).toContainText('Nicht übernehmen');
  await dialog.getByRole('button', { name: '6 Belege übernehmen' }).click();
  await expect(toast(page)).toContainText('6 Belege übernommen');

  // Summen je Mitarbeiter und Monat (wie „Einzeln berechnet“).
  const range = page.getByLabel('Zeitraum');
  const first = new Date(); first.setDate(1); first.setMonth(first.getMonth() - 1);
  const fmt = (d: Date) => `${String(d.getDate()).padStart(2, '0')}.${String(d.getMonth() + 1).padStart(2, '0')}.${d.getFullYear()}`;
  await range.fill(`${fmt(first)} - ${fmt(new Date())}`);
  await range.press('Enter');
  await page.getByRole('tab', { name: /Summen je Mitarbeiter und Monat/ }).click();
  const summary = page.locator('[id$="summaryBox"]');
  await expect(summary.getByRole('row').filter({ hasText: 'Anton Beispiel' })).toContainText('389,70');
  await expect(summary.getByRole('row').filter({ hasText: 'Berta Muster' })).toContainText('92,90');

  // Erneut hochladen: alles bereits übernommen.
  await page.getByRole('button', { name: 'Excel-Tankliste übernehmen' }).click();
  const again = page.waitForEvent('filechooser');
  await dialog.getByRole('button', { name: 'Datei wählen' }).click();
  await (await again).setFiles(`${fixture}`);
  await expect(dialog.getByText(/6 bereits übernommen/)).toBeVisible();
  await dialog.getByRole('button', { name: 'Abbrechen' }).click();

  // Ausgabe im Aufbau der Liste.
  const files = await page.evaluate(async () => {
    const out: Record<string, { status: number; type: string | null; head: string }> = {};
    for (const format of ['xlsx', 'csv', 'pdf']) {
      const response = await fetch(`/api/v1/fuel-receipts/list.${format}`);
      const bytes = new Uint8Array(await response.arrayBuffer());
      out[format] = { status: response.status, type: response.headers.get('content-type'), head: new TextDecoder().decode(bytes.slice(0, 120)) };
    }
    return out;
  });
  expect(files['xlsx'].status).toBe(200);
  expect(files['xlsx'].head.startsWith('PK')).toBe(true);
  expect(files['csv'].head).toContain('Datum;Name;Menge;Preis;Menge;Preis;Ort;Zeit u. Preis /L;Summe;Kilometerstand');
  expect(files['pdf'].head.startsWith('%PDF-')).toBe(true);
});
