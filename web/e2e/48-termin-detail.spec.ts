import { expect, test, type Page } from '@playwright/test';
import { adminPassword, signIn } from './helpers';

// Termin im Kalender: Schnellerfassung neben dem gewählten Zeitraum (Platzhalter „(Kein Titel)“), Detail als Popover neben dem
// Termin, großer Editor mit Wiederholungsvorlage, formatierter Beschreibung und höchstens drei Anhängen, Kontextmenü mit Farbe.
test.describe.configure({ mode: 'serial' });

const pad = (n: number) => String(n).padStart(2, '0');
const run = Date.now().toString(36).slice(-4);
/** Ein Mittwoch einige Wochen voraus (Werktag, außerhalb der Termine anderer Tests und früherer Läufe). */
const day = (() => {
  const d = new Date();
  d.setDate(d.getDate() + 15 + 7 * (Date.now() % 40));
  while (d.getDay() !== 3) d.setDate(d.getDate() + 1);
  return d;
})();
const iso = `${day.getFullYear()}-${pad(day.getMonth() + 1)}-${pad(day.getDate())}`;
const pdf = (name: string) => Buffer.from(`%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n${name}`);

const shots = process.env['E2E_SHOT_DIR'];
async function shot(page: Page, name: string) {
  if (!shots) return;
  await page.locator('.sapMMsgStrip', { hasText: 'Update verfügbar' })
    .evaluateAll((strips) => strips.forEach((s) => ((s as HTMLElement).style.display = 'none')));
  await page.locator('.eoToast').evaluateAll((toasts) => toasts.forEach((t) => ((t as HTMLElement).style.display = 'none')));
  await page.waitForTimeout(700);
  await page.screenshot({ path: `${shots}/${name}.png` });
}

test('Kalender: Schnellerfassung, Detail neben dem Termin, Editor mit Formatierung, höchstens drei Anhänge, Farbe per Rechtsklick', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await signIn(page, 'admin', adminPassword);
  await page.goto(`/kalender?ansicht=tag&datum=${iso}`);
  const column = page.locator('.eoTgCol').first();
  await expect(column).toBeVisible({ timeout: 30_000 });

  // Schnellerfassung: Klick auf 10 Uhr zeigt den Platzhalter und das Popover daneben.
  await column.click({ position: { x: 60, y: 10 * 48 + 6 } });
  const quick = page.locator('.eoQuickCreate');
  await expect(quick).toBeVisible();
  await expect(page.locator('.eoTgDraft')).toContainText('(Kein Titel)');
  await expect(quick.getByRole('option', { name: 'Termin' })).toBeVisible();
  await expect(quick.getByRole('button', { name: 'Weitere Optionen' })).toBeVisible();
  await quick.getByPlaceholder('Titel hinzufügen').fill(`Baubesprechung ${run}`);
  await quick.getByPlaceholder('Ort hinzufügen').fill('Musterstraße 1, Landshut');
  await shot(page, 'web-kalender-schnellerfassung');
  await quick.getByRole('button', { name: 'Speichern' }).click();
  await expect(quick).toBeHidden();
  await expect(page.locator('.eoToast', { hasText: 'Termin gespeichert' })).toBeVisible();
  await expect(page.locator('.eoTgDraft')).toHaveCount(0);
  const tile = page.locator('.eoTgTile', { hasText: `Baubesprechung ${run}` });
  await expect(tile).toBeVisible();

  // Detail neben dem Termin: Schließen immer sichtbar, Bearbeiten öffnet den Editor.
  await tile.click();
  let detail = page.locator('.eoEventPopover');
  await expect(detail.getByText(`Baubesprechung ${run}`)).toBeVisible();
  await expect(detail.getByText('Musterstraße 1, Landshut')).toBeVisible();
  await expect(detail.getByRole('button', { name: 'Schließen' })).toBeVisible();
  await detail.getByRole('button', { name: 'Bearbeiten' }).click();
  const editor = page.getByRole('dialog', { name: 'Termin bearbeiten' });
  await expect(editor).toBeVisible();

  // Wiederholung als Vorlage.
  await editor.locator('.sapMSlt[id$="-repeat"]').click();
  await page.getByRole('option', { name: 'Jeden Werktag (Mo bis Fr)' }).click();

  // Beschreibung mit Formatierung.
  const rich = editor.locator('.eoRichText');
  await rich.click();
  await page.keyboard.type('Bitte ');
  await editor.getByRole('button', { name: 'Fett' }).click();
  await page.keyboard.type('Schlüssel');
  await editor.getByRole('button', { name: 'Fett' }).click();
  await page.keyboard.type(' mitbringen');
  await expect(rich.locator('b')).toHaveText('Schlüssel');
  await shot(page, 'web-kalender-editor');

  // Vier Dateien gewählt: drei werden angehängt, die vierte nicht (Hinweis auf die Bauakte).
  const chooser = page.waitForEvent('filechooser');
  await editor.getByRole('button', { name: /Anhang hinzufügen/ }).click();
  await (await chooser).setFiles(['EG', 'OG', 'DG', 'Keller'].map((n) => ({ name: `Plan ${n}.pdf`, mimeType: 'application/pdf', buffer: pdf(n) })));
  await expect(editor.locator('.eoAttachmentLink')).toHaveCount(3);
  const hint = editor.getByText('Maximal 3 Anhänge pro Termin. Weitere Dokumente bitte in der Bauakte ablegen.');
  await expect(hint).toBeVisible();
  await expect(editor.getByRole('button', { name: /Anhang hinzufügen \(3 von 3\)/ })).toBeVisible();
  await editor.locator('.eoAttachmentHint').scrollIntoViewIfNeeded();
  await shot(page, 'web-kalender-anhaenge-hinweis');

  await editor.getByRole('button', { name: 'Speichern' }).click();
  await expect(editor).toBeHidden();
  await expect(page.locator('.eoToast', { hasText: 'Termin gespeichert' }).last().getByRole('button', { name: 'Rückgängig' })).toBeVisible();

  // Detail zeigt Wiederholung, formatierte Beschreibung und die Anhänge als Links.
  await tile.click();
  detail = page.locator('.eoEventPopover');
  await expect(detail.getByText('Jeden Werktag (Mo bis Fr)')).toBeVisible();
  await expect(detail.locator('strong', { hasText: 'Schlüssel' })).toBeVisible();
  await expect(detail.locator('.eoAttachmentLink')).toHaveCount(3);
  await expect(detail.locator('.eoAttachmentLink').first()).toHaveAttribute('href', /\/api\/v1\/files\/[0-9a-f-]+\/content$/);
  await shot(page, 'web-kalender-detail');
  await detail.getByRole('button', { name: 'Schließen' }).click();
  await expect(detail).toBeHidden();

  // Rechtsklick: Farbe für die Serie wählen, dann löschen.
  await tile.click({ button: 'right' });
  const menu = page.locator('.eoColorMenu');
  await expect(menu.getByRole('button', { name: 'Löschen' })).toBeVisible();
  await expect(menu.locator('[aria-label="Standard"]')).toBeVisible();
  await menu.locator('[aria-label="Rot"]').click();
  await expect(page.locator('.eoToast', { hasText: 'Farbe für die ganze Serie geändert' })).toBeVisible();
  await expect(tile).toHaveCSS('background-color', 'rgb(170, 8, 8)');

  await tile.click({ button: 'right' });
  await page.locator('.eoColorMenu').getByRole('button', { name: 'Löschen' }).click();
  // Ganze Serie löschen, damit keine Werktagsserie für spätere Tests bleibt.
  await page.getByRole('alertdialog').getByRole('button', { name: 'Ganze Serie' }).click();
  await expect(page.locator('.eoToast', { hasText: 'Termin gelöscht' })).toBeVisible();
  await expect(tile).toHaveCount(0);
});
