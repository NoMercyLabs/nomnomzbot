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

import { expect, test } from '@playwright/test';

// Stoney, 2026-12-09, on the song title, artist and requester drawn far apart under the cover: "this is NEVER
// acceptable!". The music page with its sample song, drawn by the same page the website pictures come from.
test.use({ viewport: { width: 1440, height: 810 } });

test('the song lines under the cover sit together, not spread over the card', async ({ page }) => {
  await page.goto('/capture.html');
  await page.locator('html[data-capture-ready="true"]').waitFor({ state: 'attached', timeout: 120_000 });

  type Showcase = { showcase: { draw: (area: string, kind: string) => Promise<string> } };

  await page.evaluate(() =>
    (window as unknown as Showcase).showcase.draw('music', 'hero'));

  const title = (await page.locator('[data-player-title]').boundingBox())!;
  const requester = (await page.locator('[data-player-requester]').boundingBox())!;

  // Three lines with a 12px gap: the requester starts well under 100px below the title's top.
  expect(requester.y - title.y).toBeLessThan(100);
});
