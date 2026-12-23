import { expect, test, type Page } from '@playwright/test';
import { adminPassword, apiCall, choose, chooseStatus, jpeg, mp4, nav, openSection, pageTitle, pdf, signIn, toast, uploadViaDialog, rowMenu } from './helpers';

test.describe.configure({ mode: 'serial' });

const title = 'Anfrage Familie Kraus, Heizestrich';

async function openAkte(page: Page, name = title) {
  await page.goto('/bauakten');
  await page.getByRole('link', { name }).click();
  await expect(page.getByRole('heading', { name })).toBeVisible();
}

test('Anfrage mit neuem Kunden im Assistenten, Dublettenprüfung, als Auftrag übernehmen, Räume, Mängel, Notiz', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await page.goto('/bauakten');
  await page.getByRole('button', { name: 'Neue Anfrage' }).click();
  const dialog = page.getByRole('dialog', { name: 'Neue Anfrage' });
  // Schritt 1: Kunde ist Pflicht.
  await dialog.getByRole('button', { name: 'Weiter' }).click();
  await expect(dialog.getByText('Bitte den Kunden angeben').first()).toBeVisible();
  // Name zuletzt: Vorschläge vorhandener Kunden öffnen sich beim Tippen.
  await dialog.getByLabel('Straße (Kunde)').fill('Am Hang 3');
  await dialog.getByLabel('PLZ (Kunde)').fill('84028');
  await dialog.getByLabel('Ort (Kunde)').fill('Landshut');
  await dialog.getByLabel('Telefon (Kunde)').fill('0871 123456');
  await dialog.getByLabel('Name des Kunden').fill('Familie Kraus');
  await dialog.getByRole('button', { name: 'Weiter' }).click();
  // Schritt 2: Bauvorhaben und Baustelle.
  await dialog.getByRole('textbox', { name: 'Bauvorhaben' }).fill(title);
  // Baustellenadresse: „Wie Kundenanschrift“ ist vorgewählt, wenn der Kunde eine Anschrift hat.
  await expect(dialog.getByRole('option', { name: 'Wie Kundenanschrift', selected: true })).toBeVisible();
  await expect(dialog.getByLabel('Ort', { exact: true })).toHaveValue('Landshut');
  await dialog.getByRole('button', { name: 'Weiter' }).click();
  // Schritt 3 (Objekt und Estrich): Anlegen ist schon möglich, die Zusammenfassung steht rechts.
  await expect(dialog).toContainText('Familie Kraus (wird neu angelegt)');
  await dialog.getByRole('button', { name: 'Anlegen', exact: true }).click();

  await expect(page.getByRole('heading', { name: title })).toBeVisible();
  await expect(page.getByRole('button', { name: /Status: Anfrage/ })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Familie Kraus' })).toBeVisible();
  // Kopf: wer die Akte wann angelegt hat (Datum, Uhrzeit und Name; Tooltip mit vollem Text und relativer Angabe).
  const created = page.locator('[id$="akteCreated"]').filter({ visible: true }).first();
  await expect(created).toHaveText(/^Angelegt am \d{2}\.\d{2}\.\d{4} um \d{2}:\d{2} von \S/);
  await expect(created).toHaveAttribute('title', /^Angelegt am \d{2}\.\d{2}\.\d{4} um \d{2}:\d{2} von .+ \((gerade eben|vor 1 Minute)\)$/);
  await expect(page.getByRole('button', { name: 'Als Auftrag übernehmen' })).toHaveCount(0);
  await chooseStatus(page, 'Beauftragt');
  await expect(page.getByRole('button', { name: /Status: Beauftragt/ })).toBeVisible();
  // Kopf: Erstbegehung als ruhige Angabe „Offen“ in der Attributzeile (keine Chip-Zeile).
  await expect(page.locator('[id$="inspectionStatus"]').filter({ visible: true }).first()).toContainText('Offen');

  // Gleicher Kunde frei eingegeben: Dublettenprüfung bietet den vorhandenen Kunden an.
  await page.locator('[id$="newBauakteButton"]').click();
  const second = page.getByRole('dialog', { name: 'Neue Bauakte' });
  await second.getByLabel('Telefon (Kunde)').fill('0871/123456');
  await second.getByLabel('Name des Kunden').fill('Kraus');
  await second.getByRole('button', { name: 'Weiter' }).click();
  await expect(second.getByText('Mögliche Dubletten')).toBeVisible();
  await expect(second).toContainText('gleiche Telefonnummer');
  await second.getByRole('button', { name: 'Diesen Kunden verwenden' }).first().click();
  await expect(second).toContainText('Vorhandener Kunde: Familie Kraus');
  await second.getByRole('button', { name: 'Weiter' }).click();
  await second.getByRole('textbox', { name: 'Bauvorhaben' }).fill('Garage Kraus');
  await second.getByRole('button', { name: 'Weiter' }).click();
  await expect(second).toContainText('Familie Kraus (vorhanden)');
  await second.getByRole('button', { name: 'Anlegen', exact: true }).click();
  await expect(page.getByRole('heading', { name: 'Garage Kraus' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Familie Kraus' })).toBeVisible();

  await openAkte(page);
  await openSection(page, 'Räume & Flächen');
  await page.getByRole('button', { name: 'Raum hinzufügen' }).click();
  const room = page.getByRole('dialog', { name: 'Raum hinzufügen' });
  await room.getByLabel('Raum', { exact: true }).fill('Wohnen/Essen');
  // Geschoss wird gewählt, nicht getippt: Liste mit den üblichen Geschossen.
  await choose(page, room.getByLabel('Geschoss'), /^EG$/);
  await room.getByLabel('Fläche (m²)').fill('42,5');
  await room.getByLabel('Dicke (mm)').fill('65');
  await room.getByRole('switch', { name: 'Fußbodenheizung' }).click();
  await choose(page, room.getByLabel('Estrichart'), /CT|CAF|Zement|Calcium|Estrich/);
  await room.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.getByRole('row', { name: /Wohnen\/Essen/ })).toContainText('42,50 m²');
  await expect(page.locator('.eoRoomTotal')).toContainText('42,50');

  await openSection(page, 'Aufgaben & Mängel');
  await page.getByRole('button', { name: 'Mangel erfassen' }).click();
  const defectDialog = page.getByRole('dialog', { name: 'Mangel erfassen' });
  await defectDialog.getByPlaceholder('Was ist mangelhaft?').fill('Randdämmstreifen fehlt im Bad');
  await defectDialog.getByRole('button', { name: 'Anlegen' }).click();
  await expect(defectDialog).toBeHidden();
  const row = page.getByRole('row').filter({ has: page.locator('input[value="Randdämmstreifen fehlt im Bad"]') });
  await expect(row).toBeVisible();
  await row.getByRole('button', { name: 'Erledigt: Randdämmstreifen fehlt im Bad' }).click();
  await page.getByRole('option', { name: 'Alle', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Wieder öffnen: Randdämmstreifen fehlt im Bad' })).toBeVisible();

  await openSection(page, 'Notizen & Verlauf');
  await page.getByLabel('Neue Notiz').fill('Kunde wünscht Ausführung ab KW 46');
  await page.getByRole('button', { name: 'Notiz speichern' }).click();
  await expect(page.locator('.notes').getByText('Kunde wünscht Ausführung ab KW 46')).toBeVisible();
  await expect(page.getByText('Anna Admin hat einen Raum angelegt.').filter({ visible: true }).first()).toBeVisible();
  await expect(page.getByText('Anna Admin hat einen Mangel als behoben markiert.').filter({ visible: true }).first()).toBeVisible();
});

test('Dokumente: Ablage, Mehrfach-Upload, Umbenennen, Unterordner, Fassungen, Vorschau, ZIP, Löschen', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  await openSection(page, 'Dokumente');
  // Ablage mit dezentem Zähler: leere Ordner ohne Zahl.
  await page.locator('.sapMTreeItemBase').filter({ hasText: /^Angebote$/ }).click();
  // Hochladen im Dialog: Kopf mit Aktendaten, Ziel aus dem gewählten Ordner vorbelegt.
  const upload = await uploadViaDialog(page, [
    { name: 'Angebot.pdf', mimeType: 'application/pdf', buffer: pdf },
    { name: 'Leistungsverzeichnis.pdf', mimeType: 'application/pdf', buffer: Buffer.concat([pdf, Buffer.from('% LV\n')]) },
  ], async (dialog) => {
    await expect(dialog.locator('.eoAkteHeader')).toContainText(title);
    await expect(dialog.getByRole('combobox', { name: 'Dokumentart' })).toContainText('Angebote');
  });
  await expect(toast(page)).toContainText('2 Dateien hochgeladen.');
  await expect(upload).toBeHidden();
  const table = page.locator('.eoDocTablePane').filter({ hasText: 'Angebote (2)' }).last();
  await expect(table.getByRole('link', { name: 'Angebot.pdf' })).toBeVisible();
  await expect(page.locator('.sapMTreeItemBase').filter({ hasText: /^Angebote/ }).locator('.sapMLIBCounter')).toHaveText('2');

  // Umbenennen
  const angebot = page.getByRole('row').filter({ hasText: 'Angebot.pdf' });
  await rowMenu(page, angebot, 'Umbenennen …');
  const rename = page.getByRole('dialog', { name: 'Umbenennen' });
  await rename.getByLabel('Dateiname').fill('Angebot 2026-117');
  await rename.getByLabel('Beschreibung').fill('Heizestrich EG, Stand Oktober');
  await rename.getByRole('button', { name: 'Umbenennen' }).click();
  await expect(page.getByRole('link', { name: 'Angebot 2026-117.pdf' })).toBeVisible();
  await expect(page.getByText('Heizestrich EG, Stand Oktober')).toBeVisible();

  // Unterordner anlegen und das Leistungsverzeichnis verschieben
  await page.getByRole('button', { name: 'Neuer Unterordner' }).click();
  const folder = page.getByRole('dialog', { name: 'Neuer Unterordner' });
  await folder.getByRole('textbox').fill('Ausschreibung');
  await folder.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.getByText('Angebote / Ausschreibung (0)')).toBeVisible();
  await page.locator('.sapMTreeItemBase').filter({ hasText: /^Bauakte \S+/ }).first().click();
  const lv = page.getByRole('row').filter({ hasText: 'Leistungsverzeichnis.pdf' });
  await rowMenu(page, lv, 'Verschieben …');
  const move = page.getByRole('dialog', { name: /verschieben/ });
  await move.getByLabel('Unterordner').fill('Ausschreibung');
  await move.getByRole('button', { name: 'Verschieben' }).click();
  await expect(page.locator('.sapMTreeItemBase').filter({ hasText: /^Ausschreibung/ }).locator('.sapMLIBCounter')).toHaveText('1');
  // Ablage steht je nach Breite in der Spalte oder unter dem Namen (eigene Zeile); nur das Leistungsverzeichnis liegt dort.
  await expect(page.locator('.eoDocTablePane').filter({ visible: true }).locator('tbody')).toContainText('Ausschreibung');

  // Neue Fassung
  await rowMenu(page, page.getByRole('row').filter({ hasText: 'Angebot 2026-117.pdf' }), 'Neue Fassung hochladen …');
  const version = page.getByRole('dialog', { name: 'Neue Fassung hochladen' });
  await version.locator('input[type=file]').setInputFiles({ name: 'Angebot 2026-117 v2.pdf', mimeType: 'application/pdf', buffer: Buffer.concat([pdf, Buffer.from('% v2\n')]) });
  await version.getByRole('button', { name: 'Als neue Fassung hochladen' }).click();
  await expect(toast(page)).toContainText('Neue Fassung hochgeladen');
  const current = page.getByRole('row').filter({ hasText: 'Angebot 2026-117 v2.pdf' });
  await expect(current).toContainText('Fassung 2 von 2');
  await expect(page.getByRole('link', { name: 'Angebot 2026-117.pdf' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Alle Fassungen' }).click();
  await expect(page.getByRole('link', { name: 'Angebot 2026-117.pdf' })).toBeVisible();
  await page.getByRole('button', { name: 'Alle Fassungen' }).click();

  // Große Vorschau im Dialog, von dort zu den Details (ganzseitig, ohne schmale Spalten daneben) mit Fassungen
  await current.getByRole('link', { name: 'Angebot 2026-117 v2.pdf' }).click();
  const preview = page.getByRole('dialog', { name: 'Vorschau' });
  await expect(preview.locator('iframe.eoPreviewLarge')).toBeVisible();
  await expect(preview.locator('.eoAkteHeader')).toContainText(title);
  const box = await preview.locator('iframe.eoPreviewLarge').boundingBox();
  expect(box!.width).toBeGreaterThan(1000);
  await preview.getByRole('button', { name: 'Details' }).click();
  await expect(page).toHaveURL(/\/datei\//);
  await expect(page.locator('iframe.eoPreviewFrame')).toBeVisible();
  expect((await page.locator('.sapFFCLColumnBegin').boundingBox())?.width ?? 0).toBeLessThan(2);
  await expect(page.getByText('Fassung 1: Angebot 2026-117.pdf')).toBeVisible();
  await page.getByRole('button', { name: 'Schließen' }).last().click();
  await expect(page).not.toHaveURL(/\/datei\//);

  // Mehrfachauswahl: ZIP und Löschen
  await openSection(page, 'Dokumente');
  const rows = page.locator('.sapMListTbl tbody tr').filter({ hasText: '.pdf' }).filter({ visible: true });
  await expect(rows).toHaveCount(2);
  await rows.nth(0).locator('.sapMCb').click();
  await rows.nth(1).locator('.sapMCb').click();
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Auswahl herunterladen', exact: true }).click();
  expect((await download).suggestedFilename()).toMatch(/\.zip$/);
  await rowMenu(page, page.getByRole('row').filter({ hasText: 'Leistungsverzeichnis.pdf' }), 'Löschen');
  await page.getByRole('alertdialog').getByRole('button', { name: 'Löschen' }).click();
  await expect(page.getByRole('link', { name: 'Leistungsverzeichnis.pdf' })).toHaveCount(0);
  await openSection(page, 'Notizen & Verlauf');
  await expect(page.getByText('Anna Admin hat ein Dokument hinzugefügt.').filter({ visible: true }).first()).toBeVisible();
});

test('Zentrale Dokumentverwaltung: Ordner, Suche, Freigabe anfordern, ablehnen mit Begründung, freigeben, Dashboard', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await nav(page, 'Dokumente').click();
  await expect(pageTitle(page)).toHaveText('Dokumente');
  const table = page.locator('[id$="docTable"]').first();
  await expect(table.getByRole('link', { name: 'Angebot 2026-117 v2.pdf' })).toBeVisible();
  await expect(table).toContainText('v2');
  // Ordnerbaum: Kunde → Bauakte → Dokumentart
  const tree = page.locator('[id$="dmsTree"]');
  await expect(tree.locator('.sapMTreeItemBase').filter({ hasText: /Anfrage Familie Kraus, Heizestrich/ }).first()).toBeVisible();
  await tree.locator('.sapMTreeItemBase').filter({ hasText: /^Angebote \(/ }).first().click();
  await expect(table.getByRole('link', { name: 'Angebot 2026-117 v2.pdf' })).toBeVisible();
  await page.getByPlaceholder('Dateiname, Beschreibung, Bauakte').fill('gibt es nicht');
  await expect(table.getByRole('link', { name: 'Angebot 2026-117 v2.pdf' })).toHaveCount(0);
  await page.getByPlaceholder('Dateiname, Beschreibung, Bauakte').fill('Kraus');
  await expect(table.getByRole('link', { name: 'Angebot 2026-117 v2.pdf' })).toBeVisible();

  await table.getByRole('row').filter({ hasText: 'Angebot 2026-117 v2.pdf' }).getByRole('button', { name: 'Freigabe anfordern' }).click();
  const request = page.getByRole('dialog', { name: 'Freigabe anfordern' });
  await choose(page, request.getByLabel('Freigabe durch'), 'Rolle Administrator', 'Rolle Adm');
  await request.getByLabel('Nachricht').fill('Bitte Preise prüfen');
  await request.getByRole('button', { name: 'Anfordern' }).click();
  await expect(toast(page)).toContainText('Freigabe angefordert');
  await expect(table.getByRole('row').filter({ hasText: 'Angebot 2026-117 v2.pdf' })).toContainText('Wartet auf Freigabe');

  // Dashboard zeigt die offene Freigabe.
  await nav(page, 'Übersicht').click();
  const approvalsCard = page.locator('.eoStartCards .sapFCard').filter({ hasText: 'Warten auf Genehmigung' });
  await expect(approvalsCard).toContainText('Angebot 2026-117 v2.pdf');
  // Klickbar sind Titelbereich und Kennzahl des Kartenkopfs (sapFCardSectionClickable), nicht der Abstand dazwischen.
  await approvalsCard.locator('.sapFCardHeader .sapFCardSectionClickable').first().click();
  const inbox = page.locator('.sapMITBContainerContent');
  await expect(inbox.getByText('„Bitte Preise prüfen“')).toBeVisible();
  await inbox.getByRole('button', { name: 'Ablehnen' }).first().click();
  const reject = page.getByRole('dialog', { name: 'Freigabe ablehnen' });
  await reject.getByRole('button', { name: 'Ablehnen' }).click();
  await expect(reject).toBeVisible();
  await reject.getByRole('textbox', { name: /Begründung/ }).fill('Rabatt fehlt');
  await reject.getByRole('button', { name: 'Ablehnen' }).click();
  await expect(toast(page)).toContainText('Freigabe abgelehnt');
  await expect(inbox.getByRole('row').filter({ hasText: 'Angebot 2026-117 v2.pdf' }).first()).toContainText('Rabatt fehlt');

  // Erneut anfordern (in der Bauakte) und freigeben – Verlauf bleibt vollständig.
  await page.getByRole('tab', { name: /Ablage/ }).click();
  await table.getByRole('link', { name: 'Angebot 2026-117 v2.pdf' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Details' }).click();
  await expect(page).toHaveURL(/\/datei\//);
  await expect(page.getByRole('heading', { name: 'Angebot 2026-117 v2.pdf' })).toBeVisible();
  await page.locator('.sapFDynamicPageTitle').getByRole('button', { name: 'Freigabe anfordern' }).click();
  await choose(page, page.getByRole('dialog', { name: 'Freigabe anfordern' }).getByLabel('Freigabe durch'), 'Rolle Administrator', 'Rolle Adm');
  await page.getByRole('dialog', { name: 'Freigabe anfordern' }).getByRole('button', { name: 'Anfordern' }).click();
  await expect(page.getByText(/Wartet auf Freigabe durch Rolle Administrator/)).toBeVisible();
  await page.getByRole('button', { name: 'Freigeben', exact: true }).click();
  await page.getByRole('dialog', { name: 'Dokument freigeben' }).getByRole('button', { name: 'Freigeben' }).click();
  await expect(toast(page)).toContainText('Dokument freigegeben');
  // Verlauf in der ganzseitigen Vorschau (die Bauakte dahinter ist ausgeblendet).
  const itemPage = page.locator('.eoItemPage');
  await expect(itemPage.getByText('Freigegeben', { exact: true }).first()).toBeVisible();
  await expect(itemPage.getByText('Abgelehnt', { exact: true }).first()).toBeVisible();
});

test('Fotos: Upload, Zeitstrahl, Großansicht mit Vor/Zurück, Beschriftung, Zuordnung zum Raum, Filter, ZIP', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  await openSection(page, 'Fotos & Videos');
  await uploadViaDialog(page, [
    { name: 'Bad-OG.jpg', mimeType: 'image/jpeg', buffer: jpeg },
    { name: 'Wohnen-EG.jpg', mimeType: 'image/jpeg', buffer: jpeg },
  ]);
  await expect(toast(page)).toContainText('2 Dateien hochgeladen.');
  await expect(page.getByText('Fotos (2)')).toBeVisible();
  await expect(page.locator('.sapMGHLI, .sapMLIBGroupHeader, [role=group]').filter({ hasText: /2 Fotos/ }).first()).toBeVisible();

  // Kleine, einheitliche Vorschaukacheln (feste Breite) statt großer Bilder; die Großansicht öffnet das Detailfenster.
  const tiles = page.locator('.eoPhotoTile');
  for (const tile of await tiles.all()) expect((await tile.boundingBox())!.width).toBeLessThan(170);
  await tiles.first().click();
  const lightbox = page.getByRole('dialog', { name: 'Fotos' });
  await expect(lightbox.getByText('1 von 2')).toBeVisible();
  await expect(lightbox.locator('img.eoMediaStageMedia')).toBeVisible();
  await expect(lightbox.getByRole('button', { name: 'Herunterladen' })).toBeVisible();
  await lightbox.getByRole('button', { name: 'Weiter' }).click();
  await expect(lightbox.getByText('2 von 2')).toBeVisible();
  await lightbox.getByLabel('Beschriftung').fill('Randdämmung Bad OG');
  await lightbox.getByRole('button', { name: 'Beschriftung speichern' }).click();
  await expect(toast(page)).toContainText('Beschriftung gespeichert');
  await lightbox.getByRole('button', { name: 'Schließen' }).click();
  await expect(page.getByText('Randdämmung Bad OG').first()).toBeVisible();

  await page.getByRole('button', { name: 'Auswählen', exact: true }).click();
  await page.locator('.eoPhotoTile').filter({ hasText: 'Randdämmung Bad OG' }).locator('.sapMCb').click();
  await page.getByRole('button', { name: 'Zuordnen …' }).click();
  const assign = page.getByRole('dialog', { name: '1 Foto zuordnen' });
  await choose(page, assign.getByLabel('Raum'), 'Wohnen/Essen');
  await assign.getByRole('button', { name: 'Zuordnen' }).click();
  await expect(toast(page)).toContainText('Zuordnung gespeichert');
  await expect(page.locator('.eoPhotoTile').filter({ hasText: 'Randdämmung Bad OG' })).toContainText('Wohnen/Essen');

  await choose(page, page.getByLabel('Raum', { exact: true }).first(), 'Ohne Raum');
  await expect(page.getByText('Fotos (1 von 2)')).toBeVisible();
  await choose(page, page.getByLabel('Raum', { exact: true }).first(), 'Alle Räume');

  // Videos: kleine Kachel mit Abspiel-Symbol statt eingebettetem Player, der Player öffnet sich im Detailfenster.
  await uploadViaDialog(page, [{ name: 'Rundgang-EG.mp4', mimeType: 'video/mp4', buffer: mp4 }]);
  await expect(toast(page)).toContainText('1 Datei hochgeladen.');
  const videoTile = page.locator('.eoMediaThumb[data-kind="video"]');
  await expect(videoTile).toHaveCount(1);
  await expect(videoTile.locator('.eoMediaThumbPlay')).toBeAttached();
  expect((await videoTile.boundingBox())!.width).toBeLessThan(170);
  await expect(page.locator('video[controls]')).toHaveCount(0);
  await videoTile.click();
  const player = page.getByRole('dialog', { name: 'Videos' });
  await expect(player.locator('video[controls]')).toBeAttached();
  await expect(player.getByText('Rundgang-EG.mp4').first()).toBeVisible();
  await player.getByRole('button', { name: 'Schließen' }).click();
  await expect(player).toHaveCount(0);

  await page.getByRole('option', { name: 'Raster' }).click();
  const selecting = page.getByRole('button', { name: 'Auswählen', exact: true });
  if ((await selecting.getAttribute('aria-pressed')) !== 'true') await selecting.click();
  await page.getByRole('button', { name: 'Alle auswählen' }).click();
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Herunterladen (ZIP)' }).click();
  expect((await download).suggestedFilename()).toMatch(/\.zip$/);
});

test('Baustellendokumentation: Tagesbericht mit Fotos und Noch zu tun, CM-Messung, Baustellenbericht', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  await openSection(page, 'Bautagebuch');
  await page.getByRole('button', { name: 'Tagesbericht erfassen' }).click();
  const diary = page.getByRole('dialog', { name: 'Tagesbericht erfassen' });
  await diary.locator('#diaryDlgText textarea').fill('Heizestrich im EG eingebracht, 65 mm');
  await choose(page, diary.locator('#diaryDlgMedia input'), 'Randdämmung Bad OG');
  // Neues Foto direkt im Tagesbericht hochladen: landet in der Bauakte und ist gleich ausgewählt.
  const chooser = page.waitForEvent('filechooser');
  await diary.getByRole('button', { name: 'Foto oder Video hinzufügen' }).click();
  await (await chooser).setFiles({ name: 'Estrich EG.png', mimeType: 'image/png',
    buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=', 'base64') });
  await expect(diary.locator('.sapMToken').filter({ hasText: 'Bautagebuch' })).toBeVisible({ timeout: 15_000 });
  await diary.locator('.sapMDialogTitle, .sapMTitle').first().click();
  await diary.locator('#diaryDlgOpenTasks textarea').fill('Bad OG: Randstreifen kürzen');
  await diary.getByRole('button', { name: 'Speichern' }).click();
  await expect(toast(page)).toContainText('Tagesbericht erfasst');
  const entry = page.locator('[id$=diaryTable]').getByRole('row').filter({ hasText: 'Heizestrich im EG eingebracht' });
  await expect(entry).toContainText('Bad OG: Randstreifen kürzen');
  await entry.click();
  const detail = page.locator('[id$=diaryDetail]');
  await expect(detail.getByRole('button', { name: 'Randdämmung Bad OG' })).toBeVisible();
  await expect(detail.getByRole('button', { name: 'Bautagebuch' })).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(detail).toBeHidden();
  await expect(page.locator('[id$=diaryOpenTasks]')).toContainText('Bad OG: Randstreifen kürzen');

  await openSection(page, 'Dokumentation');

  await page.getByRole('tab', { name: /CM-Messungen/ }).click();
  await page.getByRole('button', { name: 'CM-Messung erfassen' }).click();
  const cm = page.getByRole('dialog', { name: 'CM-Messung erfassen' });
  await cm.getByRole('combobox', { name: 'Messstelle (Raum)' }).fill('Wohnen/Essen EG');
  await cm.getByLabel('Messwert').fill('1,6');
  await cm.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.getByRole('row', { name: /Wohnen\/Essen EG/ })).toContainText(/1,6 CM-% \(Grenzwert (1,8|2,0)\)/);
  await expect(page.getByRole('row', { name: /Wohnen\/Essen EG/ }).getByText('Belegreif', { exact: true })).toBeVisible();

  // Erstbegehung im eigenen Reiter als geführter Ablauf: Prüfpunkt beanstandet → Mangel wird angelegt.
  await page.getByRole('tab', { name: /Erstbegehung/ }).click();
  await expect(page.locator('[id$="initialStatus"]')).toContainText('Offen');
  await page.getByRole('button', { name: 'Erstbegehung durchführen' }).first().click();
  const insp = page.getByRole('dialog', { name: 'Erstbegehung erfassen' });
  await insp.getByLabel('Notizen (frei, beliebig lang)').fill('Gespräch mit Frau Kraus:\nZufahrt über den Hof, Hund im Garten.');
  await insp.getByRole('button', { name: 'Weiter' }).click();
  await insp.locator('[id="inspCheck-edgeInsulation"]').getByText('Mangel', { exact: true }).click();
  await insp.locator('[id="inspNote-edgeInsulation-inner"]').fill('fehlt an der Treppe');
  await insp.getByRole('button', { name: 'Weiter' }).click();
  await expect(insp.getByRole('button', { name: 'Foto aufnehmen oder hochladen' })).toBeVisible();
  await insp.getByRole('button', { name: 'Weiter' }).click();
  await expect(insp.getByText('Randdämmstreifen vorhanden: fehlt an der Treppe')).toBeVisible();
  await insp.getByRole('button', { name: 'Weiter' }).click();
  await expect(insp).toContainText('1 Mangel wird angelegt');
  await insp.getByRole('button', { name: 'Erstbegehung speichern' }).click();
  await expect(toast(page)).toContainText('Erstbegehung gespeichert');
  await expect(page.getByText('Erstbegehungsprotokoll', { exact: true }).filter({ visible: true }).first()).toBeVisible();
  await expect(page.getByText(/Zufahrt über den Hof, Hund im Garten/).first()).toBeVisible();
  await expect(page.locator('[id$="initialStatus"]')).toContainText('Durchgeführt');
  await expect(page.locator('[id$="initialPdfButton"]')).toBeVisible();
  // Das Protokoll-PDF legt der Server unter „Erstbegehung“ ab; es erscheint bei den Dokumenten der Erstbegehung.
  await expect(page.locator('[id$="initialDocList"]').getByText(/Erstbegehungsprotokoll .*\.pdf/).first()).toBeVisible({ timeout: 20_000 });

  // Bauakte als PDF (Server): Deckblatt, Räume, Tagebuch, Prüfungen, Mängel, Fotodokumentation.
  const pdfDownload = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Aktionen' }).click();
  await page.getByRole('menuitem', { name: 'Drucken und PDF' }).click();
  await page.getByRole('menuitem', { name: 'Bauakte als PDF (mit Fotos)' }).click();
  const pdfFile = await pdfDownload;
  expect(pdfFile.suggestedFilename()).toMatch(/^Bauakte .*\.pdf$/);
  const pdfPath = await pdfFile.path();
  const fs = await import('node:fs');
  const bytes = fs.readFileSync(pdfPath!);
  expect(bytes.subarray(0, 5).toString()).toBe('%PDF-');
  expect(bytes.length).toBeGreaterThan(30_000);
  if (process.env['SCREENSHOTS']) fs.copyFileSync(pdfPath!, 'test-results/bauakte.pdf');

  // Alle Ausdrucke als Server-PDF; Berichte liegen danach automatisch in der Bauakte.
  await page.getByRole('tab', { name: 'Berichte' }).click();
  const report = page.waitForEvent('download');
  await page.getByRole('button', { name: 'PDF erstellen' }).first().click();
  expect((await report).suggestedFilename()).toMatch(/\.pdf$/);
  const form = page.waitForEvent('download');
  await page.getByRole('button', { name: 'PDF erstellen' }).nth(1).click();
  expect((await form).suggestedFilename()).toBe('Abnahmeprotokoll (Vordruck).pdf');
  await openSection(page, 'Dokumente');
  await expect(page.locator('.sapMTreeItemBase').filter({ hasText: /^Protokolle[1-9]/ }).first()).toBeVisible();
});

test('Prüfungen und Bautagebuch aus der App erscheinen in der Bauakte', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  const bauakte = crypto.randomUUID();
  const op = (type: string, entityId: string, payload: unknown) => ({ opId: crypto.randomUUID(), type, entityId, baseVersion: null, payload });
  const result = await apiCall<{ results: { status: string }[] }>(page, 'POST', '/api/v1/sync/push', {
    operations: [
      op('bauakte.create', bauakte, { title: 'EFH Prüfung E2E', city: 'Landshut' }),
      op('diary.create', crypto.randomUUID(), { bauakteId: bauakte, day: '2026-10-20', text: 'Estrich im EG eingebracht', weather: 'rain', temperatureCelsius: 9 }),
      op('inspection.create', crypto.randomUUID(), { bauakteId: bauakte, kind: 'cmMeasurement', location: 'Bad OG', binder: 'cement', heated: true, measuredCmPercent: 1.6 }),
      op('inspection.create', crypto.randomUUID(), { bauakteId: bauakte, kind: 'initialInspection', checks: { substrate: 'ok', edgeInsulation: 'notOk' }, remarks: 'Randdämmung fehlt' }),
    ],
  });
  expect(result.json.results.map((r) => r.status)).toEqual(['applied', 'applied', 'applied', 'applied']);

  await page.goto(`/bauakten/${bauakte}?abschnitt=bautagebuch`);
  await expect(page.getByRole('heading', { name: 'EFH Prüfung E2E' })).toBeVisible();
  await expect(page.locator('[id$=diaryTable]')).toContainText('Estrich im EG eingebracht');
  // Wetter hat geringe Priorität und erscheint nicht in der Übersicht.
  await expect(page.getByText('Regen, 9 °C')).toHaveCount(0);
  await openSection(page, 'Dokumentation');
  await page.getByRole('tab', { name: /Erstbegehung/ }).click();
  await expect(page.getByText('Erstbegehungsprotokoll', { exact: true }).filter({ visible: true }).first()).toBeVisible();
  await expect(page.getByText('Mit Mängeln, Klärung erforderlich').first()).toBeVisible();
  await expect(page.locator('[id$="initialStatus"]')).toContainText('Durchgeführt');
  await expect(page.getByText('Randdämmstreifen vorhanden')).toBeVisible();
  await expect(page.getByText('Randdämmung fehlt')).toBeVisible();
  await page.getByRole('tab', { name: /CM-Messungen/ }).click();
  await expect(page.getByRole('row', { name: /Bad OG/ })).toContainText('1,6 CM-% (Grenzwert 1,8)');
  await openSection(page, 'Notizen & Verlauf');
  await expect(page.getByText('Anna Admin hat eine CM-Messung erfasst: 1,6 CM-% bei Grenzwert 1,8 CM-%, belegreif.')).toBeVisible();
});

test('Standort per Karte festlegen und in der Kopfzeile anzeigen', async ({ page }) => {
  // Kachelserver verlangen einen Referer (OSM: sonst „403 Access blocked“).
  const referers: string[] = [];
  const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=', 'base64');
  await page.route('https://tile.openstreetmap.org/**', (route) => {
    referers.push(route.request().headers()['referer'] ?? '');
    return route.fulfill({ status: 200, contentType: 'image/png', body: pixel });
  });
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  // Übersicht ohne große Karten: kompakte Tabellen (offene Aufgaben, Einsätze, Dokumente).
  await expect(page.locator('.sapFCard').filter({ visible: true })).toHaveCount(0);
  await expect(page.getByText('Offene Aufgaben und Mängel').first()).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Baustelle und Kontakt' })).toBeVisible();
  await page.getByRole('button', { name: 'Standort festlegen' }).click();
  await page.locator('.eoMap').last().click({ position: { x: 200, y: 100 } });
  await page.getByRole('button', { name: 'Standort speichern' }).click();
  await expect(toast(page)).toContainText('Standort gespeichert');
  await expect(page.getByRole('button', { name: 'Standort ändern' })).toBeVisible();
  await page.getByRole('button', { name: 'Karte', exact: true }).filter({ visible: true }).last().click();
  await expect(page.locator('.leaflet-interactive').filter({ visible: true }).first()).toBeVisible();
  await expect(page.locator('img.leaflet-tile').first()).toHaveAttribute('referrerpolicy', 'strict-origin-when-cross-origin');
  expect(referers.length).toBeGreaterThan(0);
  expect(referers.every((r) => r.startsWith(new URL(page.url()).origin))).toBe(true);
});

test('Kennwerte bearbeiten und speichern, Bauakte bearbeiten im großen Fenster', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  const id = new URL(page.url()).pathname.split('/')[2];
  // Fehlerbild 1.0.25: Der Dialog öffnete sich nicht (ungültige Breite „min(…)“ für sap.m.Dialog).
  await page.getByRole('button', { name: 'Kennwerte bearbeiten' }).click();
  const dialog = page.getByRole('dialog', { name: 'Kennwerte bearbeiten' });
  await expect(dialog).toBeVisible();
  // Großes Fenster: fast volle Breite, Feldgruppen zweispaltig.
  expect((await dialog.boundingBox())!.width).toBeGreaterThan(1200);
  await dialog.getByLabel('Nenndicke').fill('65');
  // Geschosse werden gewählt (Mehrfachauswahl), gespeichert wie bisher als Text in der Reihenfolge des Baus.
  await choose(page, dialog.getByLabel('Geschosse'), /^OG$/);
  await choose(page, dialog.getByLabel('Geschosse'), /^KG$/);
  // Offene Auswahlliste schließen (nicht den Dialog).
  if (await page.locator('.sapMComboBoxBasePicker').filter({ visible: true }).count()) await page.keyboard.press('Escape');
  await expect(dialog).toBeVisible();
  await dialog.getByRole('button', { name: 'Speichern' }).click();
  await expect(dialog).toBeHidden();
  await expect(toast(page)).toContainText('Gespeichert');
  const saved = await apiCall<{ project: { nominalThicknessMm: number | null; floors: string | null } }>(page, 'GET', `/api/v1/bauakten/${id}`);
  expect(saved.json.project.nominalThicknessMm).toBe(65);
  expect(saved.json.project.floors).toMatch(/^KG, (EG, )?OG$/);
  // Erneut öffnen: der gespeicherte Wert steht im Formular.
  await page.getByRole('button', { name: 'Kennwerte bearbeiten' }).click();
  await expect(dialog.getByLabel('Nenndicke')).toHaveValue('65');
  await dialog.getByRole('button', { name: 'Abbrechen' }).click();

  // „Bauakte bearbeiten“ nutzt dasselbe große Fenster (Basisdaten links, Baustelle rechts).
  await page.getByRole('button', { name: 'Bearbeiten', exact: true }).first().click();
  const edit = page.getByRole('dialog', { name: 'Bauakte bearbeiten' });
  await expect(edit).toBeVisible();
  expect((await edit.boundingBox())!.width).toBeGreaterThan(1200);
  const left = (await edit.getByLabel('Bauvorhaben').boundingBox())!;
  const right = (await edit.getByLabel('Straße').boundingBox())!;
  expect(right.x).toBeGreaterThan(left.x + left.width / 2);
  await edit.getByRole('button', { name: 'Abbrechen' }).click();
});

test('Kontakte, Zuweisung, Storno mit Begründung, Löschen mit Passwort', async ({ page }) => {
  await signIn(page, 'admin', adminPassword);
  await openAkte(page);
  // Reiter „Kontakte“ direkt hinter „Übersicht“
  const tabs = await page.locator('.sapUxAPAnchorBar [role=option], .sapUxAPAnchorBar button, .sapMITBFilter').allInnerTexts();
  const names = tabs.map((t) => t.trim()).filter(Boolean);
  expect(names.indexOf('Kontakte')).toBe(names.indexOf('Übersicht') + 1);
  await openSection(page, 'Kontakte');
  const site = page.locator('.sapFCard').filter({ hasText: 'Ansprechpartner vor Ort' }).filter({ visible: true }).first();
  await site.getByRole('button', { name: 'Bearbeiten' }).click();
  const contact = page.getByRole('dialog', { name: 'Ansprechpartner vor Ort bearbeiten' });
  await contact.getByLabel('Name', { exact: true }).fill('Herr Bauer (Bauleitung)');
  await contact.getByLabel('Telefon').fill('0171 2345678');
  await contact.getByLabel('Hinweise und Zugang').fill('Schlüssel beim Nachbarn Nr. 5');
  await contact.getByRole('button', { name: 'Speichern' }).click();
  await expect(page.locator('.sapFCard').filter({ hasText: 'Herr Bauer (Bauleitung)' }).first()).toContainText('Schlüssel beim Nachbarn Nr. 5');

  // Neuen Beteiligten mit Rolle erfassen (Kontaktkarte mit klickbarer Nummer, Gruppe nach Rolle)
  await page.getByRole('button', { name: 'Kontakt hinzufügen' }).filter({ visible: true }).first().click();
  await page.getByRole('menuitem', { name: 'Neuen Kontakt erfassen …' }).click();
  const quick = page.getByRole('dialog', { name: 'Neuen Kontakt erfassen' });
  await choose(page, quick.getByLabel('Rolle'), 'Architekt');
  await quick.getByLabel('Name', { exact: true }).fill('Frau Lehner');
  await quick.getByLabel('Firma').fill('Architekturbüro Lehner');
  await quick.getByLabel('Telefon', { exact: true }).fill('0871 12345');
  await quick.getByLabel('Mobil', { exact: true }).fill('0171 9876543');
  await quick.getByRole('button', { name: 'Speichern' }).click();
  const architect = page.locator('.sapFCard').filter({ hasText: 'Frau Lehner' }).filter({ visible: true }).first();
  await expect(architect).toContainText('Architekt');
  await expect(architect.getByRole('link', { name: /0871 12345/ })).toHaveAttribute('href', 'tel:087112345');
  await expect(architect.getByRole('link', { name: /0171 9876543/ })).toBeVisible();
  await expect(page.locator('.eoContactCard').filter({ hasText: 'Frau Lehner' }).filter({ visible: true }).first()).toBeVisible();

  // Hauptkontakt markieren und Rolle ändern über das Kartenmenü
  await architect.getByRole('button', { name: 'Mehr zum Kontakt' }).click();
  await page.getByRole('menuitem', { name: 'Als Hauptkontakt markieren' }).click();
  await expect(toast(page)).toContainText('ist jetzt Hauptkontakt');
  await expect(page.locator('.sapFCard').filter({ hasText: 'Frau Lehner' }).filter({ visible: true }).first()).toContainText('Hauptkontakt');

  // Letzte Aktivitäten im eigenen Fenster
  await page.getByRole('button', { name: 'Aktionen' }).click();
  await page.getByRole('menuitem', { name: 'Letzte Aktivitäten …' }).click();
  const activities = page.getByRole('dialog', { name: 'Letzte Aktivitäten' });
  await expect(activities.getByText(/„Frau Lehner“ als Architekt hinzugefügt/)).toBeVisible();
  await activities.getByRole('button', { name: 'Schließen' }).click();

  // Nach dem Blättern in den Kontakten ist der Kopf eingeklappt; „Zuständig“ steht im Kopf, also erst aufklappen.
  const assignLink = page.locator('[id$="--assignButton"]').filter({ visible: true });
  if (await assignLink.count() === 0) await page.getByRole('button', { name: 'Kopfbereich expandieren' }).filter({ visible: true }).first().click();
  await assignLink.first().click();
  const assign = page.getByRole('dialog', { name: 'Bauakte zuweisen' });
  await expect(assign.getByRole('combobox', { name: 'Zugewiesene Mitarbeiter' })).toBeVisible();
  await assign.getByRole('button', { name: 'Zuweisen' }).click();
  await expect(toast(page)).toContainText('Zuweisung gespeichert');

  await page.getByRole('button', { name: 'Aktionen' }).click();
  await page.getByRole('menuitem', { name: 'Bauakte stornieren' }).click();
  const cancel = page.getByRole('dialog', { name: 'Bauakte stornieren' });
  await cancel.getByLabel('Stornogrund').fill('Kunde hat verschoben');
  await cancel.getByRole('button', { name: 'Stornieren' }).click();
  await expect(page.locator('[id$="hintsLink"]').filter({ visible: true }).first()).toContainText('Storniert: Kunde hat verschoben');
  await page.getByRole('button', { name: 'Aktionen' }).click();
  await page.getByRole('menuitem', { name: 'Storno aufheben' }).click();
  await expect(page.getByRole('button', { name: /Status: Beauftragt/ })).toBeVisible();

  await openAkte(page, 'Garage Kraus');
  await page.getByRole('button', { name: 'Aktionen' }).click();
  await page.getByRole('menuitem', { name: 'In den Papierkorb' }).click();
  const remove = page.getByRole('alertdialog', { name: /Bauakte löschen/ });
  await remove.getByLabel('Passwort bestätigen').fill('falsch-falsch');
  await remove.getByRole('button', { name: 'In den Papierkorb' }).click();
  await expect(remove.getByText('Das Passwort ist nicht korrekt. Die Bauakte wurde nicht gelöscht.')).toBeVisible();
  await remove.getByLabel('Passwort bestätigen').fill(adminPassword);
  await remove.getByRole('button', { name: 'In den Papierkorb' }).click();
  await expect(pageTitle(page)).toHaveText('Bauakten');
  await expect(page.getByRole('link', { name: 'Garage Kraus' })).toHaveCount(0);
});
