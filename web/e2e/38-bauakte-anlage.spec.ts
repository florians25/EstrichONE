import { expect, test, type Page } from '@playwright/test';
import { adminPassword, choose, signIn, dialogReady } from './helpers';

// Geführte Anlage: sieben Schritte, Freitexte erst im letzten Schritt, Baustellenbedingungen mit Mischplatz-Fotos,
// Wunschtermin statt Ausführung von/bis. Mit SHOT_DIR entstehen Bildschirmfotos jedes Schritts (hell und dunkel).
const shotDir = process.env['SHOT_DIR'];

async function shot(page: Page, name: string) {
  if (!shotDir) return;
  await page.waitForTimeout(600);
  for (const scheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme: scheme });
    await page.waitForTimeout(scheme === 'dark' ? 1500 : 1000);
    await page.screenshot({ path: `${shotDir}/web-${name}-${scheme === 'light' ? 'hell' : 'dunkel'}.png` });
  }
  await page.emulateMedia({ colorScheme: 'light' });
  await page.waitForTimeout(800);
}

/** Erfundenes Foto eines Mischplatzes (Kies auf Pflaster), im Browser gezeichnet. */
async function mixingPhoto(page: Page): Promise<Buffer> {
  const data = await page.evaluate(() => {
    const c = document.createElement('canvas');
    c.width = 640; c.height = 480;
    const g = c.getContext('2d')!;
    g.fillStyle = '#8d8f91'; g.fillRect(0, 0, 640, 480);
    for (let y = 0; y < 480; y += 40) for (let x = (y / 40) % 2 ? 0 : 30; x < 640; x += 60) { g.fillStyle = '#7b7d80'; g.fillRect(x, y, 56, 36); }
    g.fillStyle = '#c8b48a'; g.beginPath(); g.ellipse(330, 300, 220, 110, 0, 0, Math.PI * 2); g.fill();
    g.fillStyle = '#b39d72'; g.beginPath(); g.ellipse(330, 280, 150, 70, 0, 0, Math.PI * 2); g.fill();
    g.fillStyle = '#2f5d8a'; g.fillRect(40, 60, 140, 110);
    return c.toDataURL('image/jpeg', 0.85).split(',')[1];
  });
  return Buffer.from(data, 'base64');
}

test('Neue Bauakte: Schritte, Baustellenbedingungen, Mischplatz-Fotos, Wunschtermin, Freitexte zuletzt', async ({ page }) => {
  test.setTimeout(240_000);
  await signIn(page, 'admin', adminPassword);
  await page.goto('/bauakten');
  await page.getByRole('button', { name: 'Neue Bauakte' }).first().click();
  const wizard = page.getByRole('dialog', { name: 'Neue Bauakte' });
  await dialogReady(wizard);
  // „Aus Lexware Office übernehmen …“ nur mit Verbindung und Recht; je nach vorher gelaufenen Specs vorhanden oder nicht.
  await wizard.getByLabel('Straße (Kunde)').fill('Birkenweg 12');
  await wizard.getByLabel('PLZ (Kunde)').fill('84034');
  await wizard.getByLabel('Ort (Kunde)').fill('Landshut');
  await wizard.getByLabel('Name des Kunden').fill('Familie Sommer');
  await shot(page, '1-kunde');
  await wizard.getByRole('button', { name: 'Weiter' }).click();

  // 2 Baustelle: keine Freitexte, keine Kennwerte.
  await wizard.getByRole('textbox', { name: 'Bauvorhaben' }).fill('EFH Sommer, Garage und Wohnhaus');
  await expect(wizard.getByLabel('Beschreibung')).toBeHidden();
  await shot(page, '2-baustelle');
  await wizard.getByRole('button', { name: 'Weiter' }).click();

  // 3 Objekt und Estrich: Garage als Geschoss.
  await choose(page, wizard.getByLabel('Geschosse'), /^Garage$/);
  await wizard.getByLabel('Gesamtfläche').fill('168');
  await expect(wizard.getByLabel('Ausführung von')).toHaveCount(0);
  await shot(page, '3-objekt');
  await wizard.getByRole('button', { name: 'Weiter' }).click();

  // 4 Baustellenbedingungen: Ort des Wasseranschlusses nur bei „Ja“.
  await expect(wizard.getByLabel('Ort Wasseranschluss')).toBeHidden();
  await wizard.getByLabel('Zugang zum Gebäude').fill('Über die Garage, Schlüssel beim Nachbarn');
  await wizard.getByLabel('Mischplatz').fill('Hofeinfahrt links, befestigt');
  const chooser = page.waitForEvent('filechooser');
  await wizard.getByRole('button', { name: 'Fotos hinzufügen …' }).click();
  await (await chooser).setFiles({ name: 'mischplatz.jpg', mimeType: 'image/jpeg', buffer: await mixingPhoto(page) });
  await expect(wizard).toContainText('1 Foto wird nach dem Anlegen in der Bauakte gespeichert.');
  await choose(page, wizard.getByLabel('Anlieferung mit Sattelzug möglich'), 'Nein');
  await wizard.getByLabel('Hinweise zur Anlieferung').fill('Nur Solofahrzeug, enge Zufahrt');
  await choose(page, wizard.getByLabel('Wasser vor Ort'), 'Ja');
  await expect(wizard.getByLabel('Ort Wasseranschluss')).toBeVisible();
  await wizard.getByLabel('Ort Wasseranschluss').fill('Außenhahn an der Garage');
  await choose(page, wizard.getByLabel('Strom vor Ort'), 'Nein');
  await expect(wizard.getByLabel('Ort Stromanschluss')).toBeHidden();
  await choose(page, wizard.getByLabel('Restsand'), 'BigPack');
  await shot(page, '4-bedingungen');
  await wizard.getByRole('button', { name: 'Weiter' }).click();

  // 5 Termine: Wunschtermin statt Ausführung von/bis.
  await expect(wizard.getByLabel('Ausführung bis')).toHaveCount(0);
  await wizard.getByLabel('Wunschtermin').fill('15.03.2027');
  await wizard.getByLabel('Wunschtermin').press('Enter');
  await shot(page, '5-termine');
  await wizard.getByRole('button', { name: 'Weiter' }).click();

  // 6 Beteiligte: ohne Freitext.
  await expect(wizard.getByLabel('Name', { exact: true }).first()).toBeVisible();
  await shot(page, '6-beteiligte');
  await wizard.getByRole('button', { name: 'Weiter' }).click();

  // 7 Abschluss: Freitexte und Zusammenfassung.
  await wizard.getByRole('textbox', { name: 'Beschreibung', exact: true }).fill('Heizestrich im Wohnhaus, Zementestrich in der Garage');
  await expect(wizard).toContainText('Baustellenbedingungen');
  await expect(wizard).toContainText('Außenhahn an der Garage');
  await expect(wizard).toContainText('15.03.2027');
  await shot(page, '7-abschluss');
  await wizard.getByRole('button', { name: 'Anlegen', exact: true }).click();

  // Ist Lexware Office verbunden (vorher gelaufene Specs), fragt EstrichONE beim neuen Kunden ggf. nach.
  const heading = page.getByRole('heading', { name: 'EFH Sommer, Garage und Wohnhaus' });
  const lexwareQuestion = page.getByRole('alertdialog').getByRole('button', { name: /^(Ohne Prüfung anlegen|Trotzdem neu anlegen)$/ });
  await expect(heading.or(lexwareQuestion)).toBeVisible({ timeout: 60_000 });
  if (await lexwareQuestion.isVisible()) await lexwareQuestion.click();
  await expect(heading).toBeVisible({ timeout: 30_000 });
  // Übersicht: eigener Block „Baustellenbedingungen“ ohne Bearbeiten, Mischplatz-Fotos als Vorschaubilder darin; nicht noch einmal
  // unter „Alle Basisdaten“. Wunschtermin im Kopf und bei den Terminen.
  const conditions = page.locator('[id$="siteConditions"]');
  await expect(conditions.getByRole('heading', { name: 'Baustellenbedingungen' })).toBeVisible();
  for (const [label, value] of [
    ['Zugang zum Gebäude', 'Über die Garage, Schlüssel beim Nachbarn'], ['Anlieferung', 'Kein Sattelzug'], ['Anlieferung', 'Nur Solofahrzeug, enge Zufahrt'],
    ['Mischplatz', 'Hofeinfahrt links, befestigt'], ['Wasser vor Ort', 'Ja'], ['Wasser vor Ort', 'Außenhahn an der Garage'], ['Strom vor Ort', 'Nein'], ['Restsand', 'BigPack'],
  ]) {
    const item = conditions.locator('.eoSiteCondition').filter({ hasText: label }).first();
    await expect(item).toContainText(value);
  }
  const base = page.locator('[id$="allBaseData"]');
  await expect(base).not.toContainText('Außenhahn an der Garage');
  await expect(base).not.toContainText('Wunschtermin');
  await expect(page.locator('[id$="desiredDateHead"]')).toHaveText('15.03.2027');
  await expect(page.locator('.sapMText[id$="desiredDateText"]')).toHaveText('15.03.2027');
  const photos = conditions.locator('[id$="fieldPhotos"]');
  await expect(photos).toContainText('Fotos zum Mischplatz');
  await expect(photos.locator('img')).toHaveCount(1);
  await photos.scrollIntoViewIfNeeded();
  await shot(page, '8-baustellenbedingungen');
});
