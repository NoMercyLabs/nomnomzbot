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

// Stoney, 2026-12-24: "i also want a chat participants list like twitch chat with the users grouped by role
// status". The list is opened and measured on the chat page and the popout, on a phone and on a desktop.
import { expect, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/chat-frame.html';
const HEIGHT = 900;
const WIDTHS = [360, 390, 1280] as const;
const LOCALES = ['en', 'nl'] as const;
const PATHS = ['/app/chat', '/popout/chat'] as const;

async function openPeople(page: Page, locale: string, width: number, query: string): Promise<void> {
  await page.addInitScript((chosen) => {
    localStorage.setItem('nnz.locale', chosen);
  }, locale);

  await page.setViewportSize({
    width,
    height: HEIGHT,
  });

  await page.goto(`${PAGE_URL}?${query}`, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });
  await page.locator('[data-chat-controls], [data-dock-header]').first().waitFor();

  const button = page.locator('[data-people-toggle]:visible');
  const more = page.locator('[data-chat-more]:visible, [data-dock-more]:visible');

  await expect(button.or(more).first()).toBeVisible();

  if (await button.count() === 0) {
    await more.first().click();
    await page.locator('[data-more-people]').click();
  } else {
    await button.click();
  }

  await page.locator('[data-people-panel] [data-person]').first().waitFor();
}

// What spills out of the panel sideways, and names that take more than one line.
function misfits(): string[] {
  const panel = document.querySelector<HTMLElement>('[data-people-panel]')!;
  const edge = panel.getBoundingClientRect();
  const parts = panel.querySelectorAll<HTMLElement>('[data-person], [data-people-group], input, p');

  return [...parts]
    .filter((part) => {
      const box = part.getBoundingClientRect();

      return box.left < edge.left - 1 || box.right > edge.right + 1 || box.right > innerWidth + 1;
    })
    .map((part) =>
      part.textContent?.trim() ?? part.tagName);
}

for (const path of PATHS) {
  for (const locale of LOCALES) {
    for (const width of WIDTHS) {
      test(`the list fits on ${path} at ${width} px in ${locale}`, async ({ page }) => {
        await openPeople(page, locale, width, `people=800&path=${path}`);

        await expect(page.locator('[data-people-panel] [data-people-group]').first())
          .toHaveAttribute('data-people-group', 'Streamer');

        // Polled: the sheet slides in, and every row is outside the screen until it has arrived.
        await expect.poll(() => page.evaluate(misfits)).toEqual([]);

        // A long name is cut, never wrapped: every row without pronouns is as high as the others.
        const heights = await page.locator('[data-people-panel] [data-person]').evaluateAll((rows) =>
          rows
            .filter((row) =>
              !row.textContent?.includes('they/them'))
            .map((row) =>
              row.getBoundingClientRect().height));

        expect(Math.max(...heights) - Math.min(...heights)).toBeLessThanOrEqual(1);
      });
    }
  }
}

for (const width of WIDTHS) {
  test(`search, a person, back and close work at ${width} px`, async ({ page }) => {
    await openPeople(page, 'en', width, 'people=800');

    const panel = page.locator('[data-people-panel]');

    await panel.locator('input').fill('sample_799');
    await expect(panel.locator('[data-person]')).toHaveCount(1);
    await panel.locator('[data-person] button').click();
    await expect(page.locator('[data-viewer-panel]')).toContainText('sample_799');

    await page.locator('[data-viewer-back]').click();
    await expect(panel.locator('[data-person]').first()).toBeVisible();

    await panel.locator('[data-drawer-close]').click();
    await expect(panel).toHaveCount(0);
  });

  test(`the viewers fold and open again at ${width} px`, async ({ page }) => {
    await openPeople(page, 'en', width, 'people=8');

    const panel = page.locator('[data-people-panel]');
    const names = panel.locator('[data-person]');

    await panel.locator('[data-people-fold]').scrollIntoViewIfNeeded();
    await expect(names).toHaveCount(8);
    await panel.locator('[data-people-fold]').click();
    await expect(names).toHaveCount(7);
    await panel.locator('[data-people-fold]').click();
    await expect(names).toHaveCount(8);
  });

  test(`a missing permission is named and can be fixed at ${width} px`, async ({ page }) => {
    await openPeople(page, 'nl', width, 'people=3&problem=MissingScope');

    const notice = page.locator('[data-people-panel] [data-people-problem]');

    await expect(page.locator('[data-people-panel] [data-people-platforms]')).toBeVisible();
    await expect.poll(() => page.evaluate(misfits)).toEqual([]);

    // The button goes under the text rather than squeezing it into one word a line.
    const text = await notice.locator('p').boundingBox();

    expect(text!.width).toBeGreaterThan(180);

    await notice.getByRole('button').click();
    const dialog = page.getByRole('dialog', { name: 'Geef de bot meer Twitch-rechten' });

    await dialog.getByText('Toon de namen van de Twitch-rechten').click();
    await expect(dialog).toContainText('moderator:read:chatters');
  });
}
