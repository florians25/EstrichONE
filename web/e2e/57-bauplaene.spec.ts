import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, layoutIssues, openSection, signIn, toast } from './helpers';

// Digitale Baupläne: Plan öffnen, Maßstab über eine bekannte Strecke, Fläche messen, Markierung, Rückgängig, Übernahme in das Aufmaß.

/** Kleiner Grundriss als PDF (A4 quer): Räume und Maßkette, 1 Meter = 40 Punkt. */
function planPdf(): Buffer {
  const line = (x1: number, y1: number, x2: number, y2: number) => `${x1} ${y1} m ${x2} ${y2} l S`;
  const text = (x: number, y: number, t: string) => `BT /F1 14 Tf ${x} ${y} Td (${t}) Tj ET`;
  const content = ['3 w', '121 160 600 320 re S', line(441, 160, 441, 480), line(121, 320, 441, 320), '1 w', line(121, 120, 721, 120), line(121, 110, 121, 130), line(721, 110, 721, 130),
    text(400, 126, '15,00 m'), text(240, 400, 'Wohnen'), text(240, 240, 'Kueche'), text(540, 320, 'Halle'), text(121, 520, 'Grundriss Erdgeschoss')].join('\n');
  const objects = ['<</Type/Catalog/Pages 2 0 R>>', '<</Type/Pages/Kids[3 0 R]/Count 1>>',
    '<</Type/Page/Parent 2 0 R/MediaBox[0 0 842 595]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>',
    `<</Length ${content.length}>>stream\n${content}\nendstream`, '<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>'];
  let out = '%PDF-1.4\n';
  const offsets = objects.map((o, i) => {
    const at = out.length;
    out += `${i + 1} 0 obj${o}endobj\n`;
    return at;
  });
  const start = out.length;
  out += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n${offsets.map((o) => `${String(o).padStart(10, '0')} 00000 n \n`).join('')}trailer<</Size ${objects.length + 1}/Root 1 0 R>>\nstartxref\n${start}\n%%EOF\n`;
  return Buffer.from(out, 'latin1');
}

/** Klick auf eine Stelle des Plans, angegeben in PDF-Punkten von oben links. */
async function at(page: Page, x: number, y: number, double = false): Promise<void> {
  const box = (await page.locator('.eoPlanStage').boundingBox())!;
  const point = [box.x + (x / 842) * box.width, box.y + (y / 595) * box.height] as const;
  await (double ? page.mouse.dblclick(...point) : page.mouse.click(...point));
}

test('Bauplan: Maßstab, Fläche messen und in das Aufmaß übernehmen', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await signIn(page, 'admin', adminPassword);
  const id = crypto.randomUUID();
  expect((await apiCall(page, 'POST', '/api/v1/bauakten', { id, title: `Bauplan ${Date.now().toString(36)}`, street: 'Lindenweg 4', postalCode: '84028', city: 'Landshut' })).status).toBe(201);

  await page.goto(`/bauakten/${id}`);
  await openSection(page, 'Baupläne');
  await page.getByRole('button', { name: 'Plan hochladen' }).click();
  const upload = page.getByRole('dialog', { name: 'Plan hochladen' });
  await upload.locator('input.eoFileInput').setInputFiles({ name: 'Grundriss EG.pdf', mimeType: 'application/pdf', buffer: planPdf() });
  await upload.getByRole('button', { name: 'Hochladen', exact: true }).click();
  await expect(upload).toBeHidden();
  await page.locator('[id$="planTable"]').getByText('Grundriss EG.pdf').click();
  const sheet = page.locator('[id$="planSheet"]');
  await expect(sheet.locator('.eoPlanStage canvas')).toHaveAttribute('width', /[1-9]\d{2}/);
  await expect(sheet).toContainText('Kein Maßstab');

  // Fläche ohne Maßstab führt zuerst zum Maßstab.
  const tools = sheet.locator('[id$="planTools"]');
  await tools.getByText('Fläche').click();
  await expect(sheet).toContainText('deren Länge Sie kennen');
  await sheet.locator('.eoPlanViewer').scrollIntoViewIfNeeded();
  await at(page, 121, 475);
  await at(page, 721, 475);
  const scale = page.getByRole('dialog', { name: 'Maßstab festlegen' });
  await scale.getByRole('textbox').fill('15,00');
  await scale.getByRole('button', { name: 'Übernehmen' }).click();
  await expect(scale).toBeHidden();
  await expect(sheet).toContainText('Über 15 m');

  // Wohnen: 320 x 160 Punkt, also 8 x 4 m.
  await tools.getByText('Fläche').click();
  await at(page, 121, 115);
  await at(page, 441, 115);
  await at(page, 441, 275);
  await at(page, 121, 275);
  await sheet.getByRole('button', { name: 'Fertig' }).click();
  const form = page.getByRole('dialog', { name: 'Fläche' });
  await form.getByRole('textbox', { name: 'Bezeichnung' }).fill('Wohnen');
  await form.getByRole('button', { name: 'Speichern' }).click();
  await expect(form).toBeHidden();
  const list = sheet.locator('[id$="planShapes"]');
  await expect(list).toContainText('Wohnen');
  const area = Number(/(\d+,\d{2}) m²/.exec(await list.innerText())![1].replace(',', '.'));
  expect(Math.abs(area - 32)).toBeLessThan(0.6);

  await tools.getByText('Strecke').click();
  await at(page, 441, 115);
  await at(page, 721, 115, true);
  await expect(list).toContainText('Strecke 1');
  await expect(list).toContainText(/[67],\d{2} m/);

  await tools.getByText('Markierung').click();
  await at(page, 580, 200);
  const pin = page.getByRole('dialog', { name: 'Markierung' });
  await pin.getByRole('textbox', { name: 'Bezeichnung' }).fill('Bodenablauf');
  await pin.getByRole('button', { name: 'Speichern' }).click();
  await expect(list).toContainText('Bodenablauf');
  await expect(sheet).toContainText('Gespeichert');
  await tools.getByText('Ansehen').click();
  await page.waitForTimeout(400);
  await page.screenshot({ path: `${process.env['SCREENSHOT_DIR'] ?? 'test-results'}/web-bauplan.png` });
  expect(await layoutIssues(page)).toEqual([]);

  await list.getByRole('row', { name: /Strecke 1/ }).getByRole('button', { name: 'Messung löschen' }).click();
  await expect(list).not.toContainText('Strecke 1');
  await sheet.getByRole('button', { name: 'Rückgängig' }).click();
  await expect(list).toContainText('Strecke 1');

  await sheet.getByRole('button', { name: 'Ins Aufmaß übernehmen' }).click();
  const transfer = page.getByRole('dialog', { name: 'Flächen in das Aufmaß übernehmen' });
  await transfer.getByRole('button', { name: 'Übernehmen', exact: true }).click();
  await expect(toast(page)).toContainText('übernommen');
  const sheets = await apiCall<{ net: number; basis: string }[]>(page, 'GET', `/api/v1/bauakten/${id}/measurements`);
  expect(sheets.json[0].basis).toBe('plan');
  expect(Math.abs(sheets.json[0].net - area)).toBeLessThan(0.02);

  await page.reload();
  await openSection(page, 'Baupläne');
  await expect(page.locator('[id$="planTable"]')).toContainText('3');
});
