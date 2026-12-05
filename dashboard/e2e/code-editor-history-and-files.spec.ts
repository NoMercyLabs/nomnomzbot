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

// The editor window's saved versions and its file actions, as a page uses them: the fixture hands the window a
// fake history runner (e2e/fixtures/code-editor-window.ts), and Save shows what files the window would send.
import { readFileSync } from 'node:fs';
import { expect, test, type Locator, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const SCRIPT_SDK = readFileSync(new URL('./fixtures/sdk/script-command.d.ts.txt', import.meta.url), 'utf8');
const SOURCE = 'const a = 1;\n';
const LIB = 'export const lib = 1;\n';

test.use({ headless: true });
test.describe.configure({ timeout: 60_000 });

async function openWindow(
  page: Page,
  history?: { canDelete: boolean; versions?: number },
  sdkTypes?: string,
  withTestRun = false,
): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.prepareWindow(payload), {
    title: 'Chat greeter',
    files: { 'index.js': SOURCE, 'src/lib.js': LIB },
    entry: 'index.js',
    sdkTypes,
    withTestRun,
    ...(history
      ? { history }
      : {}),
  });

  await page.locator('#opener').click();
  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

function versionRows(page: Page): Locator {
  return page.locator('[data-editor-version]');
}

function versionRow(page: Page, label: string): Locator {
  return versionRows(page).filter({ hasText: label });
}

function fileRow(page: Page, path: string): Locator {
  return page.locator('li', { has: page.locator(`[data-editor-file][title="${path}"]`) });
}

async function savedFiles(page: Page): Promise<Record<string, string>> {
  await page.locator('[data-editor-save]').click();
  await expect(page.locator('[data-compile-result]')).toHaveText('Compiled');

  return page.evaluate(() => window.savedFiles.at(-1) ?? {});
}

function filePaths(page: Page): Promise<string[]> {
  return page.locator('[data-editor-file]').evaluateAll((rows) => rows.map((row) => row.getAttribute('title') ?? ''));
}

test.describe('Code editor window on a phone', () => {
  test.use({ viewport: { width: 390, height: 844 } });

  // Seen live 2026-12-05: on a phone the side panels kept their desktop widths, the editor shrank to
  // nothing and its settings row lay over the version list.
  test('stacks the files, the editor and the run panel, each the full width, none over another', async ({ page }) => {
    await openWindow(page, { canDelete: true }, undefined, true);

    const viewport = page.viewportSize()!;
    const sidebar = (await page.locator('[data-editor-sidebar]').boundingBox())!;
    const host = (await page.locator('[data-editor-host]').boundingBox())!;
    const options = (await page.locator('[data-editor-view-options]').boundingBox())!;
    const aside = (await page.locator('[data-editor-aside]').boundingBox())!;

    expect(host.width).toBeGreaterThan(viewport.width * 0.75);
    expect(host.height).toBeGreaterThan(200);
    expect(sidebar.x + sidebar.width).toBeLessThanOrEqual(viewport.width);
    expect(aside.x + aside.width).toBeLessThanOrEqual(viewport.width);

    // The settings row sits under the editor, never on top of the sidebar.
    const optionsBelowSidebar = options.y >= sidebar.y + sidebar.height;
    const optionsAboveSidebar = sidebar.y >= options.y + options.height;

    expect(optionsBelowSidebar || optionsAboveSidebar).toBe(true);

    await expect(page.locator('[data-split-handle]').first()).toBeHidden();
  });
});

test.describe('Code editor window history', () => {
  test('lists the saved versions with the live one marked and without actions, and loads more', async ({ page }) => {
    await openWindow(page, { canDelete: true });

    await expect(versionRows(page)).toHaveText([/^v3 - Valid\s*\(current\)$/, /^v2 - Valid/]);
    await expect(versionRow(page, 'v3').locator('[data-version-publish], [data-version-delete]')).toHaveCount(0);
    await expect(versionRow(page, 'v2').locator('[data-version-publish]')).toBeVisible();

    await page.locator('[data-history-more]').click();

    await expect(versionRows(page)).toHaveCount(3);
    await expect(page.locator('[data-history-more]')).toHaveCount(0);
  });

  // Seen live 2026-12-05: the history and the SDK reference squeezed the file list to one cut-off row.
  test('on a short window the history never squeezes the file list', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 600 });
    await openWindow(page, { canDelete: true, versions: 14 }, SCRIPT_SDK);

    while (await page.locator('[data-history-more]').count() > 0) {
      await page.locator('[data-history-more]').click();
    }

    await expect(versionRows(page)).toHaveCount(14);

    const clipped = await page.locator('[data-editor-file]').evaluateAll((rows) => rows.filter((row) => {
      const list = row.closest('nav');
      const box = row.getBoundingClientRect();

      return !list || box.height === 0 || box.bottom > list.getBoundingClientRect().bottom + 1;
    }).length);

    expect(clipped).toBe(0);
  });

  test('publishing an older version makes it the live one', async ({ page }) => {
    await openWindow(page, { canDelete: true });

    await versionRow(page, 'v2').locator('[data-version-publish]').click();

    await expect(versionRow(page, 'v2')).toHaveAttribute('data-current', 'true');
    await expect(versionRow(page, 'v3')).not.toHaveAttribute('data-current', 'true');
    expect(await page.evaluate(() => window.historyCalls)).toEqual(['rollback v2']);
  });

  test('delete asks first, and only the confirm deletes the version', async ({ page }) => {
    await openWindow(page, { canDelete: true });

    await versionRow(page, 'v2').locator('[data-version-delete]').click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Cancel' }).click();

    expect(await page.evaluate(() => window.historyCalls)).toEqual([]);
    await expect(versionRow(page, 'v2')).toHaveCount(1);

    await versionRow(page, 'v2').locator('[data-version-delete]').click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Delete version' }).click();

    await expect(versionRow(page, 'v2')).toHaveCount(0);
    expect(await page.evaluate(() => window.historyCalls)).toEqual(['remove v2']);
  });

  test('a widget, whose versions the bot cannot delete, shows no Delete', async ({ page }) => {
    await openWindow(page, { canDelete: false });

    await expect(versionRow(page, 'v2').locator('[data-version-publish]')).toBeVisible();
    await expect(page.locator('[data-version-delete]')).toHaveCount(0);
  });

  test('a save puts the new version on top as the live one', async ({ page }) => {
    await openWindow(page, { canDelete: true });

    await savedFiles(page);

    await expect(versionRows(page).first()).toHaveText(/^v4 - Valid\s*\(current\)$/);
    expect(await page.evaluate(() => window.historyCalls)).toEqual(['refresh']);
  });

  test('without a history runner the window shows no history', async ({ page }) => {
    await openWindow(page);

    await expect(page.locator('[data-editor-history]')).toHaveCount(0);
  });
});

test.describe('Code editor window file actions', () => {
  test('a new file is added at its typed path, opens, and is sent on Save', async ({ page }) => {
    await openWindow(page);

    await page.locator('[data-editor-new-file]').click();
    await page.locator('[data-editor-file-name]').fill('lib//util.js');
    await page.locator('[data-editor-file-name]').press('Enter');

    expect(await filePaths(page)).toEqual(['lib/util.js', 'src/lib.js', 'index.js']);
    await expect(page.locator('[data-editor-file][title="lib/util.js"]')).toHaveAttribute('aria-current', 'page');

    expect(await savedFiles(page)).toEqual({
      'index.js': SOURCE,
      'lib/util.js': '',
      'src/lib.js': LIB,
    });
  });

  test('a taken path is refused where it was typed, and nothing is added', async ({ page }) => {
    await openWindow(page);

    await page.locator('[data-editor-new-file]').click();
    await page.locator('[data-editor-file-name]').fill('src/lib.js');
    await page.locator('[data-editor-file-name]').press('Enter');

    await expect(page.getByRole('navigation', { name: 'Explorer' }).getByRole('alert'))
      .toHaveText('src/lib.js already exists.');

    await expect(page.locator('[data-editor-file-name]')).toHaveAttribute('aria-invalid', 'true');
    expect(await filePaths(page)).toEqual(['src/lib.js', 'index.js']);
  });

  test('Esc in the name field drops it and keeps the editor open', async ({ page }) => {
    await openWindow(page);

    await page.locator('[data-editor-new-file]').click();
    await page.locator('[data-editor-file-name]').fill('draft.js');
    await page.locator('[data-editor-file-name]').press('Escape');

    await expect(page.locator('[data-editor-file-name]')).toHaveCount(0);
    await expect(page.locator('[data-code-editor-window]')).toBeVisible();
    expect(await filePaths(page)).toEqual(['src/lib.js', 'index.js']);
  });

  test('a rename moves the file with its text, and Save sends only the new path', async ({ page }) => {
    await openWindow(page);

    await fileRow(page, 'src/lib.js').hover();
    await fileRow(page, 'src/lib.js').locator('[data-editor-file-rename]').click();
    await page.locator('[data-editor-file-name]').fill('src/numbers.js');
    await page.locator('[data-editor-file-name]').press('Enter');

    expect(await filePaths(page)).toEqual(['src/numbers.js', 'index.js']);
    expect(await savedFiles(page)).toEqual({ 'index.js': SOURCE, 'src/numbers.js': LIB });
  });

  test('delete asks first, then the file is gone from the list and from Save', async ({ page }) => {
    await openWindow(page);

    await fileRow(page, 'src/lib.js').hover();
    await fileRow(page, 'src/lib.js').locator('[data-editor-file-delete]').click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Cancel' }).click();

    expect(await filePaths(page)).toEqual(['src/lib.js', 'index.js']);

    await fileRow(page, 'src/lib.js').hover();
    await fileRow(page, 'src/lib.js').locator('[data-editor-file-delete]').click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click();

    expect(await filePaths(page)).toEqual(['index.js']);
    expect(await savedFiles(page)).toEqual({ 'index.js': SOURCE });
  });

  // Stoney, 2026-12-05: "Make sure you use a file tree and not full relative paths for each file".
  test('the files show as a tree: a folder row holds its files by name, and closing it hides them', async ({ page }) => {
    await openWindow(page);

    const folder = page.locator('[data-editor-folder][title="src"]');
    const nested = page.locator('[data-editor-file][title="src/lib.js"]');

    await expect(folder).toHaveText('src');
    await expect(folder).toHaveAttribute('aria-expanded', 'true');
    await expect(nested).toHaveText('lib.js');

    const indent = async (row: Locator): Promise<number> =>
      row.evaluate((element) => parseFloat(getComputedStyle(element).paddingLeft));

    expect(await indent(nested)).toBeGreaterThan(await indent(folder));

    await folder.click();

    await expect(folder).toHaveAttribute('aria-expanded', 'false');
    await expect(nested).toHaveCount(0);

    await folder.click();

    await expect(nested).toBeVisible();
  });

  // Seen 2026-12-05: on hover the rename and delete icons covered the end of a nested file's name.
  test('on hover the file actions sit beside the name and never cover it', async ({ page }) => {
    await openWindow(page);

    await fileRow(page, 'src/lib.js').hover();

    const name = page.locator('[data-editor-file][title="src/lib.js"] span.truncate');
    const rename = fileRow(page, 'src/lib.js').locator('[data-editor-file-rename]');

    await expect(rename).toBeVisible();

    const nameBox = await name.boundingBox();
    const renameBox = await rename.boundingBox();

    expect(nameBox && renameBox && nameBox.x + nameBox.width <= renameBox.x).toBe(true);
  });

  test('the entry file has no rename or delete', async ({ page }) => {
    await openWindow(page);

    await fileRow(page, 'index.js').hover();

    await expect(fileRow(page, 'index.js').locator('[data-editor-file-rename], [data-editor-file-delete]')).toHaveCount(0);
  });
});
