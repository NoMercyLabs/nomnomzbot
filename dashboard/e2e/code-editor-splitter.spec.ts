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

// The splitters and the view options of the code editor window. Ported from the server editor's E2E tests
// (EditorSplitterTests, EditorViewOptionsTests): a drag changes the width of the panel, the width and the
// wrap and minimap choices are kept for the next open.
import { expect, test, type Locator, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const SIDEBAR_WIDTH_KEY = 'nnz.editor.sidebarWidth';
const ASIDE_WIDTH_KEY = 'nnz.editor.asideWidth';

test.use({ headless: true });
test.describe.configure({ timeout: 60_000 });

const ONE_FILE: Record<string, string> = { 'index.js': 'const a = 1;\n' };

async function openScript(page: Page, files = ONE_FILE, language = 'script'): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Chat greeter',
    files,
    entry: 'index.js',
    language,
    withTestRun: language === 'script',
  });

  await page.locator('#opener').click();
  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

async function widthOf(locator: Locator): Promise<number> {
  const box = await locator.boundingBox();

  return box?.width ?? 0;
}

// The pointer goes down on the handle's middle and moves by `dx`; the release ends the drag.
async function drag(page: Page, handle: Locator, dx: number): Promise<void> {
  const box = await handle.boundingBox();

  if (!box)
    throw new Error('the split handle has no box');

  const x = box.x + box.width / 2;
  const y = box.y + box.height / 2;

  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.mouse.move(x + dx, y, { steps: 10 });
  await page.mouse.up();
}

function editorOption(page: Page, option: 'wordWrap' | 'minimap'): Promise<string | boolean> {
  return page.evaluate((name) => {
    const [editor] = window.monaco.editor.getEditors();

    return name === 'minimap'
      ? editor.getOption(window.monaco.editor.EditorOption.minimap).enabled
      : editor.getOption(window.monaco.editor.EditorOption.wordWrap);
  }, option);
}

test.describe('the file panel splitter', () => {
  test('dragging the handle right grows the panel by the distance and the release ends the drag', async ({ page }) => {
    await openScript(page);
    const sidebar = page.locator('[data-editor-sidebar]');
    const handle = page.locator('[data-split-handle]').first();
    const before = await widthOf(sidebar);

    await drag(page, handle, 100);
    const grown = await widthOf(sidebar);

    await page.mouse.move(600, 300, { steps: 5 });

    expect(grown - before).toBeGreaterThan(95);
    expect(grown - before).toBeLessThan(105);
    expect(await widthOf(sidebar)).toBe(grown);
  });

  test('the panel never grows past its largest width', async ({ page }) => {
    await openScript(page);
    const sidebar = page.locator('[data-editor-sidebar]');

    await drag(page, page.locator('[data-split-handle]').first(), 900);

    expect(await widthOf(sidebar)).toBe(480);
  });

  test('the width is kept for the next open', async ({ page }) => {
    await openScript(page);
    await drag(page, page.locator('[data-split-handle]').first(), 80);
    const kept = await widthOf(page.locator('[data-editor-sidebar]'));

    const savedSidebar = await page.evaluate((key) => localStorage.getItem(key), SIDEBAR_WIDTH_KEY);

    expect(savedSidebar).toBe(String(kept));

    await openScript(page);

    expect(await widthOf(page.locator('[data-editor-sidebar]'))).toBe(kept);
  });

  test('the arrow keys move the handle too', async ({ page }) => {
    await openScript(page);
    const sidebar = page.locator('[data-editor-sidebar]');
    const before = await widthOf(sidebar);

    await page.locator('[data-split-handle]').first().focus();
    await page.keyboard.press('ArrowRight');

    expect(await widthOf(sidebar)).toBe(before + 16);
  });
});

test.describe('the side panel splitter', () => {
  test('dragging the handle left grows the widget preview by the distance', async ({ page }) => {
    await openScript(page, ONE_FILE, 'vanilla-js');
    const aside = page.locator('[data-editor-aside]');
    const before = await widthOf(aside);

    await drag(page, page.locator('[data-split-handle]').nth(1), -120);
    const grown = await widthOf(aside);

    expect(grown - before).toBeGreaterThan(115);
    expect(grown - before).toBeLessThan(125);
    const savedAside = await page.evaluate((key) => localStorage.getItem(key), ASIDE_WIDTH_KEY);

    expect(savedAside).toBe(String(grown));
  });

  // Stoney, 2026-12-07: "it should also not be restricted in the width it can be displayed in".
  test('the preview grows past 720 pixels and stays inside the window', async ({ page }) => {
    await page.setViewportSize({ width: 1600, height: 900 });
    await openScript(page, ONE_FILE, 'vanilla-js');
    const aside = page.locator('[data-editor-aside]');

    await drag(page, page.locator('[data-split-handle]').nth(1), -1000);

    expect(await widthOf(aside)).toBeGreaterThan(1000);
    expect(await rightEdge(aside)).toBeLessThanOrEqual(1600);
  });
});

// Seen live 2026-12-05: a widget with many files drew its file tabs over the live preview panel.
test.describe('the file tabs', () => {
  test('many open files scroll inside the code panel and never reach the side panel', async ({ page }) => {
    const files: Record<string, string> = { 'index.js': 'export {};\n' };

    for (let index = 0; index < 14; index++) {
      files[`components/BlueScreenVersion${index}.js`] = 'export {};\n';
    }

    await openScript(page, files, 'vanilla-js');

    const tabsRight = await rightEdge(page.getByRole('tablist').first());
    const asideLeft = await leftEdge(page.locator('[data-editor-aside]'));

    expect(tabsRight).toBeLessThanOrEqual(asideLeft);
  });
});

async function rightEdge(locator: Locator): Promise<number> {
  const box = await locator.boundingBox();

  return (box?.x ?? 0) + (box?.width ?? 0);
}

async function leftEdge(locator: Locator): Promise<number> {
  const box = await locator.boundingBox();

  return box?.x ?? 0;
}

test.describe('the view options', () => {
  test('the minimap and wrap toggles change the editor and are kept for the next open', async ({ page }) => {
    await openScript(page);

    expect(await editorOption(page, 'minimap')).toBe(true);
    expect(await editorOption(page, 'wordWrap')).toBe('off');

    await page.locator('[data-editor-settings-open]').click();
    await page.locator('[data-editor-settings] [data-setting="minimap"]').click();
    await page.locator('[data-editor-settings] [data-setting="wrap"]').click();

    expect(await editorOption(page, 'minimap')).toBe(false);
    expect(await editorOption(page, 'wordWrap')).toBe('on');
    await expect(page.locator('[data-editor-settings] [data-setting="minimap"]')).toHaveAttribute('aria-checked', 'false');
    await expect(page.locator('[data-editor-settings] [data-setting="wrap"]')).toHaveAttribute('aria-checked', 'true');

    await openScript(page);

    expect(await editorOption(page, 'minimap')).toBe(false);
    expect(await editorOption(page, 'wordWrap')).toBe('on');
  });
});
