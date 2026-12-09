import { expect, test, type Page } from '@playwright/test';
import { adminNav, adminPassword, apiCall, choose, dialogFitIssues, pageTitle, signIn, toast } from './helpers';
import { LexwareStub, STUB_KEY } from './lexwareStub';

// Lexware Office mit feinen Rechten: Rechtevergabe nach Bereichen mit Vorlagen, Baustellenrollen ohne Lexware (Web blendet alles
// aus, der Server lehnt ab), „Kunden aus Lexware übernehmen“ mit Vorschau, Auswahl und Hintergrundauftrag sowie der Reiter
// „Lexware Office“ der Bauakte bei 1366 und 1920 px (hell und dunkel). Alle Daten sind erfunden.
test.describe.configure({ mode: 'serial' });

const stub = new LexwareStub();
const worker = { login: 'k.vogt', name: 'Karl Vogt', password: 'Estrich-Karl-2026!' };
const role = 'Kolonne Nord';
let bauakte = '';
let lexwareSonnleitner = '';

const shot = async (page: Page, name: string) => {
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/${name}.png` });
};

const box = (page: Page, title: string) => page.locator(`.sapMCb[title="${title}"]`).first();

test.beforeAll(async () => {
  await stub.start();
  lexwareSonnleitner = stub.addContact({ name: 'Sonnleitner Wohnbau GmbH', email: 'bau@sonnleitner.example', street: 'Mühlweg 4', zip: '83101', city: 'Rohrdorf' });
  stub.addContact({ name: 'Fliesen Ostermaier GmbH', email: 'info@ostermaier.example', street: 'Gewerbering 9', zip: '83104', city: 'Tuntenhausen' });
  for (const [name, street, zip, city] of [
    ['Trockenbau Lechner', 'Bachstr. 2', '83109', 'Großkarolinenfeld'], ['Zimmerei Wimmer KG', 'Am Moos 11', '83115', 'Neubeuern'],
    ['Haustechnik Pfeiffer', 'Ringstr. 5', '83119', 'Obing'], ['Architekturbüro Kranz', 'Marktplatz 3', '83122', 'Samerberg'],
    ['Wohnbau Seeblick eG', 'Seestr. 20', '83125', 'Eggstätt'], ['Bauträger Alpenrand GmbH', 'Bergweg 8', '83126', 'Flintsbach'],
  ]) stub.addContact({ name, street, zip, city });
});

test.afterAll(async () => {
  await stub.stop();
});

test('Einrichten: Lexware Office an, Kunde verknüpft, Belege in der Bauakte', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/integrations/lexware', { apiKey: STUB_KEY, baseUrl: stub.url, autoCreate: false, newCustomersSync: false })).status)
    .toBe(200);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { lexware: true } })).status).toBe(200);

  // Vorhandener Kunde mit gleicher Anschrift wie ein Lexware-Kontakt: mögliche Dublette in der Vorschau.
  expect((await apiCall(page, 'POST', '/api/v1/contacts', {
    id: crypto.randomUUID(), kind: 'company', name: 'Fliesen Ostermaier GmbH', street: 'Gewerbering 9', postalCode: '83104', city: 'Tuntenhausen',
    lexwareSync: false, lexwareCreateAnyway: true,
  })).status).toBe(201);

  const customer = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/contacts', {
    id: customer, kind: 'company', name: 'Sonnleitner Wohnbau GmbH', email: 'bau@sonnleitner.example', street: 'Mühlweg 4', postalCode: '83101', city: 'Rohrdorf',
    lexwareSync: false, lexwareCreateAnyway: true,
  })).status).toBe(201);
  expect((await apiCall(page, 'PUT', `/api/v1/lexware/customers/${customer}/sync`, { enabled: true })).status).toBe(200);
  expect((await apiCall(page, 'POST', `/api/v1/lexware/customers/${customer}/link`, { lexwareContactId: lexwareSonnleitner })).status).toBe(200);

  bauakte = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', {
    id: bauakte, title: 'Mehrfamilienhaus Mühlweg, Heizestrich', customerId: customer, street: 'Mühlweg 6', postalCode: '83101', city: 'Rohrdorf',
  })).status).toBe(201);
  const vouchers = [
    stub.addVoucher({ type: 'quotation', status: 'accepted', number: 'AG2611', date: '2026-09-14', dueDate: '2026-10-14', net: 18250, gross: 21717.5,
      contactId: lexwareSonnleitner, title: 'Angebot Heizestrich CAF F5, 65 mm, Mehrfamilienhaus Mühlweg 6, drei Geschosse' }),
    stub.addVoucher({ type: 'invoice', status: 'paid', number: 'RE2640', date: '2026-10-20', dueDate: '2026-11-03', net: 6000, gross: 7140,
      contactId: lexwareSonnleitner, title: '1. Abschlagsrechnung Heizestrich Erdgeschoss' }),
    stub.addVoucher({ type: 'invoice', status: 'open', number: 'RE2671', date: '2026-11-24', dueDate: '2026-12-08', net: 7500, gross: 8925,
      contactId: lexwareSonnleitner, title: '2. Abschlagsrechnung Heizestrich Obergeschoss und Dachgeschoss mit Randdämmstreifen' }),
    stub.addVoucher({ type: 'invoice', status: 'draft', number: null, date: '2026-12-07', net: 4750, gross: 5652.5, contactId: lexwareSonnleitner,
      title: 'Schlussrechnung Heizestrich' }),
  ];
  for (const [i, id] of vouchers.entries()) {
    expect((await apiCall(page, 'POST', `/api/v1/bauakten/${bauakte}/lexware/vouchers/assign`, { lexwareId: id, type: i === 0 ? 'quotation' : 'invoice' })).status)
      .toBe(201);
  }
});

test('Rollen und Rechte: Bereiche mit Beschreibung, Vorlage als Ausgangspunkt, ganzer Bereich auf einmal', async ({ page }) => {
  await page.setViewportSize({ width: 1920, height: 1080 });
  await signIn(page, 'admin', adminPassword);
  await adminNav(page, 'Rollen und Rechte');
  await expect(pageTitle(page)).toHaveText('Rollen und Rechte');

  // Lexware Office ist ein eigener Bereich mit fünf Rechten; die Baustelle hat keines davon, Büro und Bauleitung alle bis auf die Einrichtung.
  await choose(page, page.locator('[id$="roleGroupFilter"]'), 'Lexware Office');
  await expect(page.locator('.sapMGHLI').filter({ hasText: 'Lexware Office' })).toBeVisible();
  for (const label of ['Belege und Beträge sehen', 'Beleg-PDF öffnen', 'Belege zuordnen und Kunden verknüpfen', 'Kunden aus Lexware übernehmen', 'Lexware Office einrichten']) {
    await expect(page.locator('.sapMListTbl').getByText(label, { exact: true }).first()).toBeVisible();
    await expect(box(page, `Baustelle: ${label}`).locator('input')).not.toBeChecked();
  }
  await expect(box(page, 'Büro und Bauleitung: Belege und Beträge sehen').locator('input')).toBeChecked();
  await expect(box(page, 'Büro und Bauleitung: Kunden aus Lexware übernehmen').locator('input')).toBeChecked();
  await expect(page.locator('.sapMGHLI').filter({ hasText: 'Tankbelege' })).toHaveCount(0);

  // Neue Rolle aus der Vorlage „Kolonnenführer“: Baustellenrechte, aber kein Lexware Office.
  await page.getByRole('button', { name: 'Rolle anlegen' }).click();
  const dialog = page.getByRole('dialog', { name: 'Rolle anlegen' });
  await dialog.getByLabel('Name', { exact: true }).fill(role);
  await choose(page, dialog.getByLabel('Ausgangspunkt'), 'Vorlage Kolonnenführer');
  await expect(dialog).toContainText('Lexware Office');
  await dialog.getByRole('button', { name: 'Anlegen' }).click();
  await expect(toast(page)).toContainText('Rolle angelegt');
  const roles = await apiCall<{ id: string; name: string; permissions: string[] }[]>(page, 'GET', '/api/v1/access/roles');
  const created = roles.json.find((r) => r.name === role)!;
  expect(created.permissions).toContain('diary.write');
  expect(created.permissions.filter((p) => p.startsWith('invoices.') || p.startsWith('lexware.'))).toEqual([]);

  // Ganzer Bereich: ein Klick vergibt alle Rechte des Bereichs, ein zweiter entzieht sie wieder.
  await choose(page, page.locator('[id$="roleGroupFilter"]'), 'Lexware Office');
  const area = box(page, `${role}: alle Rechte im Bereich Lexware Office vergeben oder entziehen`);
  await expect(area).toBeVisible();
  await area.click();
  await expect(box(page, `${role}: Beleg-PDF öffnen`).locator('input')).toBeChecked();
  await expect(box(page, `${role}: Lexware Office einrichten`).locator('input')).toBeChecked();
  await page.locator('.eoScrollX').first().evaluate((e) => { e.scrollLeft = 0; e.parentElement?.scrollTo?.({ left: 0 }); });
  await shot(page, 'web-rollen-lexware-hell');
  await area.click();
  await expect(box(page, `${role}: Beleg-PDF öffnen`).locator('input')).not.toBeChecked();

  // Nur „Belege und Beträge sehen“: Bereich halb vergeben, gespeichert ist genau dieses Recht.
  await box(page, `${role}: Belege und Beträge sehen`).click();
  await page.getByRole('button', { name: 'Änderungen speichern' }).click();
  await expect(toast(page)).toContainText('1 Rolle gespeichert');
  const saved = (await apiCall<{ name: string; permissions: string[] }[]>(page, 'GET', '/api/v1/access/roles')).json.find((r) => r.name === role)!;
  expect(saved.permissions.filter((p) => p.startsWith('invoices.') || p.startsWith('lexware.'))).toEqual(['invoices.read']);

  await page.emulateMedia({ colorScheme: 'dark' });
  await page.reload();
  await choose(page, page.locator('[id$="roleGroupFilter"]'), 'Lexware Office');
  await expect(box(page, `${role}: Belege und Beträge sehen`).locator('input')).toBeChecked();
  await shot(page, 'web-rollen-lexware-dunkel');
  await page.emulateMedia({ colorScheme: 'light' });
});

test('Baustelle ohne Lexware Office: nichts zu sehen, der Server lehnt ab', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const roles = await apiCall<{ id: string; name: string }[]>(page, 'GET', '/api/v1/access/roles');
  const site = roles.json.find((r) => r.name === 'Baustelle')!;
  const created = await apiCall<{ oneTimePassword: string }>(page, 'POST', '/api/v1/users', { displayName: worker.name, userName: worker.login, roleIds: [site.id] });
  expect(created.status).toBe(201);
  const customer = (await apiCall<{ customerId: string | null }>(page, 'GET', `/api/v1/bauakten/${bauakte}`)).json.customerId;
  await page.context().clearCookies();

  await signIn(page, worker.login, created.json.oneTimePassword);
  await page.getByLabel('Bisheriges Passwort').fill(created.json.oneTimePassword);
  await page.getByLabel('Neues Passwort', { exact: true }).fill(worker.password);
  await page.getByLabel('Neues Passwort wiederholen').fill(worker.password);
  await page.getByRole('button', { name: 'Passwort ändern' }).click();
  await expect(pageTitle(page)).toContainText(worker.name);

  await page.goto(`/bauakten/${bauakte}`);
  await expect(page.getByRole('heading', { name: 'Mehrfamilienhaus Mühlweg, Heizestrich', level: 1 })).toBeVisible();
  await expect(page.locator('[id$="lexwareButton"]').filter({ visible: true })).toHaveCount(0);
  await expect(page.getByRole('tab', { name: 'Lexware Office', exact: true })).toHaveCount(0);

  await page.goto('/kunden');
  await expect(page.locator('[id$="lexwareImport"]').filter({ visible: true })).toHaveCount(0);
  if (customer) {
    await page.goto(`/kunden/${customer}`);
    await expect(page.getByRole('heading', { name: 'Sonnleitner Wohnbau GmbH' }).first()).toBeVisible();
    await expect(page.locator('[id$="customerSyncLine"]').filter({ visible: true })).toHaveCount(0);
    await expect(page.getByText('Lexware Office', { exact: true }).filter({ visible: true })).toHaveCount(0);
  }

  for (const path of [`/api/v1/bauakten/${bauakte}/lexware`, '/api/v1/lexware/contacts', '/api/v1/lexware/contacts/bulk-import/preview', '/api/v1/settings/integrations/lexware']) {
    expect((await apiCall(page, 'GET', path)).status, path).toBe(403);
  }
  const status = (await apiCall<{ enabled: boolean; canOpen: boolean; canImport: boolean; canManage: boolean }>(page, 'GET', '/api/v1/lexware/status')).json;
  expect(status).toMatchObject({ canOpen: false, canImport: false, canManage: false });
});

test('Kunden aus Lexware übernehmen: Vorschau, Auswahl, Fortschritt, beim zweiten Mal nichts doppelt', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 768 });
  await signIn(page, 'admin', adminPassword);
  await page.goto('/kunden');
  await page.locator('[id$="lexwareImport"]').click();
  const dialog = page.getByRole('dialog', { name: 'Kunden aus Lexware übernehmen' });
  await expect(dialog).toContainText('8 Kunden in Lexware Office: 6 neu, 1 bereits verknüpft, 1 mögliche Dublette');
  await expect(dialog.getByRole('button', { name: '6 Kunden übernehmen' })).toBeEnabled();
  expect(await dialogFitIssues(page)).toEqual([]);
  await shot(page, 'web-lexware-uebernahme-1366-hell');

  // Mögliche Dublette: Treffer mit Grund, nicht vorausgewählt.
  await dialog.getByRole('option', { name: /Mögliche Dubletten/ }).click();
  const duplicate = dialog.getByRole('row').filter({ hasText: 'Fliesen Ostermaier GmbH' });
  await expect(duplicate).toContainText('Mögliche Dublette');
  await expect(duplicate).toContainText('gleiche');
  await dialog.getByRole('option', { name: /Bereits verknüpft/ }).click();
  await expect(dialog.getByRole('row').filter({ hasText: 'Sonnleitner Wohnbau GmbH' })).toContainText('Bereits verknüpft');
  await dialog.getByRole('option', { name: /Zu übernehmen/ }).click();

  await dialog.getByRole('button', { name: '6 Kunden übernehmen' }).click();
  await expect(dialog).toContainText('Übernahme abgeschlossen', { timeout: 30_000 });
  await expect(dialog).toContainText('6 Kunden angelegt, 0 verknüpft, 0 übersprungen.');
  await shot(page, 'web-lexware-uebernahme-fertig-1366-hell');
  const names = async () => (await apiCall<{ name: string }[]>(page, 'GET', '/api/v1/contacts?limit=1000')).json.map((c) => c.name);
  const before = await names();
  expect(before.filter((n) => n === 'Trockenbau Lechner')).toHaveLength(1);
  expect(before.filter((n) => n === 'Fliesen Ostermaier GmbH')).toHaveLength(1);

  // Zweiter Durchgang: nichts mehr neu; ein erneuter Auftrag mit denselben Kontakten legt nichts doppelt an.
  await dialog.getByRole('button', { name: 'Vorschau neu laden' }).click();
  await expect(dialog).toContainText('8 Kunden in Lexware Office: 0 neu, 7 bereits verknüpft, 1 mögliche Dublette');
  const preview = await apiCall<{ items: { contact: { id: string; name: string } }[] }>(page, 'GET', '/api/v1/lexware/contacts/bulk-import/preview');
  const items = preview.json.items.filter((i) => i.contact.name !== 'Fliesen Ostermaier GmbH').map((i) => ({ lexwareContactId: i.contact.id, action: 'create' }));
  expect((await apiCall(page, 'POST', '/api/v1/lexware/contacts/bulk-import', { items })).status).toBe(202);
  await expect.poll(async () => (await apiCall<{ running: boolean }>(page, 'GET', '/api/v1/lexware/contacts/bulk-import')).json.running).toBe(false);
  expect((await apiCall<{ created: number; skipped: number }>(page, 'GET', '/api/v1/lexware/contacts/bulk-import')).json).toMatchObject({ created: 0, skipped: 7 });
  expect((await names()).length).toBe(before.length);

  await page.emulateMedia({ colorScheme: 'dark' });
  await page.reload();
  await page.locator('[id$="lexwareImport"]').click();
  await expect(dialog).toContainText('0 neu, 7 bereits verknüpft');
  await dialog.getByRole('option', { name: /Bereits verknüpft/ }).click();
  await shot(page, 'web-lexware-uebernahme-1366-dunkel');
  await page.emulateMedia({ colorScheme: 'light' });
});

for (const [width, height] of [[1366, 768], [1920, 1080]] as const) {
  test(`Reiter „Lexware Office“ der Bauakte bei ${width} px: vor Subunternehmer, kein Querscrollen, Aktionen nie abgeschnitten`, async ({ page }) => {
    await page.setViewportSize({ width, height });
    await signIn(page, 'admin', adminPassword);
    for (const scheme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: scheme });
      // Ältere Adresse ?abschnitt=lexware führt auf den Reiter; die Adresse nennt danach ?abschnitt=rechnungen.
      await page.goto(`/bauakten/${bauakte}?abschnitt=lexware`);
      // Kein eigenes Fenster und keine Schaltfläche im Kopf mehr: Lexware Office ist ein Reiter, Subunternehmer bleibt ganz rechts.
      await expect(page.locator('[id$="lexwareContact"]')).toBeVisible();
      await expect(page).toHaveURL(/abschnitt=rechnungen/);
      await expect(page.locator('[id$="lexwareButton"]')).toHaveCount(0);
      // Reihenfolge der Reiter (bei 1366 px liegen die letzten im Überlauf „+n“, daher aus allen Reitern der Leiste).
      const tabs = await page.locator('.sapUxAPObjectPageLayout .sapMITBFilter').evaluateAll((all) => all.map((t) => (t.textContent ?? '').trim()).filter(Boolean));
      const lexwareAt = tabs.indexOf('Lexware Office');
      expect(lexwareAt).toBeGreaterThan(0);
      // Der Überlauf-Schalter („Mehr“ bzw. „+n“) zählt nicht als Reiter.
      expect(tabs.slice(lexwareAt + 1).filter((t) => t !== 'Subunternehmer' && t !== 'Mehr' && !/^\+\d+$/.test(t)), tabs.join(' | ')).toEqual([]);
      await expect(page.getByRole('dialog')).toHaveCount(0);

      // Kopf: Kontakt, Abgleich und Links; darunter die Belege mit Aktualisieren und Beleg zuordnen an der Tabelle.
      const head = page.locator('[id$="lexwareContact"]');
      await expect(head.locator('span[id$="lexwareContactName"]')).toHaveText('Sonnleitner Wohnbau GmbH');
      await expect(head.getByRole('link', { name: 'In Lexware öffnen' })).toBeVisible();
      await expect(head.getByRole('link', { name: 'Zum Kunden' })).toBeVisible();
      const table = page.locator('[id$="invoiceTable"]');
      await expect(table.getByRole('row').filter({ hasText: 'RE2671' })).toBeVisible();
      await expect(table.getByRole('row').filter({ hasText: 'AG2611' })).toBeVisible();
      await expect(table.getByRole('button', { name: 'Aktualisieren' })).toBeVisible();
      await expect(table.getByRole('button', { name: 'Beleg zuordnen' })).toBeVisible();
      await page.waitForTimeout(400);

      // Normale Kopfzeile und einzeilige Zeilen.
      const headerHeight = await table.locator('thead tr').first().evaluate((r) => r.getBoundingClientRect().height);
      expect(headerHeight).toBeLessThan(52);
      const heights = await table.locator('tbody tr.sapMListTblRow').evaluateAll((rows) => rows.map((r) => r.getBoundingClientRect().height));
      expect(heights.length).toBeGreaterThanOrEqual(4);
      for (const h of heights) expect(h).toBeLessThan(56);
      // Bei 1366 und 1920 px passen alle wichtigen Spalten in die Zeile (keine Unterzeilen).
      await expect(table.locator('tbody tr.sapMListTblSubRow')).toHaveCount(0);
      await expect(table.locator('thead').getByText('Netto', { exact: true })).toBeVisible();

      // Kein Querscrollen: weder die Seite noch der Inhalt der Objektseite noch die Tabelle.
      const overflow = await table.evaluate((t) => {
        const wrapper = t.closest('.sapUxAPObjectPageWrapper') as HTMLElement | null;
        const doc = document.scrollingElement as HTMLElement;
        const inner = t.querySelector('table') as HTMLElement;
        return { doc: doc.scrollWidth - doc.clientWidth, wrapper: wrapper ? wrapper.scrollWidth - wrapper.clientWidth : 0,
          table: inner.getBoundingClientRect().right - t.getBoundingClientRect().right };
      });
      expect(overflow.doc).toBeLessThanOrEqual(0);
      expect(overflow.wrapper).toBeLessThanOrEqual(0);
      expect(overflow.table).toBeLessThanOrEqual(0.5);

      // Jede Aktionsschaltfläche liegt ganz in der Tabelle, im Fenster und links der senkrechten Bildlaufleiste.
      const issues = await table.evaluate((t) => {
        const area = t.getBoundingClientRect();
        const wrapper = t.closest('.sapUxAPObjectPageWrapper') as HTMLElement | null;
        const right = Math.min(area.right, window.innerWidth, wrapper ? wrapper.getBoundingClientRect().left + wrapper.clientWidth : Infinity);
        return [...t.querySelectorAll('tbody .sapMBtn')].filter((b) => (b as HTMLElement).offsetParent !== null).map((b) => {
          const r = b.getBoundingClientRect();
          const label = b.getAttribute('title') ?? b.textContent ?? '';
          if (r.width === 0) return `${label}: unsichtbar`;
          if (r.left < area.left - 0.5 || r.right > right + 0.5) return `${label}: ${Math.round(r.left)} bis ${Math.round(r.right)}, sichtbar bis ${Math.round(right)}`;
          if ((b as HTMLElement).scrollWidth > (b as HTMLElement).clientWidth + 1) return `${label}: Inhalt abgeschnitten`;
          return '';
        }).filter(Boolean);
      });
      expect(issues).toEqual([]);
      const buttons = await table.locator('tbody .sapMBtn:visible').count();
      expect(buttons).toBeGreaterThanOrEqual(8);
      const name = `${width}-${scheme === 'light' ? 'hell' : 'dunkel'}`;
      await shot(page, `web-lexware-reiter-${name}`);
      await table.evaluate((t) => t.scrollIntoView({ block: 'start' }));
      await shot(page, `web-lexware-belege-${name}`);
    }
    await page.emulateMedia({ colorScheme: 'light' });
  });
}
