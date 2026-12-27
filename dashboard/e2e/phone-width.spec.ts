// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// Stoney, 2026-12-22, with two phone screenshots: "do i really need to call the button stack out?". Every
// dashboard page is opened at 390 wide, with a mouse and with a finger, and at 360 and 768 wide with a finger, and
// measured against the phone rules.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import process from 'node:process';
import { expect, type Locator, type Page, test } from '@playwright/test';

import { stillOpen } from './phone-width-open';
import { HEADER_LIMIT, measurePhoneRules, type PhoneFinding } from './phone-width-rules';

const PAGE_URL = '/e2e/fixtures/phone-width.html';
const PHONE = { width: 390, height: 844 } as const;
// The rules that fail the test; d only goes into the report.
const FAILING_RULES = new Set<PhoneFinding['rule']>([
  'a-wider',
  'b-tall-header',
  'c-empty-bar',
  'e-cut-control',
  'f-covered-text',
  'g-squeezed-text',
]);
// From this width on a page has the side menu and a taller header, so the header limit of a phone does not count.
const TABLET_WIDTH = 768;
const WIDTHS = [360, PHONE.width, TABLET_WIDTH, 1280] as const;
// Set to a folder to keep a screenshot of every page and the findings of the walk there.
const reportFolder = process.env.PHONE_WIDTH_OUT;

type PageReport = {
  path: string;
  route: string;
  findings: PhoneFinding[];
};

async function openApp(page: Page, locale = 'en'): Promise<readonly string[]> {
  // The script also runs in the sandboxed overlay frames of a page, which have no storage.
  await page.addInitScript((language) => {
    if (window === window.top) {
      localStorage.setItem('nnz.locale', language);
    }
  }, locale);

  await page.goto(PAGE_URL, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });

  return page.evaluate(() => window.phoneWidth.paths);
}

// Two frames: the page has laid out what its answers drew.
function nextFrames(): Promise<void> {
  return new Promise((resolve) => {
    requestAnimationFrame(() => {
      requestAnimationFrame(() => {
        resolve();
      });
    });
  });
}

async function visit(page: Page, path: string): Promise<PageReport> {
  const { route, landed } = await page.evaluate((target) => window.phoneWidth.go(target), path);

  // The sample answers land in a few frames; a loading panel says so with aria-busy until they have.
  await expect(page.locator('[aria-busy="true"]')).toHaveCount(0);
  await page.evaluate(nextFrames);
  const findings = await page.evaluate(measurePhoneRules, HEADER_LIMIT);

  return {
    path: landed,
    route,
    findings,
  };
}

function shotName(path: string): string {
  return path.replace(/^\/app\/?/, '').replace(/[^a-z0-9]+/gi, '-') || 'home';
}

async function keep(page: Page, walk: string, report: PageReport): Promise<void> {
  if (reportFolder === undefined) return;

  const folder = join(reportFolder, walk);

  mkdirSync(folder, { recursive: true });
  await page.screenshot({ path: join(folder, `${shotName(report.path)}.png`) });
}

function keepFindings(walk: string, reports: readonly PageReport[]): void {
  if (reportFolder === undefined) return;

  writeFileSync(join(reportFolder, `${walk}.json`), JSON.stringify(reports, null, 2));
}

// Keyed by route name, so a page reached by two addresses (a list and its open detail) is one entry.
function failing(reports: readonly PageReport[], width: number): string[] {
  const counts = (rule: PhoneFinding['rule']): boolean =>
    FAILING_RULES.has(rule) && (rule !== 'b-tall-header' || width < TABLET_WIDTH);

  return reports
    .flatMap((report) => report.findings
      .filter((finding) => counts(finding.rule))
      .map((finding) => `${finding.rule} ${report.route}`))
    .filter((entry, i, list) => list.indexOf(entry) === i)
    .sort();
}

const walks = [
  {
    name: 'fine',
    width: PHONE.width,
    hasTouch: false,
  },
  {
    name: 'coarse',
    width: PHONE.width,
    hasTouch: true,
  },
  {
    name: 'narrow',
    width: 360,
    hasTouch: true,
  },
  {
    name: 'tablet',
    width: TABLET_WIDTH,
    hasTouch: true,
  },
] as const;

for (const walk of walks) {
  test.describe(`the ${walk.name} walk, ${walk.width} wide`, () => {
    test.use({ viewport: { width: walk.width, height: PHONE.height }, hasTouch: walk.hasTouch });

    test('no page breaks the phone rules, past the pages still open', async ({ page }) => {
      test.setTimeout(900_000);
      // A page that crashes keeps its loading rows and breaks no size rule, so a crash counts on its own.
      const crashes: string[] = [];
      let open = '';

      page.on('pageerror', (error) => {
        crashes.push(`${open}: ${error.message}`);
      });

      const paths = await openApp(page);
      const reports: PageReport[] = [];

      for (const path of paths) {
        open = path;
        const report = await visit(page, path);

        reports.push(report);
        await keep(page, walk.name, report);
      }

      keepFindings(walk.name, reports);
      expect(crashes, 'pages that crashed').toEqual([]);
      expect(failing(reports, walk.width)).toEqual([...stillOpen[walk.name]].sort());
    });
  });
}

// The two rows Stoney reported on 2026-12-24: the button over "The bot is in your channel", and the level pickers
// that squeezed their action and stopped short of the right edge.
for (const width of WIDTHS) {
  test(`at ${width} wide the bot row and the permission rows read normally`, async ({ page }) => {
    await page.setViewportSize({ width, height: PHONE.height });
    await openApp(page);
    const bot = await visit(page, '/app/settings/channel-management');
    const permissions = await visit(page, '/app/settings/permissions?view=actions&area=moderation');
    const faults = [bot, permissions]
      .flatMap((report) => report.findings)
      .filter((finding) => finding.rule === 'f-covered-text' || finding.rule === 'g-squeezed-text')
      .map((finding) => finding.measured);

    expect(faults).toEqual([]);
  });

  test(`at ${width} wide every level picker ends at the right edge of its row`, async ({ page }) => {
    await page.setViewportSize({ width, height: PHONE.height });
    await openApp(page);
    await visit(page, '/app/settings/permissions?view=actions&area=moderation');
    const gaps = await page.locator('[data-action]').evaluateAll((rows) =>
      rows.map((row) => {
        const picker = row.querySelector('[data-action-level]');
        const end = picker?.getBoundingClientRect().right ?? 0;

        return Math.round(row.getBoundingClientRect().right - end);
      }));

    // 12 is the inner edge every row keeps (px-3).
    expect([...new Set(gaps)], 'pixels between a picker and the edge of its row').toEqual([12]);
  });
}

// The sample channel changed one command action, so that row alone carries a reset button.
for (const width of [PHONE.width, 1280]) {
  test(`at ${width} wide every level picker on the permission actions has the same left edge`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    await openApp(page);
    await visit(page, '/app/settings/permissions?view=actions&area=commands');
    const pickers = page.locator('[data-action-level]');

    await expect(page.locator('[data-action-reset]')).toHaveCount(1);
    expect(await pickers.count()).toBeGreaterThan(1);
    const leftEdges = await pickers.evaluateAll((elements) =>
      elements.map((element) => Math.round(element.getBoundingClientRect().left)));

    expect([...new Set(leftEdges)], `left edges: ${leftEdges.join(' ')}`).toHaveLength(1);
  });
}

// The walk is English only; the longer Dutch words pushed Ban past the right edge.
for (const locale of ['en', 'nl']) {
  for (const width of [360, PHONE.width, 1280]) {
    test(`at ${width} wide every button of a profile stays on the screen in ${locale}`, async ({ page }) => {
      await page.setViewportSize({ width, height: PHONE.height });
      await openApp(page, locale);
      await visit(page, '/app/people?u=daisy_plays');
      await expect(page.locator('[data-profile-ban]')).toBeVisible();
      const row = page.locator('div:has(> [data-profile-shoutout])');
      const rightEdges = await row.locator('button').evaluateAll((buttons) =>
        buttons.map((button) => Math.round(button.getBoundingClientRect().right)));

      expect(rightEdges.length).toBeGreaterThan(3);
      expect(Math.max(...rightEdges)).toBeLessThanOrEqual(width);
    });
  }
}

test.describe('the pages Stoney reported', () => {
  test.use({ viewport: PHONE, hasTouch: true });

  for (const path of ['/app/obs', '/app/overlays']) {
    // A page action sits in the header or, on a phone, in the sticky action footer.
    test(`${path} keeps every page action on the screen`, async ({ page }) => {
      await openApp(page);
      await visit(page, path);
      const actions = page.locator('[data-slot="page-actions"] button, [data-slot="page-action-footer"] button');
      const rightEdges = await actions.evaluateAll((buttons) =>
        buttons.map((button) => Math.round(button.getBoundingClientRect().right)));

      expect(rightEdges.length).toBeGreaterThan(0);
      expect(Math.max(...rightEdges)).toBeLessThanOrEqual(PHONE.width);
    });
  }
});

// The smallest height a finger hits without touching the next row.
const FINGER = 44;
// A phone zooms the page when a person types in text under this size.
const NO_ZOOM_TEXT = 16;

// offsetHeight is the laid out height: a menu that is still zooming in does not shrink it.
async function lowestHeight(parts: Locator): Promise<number> {
  await expect(parts.first()).toBeVisible();
  const heights = await parts.evaluateAll((elements) =>
    elements.map((element) => element instanceof HTMLElement ? element.offsetHeight : 0));

  return Math.min(...heights);
}

// The first rows of an open list where a tap 2px inside the top or the bottom edge lands on another part.
async function edgesThatMiss(rows: Locator): Promise<string[]> {
  await rows.first().evaluate(async (row) => {
    const list = row.closest('[role="menu"], [role="listbox"], [data-slot$="content"]');
    const running = list?.getAnimations() ?? [];

    await Promise.all(running.map((animation) => animation.finished));
  });

  return rows.evaluateAll((elements) => elements.slice(0, 4).flatMap((row) => {
    const box = row.getBoundingClientRect();
    const middle = box.left + box.width / 2;

    return [box.top + 2, box.bottom - 2]
      .filter((edge) => !row.contains(document.elementFromPoint(middle, edge)))
      .map((edge) => `${row.textContent?.trim()} at ${Math.round(edge - box.top)}px`);
  }));
}

function textSize(field: Locator): Promise<number> {
  return field.evaluate((element) => Number.parseFloat(getComputedStyle(element).fontSize));
}

test.describe('pickers under a finger', () => {
  test.use({ viewport: PHONE, hasTouch: true });

  test('a search picker gives 44px rows and search text that does not zoom', async ({ page }) => {
    await openApp(page);
    await visit(page, '/app/stream');
    const trigger = page.locator('[data-field="stream-language"]');

    expect(await lowestHeight(trigger)).toBeGreaterThanOrEqual(FINGER);
    await trigger.tap();
    const rows = page.locator('[data-slot="command-item"]');

    expect(await lowestHeight(rows)).toBeGreaterThanOrEqual(FINGER);
    expect(await edgesThatMiss(rows)).toEqual([]);
    expect(await textSize(page.locator('[data-slot="command-input"]'))).toBeGreaterThanOrEqual(NO_ZOOM_TEXT);
  });

  test('a select gives a 44px field and 44px options that are hit edge to edge', async ({ page }) => {
    await openApp(page);
    await visit(page, '/app/settings/permissions?view=actions&area=moderation');
    const trigger = page.locator('[data-action-level]').first();

    expect(await lowestHeight(trigger)).toBeGreaterThanOrEqual(FINGER);
    await trigger.tap();
    const options = page.locator('[data-slot="select-item"]');

    expect(await lowestHeight(options)).toBeGreaterThanOrEqual(FINGER);
    expect(await edgesThatMiss(options)).toEqual([]);
  });

  test('a menu gives 44px rows that are hit edge to edge', async ({ page }) => {
    await openApp(page);
    await visit(page, '/app/overlays');
    await page.locator('[data-overlays-more]').tap();
    const rows = page.locator('[data-slot="dropdown-menu-item"]');

    expect(await lowestHeight(rows)).toBeGreaterThanOrEqual(FINGER);
    expect(await edgesThatMiss(rows)).toEqual([]);
  });

  test('a search field is 44px high with text that does not zoom', async ({ page }) => {
    await openApp(page);
    await visit(page, '/app/commands');
    const field = page.locator('[data-slot="search-field"]').first();

    expect(await lowestHeight(field)).toBeGreaterThanOrEqual(FINGER);
    expect(await textSize(field.locator('input'))).toBeGreaterThanOrEqual(NO_ZOOM_TEXT);
  });
});
