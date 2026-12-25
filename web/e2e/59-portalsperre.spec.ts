import { expect, test } from '@playwright/test';
import { adminPassword, signIn } from './helpers';

/** Kundenportal unter Hinweise & Wartung sperren und öffnen; Kunden sehen den Hinweis, das Büro arbeitet weiter. */
test('Kundenportal sperren: Freigabelink zeigt den Hinweis, danach wieder offen', async ({ page, browser }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/system/hinweise');
  await expect(page.locator('[id$="--portalState"]')).toHaveText(/Geöffnet/);
  await page.getByRole('button', { name: 'Jetzt sperren …' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByText('Vorübergehend geschlossen').click();
  await dialog.getByRole('textbox', { name: 'Nachricht an die Kunden' }).fill('Betriebsurlaub, ab Montag sind wir wieder da.');
  await dialog.getByRole('button', { name: 'Jetzt sperren' }).click();
  await expect(page.locator('[id$="--portalState"]')).toHaveText(/Gesperrt/);
  await expect(page.locator('[id$="--portalPanel"]')).toContainText('Bereiche: Webformulare, Kundenportal, Freigabelinks');

  const guest = await (await browser.newContext()).newPage();
  try {
    await guest.goto('/abnahme/unbekannt');
    const closed = guest.locator('[id$="--closedOverlay"]');
    await expect(closed.getByRole('heading', { name: 'Vorübergehend geschlossen' })).toBeVisible();
    await expect(closed).toContainText('Betriebsurlaub, ab Montag sind wir wieder da.');
    // Büro: nicht betroffen.
    await page.goto('/start');
    await expect(page.locator('[id$="--closedOverlay"]')).toBeHidden();
  } finally {
    await page.goto('/system/hinweise');
    await page.getByRole('button', { name: 'Sperre aufheben' }).click();
    await page.getByRole('button', { name: 'Aufheben', exact: true }).click();
    await expect(page.locator('[id$="--portalState"]')).toHaveText(/Geöffnet/);
  }
  await guest.reload();
  await expect(guest.locator('[id$="--closedOverlay"]')).toBeHidden();
  await expect(guest.getByText(/nicht gültig/).first()).toBeVisible();
  await guest.context().close();
});
