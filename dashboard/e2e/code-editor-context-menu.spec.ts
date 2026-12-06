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

// Owner 2026-12-06, screenshot of the editor's right-click menu drawn over the code with no background: Monaco puts
// the menu in a shadow root beside .monaco-editor, where its color variables did not reach.
import { expect, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/code-editor-workspace.html';

test.use({ headless: true });

test('the right-click menu of the code editor has a solid background', async ({ page }) => {
  await page.goto(PAGE_URL);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });

  await page.evaluate(() => window.openWorkspace({
    files: { 'main.ts': 'const speeches = {\n  win31: [1, 2, 3],\n};\n' },
    entry: 'main.ts',
    language: 'typescript',
    sdkTypes: '',
    sdkTypesUnavailable: true,
  }));

  await expect(page.locator('[data-editor-host] .view-line').first()).toBeVisible();

  await page.locator('[data-editor-host] .view-lines').click({ button: 'right' });

  // The menu paints its background on the scroll area around it; .monaco-menu itself is see-through by design.
  const background = await page.waitForFunction(() => {
    const host = [...document.querySelectorAll('*')].find((element) =>
      element.shadowRoot?.querySelector('.monaco-menu'));
    const menu = host?.shadowRoot?.querySelector('.monaco-scrollable-element:has(.monaco-menu)');

    return menu
      ? getComputedStyle(menu).backgroundColor
      : null;
  });

  expect(await background.jsonValue()).not.toBe('rgba(0, 0, 0, 0)');
});
