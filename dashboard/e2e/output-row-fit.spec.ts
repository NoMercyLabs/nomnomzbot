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

// Stoney, 2026-12-09, with a screenshot of the OBS outputs: the recording row's Stop button stuck out past the
// buttons of the other rows, and its state text was gone.
import { expect, test } from '@playwright/test';

test.use({ headless: true });

for (const width of [456, 320]) {
  test(`in a ${width}px panel the last buttons of all rows end on one line and the state stays readable`, async ({ page }) => {
    await page.goto(`/e2e/fixtures/output-row-fit.html?width=${width}`);
    const stop = (await page.getByRole('button', { name: 'Stop' }).boundingBox())!;
    const start = (await page.getByRole('button', { name: 'Start' }).boundingBox())!;

    expect(stop.x + stop.width).toBeCloseTo(start.x + start.width, 0);

    const cutOff = await page.locator('[data-output-state]').evaluateAll((states) =>
      states.filter((state) => state.scrollWidth > state.clientWidth).length);

    expect(cutOff).toBe(0);
  });
}

// Stoney, 2026-12-09, on "Openpeople ->": the button font draws a space 2px wide, so two words read as one.
test('a space in a button label is as wide as a space in the body text', async ({ page }) => {
  await page.goto('/e2e/fixtures/output-row-fit.html?width=456');
  await page.evaluate(() => document.fonts.ready);
  const label = page.getByRole('button', { name: 'Split file' });
  const gap = await label.evaluate((button) => {
    const widthOf = (text: string) => {
      const probe = document.createElement('span');

      probe.textContent = text;
      probe.style.whiteSpace = 'pre';
      button.append(probe);
      const width = probe.getBoundingClientRect().width;

      probe.remove();

      return width;
    };

    return widthOf('a b') - widthOf('ab');
  });

  expect(gap).toBeGreaterThanOrEqual(3.5);
});

test('the recording row with all its buttons is as tall as the camera row', async ({ page }) => {
  await page.goto('/e2e/fixtures/output-row-fit.html?width=456');
  const rows = page.locator('[data-output-row]');
  const recording = (await rows.nth(0).boundingBox())!;
  const camera = (await rows.nth(1).boundingBox())!;

  expect(recording.height).toBe(camera.height);
});
