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

import { expect, type Page } from '@playwright/test';

const LOADING = '[aria-busy="true"]';

// Resolves when nothing loads and the page drew no new or fewer elements for 300 ms; after 10 s it goes on anyway.
function quiet(loading: string): Promise<void> {
  return new Promise((resolve) => {
    const start = performance.now();
    let since = start;
    let last = -1;

    const look = (): void => {
      const now = performance.now();
      const count = document.querySelectorAll('body *').length;

      if (count !== last || document.querySelector(loading)) {
        last = count;
        since = now;
      }

      if (now - since > 300 || now - start > 10_000) {
        resolve();

        return;
      }

      requestAnimationFrame(look);
    };

    look();
  });
}

// Waits until a page is fully drawn. Between the move to a page and its first answer nothing says that it loads, so a
// check that only looks for the loading mark can read a page that is still half empty, and miss its buttons.
export async function pageSettled(page: Page): Promise<void> {
  await page.evaluate(quiet, LOADING);
  await expect(page.locator(LOADING)).toHaveCount(0);
}
