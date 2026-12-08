import { expect, test, type Locator, type Page } from '@playwright/test';
import { adminPassword, pdf, signIn } from './helpers';

/**
 * Bauakte, Dokumente und Dateivorschau ohne Quetschen: Vorschau ganzseitig statt dritter schmaler Spalte, Dokumentliste
 * mindestens 480 Pixel breit, Ablage neben oder (bei wenig Platz) über der Liste, Titel nicht abgeschnitten, Liste und
 * geöffnete Bauakte widersprechen sich nicht. Erfundene Beispieldaten.
 */

const titleText = 'Neubau Familie Ansicht, Heizestrich EG und OG';

/** Abgeschlossene Bauakte mit Dokumenten in mehreren Ordnern über die Module der Web-App anlegen. */
async function seed(page: Page): Promise<{ id: string; number: string; files: Record<string, string> }> {
  await page.waitForFunction(() => !!(window as unknown as { sap?: { ui?: { require?: unknown } } }).sap?.ui?.require);
  return page.evaluate(async ([title, pdfBase64]) => {
    type Api = { get: (p: string, q?: object) => Promise<any>; post: (p: string, b: object) => Promise<any> };
    const load = (names: string[]) => new Promise<any[]>((resolve) => (window as any).sap.ui.require(names, (...m: any[]) => resolve(m)));
    const [api, upload, bauakte] = (await load(['estrichone/util/api', 'estrichone/util/upload', 'estrichone/util/bauakte'])) as [Api, any, any];
    const contact = await api.post('contacts', { id: crypto.randomUUID(), kind: 'person', name: 'Familie Ansicht', customerNumber: null, street: 'Probeweg 3',
      postalCode: '12345', city: 'Beispielstadt', phone: null, email: null, notes: null });
    const created = await api.post('bauakten', { id: crypto.randomUUID(), title, customerId: contact.id, street: 'Probeweg 3', postalCode: '12345',
      city: 'Beispielstadt', description: null, status: 'planned', templateKey: null });
    const bytes = Uint8Array.from(atob(pdfBase64), (c) => c.charCodeAt(0));
    const files: Record<string, string> = {};
    for (const [name, category, folder] of [['Angebot Ansicht.pdf', 'offer', null], ['Grundriss Ansicht.pdf', 'plan', 'Ausführungspläne'],
      ['Bericht Ansicht.pdf', 'protocol', 'Berichte']] as [string, string, string | null][]) {
      files[name] = (await upload.uploadFile(new File([bytes], name, { type: 'application/pdf' }), { bauakteId: created.id, category, folder })).id;
    }
    await bauakte.saveBauakte(await api.get(`bauakten/${created.id}`), { phase: 'completed' });
    return { id: created.id, number: created.number as string, files };
  }, [titleText, pdf.toString('base64')] as const);
}

const width = async (locator: Locator) => (await locator.boundingBox())?.width ?? 0;

/** Text vollständig sichtbar (kein Abschneiden mit Auslassungspunkten). */
async function notTruncated(locator: Locator) {
  const clipped = await locator.evaluate((element) => {
    const nodes = [element, ...element.querySelectorAll('*')] as HTMLElement[];
    return nodes.some((n) => n.scrollWidth > n.clientWidth + 1 && getComputedStyle(n).overflow !== 'visible' && n.clientWidth > 0);
  });
  expect(clipped).toBe(false);
}

/** Alle sichtbaren Knöpfe der Werkzeugleisten liegen vollständig innerhalb der Dokumentliste (nach dem Einblenden der Spalte). */
async function toolbarFits(page: Page) {
  await expect(async () => {
    const pane = page.locator('.eoDocTablePane').filter({ visible: true }).first();
    const box = (await pane.boundingBox())!;
    for (const button of await pane.locator('.sapMTB .sapMBtn').filter({ visible: true }).all()) {
      const b = (await button.boundingBox())!;
      expect(b.x + b.width, await button.textContent() ?? '').toBeLessThanOrEqual(box.x + box.width + 1);
    }
  }).toPass({ timeout: 10_000 });
}

test('Dokumente und Vorschau der Bauakte: großzügig auf 1366, 1920 und Tablet, nichts abgeschnitten', async ({ page }) => {
  test.setTimeout(240_000);
  await page.setViewportSize({ width: 1366, height: 768 });
  await signIn(page, 'admin', adminPassword);
  await page.goto('/bauakten');
  const data = await seed(page);

  // Vorschau: keine dritte schmale Spalte, die Datei bekommt die ganze Breite; PDF ohne geöffnete Seitenleiste.
  await page.goto(`/bauakten/${data.id}/datei/${data.files['Bericht Ansicht.pdf']}?abschnitt=dokumente`);
  const item = page.locator('.eoItemPage');
  await expect(item.getByRole('heading', { name: 'Bericht Ansicht.pdf' })).toBeVisible();
  expect(await width(page.locator('.sapFFCLColumnBegin'))).toBeLessThan(2);
  expect(await width(page.locator('.sapFFCLColumnMid'))).toBeLessThan(2);
  expect(await width(page.locator('.sapFFCLColumnEnd'))).toBeGreaterThan(1000);
  await expect(item.locator('iframe.eoPreviewFrame')).toHaveAttribute('src', /#view=FitH&navpanes=0&pagemode=none$/);
  expect(await width(item.locator('iframe.eoPreviewFrame'))).toBeGreaterThan(600);
  await expect(item.locator('[id$="itemMeta"]')).toContainText('PDF');
  await expect(item.locator('[id$="itemMeta"]')).toContainText('Ablage: Protokolle / Berichte');
  await expect(item.locator('.sapFDynamicPageTitle').getByRole('button', { name: 'Datei herunterladen' })).toBeVisible();
  await expect(item.locator('.sapFDynamicPageTitle').getByRole('button', { name: 'In neuem Tab' })).toBeVisible();
  await expect(item.locator('.sapFDynamicPageTitle').getByRole('button', { name: 'Freigabe anfordern' })).toBeVisible();
  await expect(item.getByRole('link', { name: `${data.number}, ${titleText}` })).toBeVisible();

  // Blättern zwischen den Dateien der Bauakte (neueste zuerst wie in der Ablage), dann zurück zur Bauakte.
  await item.getByRole('button', { name: /^Nächste Datei/ }).click();
  await expect(item.getByRole('heading', { name: 'Grundriss Ansicht.pdf' })).toBeVisible();
  await expect(page).toHaveURL(new RegExp(`/datei/${data.files['Grundriss Ansicht.pdf']}`));
  await item.getByRole('button', { name: /^Vorherige Datei/ }).click();
  await expect(item.getByRole('heading', { name: 'Bericht Ansicht.pdf' })).toBeVisible();
  await item.getByRole('button', { name: 'Schließen' }).click();
  await expect(page).not.toHaveURL(/\/datei\//);
  await expect(page.getByRole('tab', { name: 'Dokumente', exact: true }).filter({ visible: true }).first()).toHaveAttribute('aria-selected', 'true');

  // Bauakte ganzseitig bei 1366: Ablage links, Liste rechts mindestens 480 Pixel, Titel vollständig.
  const tree = page.locator('[id$="folderTree"]').filter({ visible: true });
  const table = page.locator('[id$="docTable"]').filter({ visible: true }).first();
  await expect(tree).toBeVisible();
  await expect.poll(() => width(table)).toBeGreaterThanOrEqual(480);
  await notTruncated(page.locator('[id$="bauakteTitle"]').first());
  await expect(page.locator('[id$="bauakteTitle"]').first()).toHaveText(titleText);
  await toolbarFits(page);
  // Zähler dezent statt „(0)“ im Namen; leere Ordner grau gekennzeichnet.
  await expect(tree.locator('.sapMTreeItemBase').filter({ hasText: /^Rechnungen$/ })).toHaveAttribute('data-empty', 'true');
  await expect(tree.locator('.sapMTreeItemBase').filter({ hasText: /^Pläne/ }).locator('.sapMLIBCounter')).toHaveText('1');

  // Mit eingeblendeter Bauaktenliste: Ablage als Auswahl über der Liste, Liste in voller Breite; Hinweis statt Widerspruch.
  await page.goto(`/bauakten/${data.id}?liste=1&abschnitt=dokumente`);
  const hint = page.locator('[id$="openHint"]');
  await expect(hint).toContainText(`Die geöffnete Bauakte ${data.number} hat den Status „Abgeschlossen“`);
  await expect(page.locator('[id$="folderSelect"]').filter({ visible: true })).toBeVisible();
  await expect(tree).toBeHidden();
  await expect.poll(() => width(page.locator('[id$="docTable"]').filter({ visible: true }).first())).toBeGreaterThanOrEqual(480);
  await toolbarFits(page);
  await hint.getByRole('link', { name: 'Altakten anzeigen' }).click();
  await expect(page).toHaveURL(/status=old/);
  // Die geöffnete Akte steht jetzt in der Liste und ist dort als geöffnet markiert.
  const openRow = page.locator('[id$="bauaktenTable"] tr').filter({ has: page.locator(`a[href="/bauakten/${data.id}"]`) });
  await expect(openRow).toBeVisible();
  await expect(openRow.locator('.sapMLIBNavigated')).toHaveCount(1);
  await expect(hint).toBeHidden();
  await expect(page.locator('.eoDocTablePane').filter({ visible: true })).toBeVisible();

  // Ordner über die Auswahl wählen: die Liste zeigt nur diesen Ordner.
  const select = page.locator('[id$="folderSelect"]').filter({ visible: true });
  await select.click();
  await page.locator('.sapMSelectList li').filter({ hasText: /Berichte/ }).filter({ visible: true }).first().click();
  await expect(page.locator('[id$="docTableTitle"]').filter({ visible: true })).toHaveText('Protokolle / Berichte (1)');

  // 1920 Pixel: Ablage und Liste nebeneinander, auch mit eingeblendeter Bauaktenliste.
  await page.setViewportSize({ width: 1920, height: 1080 });
  await expect(tree).toBeVisible();
  await expect.poll(() => width(page.locator('[id$="docTable"]').filter({ visible: true }).first())).toBeGreaterThanOrEqual(480);
  await toolbarFits(page);

  // Tablet quer: eine Spalte, Liste in voller Breite, Vorschau ganzseitig.
  await page.setViewportSize({ width: 1024, height: 768 });
  await page.goto(`/bauakten/${data.id}?abschnitt=dokumente`);
  await expect.poll(() => width(page.locator('[id$="docTable"]').filter({ visible: true }).first())).toBeGreaterThanOrEqual(480);
  await toolbarFits(page);
  await page.goto(`/bauakten/${data.id}/datei/${data.files['Angebot Ansicht.pdf']}?abschnitt=dokumente`);
  await expect(item.getByRole('heading', { name: 'Angebot Ansicht.pdf' })).toBeVisible();
  expect(await width(page.locator('.sapFFCLColumnEnd'))).toBeGreaterThan(700);
});
