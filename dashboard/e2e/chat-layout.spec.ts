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

  const icons = [...row.querySelectorAll<SVGElement>('button svg')].map((icon) =>
    icon.getBoundingClientRect().width).filter((size) =>
    size > 0);

  if (icons.some((size) =>
    size !== 20)) {
    faults.push(`icon sizes ${icons.join(', ')}`);
  }

  const feed = document.querySelector<HTMLElement>('[data-virtual-scroll]');

  if (!feed)
    return ['the feed is not drawn yet'];

  const start = row.getBoundingClientRect().left;
  const card = feed.closest<HTMLElement>('[data-slot="panel-card"]')!.getBoundingClientRect().left;
  const search = row.querySelector<HTMLElement>('input')!.closest<HTMLElement>('[data-slot="search-field"]')!;
  const lead = search.getBoundingClientRect().left;

  // A phone draws the card edge to edge, so there the row keeps the page's own inset.
  if (innerWidth >= 768 && (Math.abs(start - card) > 1 || Math.abs(lead - card) > 1)) {
    faults.push(`row starts at ${start}, search at ${lead}, feed card at ${card}`);
  }

  return faults;
}

// The header buttons whose content is nearer one side than the other.
function unevenHeader(): string[] {
  const button = document.querySelector<HTMLElement>('[data-error-inbox]');

  if (!button || button.getBoundingClientRect().width === 0)
    return [];

  const box = button.getBoundingClientRect();
  const parts = [...button.children].map((child) =>
    child.getBoundingClientRect());
  const left = parts[0]!.left - box.left;
  const right = box.right - parts.at(-1)!.right;

  return Math.abs(left - right) <= 1
    ? []
    : [`inbox button: ${left}px left, ${right}px right, ${parts.length} parts`];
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

// What is wrong with the open message tray of one line: a missing button, a second row, a part outside the
// feed, or message text underneath it.
function trayFaults(words: string): string[] {
  const feed = document.querySelector<HTMLElement>('[data-virtual-scroll]')!;
  const lines = [...document.querySelectorAll<HTMLElement>('[data-line-id]')];
  const line = lines.find((row) =>
    row.textContent?.includes(words))!;
  const tray = line.querySelector<HTMLElement>('[data-tray]')!;
  const edge = tray.getBoundingClientRect();
  const room = feed.getBoundingClientRect();
  const buttons = [...tray.querySelectorAll<HTMLElement>('button')].map((button) =>
    button.getBoundingClientRect());
  const centers = buttons.map((box) =>
    Math.round(box.top + box.height / 2));
  const faults: string[] = [];

  if (buttons.length !== 5) {
    faults.push(`${buttons.length} buttons`);
  }

  if (Math.max(...centers) - Math.min(...centers) > 1) {
    faults.push(`button centers at ${centers.join(', ')}`);
  }

  // Without a flex row the buttons only share a line by chance of their text baseline.
  const display = getComputedStyle(tray).display;

  if (display !== 'flex') {
    faults.push(`the tray is display: ${display}`);
  }

  const outside = buttons.some((box) =>
    box.left < room.left || box.right > room.right ||
    box.top < room.top || box.bottom > room.bottom);

  if (outside) {
    faults.push('a button is outside the feed');
  }

  for (const paragraph of feed.querySelectorAll('[data-line-id] p')) {
    const range = document.createRange();

    range.selectNodeContents(paragraph);

    const covered = [...range.getClientRects()].some((text) =>
      text.left < edge.right - 1 && text.right > edge.left + 1 &&
      text.top < edge.bottom - 4 && text.bottom > edge.top + 4);

    if (covered) {
      faults.push(`covers "${paragraph.textContent?.trim().slice(-30)}"`);
    }
  }

  return faults;
}

for (const width of [390, 1280]) {
  test(`chat ${width}px: the moderator tray is one row inside the feed`, async ({ page }) => {
    await openChat(page, 'nl', width);

    const words = 'that last build';

    await page.locator('[data-line-id]', { hasText: words }).hover();

    await expect.poll(() => page.evaluate(trayFaults, words)).toEqual([]);
  });
}

for (const locale of LOCALES) {
  for (const width of WIDTHS) {
    test(`chat ${locale} ${width}px: square icons, one toolbar row, a free message box`, async ({ page }) => {
      await openChat(page, locale, width);

      await expect.poll(() => page.evaluate(crookedIcons)).toEqual([]);
      await expect.poll(() => page.evaluate(toolbarFaults)).toEqual([]);
      await expect.poll(() => cutPlaceholder(page)).toEqual([]);
      await expect.poll(() => page.evaluate(unevenHeader)).toEqual([]);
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
