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

// Pictures for people: always the screen of a real phone or desktop, never a window stretched to fit a long page
// (Stoney, 2026-12-27). A page that is longer gives one picture per screen, as a person scrolls it.
import { join } from 'node:path';
import type { Page } from '@playwright/test';

export const realViews = {
  phone: { width: 390, height: 844 },
  desktop: { width: 1440, height: 900 },
} as const;

export type RealView = keyof typeof realViews;

// The part of a screen that stays in view from one picture to the next.
const OVERLAP = 80;
const MOST_SCREENS = 6;

// Scrolls the longest scroll area of the page one screen down; false when it was at its end.
function nextScreen(page: Page): Promise<boolean> {
  return page.evaluate((overlap) => {
    const scrolls = (item: Element): boolean => {
      const { overflowY } = getComputedStyle(item);

      return item.scrollHeight > item.clientHeight + 1 && /auto|scroll/.test(overflowY);
    };

    const areas = [...document.querySelectorAll('main, main *')].filter(scrolls);
    const tallest = areas.sort((one, two) =>
      two.clientHeight - one.clientHeight)[0];
    const area = tallest ?? document.scrollingElement;

    if (!area)
      return false;

    const from = area.scrollTop;

    area.scrollBy({ top: area.clientHeight - overlap, behavior: 'instant' });

    return area.scrollTop > from + 1;
  }, OVERLAP);
}

export async function takeScreens(
  page: Page,
  folder: string,
  name: string,
  view: RealView,
): Promise<void> {
  const before = page.viewportSize();

  await page.setViewportSize(realViews[view]);

  for (let screen = 1; screen <= MOST_SCREENS; screen += 1) {
    await page.screenshot({
      path: join(folder, `${name}-${view}-${screen}.png`),
      animations: 'disabled',
      // The developer tool button of the dev server stands on top of the page; no user ever sees it.
      style: '#__vue-devtools-container__ { display: none !important; }',
    });

    if (!await nextScreen(page)) break;
  }

  if (before) {
    await page.setViewportSize(before);
  }
}
