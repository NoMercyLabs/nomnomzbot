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

// Stoney, 2026-12-09, with a phone screenshot of a stream that did not play: "Menu blocked by error, and the menu
// doesn't scroll to reveil the embed switch".
import { expect, type Page, test } from '@playwright/test';

test.use({ viewport: { width: 400, height: 800 }, hasTouch: true });

// Twitch is never called: the refused request gives the same playback error he saw.
async function openMenu(page: Page): Promise<void> {
  await page.route(/twitch\.tv/, (route) =>
    route.abort());

  await page.goto('/e2e/fixtures/stream-player.html');
  await expect(page.locator('.player-message')).toHaveClass(/visible/);
  await page.locator('.bottom-row button[aria-label="Settings"]').click();
  await expect(page.locator('.main-menu')).toBeVisible();
}

test('an open menu hides the error message', async ({ page }) => {
  await openMenu(page);

  await expect(page.locator('.player-message')).toHaveCSS('opacity', '0');
});

test('the menu fits the small player and scrolls to the Twitch player switch', async ({ page }) => {
  await openMenu(page);
  const player = (await page.locator('.nomercyplayer').boundingBox())!;
  const menu = (await page.locator('.main-menu').boundingBox())!;
  const list = page.locator('.main-scroll-container');

  expect(menu.y).toBeGreaterThanOrEqual(player.y);
  expect(menu.y + menu.height).toBeLessThanOrEqual(player.y + player.height);
  expect(await list.evaluate((element) => element.scrollHeight > element.clientHeight)).toBe(true);

  await list.hover();
  await page.mouse.wheel(0, 600);
  const choice = page.getByRole('switch', { name: 'Use the Twitch player' });

  await expect(choice).toBeInViewport({ ratio: 1 });
  await choice.click();
  await expect(choice).toHaveAttribute('aria-checked', 'true');
});

test('the Twitch player choice is still on after a reload', async ({ page }) => {
  await openMenu(page);
  await page.getByRole('switch', { name: 'Use the Twitch player' }).click();
  await page.reload();

  await expect(page.locator('.main-menu [role="switch"]')).toHaveAttribute('aria-checked', 'true');
});
