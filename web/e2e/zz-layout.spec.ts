import { expect, test, type Browser, type Page } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
import { adminPassword, dialogFitIssues, layoutIssues, openSection, signIn } from './helpers';

// Layout auf typischen Büro-Bildschirmen: Windows-Laptops mit 1920 px und 125 %/150 % Skalierung haben effektiv nur
// 1536/1280 px, 1280er-Fenster bei 125 %/150 % nur 1024/853 px. Keine Seite darf dort waagerecht überlaufen, Inhalte
// abschneiden oder Texte überlagern (Prüfung je Seite mit layoutIssues).

/** Hauptseiten (Pfade); Detailseiten mit ID werden zur Laufzeit ergänzt. */
const pages = [
  '/start', '/tagesuebersicht', '/bauakten', '/bauakten/karte', '/dokumente', '/dokumente?reiter=freigaben', '/benachrichtigungen', '/chat',
  '/anrufe', '/anfragen', '/anfragen/formulare', '/anfragen/formulare/neu', '/kunden', '/bestellungen', '/material', '/lieferanten',
  '/planung/cockpit', '/planung', '/kalender', '/planung/arbeitsplan', '/planung/kolonnen', '/planung/geraete',
  '/personal', '/personal/urlaub', '/verwaltung', '/verwaltung/stammdaten', '/verwaltung/rollen', '/verwaltung/benutzer', '/verwaltung/nachrichten',
  '/it-center/geraete', '/it-center/helpdesk', '/it-center/helpdesk-einstellungen', '/wissen', '/it-center/meldungen', '/meine-meldungen', '/system/sicherung', '/system/backup-ziele', '/system/archiv', '/system/auslagerung', '/system/e-mail',
  '/system/aktenarchiv', '/system/ueberwachung', '/system/hinweise', '/system/protokoll', '/system/versandprotokoll', '/konto/sicherheit',
  ...['firma', 'darstellung', 'pdf', 'bauakte', 'nummernkreise', 'dokumente', 'module', 'sitzungen', 'benachrichtigungen', 'speicher', 'system']
    .map((b) => `/system/firmendaten${b === 'firma' ? '' : `?bereich=${b}`}`),
];

async function settle(page: Page) {
  await page.waitForLoadState('networkidle', { timeout: 5000 }).catch(() => undefined);
  await page.locator('.sapUiLocalBusyIndicator:visible, .sapMBusyIndicator:visible').first().waitFor({ state: 'hidden', timeout: 5000 }).catch(() => undefined);
  await page.waitForTimeout(600);
}

/** Detailseiten mit echter ID (Bauakte, Kunde, Mitarbeiter), soweit Daten vorhanden. */
async function detailPages(page: Page): Promise<string[]> {
  return page.evaluate(async () => {
    const get = async (p: string) => (await fetch(`/api/v1/${p}`)).json().catch(() => null);
    const out: string[] = [];
    const akten = await get('bauakten?limit=1');
    if (akten?.items?.[0]?.id) out.push(`/bauakten/${akten.items[0].id}`);
    const kunden = await get('contacts?limit=1');
    if (kunden?.[0]?.id) out.push(`/kunden/${kunden[0].id}`);
    const staff = await get('staff/employees');
    if (staff?.[0]?.id) out.push(`/personal/${staff[0].id}`);
    return out;
  });
}

/** Abschnitte der Bauakte (Reiter der Objektseite), jeweils mit Prüfung; liefert Befunde je Abschnitt. */
const sections = ['Dokumente', 'Fotos & Videos', 'Dokumentation', 'Räume & Flächen', 'Aufgaben & Mängel', 'Material', 'Einsätze', 'Kontakte', 'Notizen & Verlauf'];
async function eachSection(page: Page, details: string[], visit: (name: string) => Promise<void>) {
  const akte = details.find((p) => p.startsWith('/bauakten/'));
  if (!akte) return;
  await page.goto(akte);
  await settle(page);
  for (const section of sections) {
    if (!(await openSection(page, section).then(() => true, () => false))) continue;
    await settle(page);
    await visit(section);
  }
}

async function session(browser: Browser, width: number, height: number, scale: number) {
  const context = await browser.newContext({ viewport: { width, height }, deviceScaleFactor: scale, locale: 'de-DE', timezoneId: 'Europe/Berlin' });
  const page = await context.newPage();
  await signIn(page, 'admin', adminPassword);
  return { context, page };
}

// Regulärer Test: 1280 × 720 bei 125 % und 150 % (CSS-Fenster 1024 × 576 bzw. 853 × 480).
for (const scale of [1.25, 1.5]) {
  test(`Hauptseiten ohne Überlauf und Überlagerung bei 1280 × 720 mit ${scale * 100} %`, async ({ browser }) => {
    test.setTimeout(300_000);
    const { context, page } = await session(browser, Math.round(1280 / scale), Math.round(720 / scale), scale);
    const found: string[] = [];
    const details = await detailPages(page);
    for (const path of [...pages, ...details]) {
      await page.goto(path);
      await settle(page);
      for (const issue of await layoutIssues(page)) found.push(`${path}: ${issue}`);
    }
    await eachSection(page, details, async (name) => { for (const issue of await layoutIssues(page)) found.push(`Bauakte › ${name}: ${issue}`); });
    await context.close();
    expect(found).toEqual([]);
  });
}

/**
 * Seitenkopf im SAP-Standard (DynamicPage bzw. Objektseite ohne eigene Gestaltung): Titel und Aktionen liegen vollständig
 * im Fenster, der Kopf reicht bis an den rechten Rand des Inhaltsbereichs, nichts läuft waagerecht über, die Aktionen überdecken den Titel nicht, und es gibt keine eigenen
 * Kopf-Sonderwege mehr (keine Pseudo-Elemente oder Fremdfarben am Kopf).
 */
async function headerIssues(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const visible = (e: Element | null): e is HTMLElement => !!e && (e as HTMLElement).getBoundingClientRect().width > 0;
    const out: string[] = [];
    const title = [...document.querySelectorAll<HTMLElement>('.sapUxAPObjectPageHeaderTitle > .sapFDynamicPageTitle, .sapFDynamicPage > .sapFDynamicPageTitleWrapper > .sapFDynamicPageTitle')]
      .find(visible);
    if (!title) return out;
    const t = title.getBoundingClientRect();
    if (t.left < 0 || t.right > window.innerWidth + 1) out.push(`Kopf außerhalb des Fensters (${Math.round(t.left)}–${Math.round(t.right)} px)`);
    const se = document.scrollingElement as HTMLElement;
    if (se.scrollWidth > se.clientWidth + 1) out.push(`Seite läuft waagerecht über (${se.scrollWidth} px bei ${se.clientWidth} px)`);
    // Kopf (Titelbereich, bei der Objektseite auch die Reiterleiste) reicht bis an den rechten Rand des Inhaltsbereichs –
    // kein Streifen rechts neben den Aktionen, auch nicht bei klassischer Bildlaufleiste.
    const area = [...document.querySelectorAll<HTMLElement>('.eoContent')].find(visible);
    if (area) {
      const edge = area.getBoundingClientRect().right;
      for (const e of [title.parentElement!, ...document.querySelectorAll<HTMLElement>('.sapUxAPObjectPageNavigation')].filter(visible)) {
        const r = e.getBoundingClientRect();
        if (Math.abs(r.right - edge) > 1) out.push(`Kopf endet ${Math.round(edge - r.right)} px vor dem rechten Rand (${e.className.split(' ')[0]})`);
      }
    }
    const heading = title.querySelector<HTMLElement>('.sapFDynamicPageTitleMainHeading');
    for (const a of title.querySelectorAll<HTMLElement>('.sapFDynamicPageTitleMainActions, .sapFDynamicPageTitleMainNavigationArea')) {
      const r = a.getBoundingClientRect();
      if (r.width === 0) continue;
      if (r.right > window.innerWidth + 1) out.push(`Aktionen rechts abgeschnitten (${Math.round(r.right)} px)`);
      const h = heading?.getBoundingClientRect();
      if (h && h.width > 0 && r.left < h.right - 1 && r.top < h.bottom - 1 && r.bottom > h.top + 1) out.push('Aktionen überdecken den Titel');
    }
    const wrapper = title.parentElement!;
    for (const pseudo of ['::before', '::after']) {
      const c = getComputedStyle(wrapper, pseudo).content;
      if (c && c !== 'none' && c !== 'normal') out.push(`Eigenes Pseudo-Element am Kopf (${pseudo})`);
    }
    return out;
  });
}

const headerPages = ['/start', '/system/backup-ziele', '/system/archiv', '/kunden', '/it-center/helpdesk', '/system/firmendaten', '/bauakten'];
for (const [width, height, scale, scheme] of [[1920, 1080, 1, 'light'], [1920, 1080, 1, 'dark'], [1280, 720, 1, 'light'], [1280, 720, 1.5, 'dark']] as const) {
  test(`Seitenkopf im SAP-Standard ohne Überlauf bei ${width} × ${height} mit ${scale * 100} % (${scheme === 'dark' ? 'dunkel' : 'hell'})`, async ({ browser }) => {
    test.setTimeout(180_000);
    const { context, page } = await session(browser, Math.round(width / scale), Math.round(height / scale), scale);
    await page.emulateMedia({ colorScheme: scheme });
    const found: string[] = [];
    const details = await detailPages(page);
    for (const path of [...headerPages, ...details]) {
      await page.goto(path);
      await settle(page);
      for (const issue of await headerIssues(page)) found.push(`${path}: ${issue}`);
    }
    await context.close();
    expect(found).toEqual([]);
  });
}

/**
 * Keine Lücke am rechten Rand mit sichtbaren Bildlaufleisten (wie Chrome/Edge unter Windows; Playwright blendet sie sonst
 * aus): Der fest stehende Seitenkopf (DynamicPage-Titel, Titel der Objektseite samt angehefteter Reiterleiste) endet genau
 * am rechten Rand des Inhaltsbereichs (= Fensterrand), der Inhaltsbereich selbst am Fensterrand und links bündig an der
 * Seitennavigation. Was im Bildlaufbereich liegt, reicht bis an dessen Bildlaufleiste.
 */
async function edgeIssues(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const visible = (e: Element | null): e is HTMLElement => !!e && (e as HTMLElement).getBoundingClientRect().width > 0;
    const out: string[] = [];
    const area = [...document.querySelectorAll<HTMLElement>('.eoContent')].find(visible);
    if (!area) return ['kein Inhaltsbereich'];
    const a = area.getBoundingClientRect();
    const right = document.documentElement.clientWidth;
    if (Math.abs(a.right - right) > 1) out.push(`Inhaltsbereich endet ${Math.round(right - a.right)} px vor dem Fensterrand`);
    const side = [...document.querySelectorAll<HTMLElement>('.sapTntToolPageAside')].find(visible);
    if (side && Math.abs(side.getBoundingClientRect().right - a.left) > 1) out.push(`Lücke links zwischen Navigation und Seite (${Math.round(a.left - side.getBoundingClientRect().right)} px)`);
    const fixed = [...document.querySelectorAll<HTMLElement>('.eoContent .sapFDynamicPage > .sapFDynamicPageTitleWrapper, .eoContent .sapUxAPObjectPageLayout > .sapUxAPObjectPageHeaderTitle')].filter(visible);
    for (const e of fixed) {
      const r = e.getBoundingClientRect();
      if (Math.abs(r.right - a.right) > 1) out.push(`Seitenkopf endet ${Math.round(a.right - r.right)} px vor dem rechten Rand (${e.className.split(' ')[0]})`);
      if (Math.abs(r.left - a.left) > 1) out.push(`Seitenkopf beginnt ${Math.round(r.left - a.left)} px rechts vom Inhaltsbereich`);
    }
    for (const sc of [...document.querySelectorAll<HTMLElement>('.eoContent .sapUxAPObjectPageWrapper, .eoContent .sapFDynamicPageContentWrapper')].filter(visible)) {
      const edge = sc.getBoundingClientRect().left + sc.clientLeft + sc.clientWidth;
      for (const c of [...sc.querySelectorAll<HTMLElement>(':scope > .sapUxAPObjectPageScroll > .sapUxAPObjectPageNavigation, :scope > .sapFDynamicPageContent')].filter(visible)) {
        const r = c.getBoundingClientRect();
        if (r.right < edge - 1) out.push(`Inhalt endet ${Math.round(edge - r.right)} px vor der Bildlaufleiste (${c.className.split(' ')[0]})`);
      }
    }
    return out;
  });
}

test('Kein Streifen am rechten Rand mit sichtbaren Bildlaufleisten (1920 und 1280 bei 125 %)', async ({ playwright }) => {
  test.setTimeout(180_000);
  const browser = await playwright.chromium.launch({ ignoreDefaultArgs: ['--hide-scrollbars'] });
  const found: string[] = [];
  for (const [width, height, scale] of [[1920, 1080, 1], [1280, 800, 1.25]] as const) {
    const { context, page } = await session(browser, Math.round(width / scale), Math.round(height / scale), scale);
    const details = (await detailPages(page)).filter((p) => p.startsWith('/bauakten/'));
    for (const path of ['/start', '/bauakten', '/kunden', '/it-center/helpdesk', '/system/backup-ziele', ...details]) {
      await page.goto(path);
      await settle(page);
      for (const issue of await edgeIssues(page)) found.push(`${width}@${scale} ${path}: ${issue}`);
      if (path.startsWith('/bauakten/')) {
        // Angehefteter Kopf beim Bildlauf: Titel und Reiterleiste bis zum Rand
        await page.locator('.sapUxAPObjectPageWrapper').first().evaluate((e) => { e.scrollTop = 400; });
        await page.waitForTimeout(600);
        for (const issue of await edgeIssues(page)) found.push(`${width}@${scale} ${path} (gescrollt): ${issue}`);
      }
    }
    await context.close();
  }
  await browser.close();
  expect(found).toEqual([]);
});

test('Helpdesk-Verlauf: Symbole berühren und überdecken die Einträge nicht, Einträge mit Abstand', async ({ browser }) => {
  for (const [width, height] of [[1920, 1080], [1280, 720]] as const) {
    const { context, page } = await session(browser, width, height, 1);
    const tickets = await page.evaluate(async () => (await (await fetch('/api/v1/tickets?filter=all&limit=3&sort=recent')).json()) as { id: string }[]);
    expect(tickets.length).toBeGreaterThan(0);
    for (const t of tickets) {
      await page.goto(`/it-center/helpdesk/${t.id}`);
      await settle(page);
      await expect(page.locator('.eoTimelineItem').first()).toBeVisible();
      const issues = await page.evaluate(() => {
        const out: string[] = [];
        const items = [...document.querySelectorAll<HTMLElement>('[id$="timeline"] > .eoTimelineItem, [id$="timeline"] .eoTimelineItem')].filter((e) => e.getBoundingClientRect().height > 0);
        let lastBottom = -Infinity;
        for (const item of items) {
          const dot = item.querySelector<HTMLElement>('.eoTimelineDot')!.getBoundingClientRect();
          for (const c of item.querySelectorAll<HTMLElement>('.eoTimelineBubble, .eoTimelineEvent, .eoTimelineItem > .sapMText')) {
            const r = c.getBoundingClientRect();
            if (r.width === 0) continue;
            if (r.left < dot.right + 8) out.push(`Symbol zu nah am Eintrag (${Math.round(r.left - dot.right)} px): ${item.textContent?.slice(0, 40)}`);
          }
          const box = item.getBoundingClientRect();
          if (box.top < lastBottom + 8) out.push(`Einträge ohne Abstand: ${item.textContent?.slice(0, 40)}`);
          if (dot.top < lastBottom) out.push(`Symbol überlappt den vorigen Eintrag: ${item.textContent?.slice(0, 40)}`);
          lastBottom = Math.max(box.bottom, dot.bottom);
        }
        for (const t of document.querySelectorAll<HTMLElement>('.eoTimelineItem .sapMText')) {
          if (t.getBoundingClientRect().height > 0 && /^[\s,.;:–-]+$/.test(t.textContent ?? '')) out.push(`Leere Zeile „${t.textContent}“ im Verlauf`);
        }
        return out;
      });
      expect(issues, `${width}: ${t.id}`).toEqual([]);
    }
    await context.close();
  }
});

/**
 * 22- und 24-Zoll-Monitore im Büro (Fensterinhalt ohne Browserleisten): 1920 × 1080 mit 125 % (1536 × 740), 1680 × 1050
 * (1680 × 930) und 1920 × 1080 (1920 × 960). Wichtige Seiten ohne waagerechten Überlauf oder abgeschnittene Inhalte,
 * Startkarten ohne einzelne Karte in der letzten Reihe, Helpdesk-Titel nicht zusammengedrückt, Zieltabelle der
 * Helpdesk-Einstellungen mit lesbaren Werten, Kopf der Bauakte mit sichtbarem „Bearbeiten“ und die großen Dialoge
 * (Kennwerte, Bauakte bearbeiten, Neue Bauakte, Was gibt’s Neues) vollständig im Fenster mit sichtbaren Knöpfen.
 */
const monitorPages = ['/start', '/bauakten', '/kunden', '/planung/cockpit', '/planung', '/kalender',
  '/it-center/helpdesk', '/it-center/helpdesk-einstellungen', '/system/firmendaten?bereich=benachrichtigungen', '/dokumente', '/personal'];
for (const [width, height, scale] of [[1536, 740, 1.25], [1680, 930, 1], [1920, 960, 1]] as const) {
  test(`Büromonitore: Seiten und Dialoge bei ${width} × ${height} mit ${scale * 100} %`, async ({ browser }) => {
    test.setTimeout(300_000);
    const { context, page } = await session(browser, width, height, scale);
    const found: string[] = [];
    const add = (where: string, issues: string[]) => { for (const issue of issues) found.push(`${where}: ${issue}`); };
    // „Was gibt’s Neues“ nach der Anmeldung ggf. schließen
    await page.waitForTimeout(1500);
    await page.getByRole('dialog', { name: /Was gibt’s Neues/ }).getByRole('button', { name: 'Verstanden' }).click({ timeout: 1000 }).catch(() => undefined);
    const details = await detailPages(page);
    for (const path of [...monitorPages, ...details.filter((p) => p.startsWith('/bauakten/'))]) {
      await page.goto(path);
      await settle(page);
      add(path, await layoutIssues(page));
      add(path, await page.evaluate(() => {
        const out: string[] = [];
        const shown = (e: Element) => (e as HTMLElement).getBoundingClientRect().width > 0;
        // Startkarten: gleichmäßig verteilt (nicht 5 + 1)
        const cards = [...document.querySelectorAll<HTMLElement>('.eoStartCards > .sapFCard')].filter(shown);
        if (cards.length > 1) {
          const rows = new Map<number, number>();
          for (const c of cards) { const top = Math.round(c.getBoundingClientRect().top); rows.set(top, (rows.get(top) ?? 0) + 1); }
          const counts = [...rows.values()];
          if (Math.max(...counts) - Math.min(...counts) > 1) out.push(`Startkarten ungleich verteilt (${counts.join(' + ')})`);
        }
        // Tabellen: keine flexible Spalte schmaler als 5,5rem; Eingabewerte und Feldbeschreibungen nicht abgeschnitten
        for (const th of [...document.querySelectorAll<HTMLElement>('.sapMListTbl th.sapMListTblCell')].filter(shown)) {
          const text = (th.textContent ?? '').trim();
          if (text.length > 2 && !th.style.width && th.getBoundingClientRect().width < 88) out.push(`Spalte „${text}“ nur ${Math.round(th.getBoundingClientRect().width)} px breit`);
        }
        for (const i of [...document.querySelectorAll<HTMLInputElement>('input')].filter(shown)) {
          if (i.value && !['checkbox', 'file', 'radio'].includes(i.type) && i.scrollWidth > i.clientWidth + 1) out.push(`Eingabewert abgeschnitten: „${i.value}“`);
        }
        for (const d of [...document.querySelectorAll<HTMLElement>('.sapMStepInputDescription')].filter(shown)) {
          if (d.scrollWidth > d.clientWidth + 1) out.push(`Beschreibung abgeschnitten: „${d.textContent}“`);
        }
        return out;
      }));
      if (path.startsWith('/bauakten/')) {
        await expect(page.getByRole('button', { name: 'Bearbeiten', exact: true }).filter({ visible: true }), `${path}: Bearbeiten im Kopf`).toHaveCount(1);
        for (const name of ['Kennwerte bearbeiten', 'Bearbeiten']) {
          await page.getByRole('button', { name, exact: true }).filter({ visible: true }).first().click();
          const dialog = page.getByRole('dialog', { name: name === 'Bearbeiten' ? 'Bauakte bearbeiten' : name });
          await expect(dialog).toBeVisible();
          await page.waitForTimeout(500);
          add(`Dialog ${name}`, await dialogFitIssues(page));
          await dialog.getByRole('button', { name: 'Abbrechen' }).click();
          await expect(dialog).toHaveCount(0);
        }
      }
    }
    await page.goto('/start');
    await settle(page);
    await page.getByRole('button', { name: 'Neue Bauakte' }).first().click();
    const wizard = page.getByRole('dialog', { name: 'Neue Bauakte' });
    await expect(wizard).toBeVisible();
    await page.waitForTimeout(500);
    add('Dialog Neue Bauakte', await dialogFitIssues(page));
    await page.keyboard.press('Escape');
    await page.getByRole('button', { name: /Verwerfen|Abbrechen/ }).filter({ visible: true }).last().click({ timeout: 1500 }).catch(() => undefined);
    await expect(wizard).toHaveCount(0);
    await page.getByLabel(/^Benutzermenü/).first().click();
    await page.getByRole('menuitem', { name: 'Was gibt’s Neues' }).click();
    const news = page.getByRole('dialog', { name: /Was gibt’s Neues/ });
    await expect(news).toBeVisible();
    await page.waitForTimeout(500);
    add('Dialog Was gibt’s Neues', await dialogFitIssues(page));
    await news.getByRole('button', { name: 'Verstanden' }).click();
    await context.close();
    expect(found).toEqual([]);
  });
}

// Durchsicht mit Bildschirmfotos über alle Breiten und Zoomstufen (LAYOUT_SWEEP=1), nicht Teil der regulären Tests.
const sweep: [string, number, number, number][] = [];
for (const [w, h] of [[1280, 720], [1366, 768], [1440, 900], [1536, 864], [1920, 1080]]) {
  for (const z of [1, 1.25, 1.5]) sweep.push([`${w}-${Math.round(z * 100)}`, Math.round(w / z), Math.round(h / z), z]);
}
sweep.push(['ipad-1024', 1024, 768, 2], ['ipad-820', 820, 1180, 2]);

test.describe('Durchsicht', () => {
  test.skip(!process.env['LAYOUT_SWEEP'], 'nur auf Anforderung');
  const only = (process.env['LAYOUT_SWEEP_ONLY'] ?? '').split(',').filter(Boolean);
  for (const [name, width, height, scale] of sweep) {
    if (only.length && !only.includes(name)) continue;
    test(`Layout ${name}`, async ({ browser }) => {
      test.setTimeout(600_000);
      const dir = `${process.env['LAYOUT_DIR'] ?? 'test-results/layout'}/${name}`;
      mkdirSync(dir, { recursive: true });
      // Bildschirmfotos in 1:1 (kleinere Dateien); die Skalierung ändert das CSS-Layout nicht.
      const { context, page } = await session(browser, width, height, process.env['LAYOUT_HIDPI'] ? scale : 1);
      const report: Record<string, string[]> = {};
      const details = await detailPages(page);
      for (const path of [...pages, ...details]) {
        await page.goto(path);
        await settle(page);
        report[path] = await layoutIssues(page);
        const file = path.replace(/^\//, '').replace(/[^a-z0-9]+/gi, '-') || 'root';
        await page.screenshot({ path: `${dir}/${file}.png` });
      }
      await eachSection(page, details, async (name) => {
        report[`Bauakte › ${name}`] = await layoutIssues(page);
        await page.screenshot({ path: `${dir}/bauakte-${name.replace(/[^a-z0-9äöü]+/gi, '-')}.png` });
      });
      writeFileSync(`${dir}/report.json`, JSON.stringify(report, null, 2));
      await context.close();
    });
  }
});
