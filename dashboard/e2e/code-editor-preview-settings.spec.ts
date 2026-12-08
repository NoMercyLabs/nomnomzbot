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

// The widget's settings form inside the editor: a change shows in the preview at once, stays through a rebuild,
// and counts as unsaved until the form saves it.
import { expect, test, type Page } from '@playwright/test';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/code-editor-window.html';
const BUILD_TIMEOUT = { timeout: 60_000 } as const;

// `runs` is random per start, so a restart of the widget shows.
const WIDGET = [
  '<!doctype html>',
  '<html><head></head><body><p id="title"></p><p id="run"></p>',
  '<script>',
  'document.getElementById(\'run\').textContent = String(Math.random());',
  'NomNomz.onSettings(function (s) { document.getElementById(\'title\').textContent = s.title; });',
  '</script></body></html>',
].join('\n');

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

test.beforeEach(async ({ page }) => {
  await page.route((url) => url.hostname !== 'localhost', (route) =>
    route.abort());

  await serveLikeTheBot(page, PAGE_URL);
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((next) => window.prepareWindow(next), {
    title: 'Settings',
    files: { 'index.html': WIDGET },
    entry: 'index.html',
    language: 'vanilla-js',
    widget: {
      id: 'w-1',
      name: 'Settings',
      settings: { title: 'before' },
    },
    settingsForm: { title: 'after' },
  });

  await page.locator('#opener').click();
  await expect(title(page)).toHaveText('before', BUILD_TIMEOUT);
  await page.locator('[data-tool-stripe] [data-tool="settings"]').click();
});

const title = (page: Page) => widgetFrame(page).locator('#title');
const run = (page: Page) => widgetFrame(page).locator('#run');

test.describe('Code editor widget settings', () => {
  test('a changed setting shows in the preview without a restart and stays after a refresh', async ({ page }) => {
    const started = await run(page).textContent();

    await page.locator('#change-settings').click();
    await expect(title(page)).toHaveText('after');
    await expect(run(page)).toHaveText(started!);

    await page.locator('[data-preview-refresh]').click();
    await expect(run(page)).not.toHaveText(started!);
    await expect(title(page)).toHaveText('after');
  });

  // Stoney 2026-12-08: "the refresh button does not work"
  test('Refresh runs the widget again when nothing changed', async ({ page }) => {
    const started = await run(page).textContent();

    await page.locator('[data-preview-refresh]').click();
    await expect(run(page)).not.toHaveText(started!);

    const again = await run(page).textContent();

    await page.locator('[data-preview-refresh]').click();
    await expect(run(page)).not.toHaveText(again!);
  });

  test('Close asks first while a setting is not saved, and not after the save', async ({ page }) => {
    await page.locator('#change-settings').click();
    await page.locator('[data-editor-close]').click();
    await expect(page.getByRole('alertdialog')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('alertdialog')).toHaveCount(0);

    await page.locator('#save-settings').click();
    await page.locator('[data-editor-close]').click();
    await expect(page.locator('[data-code-editor-window]')).toHaveCount(0);
  });
});
