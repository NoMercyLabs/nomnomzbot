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

// The SDK reference panel lists every global the declarations name, classes and functions too, and a click puts
// the call in the code. The declarations are the server emitter's output (e2e/fixtures/sdk).
import { readFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-workspace.html';
const SCRIPT_SDK = readFileSync(new URL('./fixtures/sdk/script-command.d.ts.txt', import.meta.url), 'utf8');

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

async function openWorkspace(page: Page): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.openWorkspace(payload), {
    files: { 'index.ts': 'const a = 1;\n' },
    entry: 'index.ts',
    language: 'typescript',
    sdkTypes: SCRIPT_SDK,
    sdkTypesUnavailable: false,
  });

  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
  // The SDK reference is a tool window of its own, opened from the left stripe.
  await page.locator('[data-tool-stripe] [data-tool="sdk"]').click();
  await expect(page.locator('[data-sdk-list]')).toBeVisible();
}

const rootNames = (page: Page): Promise<string[]> =>
  page.locator('[data-sdk-list] > [data-sdk-branch] > div [data-sdk-name], [data-sdk-list] > [data-sdk-leaf] [data-sdk-name]')
    .allTextContents();

test('the panel lists the globals a script can call, URL, fetch and setTimeout among them', async ({ page }) => {
  await openWorkspace(page);

  const names = await rootNames(page);

  for (const global of ['nnz', 'bot', 'console', 'URL', 'fetch', 'setTimeout', 'Headers', 'structuredClone']) {
    expect(names).toContain(global);
  }
});

test('a filter keeps the members that match, with the class around them', async ({ page }) => {
  await openWorkspace(page);

  await page.locator('[data-sdk-filter]').fill('canParse');

  await expect(page.locator('[data-sdk-list] [data-sdk-leaf]')).toHaveText([/canParse/]);
  await expect(page.locator('[data-sdk-list] [data-sdk-branch]').first()).toContainText('URL');
});

test('a click on a function puts the call in the code', async ({ page }) => {
  await openWorkspace(page);

  await page.locator('[data-sdk-filter]').fill('queueMicrotask');
  await page.locator('[data-sdk-leaf]').first().click();

  const text = await page.evaluate(() => window.monaco.editor.getModels()
    .map((model) => model.getValue())
    .join('\n'));

  expect(text).toContain('queueMicrotask()');
});
