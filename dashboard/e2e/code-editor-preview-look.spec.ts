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

// The preview looks like the live overlay page (OverlayHostController, /overlay/theme.css, the overlay SDK's look
// script): the theme and its typeface, the chosen color, the margins, and the page's own base styles.
import { expect, test, type Page } from '@playwright/test';
import type { JsonObject } from '@/lib/json';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const BUILD_TIMEOUT = { timeout: 60_000 } as const;

const THEMED_WIDGET = [
  '<template><p class="box">hello</p><p class="plain">plain</p></template>',
  '<style scoped>',
  '.box {',
  '  background: var(--nnz-accent);',
  '  padding-left: var(--nnz-m-left);',
  '  font-family: \'NNZ Jakarta\';',
  '}',
  '</style>',
].join('\n');

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

test.beforeEach(async ({ page }) => {
  await page.route((url) => url.hostname !== 'localhost', (route) =>
    route.abort());

  await serveLikeTheBot(page, PAGE_URL);
});

async function openWidget(page: Page, settings: JsonObject): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((next) => window.prepareWindow(next), {
    title: 'Look',
    files: { 'index.vue': THEMED_WIDGET },
    entry: 'index.vue',
    language: 'vue',
    widget: {
      id: 'w-1',
      name: 'Look',
      settings,
    },
  });

  await page.locator('#opener').click();
  await expect(widgetFrame(page).locator('.box')).toHaveText('hello', BUILD_TIMEOUT);
}

test.describe('Code editor preview look', () => {
  test('the widget wears the theme, color and margins of its settings', async ({ page }) => {
    await openWidget(page, {
      overlayTheme: 'ink',
      accentColor: '#123456',
      marginLeft: 24,
    });

    const box = widgetFrame(page).locator('.box');

    await expect(widgetFrame(page).locator('html')).toHaveAttribute('data-nnz-theme', 'ink');
    await expect(box).toHaveCSS('background-color', 'rgb(18, 52, 86)');
    await expect(box).toHaveCSS('padding-left', '24px');
  });

  test('a widget without a chosen color gets the color of its theme', async ({ page }) => {
    await openWidget(page, { overlayTheme: 'ink' });

    await expect(widgetFrame(page).locator('.box')).toHaveCSS('background-color', 'rgb(200, 255, 46)');
  });

  test('the theme typeface loads inside the preview', async ({ page }) => {
    await openWidget(page, {});

    const loaded = () => widgetFrame(page).locator('html').evaluate(() =>
      Array.from(document.fonts).some((font) =>
        font.family.includes('NNZ Jakarta') && font.status === 'loaded'));

    await expect.poll(loaded).toBe(true);
  });

  test('text without a color is black, as it is in OBS', async ({ page }) => {
    await openWidget(page, {});

    await expect(widgetFrame(page).locator('.plain')).toHaveCSS('color', 'rgb(0, 0, 0)');
  });
});
