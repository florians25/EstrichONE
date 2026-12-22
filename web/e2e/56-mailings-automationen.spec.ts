import { expect, test } from '@playwright/test';
import { adminPassword, apiCall, choose, layoutIssues, signIn, toast } from './helpers';

// Kundenmailings (Rundschreiben mit Sperre und Vorschau, Vorlage, Vermerk am Kunden) und Automatisierungen (Vorlage, Probelauf, Einschalten).
const shots = process.env['SCREENSHOT_DIR'] ?? 'test-results';

test('Rundschreiben: Auswahl, Sperre, Vorlage und Vorschau; Vermerk am Kunden', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await signIn(page, 'admin', adminPassword);
  const mark = Date.now().toString(36);
  const anna = crypto.randomUUID();
  const blocked = crypto.randomUUID();
  for (const [id, name] of [[anna, `Anna ${mark}`], [blocked, `Gesperrt ${mark}`]] as const) {
    expect((await apiCall(page, 'POST', '/api/v1/contacts', { id, kind: 'person', name, lexwareSync: false, lexwareSkipCheck: true, salutation: 'Frau', email: `${id}@example.org`, postalCode: '99999', city: 'Musterstadt' })).status).toBe(201);
  }

  await page.goto(`/kunden/${blocked}`);
  await page.getByRole('button', { name: 'Vermerk zu Rundschreiben ändern' }).click();
  const consent = page.getByRole('dialog', { name: 'Rundschreiben' });
  await choose(page, consent.getByRole('combobox'), 'Möchte keine Rundschreiben');
  await consent.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.locator('[id$="customerConsent"]')).toContainText('Keine Rundschreiben');

  await page.goto('/kundenmailings');
  await page.getByRole('button', { name: 'Neues Rundschreiben' }).click();
  await page.getByRole('textbox', { name: 'PLZ beginnt mit' }).fill('99999');
  await page.getByRole('textbox', { name: 'PLZ beginnt mit' }).press('Tab');
  const audience = page.locator('[id$="audienceTable"]');
  await expect(audience).toContainText(`Anna ${mark}`);
  await expect(audience).toContainText('Möchte keine Rundschreiben');
  await page.getByRole('textbox', { name: 'Betreff' }).fill('Betriebsurlaub im August');
  await page.getByRole('textbox', { name: 'Text', exact: true }).fill('{Anrede},\n\nvom 10. bis 21. August haben wir Betriebsurlaub.');
  await expect(page.locator('[id$="mailingSelection"]')).toContainText(/^(\d+) von \1 ausgewählt/);
  await page.screenshot({ path: `${shots}/web-rundschreiben.png` });
  expect(await layoutIssues(page)).toEqual([]);

  await page.getByRole('button', { name: 'Vorschau' }).click();
  const preview = page.getByRole('dialog', { name: 'Vorschau' });
  await expect(preview.getByRole('textbox').last()).toHaveValue(/Sehr geehrte Frau/);
  await preview.getByRole('button', { name: 'Schließen' }).click();

  await page.getByRole('button', { name: 'Als Vorlage speichern' }).click();
  const template = page.getByRole('dialog', { name: 'Neue Vorlage' });
  await template.getByRole('textbox', { name: 'Name der Vorlage' }).fill(`Urlaub ${mark}`);
  await template.getByRole('button', { name: 'Speichern' }).click();
  await expect(template).toBeHidden();
  await page.getByRole('button', { name: 'Abbrechen' }).click();
  await page.getByRole('alertdialog').or(page.getByRole('dialog')).getByRole('button', { name: 'Verwerfen' }).click();
  await page.goto('/kundenmailings?reiter=vorlagen');
  await expect(page.locator('[id$="templateTable"]')).toContainText(`Urlaub ${mark}`);
});

test('Automatisierungen: Vorlage verwenden, Probelauf, speichern, einschalten, löschen', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await signIn(page, 'admin', adminPassword);
  const start = new Date(Date.now() + 2 * 86_400_000).toISOString().slice(0, 10);
  const title = `Regeltest ${Date.now().toString(36)}`;
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id: crypto.randomUUID(), title, street: 'Lindenweg 4', postalCode: '84028', city: 'Landshut', plannedStart: start })).status).toBe(201);
  await page.goto('/verwaltung/automatisierungen');
  await expect(page.locator('.eoPreset').first()).toBeVisible();
  await page.screenshot({ path: `${shots}/web-automatisierungen.png` });
  expect(await layoutIssues(page)).toEqual([]);
  await page.locator('.eoPreset', { hasText: 'Baustelle vorbereiten' }).getByRole('button', { name: 'Verwenden' }).click();
  await expect(page.getByRole('textbox', { name: 'Name der Regel' })).toHaveValue('Baustelle vorbereiten');
  await page.getByRole('button', { name: 'Probelauf' }).click();
  await expect(page.locator('[id$="rulePreview"]')).toContainText(title);
  await page.screenshot({ path: `${shots}/web-automatisierung-regel.png` });
  await page.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('noch ausgeschaltet');
  const row = page.locator('[id$="ruleTable"] tr', { hasText: 'Baustelle vorbereiten' }).first();
  await expect(row).toContainText('5 Tage vor Ausführungsbeginn');
  await row.getByRole('switch').click();
  await expect(toast(page)).toContainText('gilt ab jetzt');
  await row.getByText('Baustelle vorbereiten', { exact: true }).click();
  await page.getByRole('button', { name: 'Löschen' }).click();
  await page.getByRole('alertdialog').or(page.getByRole('dialog')).getByRole('button', { name: 'Löschen' }).click();
  await expect(toast(page)).toContainText('gelöscht');
});
