import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, setCalendarInvitations, signIn } from './helpers';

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
  await page.getByRole('option', { name: 'Werktags (Mo bis Fr)' }).click();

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
  await expect(detail.getByText('Werktags (Mo bis Fr)')).toBeVisible();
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

test('Kalender: Wiederholung direkt bei der Zeit (benutzerdefiniert mit Zusammenfassung), Teilnehmer ohne Einladungen, Schalter in den Einstellungen', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await signIn(page, 'admin', adminPassword);
  // Ab Werk ohne Einladungen und Zusagen (frühere Tests schalten sie wieder aus).
  await setCalendarInvitations(page, false);
  await page.goto('/system/firmendaten?bereich=kalender');
  const toggle = page.getByRole('switch', { name: 'Einladungen und Zusagen verwenden' });
  await expect(toggle).toBeVisible({ timeout: 30_000 });
  await expect(toggle).not.toBeChecked();

  await page.goto(`/kalender?ansicht=woche&datum=${iso}`);
  await expect(page.locator('.eoTgCol').first()).toBeVisible({ timeout: 30_000 });
  await page.getByRole('button', { name: 'Neuer Termin' }).first().click();
  const editor = page.getByRole('dialog', { name: 'Neuer Termin' });
  await expect(editor).toBeVisible();
  const title = `Jour fixe ${run}`;
  await editor.getByRole('textbox', { name: 'Titel' }).fill(title);
  const startDay = editor.locator('[id$="-startday-inner"]');
  await startDay.fill(`${pad(day.getDate())}.${pad(day.getMonth() + 1)}.${day.getFullYear()}`);
  await startDay.press('Enter');
  await editor.locator('[id$="-starttime-inner"]').fill('08:00');
  await editor.locator('[id$="-endtime-inner"]').fill('08:30');
  await editor.locator('[id$="-endtime-inner"]').press('Tab');
  // Wiederholung direkt unter der Zeit: „Benutzerdefiniert“ klappt darunter auf, vorgeschlagen ist der Wochentag des Beginns.
  await editor.locator('.sapMSlt[id$="-repeat"]').click();
  await page.getByRole('option', { name: 'Benutzerdefiniert' }).click();
  const custom = editor.locator('[id$="-custom"]');
  await expect(custom).toBeVisible();
  await expect(custom.getByRole('button', { name: 'Mi', exact: true })).toHaveAttribute('aria-pressed', 'true');
  await custom.locator('[id$="-interval"] input').fill('2');
  await custom.locator('[id$="-interval"] input').press('Tab');
  await custom.getByRole('button', { name: 'Mo', exact: true }).click();
  await custom.locator('.sapMSlt[id$="-endmode"]').click();
  await page.getByRole('option', { name: 'Am', exact: true }).click();
  const last = new Date(day);
  last.setDate(last.getDate() + 42);
  const lastIso = `${last.getFullYear()}-${pad(last.getMonth() + 1)}-${pad(last.getDate())}`;
  const lastText = `${pad(last.getDate())}.${pad(last.getMonth() + 1)}.${last.getFullYear()}`;
  await custom.locator('[id$="-until-inner"]').fill(lastText);
  await custom.locator('[id$="-until-inner"]').press('Enter');
  await expect(custom.locator('[id$="-repeatsummary"]')).toHaveText(`Alle 2 Wochen am Montag und Mittwoch, bis ${lastText}.`);
  // Teilnehmer ohne Einladungen: zugeordnet, keine Einladungs-E-Mail.
  await expect(editor.getByRole('combobox', { name: 'Teilnehmer', exact: true })).toBeVisible();
  await expect(editor.getByText('Einladung per E-Mail senden')).toHaveCount(0);
  await choose(page, editor.getByRole('combobox', { name: 'Teilnehmer', exact: true }), 'Anna Admin');
  await editor.getByRole('heading', { name: 'Neuer Termin' }).click();
  await shot(page, 'web-kalender-wiederholung-benutzerdefiniert');
  await editor.getByRole('button', { name: 'Speichern' }).click();
  await expect(editor).toBeHidden();

  const saved = await apiCall<{ eventId: string; title: string; myResponse: string | null }[]>(page, 'GET', `/api/v1/calendar/events?from=${iso}&to=${iso}`);
  const item = saved.json.find((e) => e.title === title)!;
  expect(item.myResponse).toBeNull();
  const full = await apiCall<{ recurrence: { frequency: string; interval: number; weekdays: string[]; until: string | null } }>(page, 'GET', `/api/v1/calendar/events/${item.eventId}`);
  expect(full.json.recurrence).toMatchObject({ frequency: 'weekly', interval: 2, until: lastIso });
  expect([...full.json.recurrence.weekdays].sort()).toEqual(['monday', 'wednesday']);

  // Anzeige: Wiederholung als Text direkt unter der Zeit, Teilnehmer ohne Antwortstatus und ohne Zusage-Knöpfe.
  const tile = page.locator('.eoTgTile', { hasText: title }).first();
  await expect(tile).toBeVisible();
  await expect(tile).not.toHaveClass(/eoTgTentative/);
  await tile.click();
  const detail = page.locator('.eoEventPopover');
  await expect(detail.getByText(`Alle 2 Wochen am Montag und Mittwoch, bis ${lastText}`)).toBeVisible();
  await expect(detail.getByText('Anna Admin', { exact: true })).toBeVisible();
  await expect(detail.getByText('Ihre Antwort')).toHaveCount(0);
  await expect(detail.getByRole('button', { name: 'Schließen' })).toBeVisible();
  await detail.getByRole('button', { name: 'Löschen' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Ganze Serie' }).click();
  await expect(page.locator('.eoToast', { hasText: 'Termin gelöscht' })).toBeVisible();
});
