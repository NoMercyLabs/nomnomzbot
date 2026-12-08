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

// The code editor workspace paints its code in the dashboard's syntax colors, and its problems list carries
// the problems of every file, not only the open one.
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-workspace.html';
const LANGUAGE_SERVICE_TIMEOUT = 60_000;
const THEMES = ['dark', 'light'] as const;

test.use({ headless: true });
test.describe.configure({ timeout: 120_000 });

async function openWorkspace(
  page: Page,
  theme: string,
  files: Record<string, string>,
  entry: string,
): Promise<void> {
  await page.goto(`${PAGE_URL}?theme=${theme}`);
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

// The painted color of the first token whose text, trimmed, is `text`.
async function tokenColor(page: Page, text: string): Promise<string> {
  const token = page.locator('[data-editor-host] .view-line span span').filter({ hasText: text }).first();

  return token.evaluate((element) => getComputedStyle(element).color);
}

// The spread of each box-shadow layer: the last length before a comma or the end.
const SHADOW_SPREAD = /(\d+(?:\.\d+)?)px(?=,|$)/g;

// The widest spread among the box-shadow layers, which is the focus ring's width.
function ringWidth(shadow: string): number {
  const spreads = [...shadow.matchAll(SHADOW_SPREAD)].map((match) => Number(match[1]));

  return Math.max(0, ...spreads);
}

type Sample = {
  file: string;
  source: string;
  keyword: string;
  string: string;
  plain: string;
};

// True once the keyword is painted apart from the plain name.
// Keywords paint first; strings follow once the language grammar has loaded, so wait for both.
async function tokensPainted(page: Page, sample: Sample): Promise<boolean> {
  const plain = await tokenColor(page, sample.plain);

  const keyword = await tokenColor(page, sample.keyword);
  const string = await tokenColor(page, sample.string);

  return keyword !== plain && string !== plain;
}

const SAMPLES = [
  {
    file: 'App.vue',
    source: `<script setup lang="ts">
import { ref } from 'vue';
const count = ref<number>(0);
</script>

<template>
  <p>{{ count }}</p>
</template>`,
    keyword: 'const',
    string: '\'vue\'',
    plain: 'count',
  },
  {
    file: 'helpers.ts',
    source: `export function shout(text: string): string {
  const loud = text + '!';
  return loud;
}`,
    keyword: 'return',
    string: '\'!\'',
    plain: 'loud;',
  },
] as const satisfies readonly Sample[];

test.describe('Code editor workspace syntax colors', () => {
  for (const theme of THEMES) {
    for (const sample of SAMPLES) {
      test(`${sample.file} paints keywords and strings apart from plain names in ${theme}`, async ({ page }) => {
        await openWorkspace(page, theme, { [sample.file]: sample.source }, sample.file);

        // The grammars load lazily.
        await expect
          .poll(() => tokensPainted(page, sample), { timeout: LANGUAGE_SERVICE_TIMEOUT })
          .toBe(true);

        const keyword = await tokenColor(page, sample.keyword);
        const string = await tokenColor(page, sample.string);
        const plain = await tokenColor(page, sample.plain);

        expect(string).not.toBe(plain);
        expect(keyword).not.toBe(string);
      });
    }
  }
});

test.describe('Code editor workspace problems', () => {
  test('a type error in a file that is not open is listed, and a click opens it at its line', async ({ page }) => {
    await openWorkspace(page, 'dark', {
      'index.ts': 'export const ready: boolean = true;',
      'lib/score.ts': `export const base: number = 1;
export const score: number = 'high';`,
    }, 'index.ts');

    const problem = page.locator('[data-editor-problem]', { hasText: /not assignable.*lib\/score\.ts:2:/ });

    await expect(problem).toBeVisible({ timeout: LANGUAGE_SERVICE_TIMEOUT });
    await expect(page.locator('[data-editor-file]', { hasText: 'index.ts' })).toHaveAttribute('aria-current', 'page');

    await problem.click();

    await expect(page.locator('[data-editor-file]', { hasText: 'score.ts' })).toHaveAttribute('aria-current', 'page');

    const cursor = await page.evaluate(() => {
      const editor = window.monaco.editor.getEditors()[0];

      return { path: editor?.getModel()?.uri.path, line: editor?.getPosition()?.lineNumber };
    });

    expect(cursor).toEqual({ path: '/lib/score.ts', line: 2 });
  });

  test('a focused problem shows its whole focus ring inside the scrolling list', async ({ page }) => {
    await openWorkspace(page, 'dark', {
      'index.ts': 'export const score: number = \'high\';',
    }, 'index.ts');

    const problem = page.locator('[data-editor-problem]').first();

    await expect(problem).toBeVisible({ timeout: LANGUAGE_SERVICE_TIMEOUT });
    await problem.focus();

    const geometry = await problem.evaluate((element) => {
      const list = element.closest('ul') as HTMLElement;
      const box = element.getBoundingClientRect();
      const clipTop = list.getBoundingClientRect().top + list.clientTop;

      return {
        shadow: getComputedStyle(element).boxShadow,
        spaceAbove: box.top - clipTop,
        spaceBelow: clipTop + list.clientHeight - box.bottom,
      };
    });
    const ring = ringWidth(geometry.shadow);

    // A ring that is not drawn would always fit, so prove it is drawn first.
    expect(ring).toBeGreaterThan(0);
    expect(geometry.spaceAbove).toBeGreaterThanOrEqual(ring);
    expect(geometry.spaceBelow).toBeGreaterThanOrEqual(ring);
  });
});
