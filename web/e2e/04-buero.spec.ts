import { expect, test } from '@playwright/test';
import { adminNav, adminPassword, apiCall, choose, helpNav, jpeg, nav, pageTitle, signIn, toast } from './helpers';

test.describe.configure({ mode: 'serial' });

test('IT-Ticket als normaler Benutzer im Web anlegen (Kategorie, Priorität, Bildschirmfoto), eigene Tickets mit Verlauf', async ({ page }) => {
  await signIn(page, 'l.brandl', 'Estrich-Lukas-2026!');
  await helpNav(page, 'Helpdesk');
  await expect(page.getByText('Ihre IT-Meldungen mit Verlauf')).toBeVisible();
  await page.getByRole('button', { name: 'Neues Ticket' }).click();
  const dialog = page.getByRole('dialog', { name: 'Neues IT-Ticket' });
  await dialog.getByLabel('Kurzbeschreibung').fill('Tablet zeigt keine Pläne an');
  await choose(page, dialog.getByLabel('Kategorie'), 'App-Fehler');
  await choose(page, dialog.getByLabel('Priorität'), 'Hoch');
  await dialog.getByRole('textbox', { name: /^Beschreibung/ }).fill('Seit dem Update bleibt die Planansicht weiß.');
  const chooser = page.waitForEvent('filechooser');
  await dialog.getByRole('button', { name: 'Anhang oder Bildschirmfoto' }).click();
  await (await chooser).setFiles({ name: 'bildschirm.jpg', mimeType: 'image/jpeg', buffer: jpeg });
  await expect(dialog.getByText('bildschirm.jpg')).toBeVisible();
  await dialog.getByRole('button', { name: 'Ticket anlegen' }).click();

  await expect(page).toHaveURL(/\/it-center\/helpdesk\/[0-9a-f-]{36}/);
  await expect(page.locator('[id$="ticketTitle"]')).toHaveText('Tablet zeigt keine Pläne an');
  await expect(page.locator('#ticketTags, [id$="ticketTags"]').getByText('Hoch')).toBeVisible();
  await expect(page.locator('.eoTimeline').getByAltText('bildschirm.jpg')).toBeVisible();
  // Keine Bearbeitungsfunktionen für Melder.
  await expect(page.getByText('Interne Notiz (für den Melder unsichtbar)')).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Mir zuweisen' })).toHaveCount(0);
  await page.getByLabel('Antwort oder Notiz').fill('Neustart hat nicht geholfen.');
  await page.getByRole('button', { name: 'Senden', exact: true }).click();
  await expect(page.locator('.eoTimeline').getByText('Neustart hat nicht geholfen.')).toBeVisible();

  // Liste links („Meine Tickets“) mit Priorität; Suche filtert.
  const row = page.locator('[id$="hdList"] li').filter({ hasText: 'Tablet zeigt keine Pläne an' });
  await expect(row).toContainText('Hoch');
  await page.locator('[id$="hdSearch"] input').fill('gibt es nicht');
  await expect(row).toHaveCount(0);
  await page.locator('[id$="hdSearch"] input').fill('');
});

test('Helpdesk: Meldung bearbeiten, interne Notiz, Lösung dokumentieren', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const created = await apiCall(page, 'POST', '/api/v1/tickets', {
    id: crypto.randomUUID(), title: 'Drucker im Büro druckt nicht', category: 'officeIt', source: 'web', reporterBlocked: true,
    diagnostics: { appVersion: '1.0.0', platform: 'Web' },
  });
  expect(created.status).toBe(201);

  await helpNav(page, 'Helpdesk');
  await expect(page.locator('[id$="hdTitle"]')).toHaveText('Helpdesk');
  // Arbeitsplatz der IT: Liste mit Ansichten; ein Klick öffnet das Ticket.
  const row = page.locator('[id$="hdTable"] tr').filter({ hasText: 'Drucker im Büro druckt nicht' });
  await expect(row.getByText('Kann nicht arbeiten')).toBeVisible();
  await row.first().locator('td').nth(2).click();
  await expect(page).toHaveURL(/\/it-center\/helpdesk\//);

  await page.getByLabel('Antwort oder Notiz').fill('Toner prüfen, vermutlich leer');
  await page.getByText('Interne Notiz (für den Melder unsichtbar)').click();
  await page.getByRole('button', { name: /Notiz speichern|Senden|Antwort senden/ }).first().click();
  await expect(page.locator('.eoTimeline').getByText('Toner prüfen, vermutlich leer')).toBeVisible();

  await choose(page, page.getByLabel('Status', { exact: true }), 'Gelöst');
  await page.getByLabel(/Lösung/).fill('Toner gewechselt.');
  await page.getByRole('button', { name: 'Speichern', exact: true }).click();
  await expect(page.getByText(/Status geändert: Gelöst|hat den Status|Status: .* → Gelöst/).first()).toBeVisible();
});

test('Büro: Telefon-Schnellerfassung mit Wiedervorlage, Anfrage erfassen und in Bauakte umwandeln, Tagesübersicht', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.getByRole('button', { name: 'Telefon' }).click();
  const quick = page.getByRole('dialog', { name: /Telefon-Schnellerfassung/ });
  await expect(quick).toContainText('Gespräch läuft');
  await quick.getByLabel('Wer ruft an?').fill('Herr Bauer');
  await quick.getByLabel('Notiz').fill('Fragt nach Termin für Erstbegehung');
  await quick.getByText('Wiedervorlage', { exact: true }).click();
  await quick.getByRole('button', { name: /Speichern/ }).click();
  await expect(toast(page)).toContainText('gespeichert');

  await nav(page, 'Anrufe').click();
  await expect(pageTitle(page)).toHaveText('Anrufe');
  await expect(page.getByText('Herr Bauer').first()).toBeVisible();
  await expect(page.getByText('Fragt nach Termin für Erstbegehung').first()).toBeVisible();

  await nav(page, 'Anfragen').click();
  await page.getByRole('button', { name: 'Anfrage erfassen' }).click();
  const form = page.getByRole('dialog', { name: 'Anfrage erfassen' });
  await form.getByLabel('Name', { exact: true }).fill('Petra Lang');
  await form.getByLabel('Firma').fill('Lang Bau GmbH');
  await form.getByLabel('Anliegen').fill('Heizestrich Halle Süd');
  await form.getByLabel('Ort', { exact: true }).fill('Landshut');
  await form.getByRole('button', { name: 'Speichern' }).click();
  // Nach dem Speichern öffnet sich die Seite der Anfrage; sie steht auch in der Liste.
  await expect(page).toHaveURL(/\/anfragen\/[0-9a-f-]{36}/);
  await nav(page, 'Anfragen').click();
  await page.getByRole('row', { name: /Heizestrich Halle Süd/ }).click();
  await page.getByRole('button', { name: 'In Bearbeitung nehmen' }).click();
  await page.getByRole('button', { name: 'In Bauakte umwandeln' }).click();
  const convert = page.getByRole('dialog', { name: 'In Bauakte umwandeln' });
  await expect(convert.getByRole('textbox', { name: 'Bauvorhaben' })).toHaveValue('Heizestrich Halle Süd, Landshut'); // Vorschlag aus Anliegen und Ort
  await convert.getByRole('textbox', { name: 'Bauvorhaben' }).fill('Heizestrich Halle Süd');
  await convert.getByRole('button', { name: 'Bauakte anlegen' }).click();
  await expect(page.getByRole('heading', { name: 'Heizestrich Halle Süd' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Lang Bau GmbH' })).toBeVisible();

  await nav(page, 'Tagesübersicht').click();
  await expect(pageTitle(page)).toContainText('Tagesübersicht');
});

test('Material: Lieferant und Artikel anlegen, Bestellungen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await nav(page, 'Lieferanten').click();
  await page.getByRole('button', { name: 'Lieferant anlegen' }).click();
  const supplier = page.getByRole('dialog', { name: 'Lieferant anlegen' });
  await supplier.getByLabel('Name', { exact: true }).fill('Baustoff Huber KG');
  await supplier.getByLabel('Unsere Kundennummer').fill('K-4711');
  await supplier.getByLabel('Telefon (Disposition)').fill('0871 99887');
  await supplier.getByLabel('Bestellhinweise').fill('Bestellschluss 12 Uhr für Lieferung am Folgetag');
  await supplier.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.getByRole('row', { name: /Baustoff Huber KG/ })).toContainText('K-4711');
  // Lieferantennummer vergibt der Server aus dem Nummernkreis (Standard 70{NNNN}).
  await expect(page.getByRole('row', { name: /Baustoff Huber KG/ }).first()).toContainText(/70\d{4}/);

  await nav(page, 'Materialstamm').click();
  await page.getByRole('button', { name: 'Artikel anlegen' }).click();
  const material = page.getByRole('dialog', { name: 'Artikel anlegen' });
  await material.getByLabel('Bezeichnung').fill('Randdämmstreifen 8 mm');
  await choose(page, material.getByLabel('Kategorie'), 'Randdämmstreifen');
  await choose(page, material.getByLabel('Einheit'), 'Rolle', 'Rolle');
  await material.getByLabel('Einkaufspreis je Einheit (netto)').fill('12,90');
  await choose(page, material.getByLabel('Standardlieferant'), 'Baustoff Huber KG');
  await material.getByRole('heading', { name: 'Artikel anlegen' }).click();
  await material.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.getByRole('row', { name: /Randdämmstreifen 8 mm/ })).toContainText('12,90');
  await expect(page.getByRole('row', { name: /Randdämmstreifen 8 mm/ }).first()).toContainText(/50\d{4}/);

  await nav(page, 'Bestellungen').click();
  await expect(pageTitle(page)).toHaveText('Bestellungen');
});

test('Kunden bearbeiten, Baustellenkarte, Firmendaten und Protokoll', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await nav(page, 'Kunden').click();
  await expect(pageTitle(page)).toHaveText('Kunden');
  await page.getByRole('button', { name: 'Bearbeiten: Familie Kraus' }).click();
  const dialog = page.getByRole('dialog', { name: 'Kunde bearbeiten' });
  await dialog.getByRole('textbox', { name: 'Telefonnummer 1' }).fill('0871 654321');
  await dialog.getByRole('button', { name: 'Nummer hinzufügen' }).click();
  await dialog.getByRole('textbox', { name: 'Telefonnummer 2' }).fill('0171 1112223');
  await dialog.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.getByRole('row', { name: /Familie Kraus/ })).toContainText('0871 654321');
  await expect(page.getByRole('row', { name: /Familie Kraus/ })).toContainText('0171 1112223');
  // Kundenseite mit Bauakten des Kunden.
  await page.getByRole('row', { name: /Familie Kraus/ }).getByText('Familie Kraus', { exact: true }).click();
  await expect(page).toHaveURL(/\/kunden\/[0-9a-f-]{36}/);
  await expect(pageTitle(page)).toHaveText('Familie Kraus');
  await page.getByRole('tab', { name: 'Bauakten' }).click();
  await expect(page.getByRole('row', { name: /Kraus/ }).first()).toBeVisible();

  await nav(page, 'Baustellenkarte').click();
  await expect(page.getByRole('heading', { name: 'Baustellenkarte' }).first()).toBeVisible();

  await adminNav(page, 'Systemeinstellungen');
  await expect(pageTitle(page)).toHaveText('Systemeinstellungen');

  await adminNav(page, 'Protokoll');
  await expect(pageTitle(page)).toHaveText('Protokoll');
  await expect(page.getByText('Benutzer angelegt').first()).toBeVisible();
});
