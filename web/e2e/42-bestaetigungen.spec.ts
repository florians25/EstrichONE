import { mkdirSync, writeFileSync } from 'node:fs';
import { createServer, type Server, type Socket } from 'node:net';
import type { AddressInfo } from 'node:net';
import { expect as baseExpect, test, type Browser, type Page } from '@playwright/test';
import { adminPassword, apiCall, rowMenu, signIn, toast } from './helpers';
import { fetchPdfText } from './pdfText';

/**
 * Bestätigungen per E-Mail (Sign and Confirm): Anfrage aus den Dokumenten der Bauakte, Mail mit persönlichem Link (eigene
 * SMTP-Senke im Test), Bestätigungsseite ohne Anmeldung auf Telefon und Desktop, Bestätigen mit Name und Häkchen, Link danach
 * ungültig, Nachweis-PDF in der Bauakte, Ablehnen mit Grund, Liste „Bestätigungen“ in der Dokumentverwaltung. Erfundene Daten.
 * Bildschirmfotos nur mit SCREENSHOTS=1 (Ordner SCREENSHOT_DIR).
 */
test.describe.configure({ mode: 'serial' });
// Bauakte und Dokumentliste laden nach dem Neuladen mehrere Abschnitte: großzügigere Wartezeit als die Vorgabe.
const expect = baseExpect.configure({ timeout: 45_000 });

const shotDir = process.env['SCREENSHOTS'] ? process.env['SCREENSHOT_DIR'] ?? 'test-results/screenshots' : null;
const shot = async (page: Page, name: string, fullPage = false) => {
  if (!shotDir) return;
  mkdirSync(shotDir, { recursive: true });
  await page.waitForTimeout(600);
  await page.screenshot({ path: `${shotDir}/${name}.png`, fullPage });
};

interface Mail { to: string[]; raw: string }

/** Kleinste SMTP-Senke: nimmt jede Mail an und hält sie im Speicher (kein TLS, keine Anmeldung). */
function smtpSink(mails: Mail[]): Server {
  return createServer((socket: Socket) => {
    let buffer = '';
    let data = false;
    let to: string[] = [];
    const say = (line: string) => socket.write(`${line}\r\n`);
    say('220 senke.test ESMTP');
    socket.on('data', (chunk) => {
      buffer += chunk.toString('latin1');
      for (;;) {
        if (data) {
          const end = buffer.indexOf('\r\n.\r\n');
          if (end < 0) return;
          mails.push({ to, raw: buffer.slice(0, end).replace(/\r\n\.\./g, '\r\n.') });
          buffer = buffer.slice(end + 5);
          data = false;
          to = [];
          say('250 OK');
          continue;
        }
        const at = buffer.indexOf('\r\n');
        if (at < 0) return;
        const line = buffer.slice(0, at);
        buffer = buffer.slice(at + 2);
        const verb = line.slice(0, 4).toUpperCase();
        if (verb === 'EHLO') socket.write('250-senke.test\r\n250 8BITMIME\r\n');
        else if (verb === 'RCPT') { to.push(line.replace(/^RCPT TO:\s*<?([^>]*)>?.*$/i, '$1')); say('250 OK'); }
        else if (verb === 'DATA') { data = true; say('354 weiter'); }
        else if (verb === 'QUIT') { say('221 Ende'); socket.end(); return; }
        else say('250 OK');
      }
    });
    socket.on('error', () => undefined);
  });
}

/** Textteile einer MIME-Nachricht dekodiert (Base64, Quoted-Printable), dazu Betreff und Dateinamen der Anhänge. */
function decodeMail(raw: string): { subject: string; text: string; attachments: string[] } {
  const header = raw.slice(0, raw.indexOf('\r\n\r\n')).replace(/\r\n[ \t]+/g, ' ');
  const word = (s: string) => s.replace(/=\?utf-8\?([bq])\?([^?]*)\?=/gi, (_, enc: string, v: string) => enc.toLowerCase() === 'b'
    ? Buffer.from(v, 'base64').toString('utf8')
    : Buffer.from(v.replace(/_/g, ' ').replace(/=([0-9A-F]{2})/gi, (__, h: string) => String.fromCharCode(parseInt(h, 16))), 'latin1').toString('utf8'))
    .replace(/\?=\s+=\?/g, '');
  const subject = word(/^Subject: (.*)$/im.exec(header)?.[1] ?? '').trim();
  const parts = raw.split(/\r\n--[^\r\n]+\r\n/);
  const texts: string[] = [];
  const attachments: string[] = [];
  for (const part of parts) {
    const split = part.indexOf('\r\n\r\n');
    if (split < 0) continue;
    const head = part.slice(0, split).replace(/\r\n[ \t]+/g, ' ');
    const body = part.slice(split + 4).replace(/\r\n--[^\r\n]+--\s*$/, '');
    const name = /filename\*?=(?:utf-8'')?"?([^";\r\n]+)/i.exec(head)?.[1];
    if (name) { attachments.push(word(decodeURIComponent(name))); continue; }
    if (!/content-type: text\/plain/i.test(head) && !/^content-type: text\/plain/im.test(header)) continue;
    if (/transfer-encoding: base64/i.test(head)) texts.push(Buffer.from(body.replace(/\s/g, ''), 'base64').toString('utf8'));
    else if (/transfer-encoding: quoted-printable/i.test(head)) {
      texts.push(Buffer.from(body.replace(/=\r\n/g, '').replace(/=([0-9A-F]{2})/gi, (_, h: string) => String.fromCharCode(parseInt(h, 16))), 'latin1').toString('utf8'));
    } else texts.push(Buffer.from(body, 'latin1').toString('utf8'));
  }
  return { subject, text: texts.join('\n'), attachments };
}

/** Einseitiges PDF mit etwas Text (Beispiel eines Abnahmeprotokolls, erfunden). */
function samplePdf(lines: string[]): Buffer {
  const text = lines.map((l, i) => `BT /F1 ${i === 0 ? 18 : 11} Tf 60 ${770 - i * 22} Td (${l.replace(/[()\\]/g, '\\$&')}) Tj ET`).join('\n');
  const objects = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>',
    `<< /Length ${Buffer.byteLength(text, 'latin1')} >>\nstream\n${text}\nendstream`,
  ];
  let out = '%PDF-1.4\n';
  const offsets: number[] = [];
  objects.forEach((o, i) => { offsets.push(Buffer.byteLength(out, 'latin1')); out += `${i + 1} 0 obj\n${o}\nendobj\n`; });
  const xref = Buffer.byteLength(out, 'latin1');
  out += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n${offsets.map((o) => `${String(o).padStart(10, '0')} 00000 n \n`).join('')}`;
  out += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`;
  return Buffer.from(out, 'latin1');
}

const mails: Mail[] = [];
let sink: Server;
let bauakteId = '';
let fileId = '';

test.beforeAll(async () => {
  sink = smtpSink(mails);
  await new Promise<void>((resolve) => sink.listen(0, '127.0.0.1', resolve));
});

test.afterAll(async () => {
  await new Promise<void>((resolve) => sink.close(() => resolve()));
});

async function mailTo(address: string, index = 0) {
  await expect.poll(() => mails.filter((m) => m.to.includes(address)).length, { timeout: 60_000 }).toBeGreaterThan(index);
  return decodeMail(mails.filter((m) => m.to.includes(address))[index].raw);
}

const tokenOf = (text: string) => /\/bestaetigen\/([A-Za-z0-9_-]{43})/.exec(text)?.[1] ?? '';

/** Fenster ohne Anmeldung (wie der Kunde aus seinem Postfach). */
async function anonymous(browser: Browser, width: number, height: number, mobile = false) {
  const context = await browser.newContext({
    baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:4200', ignoreHTTPSErrors: true, locale: 'de-DE', timezoneId: 'Europe/Berlin',
    viewport: { width, height }, isMobile: mobile, hasTouch: mobile, deviceScaleFactor: mobile ? 2 : 1,
    userAgent: mobile ? 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148 Safari/604.1' : undefined,
  });
  return { context, page: await context.newPage() };
}

test('Bestätigung anfordern, per Link bestätigen, Nachweis in der Bauakte, Link danach ungültig', async ({ page, browser }) => {
  test.setTimeout(420_000);
  await signIn(page, 'admin', adminPassword);
  expect((await apiCall(page, 'PUT', '/api/v1/settings/modules', { modules: { confirmations: true } })).status).toBe(200);
  const port = (sink.address() as AddressInfo).port;
  expect((await apiCall(page, 'PUT', '/api/v1/mail/settings', {
    enabled: true, host: '127.0.0.1', port, security: 'none', userName: null, password: null, clearPassword: false,
    fromAddress: 'buero@estrichbau.example', fromName: 'Estrichbau E2E', replyTo: null,
  })).status).toBe(200);

  // Bauakte mit Abnahmeprotokoll als PDF (über die Module der Web-App wie beim Hochladen).
  await page.goto('/bauakten');
  await page.waitForFunction(() => !!(window as unknown as { sap?: { ui?: { require?: unknown } } }).sap?.ui?.require);
  const pdf = samplePdf(['Abnahmeprotokoll Estricharbeiten', 'Bauvorhaben: Einfamilienhaus Muster, Probeweg 7, 12345 Beispielstadt',
    'Leistung: Zementestrich CT-C25-F4, 65 mm, auf Fussbodenheizung, EG und OG', 'Flaeche: 182,40 m2', 'Ergebnis: ohne Maengel abgenommen',
    'Hinweis: Belegreife nach CM-Messung, Heizprotokoll beachten.']);
  ({ bauakteId, fileId } = await page.evaluate(async ([pdfBase64]) => {
    type Api = { post: (p: string, b: object) => Promise<{ id: string }> };
    const load = (names: string[]) => new Promise<unknown[]>((resolve) => (window as any).sap.ui.require(names, (...m: unknown[]) => resolve(m)));
    const [api, upload] = (await load(['estrichone/util/api', 'estrichone/util/upload'])) as [Api, any];
    const created = await api.post('bauakten', { id: crypto.randomUUID(), title: 'Einfamilienhaus Muster, Bestätigung', customerId: null,
      street: 'Probeweg 7', postalCode: '12345', city: 'Beispielstadt', description: null, status: 'planned', templateKey: null });
    const bytes = Uint8Array.from(atob(pdfBase64), (c) => c.charCodeAt(0));
    const file = await upload.uploadFile(new File([bytes], 'Abnahmeprotokoll EG OG.pdf', { type: 'application/pdf' }), { bauakteId: created.id, category: 'protocol' });
    return { bauakteId: created.id, fileId: file.id as string };
  }, [pdf.toString('base64')] as const));

  // Anfrage über das Zeilenmenü des Dokuments.
  await page.goto(`/bauakten/${bauakteId}?abschnitt=dokumente`);
  const row = page.locator('[id$="docTable"] tr').filter({ hasText: 'Abnahmeprotokoll EG OG.pdf' }).filter({ visible: true }).first();
  await expect(row).toBeVisible();
  await rowMenu(page, row, 'Bestätigung anfordern');
  const dialog = page.getByRole('dialog', { name: 'Bestätigung anfordern' });
  await expect(dialog).toBeVisible();
  await expect(dialog).toContainText('einfache elektronische Signatur nach eIDAS');
  await dialog.getByLabel('Weitere E-Mail-Adressen').fill('karin.kunde@beispiel.example');
  await dialog.getByLabel('Nachricht (optional)').fill('Bitte bestätigen Sie die Abnahme bis Freitag.');
  await shot(page, 'r133-anforderung-dialog');
  await dialog.getByRole('button', { name: 'Senden' }).click();
  await expect(toast(page)).toContainText('Bitte um Bestätigung an karin.kunde@beispiel.example gesendet');
  await expect(row).toContainText('Bestätigung offen');
  const box = page.locator('[id$="confirmationsBox"]').filter({ visible: true });
  await expect(box).toContainText('karin.kunde@beispiel.example');
  await expect(box).toContainText('noch nicht geöffnet');

  // Mail: Betreff, persönlicher Link, Ablehnen-Link, Prüfsumme, Hinweise, PDF im Anhang. Der Link steht nie in der Oberfläche.
  const mail = await mailTo('karin.kunde@beispiel.example');
  expect(mail.subject).toContain('Bitte um Bestätigung: Abnahmeprotokoll EG OG.pdf');
  const token = tokenOf(mail.text);
  expect(token).toHaveLength(43);
  expect(mail.text).toContain(`/bestaetigen/${token}?antwort=ablehnen`);
  expect(mail.text).toContain('Bitte bestätigen Sie die Abnahme bis Freitag.');
  expect(mail.text).toContain('nicht ausgewertet');
  expect(mail.attachments).toContain('Abnahmeprotokoll EG OG.pdf');
  expect(await page.content()).not.toContain(token);
  if (shotDir) {
    // Vorschau der empfangenen Mail (Text wie im Postfach des Kunden).
    const preview = await browser.newPage({ viewport: { width: 900, height: 1000 } });
    await preview.setContent(`<html><body style="font-family:Arial,sans-serif;margin:24px;color:#222">
      <div style="border:1px solid #ccc;border-radius:6px;max-width:820px">
      <div style="padding:12px 16px;background:#f4f6f8;border-bottom:1px solid #ccc;font-size:14px;line-height:1.6">
      <b>Von:</b> Estrichbau E2E &lt;buero@estrichbau.example&gt;<br><b>An:</b> karin.kunde@beispiel.example<br>
      <b>Betreff:</b> ${mail.subject.replace(/</g, '&lt;')}<br><b>Anhang:</b> ${mail.attachments.join(', ')}</div>
      <pre style="white-space:pre-wrap;font-family:Arial,sans-serif;font-size:14px;padding:16px;margin:0">${mail.text.replace(/&/g, '&amp;').replace(/</g, '&lt;')}</pre>
      </div></body></html>`);
    await preview.screenshot({ path: `${shotDir}/r133-email-vorschau.png`, fullPage: true });
    await preview.close();
  }

  // Bestätigungsseite auf dem Telefon: Dokument, Prüfsumme, Häkchen und Name nötig.
  const phone = await anonymous(browser, 390, 844, true);
  await phone.page.goto(`/bestaetigen/${token}`);
  await expect(phone.page.locator('[id$="confDocName"]')).toHaveText('Abnahmeprotokoll EG OG.pdf');
  await expect(phone.page.getByText('Prüfsumme (SHA-256)')).toBeVisible();
  await expect(phone.page.getByText('k***@beispiel.example', { exact: false })).toBeVisible();
  const submit = phone.page.locator('[id$="confSubmitConfirm"]');
  await expect(submit).toBeDisabled();
  await phone.page.locator('[id$="confName-inner"]').fill('Karin Kunde');
  await expect(submit).toBeDisabled();
  await phone.page.locator('[id$="confAccepted"]').click();
  await expect(submit).toBeEnabled();
  await shot(phone.page, 'r133-bestaetigung-telefon', true);
  await submit.click();
  await expect(phone.page.locator('[id$="confDone"]')).toContainText('bestätigt');
  await shot(phone.page, 'r133-bestaetigung-telefon-fertig');
  // Einmalig: derselbe Link zeigt danach nur die allgemeine Meldung ohne Daten.
  await phone.page.reload();
  await expect(phone.page.locator('[id$="confInvalid"]')).toBeVisible();
  await expect(phone.page.getByText('Abnahmeprotokoll EG OG.pdf')).toHaveCount(0);
  // Unbekannte und verfälschte Links: gleiche Meldung.
  await phone.page.goto(`/bestaetigen/${token.slice(0, 42)}A`);
  await expect(phone.page.locator('[id$="confInvalid"]')).toBeVisible();
  await phone.context.close();

  // Bauakte: Stand, Nachweis-PDF in den Dokumenten (Ordner Bestätigungen), Verlauf.
  await page.goto(`/bauakten/${bauakteId}?abschnitt=dokumente`);
  await expect(page.locator('[id$="docTable"] tr').filter({ hasText: 'Abnahmeprotokoll EG OG.pdf' }).filter({ visible: true }).first()).toContainText('Bestätigt');
  await expect(box).toContainText('Bestätigt von Karin Kunde');
  await expect(page.locator('[id$="docTable"] tr').filter({ hasText: /Bestätigungsnachweis Abnahmeprotokoll EG OG/ }).filter({ visible: true }).first()).toBeVisible();
  const list = (await apiCall<{ id: string; state: string; evidenceFileId: string }[]>(page, 'GET', `/api/v1/bauakten/${bauakteId}/confirmations`)).json;
  expect(list[0].state).toBe('confirmed');
  const evidenceUrl = `/api/v1/confirmations/${list[0].id}/evidence.pdf`;
  const evidence = await fetchPdfText(page, evidenceUrl);
  expect(evidence).toContain('Karin Kunde');
  expect(evidence).toContain('eIDAS');
  if (shotDir) {
    const base64 = await page.evaluate(async (u) => {
      const bytes = new Uint8Array(await (await fetch(u)).arrayBuffer());
      let text = '';
      for (const b of bytes) text += String.fromCharCode(b);
      return btoa(text);
    }, evidenceUrl);
    writeFileSync(`${shotDir}/r133-nachweis.pdf`, Buffer.from(base64, 'base64'));
  }
  await shot(page, 'r133-bauakte-dokumente');
});

test('Ablehnen mit Grund auf dem Desktop, Liste der Bestätigungen in der Dokumentverwaltung', async ({ page, browser }) => {
  test.setTimeout(300_000);
  await signIn(page, 'admin', adminPassword);
  const created = await apiCall<{ id: string }[]>(page, 'POST', `/api/v1/bauakten/${bauakteId}/confirmations`, {
    fileId, recipients: [{ email: 'bauleitung@architekt.example', name: 'Paul Planer' }], message: null, expiresOn: null,
  });
  expect(created.status).toBe(201);
  const token = tokenOf((await mailTo('bauleitung@architekt.example')).text);

  const desktop = await anonymous(browser, 1366, 900);
  await desktop.page.goto(`/bestaetigen/${token}?antwort=ablehnen`);
  await expect(desktop.page.locator('[id$="confDocName"]')).toHaveText('Abnahmeprotokoll EG OG.pdf');
  // Vorschau des Dokuments auf breiten Bildschirmen direkt auf der Seite.
  await expect(desktop.page.locator('iframe').first()).toBeVisible();
  await desktop.page.locator('[id$="confName-inner"]').fill('Paul Planer');
  await desktop.page.locator('[id$="confReason-inner"]').fill('Im OG fehlt die Randfuge am Treppenauge, bitte vor Abnahme ergänzen.');
  await shot(desktop.page, 'r133-bestaetigung-desktop-ablehnen');
  await desktop.page.locator('[id$="confSubmitReject"]').click();
  await expect(desktop.page.locator('[id$="confDone"]')).toContainText('übermittelt');
  await desktop.context.close();

  // Dokumentverwaltung, Reiter „Bestätigungen“: Filter „Alle“ zeigt beide Antworten.
  await page.goto('/dokumente?reiter=bestaetigungen');
  const listTable = page.locator('[id$="confList"]').filter({ visible: true });
  await expect(listTable).toBeVisible();
  await page.getByRole('option', { name: 'Alle', exact: true }).filter({ visible: true }).first().click();
  await expect(listTable).toContainText('Bestätigt von Karin Kunde');
  await expect(listTable).toContainText('Abgelehnt von Paul Planer');
  await shot(page, 'r133-liste-bestaetigungen');
  await page.goto(`/bauakten/${bauakteId}?abschnitt=dokumente`);
  await expect(page.locator('[id$="confirmationsBox"]').filter({ visible: true })).toContainText('Randfuge am Treppenauge');
});
