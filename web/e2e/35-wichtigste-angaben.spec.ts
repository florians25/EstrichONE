import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, signIn, toast } from './helpers';

// Verwaltung › Stammdaten › Wichtigste Angaben: bis zu zehn Felder der Basisdaten wählen und ordnen. Die Bauakte zeigt sie
// oben, den Rest unter „Alle Basisdaten“; „Bemerkungen“ steht immer da (auch leer) und ist direkt bearbeitbar.
const shot = (page: Page, name: string) => process.env['SCREENSHOTS']
  ? page.waitForTimeout(700).then(() => page.screenshot({ path: `test-results/screenshots/${name}.png` }))
  : Promise.resolve();

const keyFacts = (page: Page) => page.locator('.eoKeyFacts').filter({ visible: true });
const factLabels = (page: Page) => keyFacts(page).locator('.eoKeyFact .sapMLabel');

test('Wichtigste Angaben wählen und ordnen, Bauakte zeigt sie oben, Bemerkungen immer', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/forms/bauakte/key-fields', { keyFields: null })).status).toBe(200);
  const id = crypto.randomUUID();
  const created = await apiCall(page, 'POST', '/api/v1/bauakten', {
    id, title: 'Wichtigste Angaben EFH Beispiel', city: 'Landshut',
    project: { projectType: 'newBuild', objectType: 'efh', construction: 'heated', strengthClass: 'C25-F4', heatingType: 'water', screedType: 'ct', baseLeveling: 'eps075', nominalThicknessMm: 65, totalArea: 142.5, underfloorHeating: true, priority: 'high', floors: 'EG, OG' },
  });
  expect(created.status).toBe(201);

  // Vorgabe: Projektart, alle Estrichdaten, Gesamtfläche und Wunschtermin; Bemerkungen leer, aber sichtbar.
  await page.goto(`/bauakten/${id}`);
  await expect(factLabels(page)).toHaveText(['Projektart', 'Estrichart', 'Ausgleich Bodenplatte', 'Konstruktion', 'Nenndicke', 'Gesamtfläche',
    'Fußbodenheizung', 'Art der Fußbodenheizung', 'Festigkeitsklasse', 'Wunschtermin'], { timeout: 30_000 });
  await expect(keyFacts(page)).toContainText('65 mm');
  await expect(keyFacts(page)).toContainText('Neubau');
  // Estrichart und Ausgleich der Bodenplatte stehen zusammen.
  await expect(keyFacts(page)).toContainText('Zementestrich (CT)');
  await expect(keyFacts(page)).toContainText('EPS-Estrich WLG 075');
  await shot(page, 'ausgleich-bodenplatte');
  const remarks = page.locator('.eoFreeText').filter({ visible: true }).filter({ hasText: 'Bemerkungen' });
  await expect(remarks).toContainText('Keine Bemerkungen');
  const all = page.locator('[id$="allBaseData"]').filter({ visible: true });
  await expect(page.getByText('Alle Basisdaten', { exact: true }).filter({ visible: true })).toBeVisible();
  await expect(all).toContainText('Objektart');
  await expect(all).toContainText('Priorität');
  await expect(all.getByText('Estrichart', { exact: true })).toHaveCount(0);

  // Bemerkungen direkt bearbeiten.
  await remarks.getByRole('button', { name: 'Bemerkungen bearbeiten' }).click();
  const editor = page.getByRole('dialog', { name: 'Bemerkungen bearbeiten' });
  await editor.getByRole('textbox').fill('Estrich erst nach Freigabe der Heizungsfirma einbringen.');
  await editor.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toHaveText('Gespeichert');
  await expect(remarks).toContainText('Estrich erst nach Freigabe der Heizungsfirma einbringen.');
  expect((await apiCall<{ description: string }>(page, 'GET', `/api/v1/bauakten/${id}`)).json.description)
    .toBe('Estrich erst nach Freigabe der Heizungsfirma einbringen.');

  // Verwaltung: Auswahl ändern (entfernen, hinzufügen, verschieben).
  await page.goto('/verwaltung/stammdaten');
  await page.locator('.eoMdList').getByText('Wichtigste Angaben', { exact: true }).click();
  const pane = page.locator('[id$="keyFieldsPane"]');
  const table = pane.locator('[id$="keyFieldTable"]');
  await expect(table.getByRole('row')).toHaveCount(11);
  await expect(pane.locator('[id$="keyFieldAdd"]')).toBeDisabled();
  await expect(pane.getByText('Vorgabe', { exact: true })).toBeVisible();
  await shot(page, 'wichtigste-angaben-verwaltung');

  for (const label of ['Projektart', 'Ausgleich Bodenplatte', 'Konstruktion', 'Art der Fußbodenheizung', 'Festigkeitsklasse', 'Fußbodenheizung', 'Wunschtermin', 'Gesamtfläche']) {
    await table.getByRole('button', { name: `${label} entfernen` }).click();
    // Die Tabelle zeichnet die Zeilen neu: erst danach weiter, sonst trifft der nächste Klick die Nachbarzeile.
    await expect(table.getByRole('button', { name: `${label} entfernen`, exact: true })).toHaveCount(0);
  }
  await expect(table.getByRole('row')).toHaveCount(3);
  await pane.locator('[id$="keyFieldAdd"]').click();
  const add = page.getByRole('dialog', { name: 'Feld hinzufügen' });
  await choose(page, add.getByLabel('Feld'), 'Priorität (Bauvorhaben)');
  await add.getByRole('button', { name: 'Hinzufügen' }).click();
  // Priorität ganz nach oben.
  // Nach jedem Schritt die neue Position abwarten: die Tabelle zeichnet die Zeilen neu, ein zweiter Klick auf den alten Knopf ginge verloren.
  await table.getByRole('button', { name: 'Priorität nach oben' }).click();
  await expect(table.getByRole('row').nth(2)).toContainText('Priorität');
  await table.getByRole('button', { name: 'Priorität nach oben' }).click();
  await expect(table.getByRole('row').nth(1)).toContainText('Priorität');
  await expect(page.locator('[id$="mdFooter"]')).toContainText('Ungespeicherte Änderungen');
  await page.locator('[id$="mdSave"]').click();
  await expect(toast(page)).toHaveText('Wichtigste Angaben gespeichert');
  const saved = await apiCall<{ keyFields: string[]; isDefault: boolean }>(page, 'GET', '/api/v1/forms/bauakte/key-fields');
  expect(saved.json).toMatchObject({ keyFields: ['priority', 'screedType', 'nominalThicknessMm'], isDefault: false });

  // Server lehnt mehr als zehn ab.
  const tooMany = await apiCall(page, 'PUT', '/api/v1/forms/bauakte/key-fields',
    { keyFields: ['priority', 'screedType', 'nominalThicknessMm', 'totalArea', 'objectType', 'floors', 'construction',
      'strengthClass', 'insulation', 'plannedStart', 'plannedEnd'] });
  expect(tooMany.status).toBe(422);

  // Bauakte: neue Reihenfolge oben, Gesamtfläche jetzt unter „Alle Basisdaten“.
  await page.goto(`/bauakten/${id}`);
  await expect(factLabels(page)).toHaveText(['Priorität', 'Estrichart', 'Nenndicke']);
  await expect(keyFacts(page)).toContainText('Hoch');
  await expect(all).toContainText('Gesamtfläche');
  await expect(all.getByText('Priorität', { exact: true })).toHaveCount(0);
  await expect(remarks).toBeVisible();
  await shot(page, 'wichtigste-angaben-bauakte');

  // Zurück auf die Vorgabe.
  expect((await apiCall(page, 'PUT', '/api/v1/forms/bauakte/key-fields', { keyFields: null })).status).toBe(200);
  expect((await apiCall(page, 'DELETE', `/api/v1/bauakten/${id}`)).status).toBeLessThan(500);
});
