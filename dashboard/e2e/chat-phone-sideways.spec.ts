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

// The chat on a phone held sideways (Stoney, 2026-12-28, a picture with one and a half messages on it:
// "This view is 100% usable"). One bar on top, the message box below, and the feed gets what is left.
import { expect, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/chat-frame.html';
// The phone of the report without its system bars, and a small phone.
const SIZES = [{ width: 780, height: 350 }, { width: 667, height: 331 }] as const;

test.use({ hasTouch: true, isMobile: true });

for (const size of SIZES) {
  test(`the feed gets most of a phone held sideways, ${size.width} wide`, async ({ page }, info) => {
    await page.setViewportSize(size);
    await page.goto(PAGE_URL, { timeout: 300_000 });
    await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });

    const bar = page.locator('[data-slot=frame-header] [data-dock-header]');
    const composer = page.locator('[data-composer-box]');

    await expect(bar).toBeVisible();
    await expect(composer).toBeInViewport({ ratio: 1 });
    await expect(page.locator('[data-slot=page-bar]')).toHaveCount(0);

    const frame = await page.locator('[data-slot=frame-header]').boundingBox();
    const box = await composer.boundingBox();
    const feed = (box?.y ?? 0) - ((frame?.y ?? 0) + (frame?.height ?? 0));

    await info.attach('chat', { body: await page.screenshot(), contentType: 'image/png' });
    expect(feed / size.height).toBeGreaterThan(0.6);
    expect(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBe(0);
  });
}
