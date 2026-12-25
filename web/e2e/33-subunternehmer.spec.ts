import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, jpeg, pdf, signIn, toast } from './helpers';

test.describe.configure({ mode: 'serial' });

// Bildschirmfotos nur auf Anforderung (SCREENSHOTS=1, Ordner SCREENSHOT_DIR).
const shot = async (page: Page, name: string) => {
  if (!process.env['SCREENSHOTS']) return;
  await page.waitForTimeout(800);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results/screenshots'}/${name}.png` });
};

const firmId = crypto.randomUUID();
let bauakteId = '';
let foreignId = '';
let oneTimePassword = '';
const portalPassword = 'Kachel-Zugang-7391!';
const portalLogin = 'portal.fliesen@example.org';

async function call<T>(page: Page, method: string, path: string, body?: unknown): Promise<T> {
  const r = await apiCall<T>(page, method, path, body);
  expect(r.status, `${method} ${path}: ${JSON.stringify(r.json)}`).toBeLessThan(300);
  return r.json;
}

async function uploadOffice(page: Page, bauakte: string, name: string, category: string) {
  const id = crypto.randomUUID();
  const bytes = Array.from(pdf);
  await page.evaluate(async ([fileId, akte, fileName, cat, content]) => {
    const data = new Uint8Array(content as number[]);
    const hash = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', data))).map((b) => b.toString(16).padStart(2, '0')).join('');
    const xsrf = decodeURIComponent(document.cookie.split('; ').find((c) => c.startsWith('XSRF-TOKEN='))?.split('=')[1] ?? '');
    const announce = await fetch('/api/v1/files', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-XSRF-TOKEN': xsrf },
      body: JSON.stringify({ id: fileId, bauakteId: akte, kind: 'document', originalName: fileName, contentType: 'application/pdf', sizeBytes: data.length, sha256: hash, category: cat }) });
    if (!announce.ok) throw new Error(`announce ${announce.status}`);
    const put = await fetch(`/api/v1/files/${fileId}/content`, { method: 'PUT', headers: { 'Content-Type': 'application/octet-stream', 'X-XSRF-TOKEN': xsrf }, body: data });
    if (!put.ok) throw new Error(`upload ${put.status}`);
  }, [id, bauakte, name, category, bytes] as const);
  return id;
}

test('Subunternehmerportal: Büro legt Subunternehmer, Zugang und Freigabe an', async ({ page }) => {
  test.setTimeout(180_000);
  await signIn(page, 'admin', adminPassword);
  await call(page, 'PUT', '/api/v1/settings/modules', { modules: { subcontractors: true } });
  const created = await call<{ id: string }>(page, 'POST', '/api/v1/bauakten', {
    id: crypto.randomUUID(), title: 'EFH Portal Sonnenweg', street: 'Sonnenweg 4', postalCode: '84028', city: 'Landshut', latitude: 48.537, longitude: 12.152,
    siteNotes: 'Zufahrt über die Gartenstraße. Schlüssel beim Nachbarn Hausnummer 6. Strom im Keller.',
  });
  bauakteId = created.id;
  foreignId = (await call<{ id: string }>(page, 'POST', '/api/v1/bauakten', { id: crypto.randomUUID(), title: 'MFH Nicht freigegeben', city: 'Moosburg' })).id;
  await uploadOffice(page, bauakteId, 'Grundriss EG.pdf', 'plan');
  await uploadOffice(page, bauakteId, 'Kalkulation intern.pdf', 'office');

  // Verwaltung › Subunternehmer: Firma anlegen.
  await page.goto('/verwaltung/subunternehmer');
  await expect(page.getByRole('heading', { name: 'Subunternehmer', level: 1 })).toBeVisible();
  await call(page, 'PUT', `/api/v1/subcontractors/${firmId}`, { name: 'Fliesen Beispiel GmbH', trade: 'Fliesen', email: 'info@fliesen.example', phone: '0871 5550' });
  await page.reload();
  await expect(page.getByText('Fliesen Beispiel GmbH')).toBeVisible();
  await shot(page, 'web-subunternehmer-liste');

  // Objektseite: Zugang anlegen und einladen (Einmalpasswort einmalig sichtbar).
  await page.getByText('Fliesen Beispiel GmbH').click();
  await expect(page).toHaveURL(new RegExp(`/verwaltung/subunternehmer/${firmId}`));
  await page.getByRole('button', { name: 'Zugang anlegen und einladen' }).click();
  const dialog = page.getByRole('dialog', { name: 'Zugang anlegen und einladen' });
  await dialog.getByLabel('Name').fill('Paul Kachel');
  await dialog.getByLabel('E-Mail').fill(portalLogin);
  await dialog.getByRole('button', { name: 'Anlegen und einladen' }).click();
  const info = page.getByRole('dialog', { name: 'Zugang angelegt' }).or(page.getByRole('alertdialog', { name: 'Zugang angelegt' }));
  await expect(info).toContainText('Einmalpasswort');
  oneTimePassword = ((await info.textContent()) ?? '').match(/Einmalpasswort: (\S+)/)?.[1] ?? '';
  expect(oneTimePassword.length).toBeGreaterThan(6);
  await info.getByRole('button', { name: 'OK' }).click();
  await expect(page.locator('#__xmlview0--accountTable, [id$="accountTable"]').first()).toContainText('Paul Kachel');

  // Freigabe aus der Bauakte heraus: Abschnitt „Subunternehmer“.
  await page.goto(`/bauakten/${bauakteId}?abschnitt=subunternehmer`);
  await page.getByRole('button', { name: 'Für Subunternehmer freigeben' }).click();
  const share = page.getByRole('dialog', { name: 'Für Subunternehmer freigeben' });
  await expect(share).toContainText('Was der Subunternehmer sieht und darf');
  await expect(share).toContainText('So sieht der Subunternehmer die Baustelle');
  await expect(share).toContainText(/Fotos \(0\): nicht sichtbar/);
  // Schalter „Fotos“ einschalten: die Vorschau daneben ändert sich sofort.
  await share.locator('.eoShareArea').filter({ hasText: 'Fotos der Bauakte' }).locator('.sapMSwt').click();
  await expect(share).not.toContainText(/Fotos \(0\): nicht sichtbar/);
  await shot(page, 'web-subunternehmer-freigabe-dialog');
  await share.getByLabel('Hinweis an den Subunternehmer').fill('Fliesen Bad und WC im EG. Bitte vor Beginn die Belegreife abwarten.');
  await share.getByRole('button', { name: 'Freigeben' }).click();
  await expect(toast(page)).toContainText('Bauakte freigegeben');
  await expect(page.locator('[id$="akteShareTable"]')).toContainText('Fliesen Beispiel GmbH');
  await expect(page.locator('[id$="akteShareTable"]')).toContainText('Aktiv');

  // Termin eintragen.
  const shares = await call<{ id: string }[]>(page, 'GET', `/api/v1/subcontractors/shares?bauakteId=${bauakteId}`);
  const day = new Date(Date.now() + 3 * 86_400_000).toISOString().slice(0, 10);
  await call(page, 'PUT', `/api/v1/subcontractors/shares/${shares[0]!.id}/appointments/${crypto.randomUUID()}`,
    { date: day, startTime: '07:30:00', endTime: '16:00:00', title: 'Fliesen Bad EG', note: 'Material liegt in der Garage.' });
  await page.reload();
  await expect(page.locator('[id$="akteShareTable"]')).toContainText('Fliesen Bad EG');
  await shot(page, 'web-subunternehmer-bauakte');

  // Vorschau „So sieht der Subunternehmer die Baustelle“.
  await page.locator('[id$="akteShareTable"]').getByRole('button', { name: 'So sieht der Subunternehmer die Baustelle' }).click();
  const preview = page.getByRole('dialog', { name: /Vorschau/ });
  await expect(preview).toContainText('Grundriss EG.pdf');
  await expect(preview).not.toContainText('Kalkulation intern.pdf');
  await preview.getByRole('button', { name: 'Schließen' }).click();

  // Verwaltung: Übersicht aller laufenden Freigaben.
  await page.goto('/verwaltung/subunternehmer?reiter=freigaben');
  await expect(page.locator('[id$="activeShareTable"]')).toContainText('EFH Portal Sonnenweg');
  await expect(page.locator('[id$="activeShareTable"]')).toContainText('unbefristet');

  // Verlauf der Bauakte nennt die Freigabe.
  const history = await call<{ text: string }[]>(page, 'GET', `/api/v1/bauakten/${bauakteId}/history`);
  expect(history.map((h) => h.text).join('\n')).toContain('für den Subunternehmer „Fliesen Beispiel GmbH“ freigegeben');
});

test('Subunternehmerportal: Subunternehmer sieht nur die freigegebene Baustelle, lädt Fotos hoch und schreibt eine Rückmeldung', async ({ page }) => {
  test.setTimeout(180_000);
  // Eigene Anmeldeseite des Portals mit Firmenlogo; verständliche Fehlermeldung.
  await page.goto('/portal');
  await expect(page).toHaveURL(/\/portal\/anmelden/);
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible();
  // Eigene Gestaltung der Seiten für Kunden und Subunternehmer (css/carbon.css).
  await expect(page.locator('body')).toHaveClass(/eoCarbon/);
  await page.locator('[id$="portalLoginUser"] input').fill(portalLogin);
  await page.locator('[id$="portalLoginPassword"] input').fill('falsch-falsch-falsch');
  await page.getByRole('button', { name: 'Anmelden' }).click();
  await expect(page.locator('[id$="portalLoginError"]')).toContainText('nicht korrekt');
  await shot(page, 'web-portal-anmeldung');
  await page.locator('[id$="portalLoginPassword"] input').fill(oneTimePassword);
  await expect(page.locator('[id$="portalLoginPassword"] input')).toHaveValue(oneTimePassword);
  await page.getByRole('button', { name: 'Anmelden' }).click();
  // Einmalpasswort: erst ein eigenes Passwort, im Stil des Portals (Anmeldung mit Passwortprüfung kann dauern).
  await expect(page).toHaveURL(/\/portal\/passwort/, { timeout: 30_000 });
  // Die Seite leert ihre Felder beim Öffnen und setzt danach den Cursor in das erste Feld: erst dann ausfüllen.
  await expect(page.locator('[id$="portalPwCurrent"] input')).toBeFocused();
  await page.locator('[id$="portalPwCurrent"] input').fill(oneTimePassword);
  await page.locator('[id$="portalPwNew"] input').fill(portalPassword);
  await page.locator('[id$="portalPwRepeat"] input').fill(portalPassword);
  await page.getByRole('button', { name: 'Passwort speichern' }).click();
  await expect(page).toHaveURL(/\/portal$/);
  await expect(page.locator('[id$="portalGreeting"]')).toContainText('Paul Kachel');
  // Kontakt des Betriebs steht auf jeder Seite des Portals.
  await expect(page.locator('.eoCbContact')).toContainText('Ihr Kontakt');
  await expect(page.locator('.sapTntSideNavigation')).toHaveCount(0);
  const card = page.locator('.eoPortalSiteCard').filter({ hasText: 'EFH Portal Sonnenweg' });
  await expect(card).toBeVisible();
  await expect(card).toContainText('neue Datei');
  await expect(card).toContainText('Fliesen Bad EG');
  await expect(page.getByText('MFH Nicht freigegeben')).toHaveCount(0);
  await shot(page, 'web-portal-baustellen');

  // Andere Seiten führen zurück ins Portal; die API lehnt alles außerhalb ab.
  await page.goto('/bauakten');
  await expect(page).toHaveURL(/\/portal$/);
  expect((await apiCall(page, 'GET', '/api/v1/bauakten')).status).toBe(403);
  expect((await apiCall(page, 'GET', `/api/v1/portal/sites/${foreignId}`)).status).toBe(404);

  await card.getByRole('button', { name: 'Öffnen' }).click();
  await expect(page).toHaveURL(new RegExp(`/portal/baustellen/${bauakteId}`));
  await expect(page.getByText('Zufahrt über die Gartenstraße', { exact: false })).toBeVisible();
  await expect(page.getByText('Fliesen Bad und WC im EG', { exact: false })).toBeVisible();
  await expect(page.getByText('Fliesen Bad EG').first()).toBeVisible();
  await shot(page, 'web-portal-baustelle');

  // Reiter „Pläne und Dokumente“: gruppiert, neu seit dem letzten Besuch, Vorschau im Portal.
  await page.getByRole('tab', { name: /Pläne und Dokumente/ }).click();
  const docs = page.locator('[id$="portalDocList"]');
  await expect(docs).toContainText('Grundriss EG.pdf');
  await expect(docs).toContainText('Pläne');
  await expect(docs).toContainText('Neu');
  await expect(page.getByText('Kalkulation intern.pdf')).toHaveCount(0);
  await docs.getByText('Grundriss EG.pdf').click();
  const viewer = page.getByRole('dialog', { name: 'Vorschau' });
  await expect(viewer.locator('iframe.eoViewerFrame')).toBeVisible();
  await viewer.getByRole('button', { name: 'Schließen' }).click();

  // Hochladen: mehrere Dateien mit Fortschritt.
  await page.locator('[id$="portalUpload"]').click();
  const upload = page.getByRole('dialog', { name: 'Fotos und Dokumente hochladen' });
  const chooser = page.waitForEvent('filechooser');
  await upload.getByRole('button', { name: 'Dateien auswählen' }).click();
  await (await chooser).setFiles([{ name: 'Bad-EG.jpg', mimeType: 'image/jpeg', buffer: jpeg }, { name: 'Aufmass Bad.pdf', mimeType: 'application/pdf', buffer: pdf }]);
  await expect(upload).toContainText('Bad-EG.jpg');
  await expect(upload).toContainText('Aufmass Bad.pdf');
  await upload.getByRole('button', { name: 'Hochladen' }).click();
  await expect(toast(page)).toContainText('2 Dateien hochgeladen');
  await page.getByRole('tab', { name: /Fotos/ }).click();
  await expect(page.locator('[id$="psPhotos"]').locator('img, .sapMImg').first()).toBeVisible();

  // Nachrichten als Chatverlauf.
  await page.getByRole('tab', { name: /Nachrichten/ }).click();
  await page.locator('[id$="portalMessageInput"] textarea').fill('Bad EG verfliest, Fugen folgen morgen.');
  await page.locator('[id$="portalSend"]').click();
  await expect(toast(page)).toContainText('Nachricht gesendet');
  await expect(page.locator('.eoPortalBubble').filter({ hasText: 'Bad EG verfliest, Fugen folgen morgen.' })).toContainText('gesendet');
  await shot(page, 'web-portal-rueckmeldung');
});

test('Subunternehmerportal: Büro sieht Upload, Rückmeldung und Verlauf', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const history = await call<{ text: string }[]>(page, 'GET', `/api/v1/bauakten/${bauakteId}/history`);
  const texts = history.map((h) => h.text).join('\n');
  expect(texts).toContain('hat ein Foto im Portal hochgeladen');
  expect(texts).toContain('hat im Portal eine Nachricht geschrieben');
  await page.goto(`/bauakten/${bauakteId}?abschnitt=subunternehmer`);
  await page.locator('[id$="akteShareTable"]').getByRole('button', { name: /Nachrichten/ }).click();
  const messages = page.getByRole('dialog', { name: /Nachrichten/ });
  await expect(messages).toContainText('Bad EG verfliest');
  await shot(page, 'web-subunternehmer-nachrichten');
  await messages.getByRole('button', { name: 'Schließen' }).click();
  // Die Rückmeldung ist im Portal jetzt als gelesen markiert.
  const msgs = await call<{ text: string; readAt: string | null }[]>(page, 'GET', `/api/v1/subcontractors/shares/${(await call<{ id: string }[]>(page, 'GET', `/api/v1/subcontractors/shares?bauakteId=${bauakteId}`))[0]!.id}/messages`);
  expect(msgs.find((m) => m.text.startsWith('Bad EG verfliest'))?.readAt).toBeTruthy();
  // Modul wieder aus (Ausgangszustand für andere Tests).
  await call(page, 'PUT', '/api/v1/settings/modules', { modules: { subcontractors: false } });
});
