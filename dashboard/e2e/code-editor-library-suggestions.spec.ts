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

import type { Page } from '@playwright/test';
import { expect, test } from '@playwright/test';

// What a person sees while typing with a shared library, in a script and in a Vue overlay.
const SUGGEST_TIMEOUT = 60_000;
const CURSOR = '|';

const LIBRARY = {
  slug: 'my-greetings',
  entry: 'index.ts',
  files: {
    'index.ts': '/** Turns a name into a greeting. */\nexport function greetViewer(name: string): string { return name; }\n',
  },
};

const PLACES = [
  {
    place: 'a script',
    language: 'script',
    entry: 'index.ts',
    wrap: (code: string): string => code,
  },
  {
    place: 'a Vue overlay',
    language: 'vue',
    entry: 'App.vue',
    wrap: (code: string): string =>
      `<script setup lang="ts">\n${code}\n</script>\n\n<template>\n  <p>hi</p>\n</template>\n`,
  },
] as const;

type Place = (typeof PLACES)[number];

test.use({ headless: true });
test.describe.configure({ timeout: 120_000 });

// Opens the code with the text cursor at the `|`.
async function openAt(page: Page, { language, entry, wrap }: Place, code: string): Promise<void> {
  // The unknown name gets a red line once the language service answers.
  const marked = wrap(`${code}\n\nnotReadyYet;`);
  const source = marked.replace(CURSOR, '');

  await page.addInitScript(() => localStorage.setItem('nnz.editor.strictRules', 'false'));
  await page.goto('/e2e/fixtures/code-editor-workspace.html');
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.openWorkspace(payload), {
    files: { [entry]: source },
    entry,
    language,
    sdkTypes: 'declare const bot: { args: string[] };',
    sdkTypesUnavailable: false,
    libraries: [LIBRARY],
  });

  await expect
    .poll(() => page.evaluate(() =>
      window.monaco.editor.getModelMarkers({}).some((marker) => marker.message.includes('notReadyYet'))), {
      timeout: SUGGEST_TIMEOUT,
    })
    .toBe(true);

  await page.evaluate((offset) => {
    const editor = window.monaco.editor.getEditors()[0];
    const position = editor?.getModel()?.getPositionAt(offset);

    if (position) {
      editor?.setPosition(position);
    }

    editor?.focus();
  }, marked.indexOf(CURSOR));
}

function suggestion(page: Page, text: string) {
  return page.locator('.suggest-widget.visible .monaco-list-row', { hasText: text }).first();
}

for (const place of PLACES) {
  test.describe(`A shared library in ${place.place}`, () => {
    test('typing the import path lists the libraries', async ({ page }) => {
      await openAt(page, place, 'import { greetViewer } from \'|\';');
      await page.keyboard.type('@lib/');

      await expect(suggestion(page, 'my-greetings')).toBeVisible({ timeout: SUGGEST_TIMEOUT });
    });

    test('the import braces list what the library exports', async ({ page }) => {
      await openAt(page, place, 'import { | } from \'@lib/my-greetings\';');
      await page.keyboard.type('gre');

      await expect(suggestion(page, 'greetViewer')).toBeVisible({ timeout: SUGGEST_TIMEOUT });
    });

    test('typing a function name offers it and writes the import', async ({ page }) => {
      await openAt(page, place, 'const count = 1;\n|');
      await page.keyboard.type('greetV');
      await expect(suggestion(page, 'greetViewer')).toBeVisible({ timeout: SUGGEST_TIMEOUT });
      await page.keyboard.press('Enter');

      await expect
        .poll(() => page.evaluate(() => window.monaco.editor.getEditors()[0]?.getValue()))
        .toMatch(/import \{ greetViewer \} from ['"]@lib\/my-greetings['"]/);
    });

    test('a call shows what the function needs', async ({ page }) => {
      await openAt(page, place, 'import { greetViewer } from \'@lib/my-greetings\';\ngreetViewer|');
      await page.keyboard.type('(');

      await expect(page.locator('.parameter-hints-widget.visible'))
        .toContainText('name: string', { timeout: SUGGEST_TIMEOUT });
    });
  });
}
