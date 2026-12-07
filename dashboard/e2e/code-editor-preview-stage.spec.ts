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

// The stage of the widget preview: the widget is drawn at the size of its OBS browser source and scaled to fit
// the panel, on a background the author picks. The widget reports the window size it sees.
import { expect, test, type Page } from '@playwright/test';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const BUILD_TIMEOUT = { timeout: 60_000 } as const;

const SIZE_WIDGET = [
  '<!doctype html>',
  '<html><head></head><body><p id="size"></p>',
  '<script>',
  'function show() { document.getElementById(\'size\').textContent = innerWidth + \'x\' + innerHeight; }',
  'addEventListener(\'resize\', show);',
  'show();',
  '</script></body></html>',
].join('\n');

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

test.beforeEach(async ({ page }) => {
  await page.route((url) => url.hostname !== 'localhost', (route) =>
    route.abort());

  await serveLikeTheBot(page, PAGE_URL);
});

async function openWidget(page: Page, size?: { width: number; height: number }): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((next) => window.prepareWindow(next), {
    title: 'Stage',
    files: { 'index.html': SIZE_WIDGET },
    entry: 'index.html',
    language: 'vanilla-js',
    widget: {
      id: 'w-1',
      name: 'Stage',
      settings: {},
      size,
    },
  });

  await page.locator('#opener').click();
}

const seenSize = (page: Page) => widgetFrame(page).locator('#size');

async function choose(page: Page, control: string, option: string): Promise<void> {
  await page.locator(control).click();
  await page.getByRole('option', { name: option }).click();
}

// How far the drawn stage sticks out of the panel, in screen pixels; zero or less means all of it is visible.
function overflow(page: Page): Promise<number> {
  return page.locator('[data-preview-body]').evaluate((body) => {
    const panel = body.getBoundingClientRect();
    const stage = body.querySelector('[data-preview-frame]')!.getBoundingClientRect();

    return Math.max(
      stage.right - panel.right,
      stage.bottom - panel.bottom,
      panel.left - stage.left,
      panel.top - stage.top,
    );
  });
}

test.describe('Code editor preview stage', () => {
  test('the widget sees the size of its OBS source and the whole of it fits the panel', async ({ page }) => {
    await openWidget(page, { width: 1280, height: 400 });

    await expect(seenSize(page)).toHaveText('1280x400', BUILD_TIMEOUT);
    await expect.poll(() => overflow(page)).toBeLessThanOrEqual(1);
  });

  test('a widget without a known size gets the full HD canvas', async ({ page }) => {
    await openWidget(page);

    await expect(seenSize(page)).toHaveText('1920x1080', BUILD_TIMEOUT);
  });

  test('a small widget is never blown up', async ({ page }) => {
    await openWidget(page, { width: 120, height: 60 });

    await expect(seenSize(page)).toHaveText('120x60', BUILD_TIMEOUT);
    await expect.poll(async () => (await page.locator('[data-preview-frame]').boundingBox())?.width).toBe(120);
  });

  test('the size choice changes what the widget sees, without a restart', async ({ page }) => {
    await openWidget(page, { width: 1280, height: 400 });
    await expect(seenSize(page)).toHaveText('1280x400', BUILD_TIMEOUT);

    await choose(page, '[data-stage-size]', '9:16 (vertical)');
    await expect(seenSize(page)).toHaveText('1080x1920');
    await expect.poll(() => overflow(page)).toBeLessThanOrEqual(1);

    await choose(page, '[data-stage-size]', 'Custom size');
    await page.locator('[data-stage-width]').fill('640');
    await page.locator('[data-stage-height]').fill('360');
    await expect(seenSize(page)).toHaveText('640x360');
  });

  test('actual size shows every pixel and the panel scrolls', async ({ page }) => {
    await openWidget(page, { width: 1280, height: 400 });
    await expect(seenSize(page)).toHaveText('1280x400', BUILD_TIMEOUT);

    await page.locator('[data-stage-zoom]').click();

    await expect.poll(async () => (await page.locator('[data-preview-frame]').boundingBox())?.width).toBe(1280);

    const scrolls = await page.locator('[data-preview-body]').evaluate((body) => body.scrollWidth > body.clientWidth);

    expect(scrolls).toBe(true);

    // Zoom in goes past the real size, and the percentage goes back to fit.
    await page.locator('[data-stage-zoom-in]').click();
    await expect.poll(async () => (await page.locator('[data-preview-frame]').boundingBox())?.width).toBe(1920);
    await page.locator('[data-stage-zoom]').click();
    await expect.poll(() => overflow(page)).toBeLessThanOrEqual(1);
  });

  test('the background choice changes the picture behind the widget and is remembered', async ({ page }) => {
    await openWidget(page, { width: 1280, height: 400 });
    await expect(seenSize(page)).toHaveText('1280x400', BUILD_TIMEOUT);

    const stage = page.locator('[data-preview-stage]');

    await expect(stage).toHaveAttribute('data-backdrop', 'checker');

    await choose(page, '[data-stage-backdrop]', 'Light');
    await expect(stage).toHaveCSS('background-color', 'rgb(255, 255, 255)');

    await openWidget(page, { width: 1280, height: 400 });
    await expect(stage).toHaveAttribute('data-backdrop', 'light');
  });

  test('the background shows through the widget', async ({ page }) => {
    await openWidget(page, { width: 1280, height: 400 });
    await expect(seenSize(page)).toHaveText('1280x400', BUILD_TIMEOUT);

    const stage = (await page.locator('[data-preview-stage]').boundingBox())!;
    // An empty spot in the middle: the edge pixels belong to the panel around the widget.
    const clip = {
      x: stage.x + stage.width / 2,
      y: stage.y + stage.height / 2,
      width: 20,
      height: 20,
    };

    await choose(page, '[data-stage-backdrop]', 'Light');
    await expect(page.getByRole('option')).toHaveCount(0);
    const onLight = await page.screenshot({ clip });

    await choose(page, '[data-stage-backdrop]', 'Dark');
    await expect(page.getByRole('option')).toHaveCount(0);
    const onDark = await page.screenshot({ clip });

    expect(onDark.equals(onLight)).toBe(false);
  });
});
