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

// Stoney, 2026-12-06: "The code editor looks very cramped, can we make this more pannelized like webstorm and rider?
// I am also no longer seeing a proper iconized sidebar that helps to tab tooling. And mobile is not any better, it's
// 100% unusable." The editor is laid out as tool windows behind icon stripes; on a phone one view fills the screen.
import { readFileSync } from 'node:fs';
import { expect, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const SCRIPT_SDK = readFileSync(new URL('./fixtures/sdk/script-command.d.ts.txt', import.meta.url), 'utf8');
const FILES = {
  'index.js': 'const greeting = 1;\n',
  'src/lib.js': 'export const lib = 1;\nexport const greetingTwice = 2;\n',
};

test.use({ headless: true });
test.describe.configure({ timeout: 60_000 });

async function openWindow(page: Page): Promise<void> {
  await page.goto(PAGE_URL);
  await page.evaluate(() => localStorage.clear());
  await page.reload();
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Chat greeter',
    files: FILES,
    entry: 'index.js',
    sdkTypes: SCRIPT_SDK,
    withTestRun: true,
    history: { canDelete: true },
  });

  await page.locator('#opener').click();
  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

function stripeTool(page: Page, id: string) {
  return page.locator(`[data-tool-stripe] [data-tool="${id}"]`);
}

function toolWindow(page: Page, id: string) {
  return page.locator(`[data-tool-window="${id}"]`);
}

test.describe('Code editor tool windows on a wide screen', () => {
  test.use({ viewport: { width: 1440, height: 900 } });

  test('the left stripe offers every tool window of a script, and Project and Problems start open', async ({ page }) => {
    await openWindow(page);

    for (const id of ['project', 'search', 'run', 'sdk', 'history', 'problems', 'console']) {
      await expect(stripeTool(page, id)).toBeVisible();
    }

    for (const id of ['project', 'problems']) {
      await expect(stripeTool(page, id)).toHaveAttribute('aria-pressed', 'true');
      await expect(toolWindow(page, id)).toBeVisible();
    }

    await expect(toolWindow(page, 'console')).toHaveCount(0);
    await expect(stripeTool(page, 'aside')).toHaveCount(0);
  });

  // Owner 2026-12-06: "lets put the run and test to the left side."
  test('Run & test opens left of the code, and a widget opened next shows its files there', async ({ page }) => {
    await openWindow(page);
    await stripeTool(page, 'run').click();
    const run = (await toolWindow(page, 'run').boundingBox())!;
    const code = (await page.locator('[data-editor-main]').boundingBox())!;

    expect(run.x + run.width).toBeLessThanOrEqual(code.x);

    await page.reload();
    await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

    await page.evaluate((payload) => window.prepareWindow(payload), {
      title: 'Alert box',
      files: FILES,
      entry: 'index.js',
      language: 'vanilla-js',
    });

    await page.locator('#opener').click();

    await expect(toolWindow(page, 'project')).toBeVisible();
    await expect(stripeTool(page, 'run')).toHaveCount(0);
  });

  test('a left icon swaps the left window, and pressing the open one gives the editor its room', async ({ page }) => {
    await openWindow(page);
    const host = page.locator('[data-editor-host]');
    const withPanel = (await host.boundingBox())!.width;

    await stripeTool(page, 'history').click();
    await expect(toolWindow(page, 'history')).toBeVisible();
    await expect(toolWindow(page, 'project')).toHaveCount(0);
    await expect(page.locator('[data-editor-version]').first()).toBeVisible();

    await stripeTool(page, 'sdk').click();
    await expect(page.locator('[data-sdk-filter]')).toBeVisible();

    await stripeTool(page, 'sdk').click();
    await expect(page.locator('[data-tool-window][data-editor-sidebar]')).toHaveCount(0);

    await expect.poll(async () => (await host.boundingBox())!.width)
      .toBeGreaterThan(withPanel + 150);
  });

  test('the hide button in a window header closes it and unmarks its icon', async ({ page }) => {
    await openWindow(page);

    await toolWindow(page, 'problems').locator('[data-tool-hide]').click();

    await expect(toolWindow(page, 'problems')).toHaveCount(0);
    await expect(stripeTool(page, 'problems')).toHaveAttribute('aria-pressed', 'false');
  });

  test('Search finds the term in every file and a hit opens that file at its line', async ({ page }) => {
    await openWindow(page);
    await stripeTool(page, 'search').click();

    await page.locator('[data-search-term]').fill('greeting');

    await expect(page.locator('[data-search-file]')).toHaveCount(2);
    await page.locator('[data-search-file]', { hasText: 'src/lib.js' }).locator('[data-search-hit]').click();

    await expect(page.locator('[role="tab"][data-state="active"]')).toHaveAttribute('title', 'src/lib.js');
    await expect(page.locator('[data-status-cursor]')).toHaveText('Ln 2, Col 14');
  });

  test('the keyboard shortcut from the tooltip opens its window', async ({ page }) => {
    await openWindow(page);
    // The cursor text, not the bar's middle: the dev server's devtools pill floats over the middle of the footer.
    await page.locator('[data-status-cursor]').click();

    await page.keyboard.press('Control+Shift+F');

    await expect(toolWindow(page, 'search')).toBeVisible();
  });

  test('a shortcut works with the cursor in the code too', async ({ page }) => {
    await openWindow(page);
    await page.locator('[data-editor-host] .view-line').first().click();

    await page.keyboard.press('Control+Shift+U');

    await expect(toolWindow(page, 'sdk')).toBeVisible();
    await expect(page.locator('[data-editor-host] .view-line').first()).toHaveText('const greeting = 1;');
  });

  test('running a test brings the Console up under the code', async ({ page }) => {
    await openWindow(page);
    await page.keyboard.press('Control+Shift+D');

    await page.getByRole('button', { name: 'Run test' }).click();

    await expect(toolWindow(page, 'console')).toBeVisible();
    await expect(stripeTool(page, 'console')).toHaveAttribute('aria-pressed', 'true');
  });

  test('the bottom window keeps the height it is dragged to', async ({ page }) => {
    await openWindow(page);
    const bottom = toolWindow(page, 'problems');
    const before = (await bottom.boundingBox())!.height;
    const handle = (await page.locator('[data-split-handle][aria-orientation="horizontal"]').boundingBox())!;

    await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2);
    await page.mouse.down();
    await page.mouse.move(handle.x + handle.width / 2, handle.y - 120, { steps: 6 });
    await page.mouse.up();

    await expect.poll(async () => (await bottom.boundingBox())!.height)
      .toBeGreaterThan(before + 100);
  });
});

// On a phone a card takes the full width less the bot's 8 px page margin on each side (the card look, owner
// 2026-12-06); the code inside the card sits within its 8 px padding and 1 px border.
const PHONE_WIDTH = 390;
const CARD_WIDTH = PHONE_WIDTH - 16;
const CODE_WIDTH = CARD_WIDTH - 18;

test.describe('Code editor tool windows on a phone', () => {
  test.use({
    viewport: { width: PHONE_WIDTH, height: 844 },
    hasTouch: true,
    isMobile: true,
  });

  test('the code fills the screen with a bar of views under it, and nothing runs off the side', async ({ page }) => {
    await openWindow(page);
    const host = (await page.locator('[data-editor-host]').boundingBox())!;

    expect(host.width).toBeGreaterThanOrEqual(CODE_WIDTH);
    expect(host.height).toBeGreaterThan(500);
    await expect(page.locator('[data-tool-stripe]')).toHaveCount(0);
    await expect(page.locator('[data-tool-bar]')).toBeVisible();
    const pageWidth = await page.evaluate(() => document.documentElement.scrollWidth);

    expect(pageWidth).toBeLessThanOrEqual(PHONE_WIDTH);
  });

  test('a view from the bar takes the screen, and picking a file there goes back to the code', async ({ page }) => {
    await openWindow(page);

    await page.locator('[data-tool-bar] [data-tool="project"]').click();
    const project = (await toolWindow(page, 'project').boundingBox())!;

    expect(project.width).toBeGreaterThanOrEqual(CARD_WIDTH);
    await page.locator('[data-editor-file][title="src/lib.js"]').click();

    await expect(toolWindow(page, 'project')).toHaveCount(0);
    await expect(page.locator('[data-tool-bar] [data-tool="editor"]')).toHaveAttribute('aria-pressed', 'true');
    await expect(page.locator('[role="tab"][data-state="active"]')).toHaveAttribute('title', 'src/lib.js');
  });

  test('the run panel opens full width from the bar and runs a test', async ({ page }) => {
    await openWindow(page);

    await page.locator('[data-tool-bar] [data-tool="run"]').click();
    const run = (await toolWindow(page, 'run').boundingBox())!;

    expect(run.width).toBeGreaterThanOrEqual(CARD_WIDTH);
    await page.getByRole('button', { name: 'Run test' }).click();
    await expect.poll(() => page.evaluate(() => window.testRuns.length)).toBe(1);
  });
});
