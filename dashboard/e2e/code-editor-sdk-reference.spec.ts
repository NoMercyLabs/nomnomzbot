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

// The SDK declarations are a model too; only the author's file counts.
const code = (page: Page): Promise<string> =>
  page.evaluate(() => window.monaco.editor.getModels()
    .filter((model) => model.uri.path.endsWith('/index.ts'))
    .map((model) => model.getValue())
    .join('\n'));

test('a group opens to the functions a script can call, and back to the groups', async ({ page }) => {
  await openWorkspace(page);

  await page.locator('[data-sdk-group="javascript"]').click();

  for (const name of ['URL', 'fetch', 'setTimeout', 'Headers', 'structuredClone']) {
    await expect(page.locator('[data-sdk-name]').getByText(name, { exact: true })).toBeVisible();
  }

  await page.locator('[data-sdk-back]').click();
  await expect(page.locator('[data-sdk-group="actions"]')).toBeVisible();
});

test('a search finds a member of a class by the class that has it', async ({ page }) => {
  await openWorkspace(page);

  await page.locator('[data-sdk-filter]').fill('canParse');
  await expect(page.locator('[data-sdk-leaf] [data-sdk-name]')).toHaveText(['URL']);

  await page.locator('[data-sdk-leaf]').click();
  await expect(page.locator('[data-sdk-field]').filter({ hasText: 'canParse' })).toBeVisible();
});

test('an action shows its plain name, explains its inputs and goes into the code', async ({ page }) => {
  await openWorkspace(page);

  await page.locator('[data-sdk-filter]').fill('set_stream_info');

  const row = page.locator('[data-sdk-leaf]');

  await expect(row).toContainText('Set stream info');
  await row.click();
  await expect(page.locator('[data-sdk-field]').filter({ hasText: 'language' })).toContainText('The language you stream in');

  // Opening an entry changes nothing in the code; only Insert does.
  expect(await code(page)).not.toContain('set_stream_info');

  await page.locator('[data-sdk-insert]').click();
  expect(await code(page)).toContain('NomNomz.api.actions.invoke(\'set_stream_info\')');
});
