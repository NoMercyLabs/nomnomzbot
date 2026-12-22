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

// Stoney, 2026-12-06, with a screenshot of Home's Quick actions, the fourth report of the kind: "Poll or prediction"
// wrapped one word per line because its two buttons kept their width and squeezed the text. Every SummaryRow now
// moves its buttons under the text before the text gets that narrow.
import { expect, type Locator, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/summary-row-fit.html';

test.use({ headless: true });

async function open(page: Page, width: number): Promise<void> {
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.goto(`${PAGE_URL}?width=${width}`);
  await expect(page.locator('[data-row="poll"]')).toBeVisible();
}

// How many lines an element's text takes, from its height and its line height.
async function linesOf(locator: Locator): Promise<number> {
  return locator.evaluate((element) => {
    const lineHeight = Number.parseFloat(getComputedStyle(element).lineHeight);

    return Math.round(element.getBoundingClientRect().height / lineHeight);
  });
}

for (const width of [430, 360]) {
  test(`in a ${width}px panel the poll row keeps its title and detail on one line each`, async ({ page }) => {
    await open(page, width);
    const row = page.locator('[data-row="poll"]');

    expect(await linesOf(row.locator('[data-slot="summary-row-title"]'))).toBe(1);
    expect(await linesOf(row.locator('[data-slot="summary-row-text"] > span').nth(1))).toBe(1);
  });

  test(`in a ${width}px panel the poll buttons sit under the text, both fully inside the panel`, async ({ page }) => {
    await open(page, width);
    const row = page.locator('[data-row="poll"]');
    const text = (await row.locator('[data-slot="summary-row-text"]').boundingBox())!;
    const panel = (await page.locator('[data-slot="panel-card"]').boundingBox())!;

    for (const mark of ['[data-start-poll]', '[data-start-prediction]']) {
      const box = (await row.locator(mark).boundingBox())!;

      expect(box.y).toBeGreaterThanOrEqual(text.y + text.height);
      expect(box.x + box.width).toBeLessThanOrEqual(panel.x + panel.width);
    }
  });
}

test('a row with one small button keeps it beside the text', async ({ page }) => {
  await open(page, 430);
  const row = page.locator('[data-row="timers"]');
  const text = (await row.locator('[data-slot="summary-row-text"]').boundingBox())!;
  const button = (await row.locator('[data-open-timers]').boundingBox())!;

  expect(button.x).toBeGreaterThan(text.x + text.width);
  expect(button.y).toBeLessThan(text.y + text.height);
});

// The Overlays list panel is about 350px wide; a row that cuts its name keeps its one button beside it.
test('a row that cuts its text keeps its button beside the text in a narrow list panel', async ({ page }) => {
  await open(page, 350);
  const row = page.locator('[data-row="overlay"]');
  const text = (await row.locator('[data-slot="summary-row-text"]').boundingBox())!;
  const button = (await row.locator('[data-configure]').boundingBox())!;

  expect(button.x).toBeGreaterThan(text.x + text.width);
  expect(button.y).toBeLessThan(text.y + text.height);
});

for (const width of [430, 350, 300]) {
  test(`in a ${width}px panel a row keeps its switch beside the text, inside the panel`, async ({ page }) => {
    await open(page, width);
    const row = page.locator('[data-row="switch"]');
    const text = (await row.locator('[data-slot="summary-row-text"]').boundingBox())!;
    const control = (await row.getByRole('switch').boundingBox())!;
    const panel = (await page.locator('[data-slot="panel-card"]').boundingBox())!;

    expect(control.y).toBeLessThan(text.y + text.height);
    expect(control.x + control.width).toBeLessThanOrEqual(panel.x + panel.width);
  });
}

// The Guest Star slot row at a phone's panel width: its controls wrap inside the row instead of past its edge.
test('in a 358px panel every control of a crowded row stays inside the panel', async ({ page }) => {
  await open(page, 358);
  const panel = (await page.locator('[data-slot="panel-card"]').boundingBox())!;
  const controls = page.locator('[data-row="guest"] [data-slot="summary-row-trailing"] > *');
  const rightEdges = await controls.evaluateAll((elements) =>
    elements.map((element) => element.getBoundingClientRect().right));

  expect(rightEdges).toHaveLength(5);
  expect(Math.max(...rightEdges)).toBeLessThanOrEqual(panel.x + panel.width);
});

test('a wide panel keeps both poll buttons beside the text', async ({ page }) => {
  await open(page, 900);
  const row = page.locator('[data-row="poll"]');
  const text = (await row.locator('[data-slot="summary-row-text"]').boundingBox())!;
  const button = (await row.locator('[data-start-poll]').boundingBox())!;

  expect(button.x).toBeGreaterThan(text.x + text.width);
});
