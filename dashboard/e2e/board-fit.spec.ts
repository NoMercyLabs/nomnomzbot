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

// Stoney, 2026-12-04, with a screenshot of the music page on a short window: "the now playing card is not
// fitting". The two board rows split the window height, so the player's controls were cut off.
import { expect, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/board-fit.html';

async function open(page: Page, query = ''): Promise<void> {
  await page.setViewportSize({ width: 1280, height: 560 });
  await page.goto(`${PAGE_URL}${query}`);
  await expect(page.locator('[data-board-wide]')).toBeVisible();
}

// Whether the element lies inside the box of the panel card around it (a card shorter than its content cuts the
// rest off or hides it behind a scroll).
async function insideItsCard(page: Page, selector: string): Promise<boolean> {
  return page.locator(selector).evaluate((element) => {
    const card = element.closest('[data-slot="panel-card"]')!;

    return element.getBoundingClientRect().bottom <= card.getBoundingClientRect().bottom + 0.5;
  });
}

test('the player keeps all its controls on a short window', async ({ page }) => {
  await open(page);

  expect(await insideItsCard(page, '[data-transport]')).toBe(true);
  const player = (await page.locator('[data-panel="now"]').boundingBox())!;
  const below = (await page.locator('[data-panel="history"]').boundingBox())!;

  expect(player.y + player.height).toBeLessThanOrEqual(below.y);
});

test('without the fit mark the short window cuts the player off (the reported fault)', async ({ page }) => {
  await open(page, '?fit=off');

  expect(await insideItsCard(page, '[data-transport]')).toBe(false);
});

test('the board scrolls to the controls, and the queue keeps its own scroll', async ({ page }) => {
  await open(page);
  const board = page.locator('[data-slot="board-grid"]');

  await page.locator('[data-transport]').scrollIntoViewIfNeeded();
  await expect(page.locator('[data-transport]')).toBeInViewport();
  const queueCell = page.locator('[data-panel="queue"]');
  const queueList = page.locator('[data-queue]');
  const cellHeight = (await queueCell.boundingBox())!.height;

  expect(cellHeight).toBeLessThan((await queueList.boundingBox())!.height);
  expect(await board.evaluate((element) => element.scrollHeight > element.clientHeight)).toBe(true);
});
