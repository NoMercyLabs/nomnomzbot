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
// dashboard page is opened at 390 wide, with a mouse and with a finger, and measured against the phone rules.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import process from 'node:process';
import { expect, type Page, test } from '@playwright/test';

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
]);
// Set to a folder to keep a screenshot of every page and the findings of the walk there.
const reportFolder = process.env.PHONE_WIDTH_OUT;

type PageReport = {
  path: string;
  route: string;
  findings: PhoneFinding[];
};

async function openApp(page: Page): Promise<readonly string[]> {
  await page.addInitScript(() => {
    localStorage.setItem('nnz.locale', 'en');
  });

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

async function keep(page: Page, pointer: string, report: PageReport): Promise<void> {
  if (reportFolder === undefined) return;

  const folder = join(reportFolder, pointer);

  mkdirSync(folder, { recursive: true });
  await page.screenshot({ path: join(folder, `${shotName(report.path)}.png`) });
}

function keepFindings(pointer: string, reports: readonly PageReport[]): void {
  if (reportFolder === undefined) return;

  writeFileSync(join(reportFolder, `${pointer}.json`), JSON.stringify(reports, null, 2));
}

// Keyed by route name, so a page reached by two addresses (a list and its open detail) is one entry.
function failing(reports: readonly PageReport[]): string[] {
  return reports
    .flatMap((report) => report.findings
      .filter((finding) => FAILING_RULES.has(finding.rule))
      .map((finding) => `${finding.rule} ${report.route}`))
    .filter((entry, i, list) => list.indexOf(entry) === i)
    .sort();
}

const pointers = [
  { name: 'fine', hasTouch: false },
  { name: 'coarse', hasTouch: true },
] as const;

for (const pointer of pointers) {
  test.describe(`a phone with a ${pointer.name} pointer`, () => {
    test.use({ viewport: PHONE, hasTouch: pointer.hasTouch });

    test('no page breaks the phone rules, past the pages still open', async ({ page }) => {
      test.setTimeout(900_000);
      const paths = await openApp(page);
      const reports: PageReport[] = [];

      for (const path of paths) {
        const report = await visit(page, path);

        reports.push(report);
        await keep(page, pointer.name, report);
      }

      keepFindings(pointer.name, reports);
      expect(failing(reports)).toEqual([...stillOpen[pointer.name]].sort());
    });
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
