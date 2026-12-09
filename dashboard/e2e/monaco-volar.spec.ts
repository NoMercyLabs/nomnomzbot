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

import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/monaco-volar.html';
const SCRIPT_BODY_LINE = 2;
const TEMPLATE_LINE = 6;
const MIN_EDITOR_SIDE = 100;
const LANGUAGE_SERVICE_TIMEOUT = 20_000;

test.use({ headless: true });
// The first request waits for the TypeScript worker to load its libraries.
test.describe.configure({ timeout: 60_000 });

// Planted-defect switches of the fixture ("?volar=off", "?collapse=1"), to prove each check can fail.
const PLANTED_DEFECT = process.env.PROOF_DEFECT ?? '';

async function openEditor(page: Page): Promise<void> {
  await page.goto(`${PAGE_URL}${PLANTED_DEFECT}`);
  await page.locator('#editor[data-ready="true"]').waitFor({ state: 'attached' });
}

async function placeCursor(page: Page, lineNumber: number, column: number): Promise<void> {
  await page.evaluate(
    ([line, col]) => {
      window.proof.editor.setPosition({ lineNumber: line, column: col });
      window.proof.editor.focus();
    },
    [lineNumber, column],
  );
}

test.describe('Monaco with the Volar Vue language service', () => {
  test('the editor box has a size and renders its lines', async ({ page }) => {
    await openEditor(page);
    const box = await page.locator('#editor .monaco-editor').boundingBox();

    expect(box?.width).toBeGreaterThan(MIN_EDITOR_SIDE);
    expect(box?.height).toBeGreaterThan(MIN_EDITOR_SIDE);
    await expect(page.locator('#editor .view-line').first()).toBeVisible();
    expect(await page.locator('#editor .view-line').count()).toBeGreaterThan(1);
  });

  test('typing "NomNomz." in the script block suggests chat', async ({ page }) => {
    await openEditor(page);
    await placeCursor(page, SCRIPT_BODY_LINE, 1);
    await page.keyboard.type('NomNomz.');

    await expect(page.locator('.suggest-widget .monaco-list-row', { hasText: 'chat' })).toBeVisible({
      timeout: LANGUAGE_SERVICE_TIMEOUT,
    });
  });

  test('an unknown name in the template gets an error marker', async ({ page }) => {
    await openEditor(page);

    await page.evaluate((line) => {
      const range = {
        startLineNumber: line,
        startColumn: 1,
        endLineNumber: line,
        endColumn: 100,
      };

      window.proof.model.applyEdits([{ range, text: '  <div>{{ missingThing }}</div>' }]);
    }, TEMPLATE_LINE);

    await expect
      .poll(() => page.evaluate(() => window.proof.getMarkers().map((marker) => marker.message)), {
        timeout: LANGUAGE_SERVICE_TIMEOUT,
      })
      .toContainEqual(expect.stringContaining('missingThing'));

    const severities = await page.evaluate(() =>
      window.proof.getMarkers().map((marker) => marker.severity),
    );

    expect(severities).toContain(8);
  });

  test('hovering NomNomz shows its declared type', async ({ page }) => {
    await openEditor(page);

    await page.evaluate((line) => {
      const range = {
        startLineNumber: line,
        startColumn: 1,
        endLineNumber: line,
        endColumn: 1,
      };

      window.proof.model.applyEdits([{ range, text: 'NomNomz.chat\n' }]);
    }, SCRIPT_BODY_LINE);

    const position = await page.evaluate(() => {
      const target = window.proof.editor.getScrolledVisiblePosition({ lineNumber: 2, column: 2 });

      return target
        ? { x: target.left, y: target.top }
        : undefined;
    });
    const origin = await page.locator('#editor .monaco-editor').boundingBox();

    expect(position).toBeDefined();
    expect(origin).not.toBeNull();
    const x = (origin?.x ?? 0) + (position?.x ?? 0) + 2;
    const y = (origin?.y ?? 0) + (position?.y ?? 0) + 8;

    await page.mouse.move(x, y);

    await expect(page.locator('.monaco-hover:not(.hidden)').first()).toContainText('send(text: string)', {
      timeout: LANGUAGE_SERVICE_TIMEOUT,
    });
  });
});
