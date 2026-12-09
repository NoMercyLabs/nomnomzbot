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

// The link preview picture (public/og-image.png, 1200 × 630): the homepage hero as a visitor first sees it,
// without the navigation. Run it again when the hero changes:
//   node scripts/capture-og-image.mjs [address]
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { chromium } from '@playwright/test';

const dashboard = fileURLToPath(new URL('..', import.meta.url));
const [address = 'http://localhost:5173'] = process.argv.slice(2);

const browser = await chromium.launch();
const page = await browser.newPage({
  viewport: { width: 1200, height: 630 },
  locale: 'en-US',
  reducedMotion: 'reduce',
});

await page.goto(address, { waitUntil: 'networkidle' });
await page.addStyleTag({ content: 'header, #__vue-devtools-container__ { visibility: hidden !important; }' });
await page.waitForTimeout(2000);
await page.screenshot({ path: join(dashboard, 'public', 'og-image.png') });
await browser.close();
