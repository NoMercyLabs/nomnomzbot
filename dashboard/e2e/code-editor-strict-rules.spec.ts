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

// The editor holds every code file to the published strict rules, and fixes what it can on one click.
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-workspace.html';
const FIRST_CHECK_TIMEOUT = 60_000;

const LOOSE = `<script setup lang="ts">
import { ref } from 'vue'
const count = ref(0)
</script>

<template>
  <p>{{ count }}</p>
</template>
`;

const STRICT = `<script setup lang="ts">
import { ref } from 'vue';

const count = ref(0);
</script>

<template>
  <p>{{ count }}</p>
</template>
`;

test.use({ headless: true });
test.describe.configure({ timeout: 120_000 });

async function openWorkspace(
  page: Page,
  files: Record<string, string>,
  entry: string,
): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.openWorkspace(payload), {
    files,
    entry,
    language: 'vue',
    sdkTypes: '',
    sdkTypesUnavailable: false,
  });

  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

// The broken strict rules, as "file rule line".
async function brokenRules(page: Page): Promise<string[]> {
  return page.evaluate(() => window.monaco.editor.getModelMarkers({ owner: 'nnz-strict' })
    .map((marker) => `${marker.resource.path} ${String(marker.code)} ${marker.startLineNumber}`)
    .sort());
}

async function textOf(page: Page, path: string): Promise<string | undefined> {
  return page.evaluate((wanted) => window.monaco.editor.getModels()
    .find((model) => model.uri.path.endsWith(wanted))
    ?.getValue(), path);
}

test('a missing semicolon is a warning in a Vue, a TypeScript and a JavaScript file', async ({ page }) => {
  await openWorkspace(page, {
    'index.vue': LOOSE,
    'one.ts': 'export const one = 1\n',
    'two.js': 'export const two = 2\n',
  }, 'index.vue');

  await expect.poll(() => brokenRules(page), { timeout: FIRST_CHECK_TIMEOUT }).toEqual([
    '/index.vue @stylistic/padding-line-between-statements 3',
    '/index.vue @stylistic/semi 2',
    '/index.vue @stylistic/semi 3',
    '/one.ts @stylistic/semi 1',
    '/two.js @stylistic/semi 1',
  ]);
});

test('one click fixes every file, and one undo takes it back', async ({ page }) => {
  await openWorkspace(page, { 'index.vue': LOOSE, 'one.ts': 'export const one = 1\n' }, 'index.vue');

  const fixAll = page.locator('[data-fix-all]');

  await expect(fixAll).toHaveText('Fix 4 warnings', { timeout: FIRST_CHECK_TIMEOUT });
  await fixAll.click();

  await expect.poll(() => textOf(page, 'index.vue')).toBe(STRICT);
  await expect.poll(() => textOf(page, 'one.ts')).toBe('export const one = 1;\n');

  await expect.poll(() => brokenRules(page)).toEqual([]);
  await expect(fixAll).toBeHidden();

  await page.locator('[data-editor-host] .view-line').first().click();
  await page.keyboard.press('ControlOrMeta+z');
  await expect.poll(() => textOf(page, 'index.vue')).toBe(LOOSE);
});

test('one click gives every statement of a one-line if its own line', async ({ page }) => {
  await openWorkspace(page, {
    'one.js': 'if (known !== null) { pool = SCENES; targetName = known.displayName; } else { pool = UNKNOWN; }\n',
  }, 'one.js');

  const fixAll = page.locator('[data-fix-all]');

  await expect(fixAll).toBeVisible({ timeout: FIRST_CHECK_TIMEOUT });
  await fixAll.click();

  await expect.poll(() => textOf(page, 'one.js')).toBe([
    'if (known !== null) {',
    '  pool = SCENES;',
    '  targetName = known.displayName;',
    '} else {',
    '  pool = UNKNOWN;',
    '}',
    '',
  ].join('\n'));
});

test('the light bulb offers a fix for this place and one for the whole file', async ({ page }) => {
  await openWorkspace(page, { 'one.ts': 'export const one = 1\nexport const two = 2\n' }, 'one.ts');
  await expect.poll(() => brokenRules(page), { timeout: FIRST_CHECK_TIMEOUT }).toHaveLength(2);

  await page.locator('[data-editor-host] .view-line').first().click();
  await page.keyboard.press('End');
  await page.keyboard.press('ControlOrMeta+.');

  const menu = page.locator('.action-widget [role="option"]');

  await expect(menu.filter({ hasText: 'Fix the whole file' })).toBeVisible();

  await menu.filter({ hasText: 'Fix this: @stylistic/semi' }).click();
  await expect.poll(() => textOf(page, 'one.ts')).toBe('export const one = 1;\nexport const two = 2\n');
});

test('the box over a warning shows its links without a scrollbar', async ({ page }) => {
  await openWorkspace(page, { 'one.js': 'var something = 1;\n\nuse(something);\n' }, 'one.js');
  await expect.poll(() => brokenRules(page), { timeout: FIRST_CHECK_TIMEOUT }).not.toEqual([]);

  await page.locator('[data-editor-host] .view-line').first().getByText('var').hover();

  const box = page.locator('.monaco-hover:visible').filter({ hasText: 'Quick Fix' });

  await expect(box).toBeVisible();
  await page.screenshot({ path: 'test-results/hover-box.png' });

  const tooWide = await box.locator('.monaco-hover-content').first().evaluate((content) =>
    content.scrollWidth - content.clientWidth,
  );

  expect(tooWide).toBe(0);
  await expect(box.locator('.scrollbar.horizontal.visible')).toHaveCount(0);
});

test('the Strict rules switch takes the warnings away and brings them back', async ({ page }) => {
  await openWorkspace(page, { 'one.ts': 'export const one = 1\n' }, 'one.ts');
  await expect.poll(() => brokenRules(page), { timeout: FIRST_CHECK_TIMEOUT }).toHaveLength(1);

  await page.locator('[data-editor-settings-open]').click();

  const strictRules = page.locator('[data-editor-settings] [data-setting="strictRules"]');

  await strictRules.click();
  await expect.poll(() => brokenRules(page)).toEqual([]);

  await strictRules.click();
  await expect.poll(() => brokenRules(page), { timeout: FIRST_CHECK_TIMEOUT }).toHaveLength(1);
});
