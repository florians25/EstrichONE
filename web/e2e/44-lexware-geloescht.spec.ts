import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, signIn } from './helpers';
import { LexwareStub, STUB_KEY } from './lexwareStub';

// In Lexware Office gelöschter Kontakt: Kunde mit Bauakte bleibt mit der Markierung „In Lexware gelöscht“ und steht bei den
// Abweichungen zur Entscheidung. Das Löschen von Kunden ohne Bauakte und die Sicherheitsgrenze prüfen die Backend-Tests
// (LexwareChangeSyncTests): Hier zeigen ältere Verknüpfungen anderer Specs auf andere Lexware-Nachbildungen. Alle Daten sind erfunden.
const stub = new LexwareStub();
const tag = `L${Date.now().toString(36).slice(-4).toUpperCase()}`;

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png` });
};

test.beforeAll(async () => {
  await stub.start();
});

test.afterAll(async () => {
  await stub.stop();
});

test('In Lexware gelöscht: Kunde mit Bauakte bleibt erhalten und markiert, Abweichung zur Entscheidung, Verknüpfung lösen', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/integrations/lexware', {
    apiKey: STUB_KEY, baseUrl: stub.url, customerSync: 'immediate', importNewContacts: false, changeSync: 'both', autoCreate: false,
  })).status).toBe(200);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { lexware: true } })).status).toBe(200);

  const customer = async (name: string, email: string) => {
    const contact = stub.addContact({ name, email, street: 'Gewerbering 5', zip: '84030', city: 'Ergolding' });
    const id = crypto.randomUUID();
    expect((await apiCall(page, 'POST', '/api/v1/contacts', {
      id, kind: 'company', name, email, street: 'Gewerbering 5', postalCode: '84030', city: 'Ergolding', lexwareSync: true, lexwareCreateAnyway: true,
    })).status).toBe(201);
    expect((await apiCall(page, 'POST', `/api/v1/lexware/customers/${id}/link`, { lexwareContactId: contact })).status).toBe(200);
    return { id, contact };
  };
  const withBauakte = await customer(`Bau Beispiel ${tag} KG`, `info@beispiel-${tag.toLowerCase()}.example`);
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', {
    id: crypto.randomUUID(), title: `Heizestrich Musterhalle ${tag}`, street: 'Gewerbering 5', postalCode: '84030', city: 'Ergolding', customerId: withBauakte.id,
  })).status).toBe(201);

  // In Lexware Office gelöscht; der nächste Abgleich stellt das beim gezielten Abruf fest.
  stub.contacts.delete(withBauakte.contact);
  await apiCall(page, 'POST', `/api/v1/lexware/customers/${withBauakte.id}/sync/run`);

  await expect.poll(async () => (await apiCall<{ lexwareGoneAt?: string | null }>(page, 'GET', `/api/v1/contacts/${withBauakte.id}`)).json.lexwareGoneAt ?? null,
    { timeout: 60_000, intervals: [2000] }).not.toBeNull();

  // Kundenliste: Markierung „In Lexware gelöscht“.
  await page.goto('/kunden');
  await page.getByPlaceholder('Name, Nummer, Ort, Telefon, E-Mail, Ansprechpartner').fill(tag);
  await page.getByPlaceholder('Name, Nummer, Ort, Telefon, E-Mail, Ansprechpartner').press('Enter');
  const row = page.getByRole('row').filter({ hasText: `Bau Beispiel ${tag} KG` });
  await expect(row).toContainText('In Lexware gelöscht');
  await shot(page, 'web-kunden-in-lexware-geloescht');

  // Abgleich: offen zur Entscheidung mit „Verknüpfung lösen“ und „Kunden archivieren“.
  await page.goto('/system/lexware-office?reiter=kunden&liste=abweichungen');
  const deviation = page.locator('[id$="lexwareDeviations"]').getByRole('row').filter({ hasText: `Bau Beispiel ${tag} KG` });
  await expect(deviation).toContainText('gelöscht');
  await expect(deviation.getByRole('button', { name: 'Je Feld entscheiden' })).toHaveCount(0);
  await shot(page, 'web-lexware-geloescht-abweichung');
  await deviation.getByRole('button', { name: 'Verknüpfung lösen' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Lösen', exact: true }).click();
  await expect(deviation).toHaveCount(0);
  expect((await apiCall<{ lexwareGoneAt?: string | null }>(page, 'GET', `/api/v1/contacts/${withBauakte.id}`)).json.lexwareGoneAt ?? null).toBeNull();
  // In Lexware Office wurde nichts gelöscht oder archiviert.
  expect(stub.calls.filter((c) => c.method === 'DELETE')).toHaveLength(0);

  // Einstellungen: Regel und Sicherheitsgrenze erklärt.
  await page.goto('/system/lexware-office');
  await expect(page.locator('[id$="lxDeletionText"]')).toContainText('Sicherheitsgrenze: Würde ein Lauf mehr als 20 Kunden oder mehr als 10 Prozent entfernen');
  await page.locator('[id$="lxDeletionText"]').scrollIntoViewIfNeeded();
  await shot(page, 'web-lexware-geloescht-einstellung');
  expect((await apiCall(page, 'PUT', '/api/v1/settings/integrations/lexware', { customerSync: 'off', baseUrl: stub.url })).status).toBe(200);
});
