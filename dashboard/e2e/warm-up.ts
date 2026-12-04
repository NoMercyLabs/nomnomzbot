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

import { chromium, type FullConfig } from '@playwright/test';

// A cold Vite dev server pre-bundles Monaco and Volar on the first request, which takes longer than one test
// may wait. Opening each fixture once here makes every test start warm.
const WARM_PAGES = [
  { path: '/e2e/fixtures/monaco-volar.html', ready: '#editor[data-ready="true"]' },
  { path: '/e2e/fixtures/code-editor-workspace.html', ready: 'body[data-ready="true"]' },
  { path: '/e2e/fixtures/code-editor-window.html', ready: 'body[data-ready="true"]' },
] as const satisfies ReadonlyArray<{ path: string; ready: string }>;

const WARM_TIMEOUT_MS = 300_000;

export default async function warmUp(config: FullConfig): Promise<void> {
  const browser = await chromium.launch();

  try {
    const page = await browser.newPage({ baseURL: config.projects[0]?.use.baseURL });

    for (const { path, ready } of WARM_PAGES) {
      await page.goto(path, { timeout: WARM_TIMEOUT_MS });
      await page.locator(ready).waitFor({ state: 'attached', timeout: WARM_TIMEOUT_MS });
    }
  } finally {
    await browser.close();
  }
}
