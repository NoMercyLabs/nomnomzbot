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

// Code that cannot run is underlined at each broken line, also while it is being typed.
// Stoney 2026-12-08: "why is this not showing error lines"
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-workspace.html';
const FIRST_CHECK_TIMEOUT = 60_000;
const ERROR = 8;

const WHOLE = `import { onMounted, ref } from 'vue';

const delay = ref(0);
const positionSpeed = ref(0.5);
onMounted(() => delay.value + positionSpeed.value);
`;

const BROKEN = `import { onMounted, onUnmounted } from 'vue';

const delay = ref(0); // Screensaver time.
const positionSpeed = ref(0.5; // speed of position change.
const colorSpeed = ref(0.1; // speed of color change
const amount = ref(50; // percentage of light objects.
const size = ref(30; // size of light objects.
const style = ref(1;
const interval ref();
const timeout;

window.onload = function () {
  let css = \`\`;
};
`;

// Not `const timeout;` on line 10: TypeScript reports that one only once the file reads as code again.
const BROKEN_LINES = [4, 5, 6, 7, 8, 9];

test.use({ headless: true });
test.describe.configure({ timeout: 120_000 });

async function openCode(page: Page, entry: string, code: string): Promise<void> {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate((payload) => window.openWorkspace(payload), {
    files: { [entry]: code },
    entry,
    language: 'vue',
    sdkTypes: '',
    sdkTypesUnavailable: false,
  });

  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();
}

async function missingLines(page: Page, entry: string, expected: readonly number[]) {
  const found = await page.evaluate(([path, error]) =>
    window.monaco.editor.getModelMarkers({ resource: window.monaco.Uri.parse(`file:///${path}`) })
      .filter((marker) => marker.severity === error)
      .map((marker) => marker.startLineNumber), [entry, ERROR] as const);

  return expected.filter((line) => !found.includes(line));
}

function inFile(entry: string, code: string): string {
  return entry.endsWith('.vue')
    ? `<script setup lang="ts">\n${code}</script>\n\n<template>\n  <p />\n</template>\n`
    : code;
}

for (const entry of ['index.vue', 'index.ts', 'index.js']) {
  const lines = BROKEN_LINES.map((line) =>
    entry.endsWith('.vue')
      ? line + 1
      : line);

  test(`every broken line of ${entry} is underlined`, async ({ page }) => {
    await openCode(page, entry, inFile(entry, BROKEN));

    await expect.poll(() => missingLines(page, entry, lines), { timeout: FIRST_CHECK_TIMEOUT })
      .toEqual([]);

    await expect(page.locator('[data-editor-host] .squiggly-error').first()).toBeVisible();
  });

  test(`every broken line of ${entry} is underlined after good code was changed`, async ({ page }) => {
    await openCode(page, entry, inFile(entry, WHOLE));
    await page.waitForTimeout(8_000);

    await page.evaluate(([path, code]) => {
      window.monaco.editor.getModel(window.monaco.Uri.parse(`file:///${path}`))?.setValue(code);
    }, [entry, inFile(entry, BROKEN)] as const);

    await expect.poll(() => missingLines(page, entry, lines), { timeout: 20_000 }).toEqual([]);
  });
}
