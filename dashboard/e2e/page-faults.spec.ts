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

// Faults seen in pictures of the sample channel (2026-12-28), measured on the real pages in Dutch.
import { expect, type Locator, type Page, test } from '@playwright/test';

test.use({ headless: true });

const PHONE = { width: 390, height: 844 } as const;
const DESKTOP = { width: 1440, height: 900 } as const;
// One panel padding, in CSS pixels.
const INSET = 16;

async function open(page: Page, path: string, size: typeof PHONE | typeof DESKTOP): Promise<void> {
  await page.setViewportSize(size);

  await page.addInitScript(() => {
    if (window === window.top) {
      localStorage.setItem('nnz.locale', 'nl');
    }
  });

  await page.goto('/e2e/fixtures/phone-width.html', { timeout: 120_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });
  await page.evaluate((target) => window.phoneWidth.go(target), path);
}

async function box(part: Locator): Promise<{
  x: number;
  y: number;
  width: number;
  height: number;
}> {
  await part.waitFor();

  return (await part.boundingBox())!;
}

test('a phone shows no save bar until something changed, then one row with both buttons', async ({ page }) => {
  await open(page, '/app/economy', PHONE);
  const name = page.locator('#currency-name');
  const bar = page.locator('[data-slot="editor-footer"]');
  const card = page.locator('[data-slot="panel-card-footer"]');

  await name.waitFor();
  await expect(bar).toBeHidden();
  await expect(card).toBeHidden();

  await name.fill('Koekje');
  const text = await box(bar.locator('[data-unsaved]'));
  const discard = await box(bar.locator('[data-editor-discard]'));
  const save = await box(bar.locator('[data-editor-save]'));

  expect(discard.y).toBe(save.y);
  expect(text.y + (text.height / 2)).toBeCloseTo(save.y + (save.height / 2), 0);
});

test('a desktop keeps the save bar, without Discard until something changed', async ({ page }) => {
  await open(page, '/app/economy', DESKTOP);
  const bar = page.locator('[data-slot="editor-footer"]');

  await expect(bar.locator('[data-editor-save]')).toBeVisible();
  await expect(bar.locator('[data-editor-discard]')).toHaveCount(0);

  await page.locator('#currency-name').fill('Koekje');

  await expect(bar.locator('[data-editor-discard]')).toBeVisible();
});

test('fields in one row of the currency form stand on one line', async ({ page }) => {
  await open(page, '/app/economy', DESKTOP);
  const starting = await box(page.locator('#currency-starting'));
  const max = await box(page.locator('#currency-max'));

  expect(max.y).toBe(starting.y);
});

test('the first card and the jump buttons of spam defense keep off the screen edge', async ({ page }) => {
  await open(page, '/app/settings/spam-defense', PHONE);
  const first = await box(page.locator('[data-spam-everywhere-card]'));
  const jump = await box(page.locator('[data-jump]').first());

  expect(first.x).toBe(INSET);
  expect(jump.x).toBe(INSET);
});

test.describe('with a finger', () => {
  test.use({ hasTouch: true });

  test('every button of an OBS output keeps the row padding inside its card', async ({ page }) => {
    await open(page, '/app/obs', PHONE);
    const row = page.locator('[data-output="recording"]');

    await row.locator('[data-act="stop"]').waitFor();
    const card = await box(page.locator('[data-slot="panel-card"]').filter({ has: row }));
    const rights = await page.locator('[data-output-row] button').evaluateAll((buttons) =>
      buttons.map((button) => button.getBoundingClientRect().right));
    // The row's own side padding; a button flush with the card's edge is already cut by its corner.
    const rowPadding = 12;

    expect(Math.max(...rights)).toBeLessThanOrEqual(card.x + card.width - rowPadding);
  });
});
