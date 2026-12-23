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

// Stoney, 2026-12-23, on the live chat page: "You do not see the off-centered icons? You don't see the button
// wrapping?" The page is measured in the real dashboard frame, in both languages.
import { expect, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/chat-frame.html';
const HEIGHT = 900;
const WIDTHS = [360, 390, 768, 1024, 1280, 1920] as const;
const LOCALES = ['en', 'nl'] as const;

async function openChat(page: Page, locale: string, width: number): Promise<void> {
  await page.addInitScript((chosen) => {
    localStorage.setItem('nnz.locale', chosen);
  }, locale);

  await page.setViewportSize({
    width,
    height: HEIGHT,
  });

  await page.goto(PAGE_URL, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });
  // Text in the box, or the send button is disabled and takes no pointer at all.
  await page.locator('[data-composer]').fill('hello');
}

// Icon-only buttons of the toolbar whose icon is off the middle or not 20px, as "name: left/right top/bottom size".
function crookedIcons(): string[] {
  const buttons = document.querySelectorAll<HTMLElement>('[data-slot="page-bar"] button');

  return [...buttons].flatMap((button) => {
    const icon = button.querySelector('svg');
    const box = button.getBoundingClientRect();

    if (icon === null || box.width === 0 || box.width > 44)
      return [];

    const art = icon.getBoundingClientRect();
    const left = art.left - box.left;
    const right = box.right - art.right;
    const top = art.top - box.top;
    const bottom = box.bottom - art.bottom;
    const centered = Math.abs(left - right) <= 1 && Math.abs(top - bottom) <= 1;
    const name = button.getAttribute('aria-label') ?? '';

    return centered && art.width === 20
      ? []
      : [`${name}: ${left}/${right} ${top}/${bottom} ${art.width}`];
  });
}

// The search placeholder against the box the browser draws it in. That box sits in the input's own shadow
// tree and is narrower than the input when room is kept for the clear button.
async function cutPlaceholder(page: Page): Promise<string[]> {
  const session = await page.context().newCDPSession(page);
  const { root } = await session.send('DOM.getDocument');

  const { nodeId } = await session.send('DOM.querySelector', {
    nodeId: root.nodeId,
    selector: '[data-chat-controls] input',
  });

  const { node } = await session.send('DOM.describeNode', {
    nodeId,
    depth: -1,
    pierce: true,
  });

  const box = node.shadowRoots?.[0]?.children?.find((child) =>
    child.attributes?.includes('-webkit-input-placeholder'));

  const words = box?.children?.[0];

  if (!box || !words)
    return ['the placeholder was not found'];

  const room = await session.send('DOM.getBoxModel', { backendNodeId: box.backendNodeId });
  const text = await session.send('DOM.getBoxModel', { backendNodeId: words.backendNodeId });

  await session.detach();

  return text.model.width > room.model.width
    ? [`placeholder needs ${text.model.width}px and has ${room.model.width}px`]
    : [];
}

// What breaks the one toolbar row: its height or a cut label.
function toolbarFaults(): string[] {
  const row = document.querySelector<HTMLElement>('[data-chat-controls]')!;
  const faults: string[] = [];

  if (row.getBoundingClientRect().height > 44) {
    faults.push(`row is ${row.getBoundingClientRect().height}px tall`);
  }

  if (row.scrollWidth > row.clientWidth) {
    faults.push(`row is ${row.scrollWidth - row.clientWidth}px too wide`);
  }

  return faults;
}

// The parts of the message box another element covers or that sit off the screen.
function coveredComposer(): string[] {
  const parts = {
    box: '[data-composer]',
    send: 'form:has([data-composer]) button[type="submit"]',
  } as const satisfies Record<string, string>;

  return Object.entries(parts).flatMap(([part, selector]) => {
    const element = document.querySelector<HTMLElement>(selector)!;
    const box = element.getBoundingClientRect();
    const x = box.left + box.width / 2;
    const clear = [box.top + 1, box.bottom - 1].every((y) =>
      element.contains(document.elementFromPoint(x, y)));

    return clear
      ? []
      : [`${part} at ${box.top}-${box.bottom} of ${innerHeight}`];
  });
}

for (const locale of LOCALES) {
  for (const width of WIDTHS) {
    test(`chat ${locale} ${width}px: square icons, one toolbar row, a free message box`, async ({ page }) => {
      await openChat(page, locale, width);

      await expect.poll(() => page.evaluate(crookedIcons)).toEqual([]);
      await expect.poll(() => page.evaluate(toolbarFaults)).toEqual([]);
      await expect.poll(() => cutPlaceholder(page)).toEqual([]);
      await expect.poll(() => page.evaluate(coveredComposer)).toEqual([]);
    });
  }

  test(`chat ${locale} made narrow from 1280px to 390px keeps the message box free`, async ({ page }) => {
    await openChat(page, locale, 1280);

    await page.setViewportSize({
      width: 390,
      height: HEIGHT,
    });

    await expect.poll(() => page.evaluate(toolbarFaults)).toEqual([]);
    await expect.poll(() => page.evaluate(coveredComposer)).toEqual([]);
  });
}
