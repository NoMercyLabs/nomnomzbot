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

// Stoney, 2026-12-11, with a screenshot of an overlay's Test buttons: "pressing any of these buttons opens the
// editor, this is a bug". A Test press takes a history step and pops it when the work is done. In a real browser
// that pop left an extra entry, could move one entry too far when it landed late, and a closed editor could
// leave its address (?code=open) in an entry below. jsdom runs no microtasks between the listeners of one
// popstate, so only a real browser shows this.
import { expect, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/back-history.html';

test.use({ headless: true });

// The history length is no measure: a popped step stays in it as a forward entry.
type Stand = { position: number; search: string };

function stand(page: Page): Promise<Stand> {
  return page.evaluate(() => ({
    position: Number(history.state?.position),
    search: location.search,
  }));
}

async function openDetail(page: Page, guard: number): Promise<Stand> {
  await page.goto(`${PAGE_URL}?guard=${guard}`);
  await page.locator('[data-pick]').click();
  await expect(page.locator('[data-detail]')).toBeVisible();

  return stand(page);
}

async function pressTest(page: Page): Promise<void> {
  await page.locator('[data-test]').click();
  await expect(page.locator('[data-flow-message]')).toBeVisible();
  // The pop of the Test step, and anything it sets off, has landed.
  await page.waitForTimeout(500);
}

async function openAndCloseEditor(page: Page): Promise<void> {
  await page.locator('[data-edit-code]').click();
  await expect(page.locator('[data-editor]')).toBeVisible();
  await page.waitForTimeout(300);
  await page.locator('[data-editor-close]').click();
  await expect(page.locator('[data-editor]')).toHaveCount(0);
  await page.waitForTimeout(500);
}

// A route guard that takes time changes which comes first at a close: the pop of the step, or the new address.
for (const guard of [0, 20]) {
  test.describe(`with a ${guard} ms route guard`, () => {
    test('a Test press leaves the history where it stood', async ({ page }) => {
      const start = await openDetail(page, guard);

      await pressTest(page);
      expect(await stand(page)).toEqual(start);

      await page.goBack();
      await expect(page.locator('[data-detail]')).toHaveCount(0);
    });

    test('a closed editor leaves its address in no entry: Back leaves the detail', async ({ page }) => {
      const start = await openDetail(page, guard);

      await openAndCloseEditor(page);
      expect(await stand(page)).toEqual(start);

      await page.goBack();
      await page.waitForTimeout(500);
      await expect(page.locator('[data-editor]')).toHaveCount(0);
      await expect(page.locator('[data-detail]')).toHaveCount(0);
    });

    test('a Test press after the editor closed keeps the editor shut', async ({ page }) => {
      const start = await openDetail(page, guard);

      await openAndCloseEditor(page);
      await pressTest(page);
      await expect(page.locator('[data-editor]')).toHaveCount(0);
      expect(await stand(page)).toEqual(start);
    });

    test('a pop that lands late is not taken for a Back press', async ({ page }) => {
      const start = await openDetail(page, guard);

      await openAndCloseEditor(page);

      // The browser is busy: the history moves 600 ms after the pop asked for it.
      await page.evaluate(() => {
        const go = history.go.bind(history);

        history.go = (delta?: number): void => {
          setTimeout(() => go(delta), 600);
        };
      });

      await page.locator('[data-test]').click();
      await expect(page.locator('[data-flow-message]')).toBeVisible();
      await page.waitForTimeout(1500);

      await expect(page.locator('[data-editor]')).toHaveCount(0);
      await expect(page.locator('[data-detail]')).toBeVisible();
      expect(await stand(page)).toEqual(start);
    });
  });
}
