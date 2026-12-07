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

// The Editor settings dialog of the code editor window: a choice changes the live editor at once, is kept for the
// next open, and Reset puts the defaults back.
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';

test.use({ headless: true });
test.describe.configure({ timeout: 60_000 });

async function openWindow(page: Page): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Chat greeter',
    files: { 'index.js': 'const a = 1;\n' },
    entry: 'index.js',
  });

  await page.locator('#opener').click();
  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

async function openSettings(page: Page): Promise<void> {
  await page.locator('[data-editor-settings-open]').click();
  await expect(page.locator('[data-editor-settings]')).toBeVisible();
}

async function pick(page: Page, setting: string, label: string): Promise<void> {
  await page.locator(`[data-editor-settings] [data-setting="${setting}"]`).click();
  await page.getByRole('option', { name: label, exact: true }).click();
}

async function closeSettings(page: Page): Promise<void> {
  await page.getByRole('button', { name: 'Done', exact: true }).click();
  await expect(page.locator('[data-editor-settings]')).toBeHidden();
}

function fontSizeOfLine(page: Page): Promise<string> {
  return page.locator('[data-editor-host] .view-lines').first().evaluate((lines) => getComputedStyle(lines).fontSize);
}

// The relative luminance (0 black, 1 white) of the editor's painted background.
function backgroundLuminance(page: Page): Promise<number> {
  return page.locator('[data-editor-host] .monaco-editor').first().evaluate((element) => {
    const [red = 0, green = 0, blue = 0] = getComputedStyle(element).backgroundColor.match(/[\d.]+/g)?.map(Number) ?? [];

    return (0.2126 * red + 0.7152 * green + 0.0722 * blue) / 255;
  });
}

test.describe('syntax themes', () => {
  test('each named theme paints the editor with its own background and keyword color', async ({ page }) => {
    await openWindow(page);

    const themes = [
      ['Dracula', 'rgb(40, 42, 54)', 'rgb(255, 121, 198)'],
      ['One Dark', 'rgb(40, 44, 52)', 'rgb(198, 120, 221)'],
      ['Monokai', 'rgb(39, 40, 34)', 'rgb(249, 38, 114)'],
      ['GitHub Light', 'rgb(255, 255, 255)', 'rgb(207, 34, 46)'],
      ['High contrast dark', 'rgb(0, 0, 0)', 'rgb(86, 156, 214)'],
      ['High contrast light', 'rgb(255, 255, 255)', 'rgb(15, 74, 133)'],
    ] as const;

    for (const [name, background, keyword] of themes) {
      await openSettings(page);
      await pick(page, 'theme', name);
      await closeSettings(page);

      const editor = page.locator('[data-editor-host] .monaco-editor').first();

      await expect(editor).toHaveCSS('background-color', background);

      // "const" is a keyword: its span carries the theme's keyword color.
      await expect(page.locator('[data-editor-host] .view-line span span').filter({ hasText: /^const$/ }).first())
        .toHaveCSS('color', keyword);
    }
  });
});

test.describe('vim mode', () => {
  test('the switch turns vim motions on with a mode line, is kept, and turns them off again', async ({ page }) => {
    await openWindow(page);
    await expect(page.locator('[data-vim-status]')).toBeHidden();

    await openSettings(page);
    await page.locator('[data-editor-settings] [data-setting="vim"]').click();
    await closeSettings(page);

    const status = page.locator('[data-vim-status]');

    await expect(status).toBeVisible();
    await page.locator('[data-editor-host] .view-line').first().click();
    await expect(status).toContainText('NORMAL');

    // Normal mode: "x" deletes the character under the cursor instead of typing it.
    await page.keyboard.press('Home');
    await page.keyboard.press('x');
    await expect(page.locator('[data-editor-host] .view-line').first()).toHaveText('onst a = 1;');

    await page.keyboard.press('i');
    await expect(status).toContainText('INSERT');
    await page.keyboard.type('c');
    await page.keyboard.press('Escape');
    await expect(status).toContainText('NORMAL');
    await expect(page.locator('[data-editor-host] .view-line').first()).toHaveText('const a = 1;');

    // Kept for the next open.
    await openWindow(page);
    await expect(page.locator('[data-vim-status]')).toBeVisible();

    await openSettings(page);
    await page.locator('[data-editor-settings] [data-setting="vim"]').click();
    await closeSettings(page);
    await expect(page.locator('[data-vim-status]')).toBeHidden();
    await page.locator('[data-editor-host] .view-line').first().click();
    await page.keyboard.press('Home');
    await page.keyboard.type('x');
    await expect(page.locator('[data-editor-host] .view-line').first()).toHaveText('xconst a = 1;');
  });
});

test.describe('the editor settings', () => {
  // The code shows in the bundled JetBrains Mono on every machine, not in whatever monospace face the system has,
  // and the face has really loaded (a family name in CSS alone proves nothing).
  test('the code uses the bundled monospace font', async ({ page }) => {
    await openWindow(page);

    const line = page.locator('[data-editor-host] .view-line').first();

    await expect(line).toHaveCSS('font-family', /JetBrains Mono Variable/);
    await expect.poll(() => page.evaluate(() => document.fonts.check('14px "JetBrains Mono Variable"'))).toBe(true);
  });

  // Monaco measured the glyphs in the loaded face, not in a fallback: the cursor at the end of a line sits on the
  // line's last letter, not beside it.
  test('the cursor at the end of a line sits right after the last letter', async ({ page }) => {
    await openWindow(page);

    await page.locator('[data-editor-host] .view-line').first().click();
    await page.keyboard.press('End');

    // The editor draws the moved cursor a frame after the key.
    await expect.poll(async () => {
      const lastLetter = await page.locator('[data-editor-host] .view-line').first().locator('span span').last()
        .evaluate((span) => span.getBoundingClientRect().right);
      const cursor = await page.locator('[data-editor-host] .cursor').first().boundingBox();

      return Math.abs((cursor?.x ?? 0) - lastLetter);
    }).toBeLessThan(2);
  });

  test('the theme and the font size change the live editor, are kept, and reset restores the defaults', async ({ page }) => {
    await openWindow(page);

    expect(await backgroundLuminance(page)).toBeLessThan(0.3);
    expect(await fontSizeOfLine(page)).toBe('14px');

    await openSettings(page);
    await pick(page, 'theme', 'Light');
    await pick(page, 'fontSize', '18');

    expect(await backgroundLuminance(page)).toBeGreaterThan(0.8);
    expect(await fontSizeOfLine(page)).toBe('18px');

    await closeSettings(page);
    await openWindow(page);

    expect(await backgroundLuminance(page)).toBeGreaterThan(0.8);
    expect(await fontSizeOfLine(page)).toBe('18px');

    await openSettings(page);
    await page.locator('[data-setting-reset]').click();

    expect(await fontSizeOfLine(page)).toBe('14px');
    expect(await backgroundLuminance(page)).toBeLessThan(0.3);
  });

  test('the switches and the pickers reach the editor', async ({ page }) => {
    await openWindow(page);
    await openSettings(page);

    await page.locator('[data-editor-settings] [data-setting="lineNumbers"]').click();
    await expect(page.locator('[data-editor-host] .line-numbers')).toHaveCount(0);

    await page.locator('[data-editor-settings] [data-setting="minimap"]').click();
    await expect(page.locator('[data-editor-host] .minimap')).toBeHidden();

    await pick(page, 'whitespace', 'All');
    await closeSettings(page);

    expect(await page.evaluate(() => window.monaco.editor.getEditors()[0]?.getOption(
      window.monaco.editor.EditorOption.renderWhitespace,
    ))).toBe('all');
  });
});
