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
import { expect, type Locator, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/chat-frame.html';
const HEIGHT = 900;
const WIDTHS = [360, 390, 768, 1024, 1280, 1920] as const;
const LOCALES = ['en', 'nl'] as const;

async function openChat(page: Page, locale: string, width: number, height = HEIGHT, query = ''): Promise<void> {
  await page.addInitScript((chosen) => {
    localStorage.setItem('nnz.locale', chosen);
  }, locale);

  await page.setViewportSize({
    width,
    height,
  });

  await page.goto(`${PAGE_URL}${query}`, { timeout: 300_000 });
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
function trayFaults([words, expected]: readonly [string, number]): string[] {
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

  if (buttons.length !== expected) {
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

  // The words themselves: the box of the name row runs under the tray, its letters do not.
  const walker = document.createTreeWalker(feed, NodeFilter.SHOW_TEXT);

  while (walker.nextNode()) {
    const words = walker.currentNode;

    if (tray.contains(words) || !words.parentElement?.closest('[data-line-id] p')) continue;

    const range = document.createRange();

    range.selectNodeContents(words);

    const covered = [...range.getClientRects()].some((text) =>
      text.left < edge.right - 1 && text.right > edge.left + 1 &&
      text.top < edge.bottom - 1 && text.bottom > edge.top + 1);

    if (covered) {
      faults.push(`covers "${words.textContent?.trim().slice(-30)}"`);
    }
  }

  return faults;
}

// Where every line of the feed sits, as "top+height".
function linePlaces(): string[] {
  return [...document.querySelectorAll('[data-line-id]')].map((line) => {
    const box = line.getBoundingClientRect();

    return `${box.top}+${box.height}`;
  });
}

const LINE_MENU = '[data-slot="dropdown-menu-content"]';

// Stoney 2026-12-23, on his phone: "never direct under my finger". What is wrong with the open menu of one line: it
// lies over the pressed row, it leaves the window, or a choice has no words.
function menuFaults(words: string): string[] {
  const menu = document.querySelector<HTMLElement>('[data-slot="dropdown-menu-content"]');

  if (!menu)
    return ['the menu is closed'];

  const row = [...document.querySelectorAll<HTMLElement>('[data-line-id]')]
    .find((line) => line.textContent?.includes(words))!
    .getBoundingClientRect();
  const box = menu.getBoundingClientRect();
  const choices = [...menu.querySelectorAll<HTMLElement>('[data-line-action]')];
  const faults: string[] = [];

  if (box.bottom > row.top && box.top < row.bottom) {
    faults.push(`menu at ${box.top}-${box.bottom}, row at ${row.top}-${row.bottom}`);
  }

  if (box.top < 0 || box.left < 0 || box.right > innerWidth || box.bottom > innerHeight) {
    faults.push(`menu at ${box.left},${box.top} to ${box.right},${box.bottom}`);
  }

  if (choices.length !== 6) {
    faults.push(`${choices.length} choices`);
  }

  if (choices.some((choice) => !choice.textContent?.trim())) {
    faults.push('a choice has no words');
  }

  return faults;
}

// A menu under the mouse opens at its button: 4px below or above it, ending at its right edge, whole in the window.
async function expectMenuAt(page: Page, trigger: Locator) {
  const menu = page.locator(LINE_MENU);
  const button = (await trigger.boundingBox())!;

  await expect.poll(async () => {
    const box = (await menu.boundingBox())!;
    const below = box.y - button.y - button.height;
    const above = button.y - box.y - box.height;
    const right = box.x + box.width - button.x - button.width;

    return [Math.round(Math.max(below, above)), Math.round(Math.abs(right))];
  }).toEqual([4, 0]);
}

const TRAY_LINE = 'that last build';

test('chat 1280px with a mouse: the moderator tray is one row inside the feed, over no text', async ({ page }) => {
  await openChat(page, 'nl', 1280);
  await page.locator('[data-line-id]', { hasText: TRAY_LINE }).hover();

  await expect.poll(() => page.evaluate(trayFaults, [TRAY_LINE, 5] as const)).toEqual([]);
});

// Stoney 2026-12-24: "why did you change desktop? it has room and hover abilities?"
test('chat 1280px with a mouse and tight rows: the tray keeps all its buttons, over no text', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('nnz.chat.display', JSON.stringify({ spacing: 'tight' }));
  });

  await openChat(page, 'nl', 1280);
  await page.locator('[data-line-id]', { hasText: TRAY_LINE }).hover();

  await expect.poll(() => page.evaluate(trayFaults, [TRAY_LINE, 5] as const)).toEqual([]);
});

// The clock opened its lengths off the screen: the tooltip around the button took the menu's place.
test('chat 1280px with a mouse: the time-out lengths open right at the clock button', async ({ page }) => {
  await openChat(page, 'nl', 1280);

  const line = page.locator('[data-line-id]', { hasText: TRAY_LINE });
  const clock = line.locator('[data-line-action="timeout"]');

  await line.hover();
  await clock.click();
  await expectMenuAt(page, clock);
  await expect(page.locator(LINE_MENU)).toBeInViewport({ ratio: 1 });
});

// The narrow feed has room for two: Reply, and More for the rest.
test('chat 390px with a mouse: hover shows Reply and More, and More opens the menu', async ({ page }) => {
  await openChat(page, 'nl', 390);

  const line = page.locator('[data-line-id]', { hasText: TRAY_LINE });

  await line.hover();
  await expect.poll(() => page.evaluate(trayFaults, [TRAY_LINE, 2] as const)).toEqual([]);

  const more = line.locator('[data-line-more]');

  await more.click();
  await expectMenuAt(page, more);
  await expect(page.locator(LINE_MENU)).toBeInViewport({ ratio: 1 });
  await expect(page.locator(LINE_MENU).locator('[data-line-action]')).toHaveCount(6);
});

// The feed hides the line its top edge cuts. A feed with room to spare cuts none, so every message must show.
for (const width of WIDTHS) {
  test(`chat ${width}px: a feed that is not full hides no message`, async ({ page }) => {
    await openChat(page, 'nl', width, HEIGHT, '?picture=none');
    await expect(page.locator('[data-line-id]').first()).toBeVisible();

    await expect.poll(() => page.locator('[data-virtual-scroll]').evaluate((feed) => ({
      full: feed.scrollHeight > feed.clientHeight,
      hidden: [...feed.querySelectorAll('[role="listitem"]')].filter((row) =>
        getComputedStyle(row).opacity === '0').length,
    }))).toEqual({
      full: false,
      hidden: 0,
    });
  });
}

// The OBS dock and the pop-out are this narrow: a line that grows under the pointer makes chat jump.
test('chat 390px with a mouse: hovering a line moves no line', async ({ page }) => {
  await openChat(page, 'nl', 390);

  const line = page.locator('[data-line-id]', { hasText: TRAY_LINE });

  await expect(line).toBeVisible();

  const before = await page.evaluate(linePlaces);

  await line.hover();

  await expect(line.locator('[data-tray]')).toBeVisible();
  expect(await page.evaluate(linePlaces)).toEqual(before);
});

test.describe('on a touch phone', () => {
  test.use({
    hasTouch: true,
    isMobile: true,
  });

  test('a tap on a line opens its menu clear of the finger', async ({ page }) => {
    await openChat(page, 'nl', 390);
    await page.getByText(TRAY_LINE).tap();

    await expect.poll(() => page.evaluate(menuFaults, TRAY_LINE)).toEqual([]);
  });

  // Stoney 2026-12-24: "forced above is also very bad, it should be aware of its own position".
  test('the menu opens below a press near the top and above a press near the bottom', async ({ page }) => {
    await openChat(page, 'nl', 390);

    const feed = (await page.locator('[data-virtual-scroll]').boundingBox())!;
    const lines = page.locator('[data-line-id]:has([data-line-menu]) p');
    const places = await lines.evaluateAll((words) =>
      words.map((word) => {
        const box = word.getBoundingClientRect();

        return box.top + box.height / 2;
      }));
    const seen = places.filter((y) =>
      y > feed.y + 8 && y < feed.y + feed.height - 8);
    const menu = page.locator(LINE_MENU);

    for (const y of [Math.min(...seen), Math.max(...seen)]) {
      await page.touchscreen.tap(feed.x + feed.width / 2, y);
      await expect(menu).toBeVisible();

      const box = (await menu.boundingBox())!;
      const above = y > page.viewportSize()!.height / 2;

      expect(above
        ? y - box.y - box.height
        : box.y - y).toBeGreaterThanOrEqual(28);

      expect(box.y).toBeGreaterThanOrEqual(0);
      expect(box.y + box.height).toBeLessThanOrEqual(page.viewportSize()!.height);

      await page.keyboard.press('Escape');
      await expect(menu).toHaveCount(0);
    }
  });

  test('a finger held on a line opens the same menu, and letting go presses nothing', async ({ page }) => {
    await openChat(page, 'nl', 390);

    const words = (await page.getByText(TRAY_LINE).boundingBox())!;
    const finger = await page.context().newCDPSession(page);

    await finger.send('Input.dispatchTouchEvent', {
      type: 'touchStart',
      touchPoints: [{ x: words.x + words.width / 2, y: words.y + words.height / 2 }],
    });

    await page.locator(LINE_MENU).waitFor();
    await finger.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });

    await expect.poll(() => page.evaluate(menuFaults, TRAY_LINE)).toEqual([]);
    await expect(page.getByRole('alertdialog')).toHaveCount(0);
  });

  test('a tap on the newest line opens its menu and keeps the feed at the bottom', async ({ page }) => {
    // Low enough that the sample chat overflows its feed.
    await openChat(page, 'nl', 390, 640);

    const newest = page.locator('[data-virtual-scroll] [data-line-id]').last();

    await expect.poll(() => page.evaluate(() => {
      const feed = document.querySelector<HTMLElement>('[data-virtual-scroll]')!;
      const over = feed.scrollHeight - feed.clientHeight;

      return over > 0 && over - feed.scrollTop <= 1;
    })).toBe(true);

    // The message itself: a tap near the name is snapped to the name, which is a button of its own.
    await newest.getByText('I found this stream').tap();

    await expect.poll(() => page.evaluate(menuFaults, 'I found this stream')).toEqual([]);

    expect(await page.locator('[data-virtual-scroll]').evaluate((feed) =>
      feed.scrollHeight - feed.clientHeight - feed.scrollTop)).toBeLessThanOrEqual(1);
  });

  test('a tap on a line the feed edge cuts opens its menu in the window', async ({ page }) => {
    await openChat(page, 'nl', 390, 640);

    // Past the list's 8px slack, so the list no longer holds the bottom by itself.
    await page.locator('[data-virtual-scroll]').evaluate((feed) => {
      feed.scrollTop = feed.scrollHeight - feed.clientHeight - 12;
    });

    // A tap at the point itself: a locator's tap would first scroll the line into view. The "Paused" label
    // lies over the middle of the line, so its end must stay free; the name at its start opens the profile.
    const words = (await page.getByText('I found this stream').boundingBox())!;
    const label = (await page.locator('[data-new-below]').boundingBox())!;
    const end = words.x + words.width - 24;

    expect(end).toBeGreaterThan(label.x + label.width);
    await page.touchscreen.tap(end, words.y + 12);

    await expect.poll(() => page.evaluate(menuFaults, 'I found this stream')).toEqual([]);
  });
});

// Stoney 2026-12-23, on his phone: "That's a bit too big lol, it should be a small thumbnail". Any shape of picture.
const PICTURES = {
  wide: [1200, 630],
  tall: [600, 1600],
} as const satisfies Record<string, readonly [number, number]>;

for (const [shape, [pictureWidth, pictureHeight]] of Object.entries(PICTURES)) {
  for (const width of [390, 1280]) {
    test(`chat ${width}px: a link with a ${shape} picture is one small row, its popup fits`, async ({ page }) => {
      const picture = `https://pictures.example/${shape}.svg`;

      await page.route(picture, (route) =>
        route.fulfill({
          contentType: 'image/svg+xml',
          body: `<svg xmlns="http://www.w3.org/2000/svg" width="${pictureWidth}" height="${pictureHeight}">` +
            '<rect width="100%" height="100%" fill="#d97706"/></svg>',
        }));

      await openChat(page, 'nl', width, HEIGHT, `?picture=${encodeURIComponent(picture)}`);

      const card = page.locator('[data-link-preview]');

      await expect(card.locator('img')).toBeVisible();

      const row = (await card.boundingBox())!;

      expect(row.height).toBeLessThanOrEqual(48);
      expect(row.x + row.width).toBeLessThanOrEqual(width);

      await card.click();

      // Both ways to open the page are on the screen, whatever the size of the picture.
      await expect(page.locator('[data-link-details-image]')).toBeInViewport({ ratio: 1 });
      await expect(page.locator('[data-link-open-tab]')).toBeInViewport({ ratio: 1 });
      await expect(page.locator('[data-link-open-window]')).toBeInViewport({ ratio: 1 });
    });
  }
}

// The free room behind every line of the message but the last, in whole pixels, next to the width of the word that
// follows it. A line with room for the next word wrapped too early.
function earlyWraps(): string[] {
  const words = document.querySelector<HTMLElement>('[data-line-id="only-line"] p')!;
  const row = words.closest('[data-line-id]')!;
  const inset = getComputedStyle(row).paddingRight;
  const right = row.getBoundingClientRect().right - Number.parseFloat(inset);
  const walker = document.createTreeWalker(words, NodeFilter.SHOW_TEXT);
  const boxes: { word: string; box: DOMRect }[] = [];

  while (walker.nextNode()) {
    const text = walker.currentNode;

    if (text.parentElement?.closest('[data-line-head]')) continue;

    const found = text.textContent!.matchAll(/\S+/g);

    for (const match of found) {
      const range = document.createRange();

      range.setStart(text, match.index);
      range.setEnd(text, match.index + match[0].length);

      boxes.push({ word: match[0], box: range.getBoundingClientRect() });
    }
  }

  return boxes.flatMap(({ word, box }, index) => {
    const before = boxes[index - 1]?.box;

    if (!before || box.top <= before.bottom - 4)
      return [];

    const space = 6;
    const room = right - before.right - space;

    return box.width < room
      ? [`"${word}": ${box.width}px wide, ${room}px free on the line above`]
      : [];
  });
}

const LONG_WORDS = 'Ok :3 if you ever wanna start back lmk on discord. I love/hate that game';

// Stoney 2026-12-24, on this message in his dock: "the wrapping is not good".
for (const rows of ['one', 'two']) {
  for (const width of [390, 427]) {
    test(`chat ${width}px with a mouse, ${rows} row layout: a message uses its full width`, async ({ page }) => {
      await page.addInitScript((layout) => {
        localStorage.setItem('nnz.chat.display', JSON.stringify({ rows: layout }));
      }, rows);

      const query = `?say=${encodeURIComponent(LONG_WORDS)}`;

      await openChat(page, 'en', width, HEIGHT, query);
      await page.locator('[data-line-id="only-line"]').hover();
      await expect(page.locator('[data-tray]')).toBeVisible();

      expect(await page.evaluate(earlyWraps)).toEqual([]);
      expect(await page.evaluate(trayFaults, [LONG_WORDS, 2] as const)).toEqual([]);
    });
  }
}

// Stoney 2026-12-24: "its adding a new line with the username and command when it can be placed in one line".
for (const locale of LOCALES) {
  for (const width of [390, 1280]) {
    test(`chat ${locale} ${width}px: a song request is a message with its song under it`, async ({ page }) => {
      await openChat(page, locale, width, HEIGHT, '?song');
      const card = page.locator('[data-command-track] button');

      await expect(card).toBeInViewport({ ratio: 1 });
      await expect(page.locator('[data-command-line] [data-line-header]')).toHaveCount(0);
      await expect(page.locator('[data-command-line] p').first()).toContainText('!sr i hope you have');
    });
  }
}

const COVER = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1 1"><path fill="#7a5" d="M0 0h1v1H0z"/></svg>';

// The dock as Stoney has it: the person's picture at the left, the name over the message.
const LAYOUTS = [
  {
    over: 'time',
    height: 20,
    display: { timestamps: '24' },
  },
  {
    over: 'time',
    height: 20,
    display: { timestamps: '12' },
  },
  {
    over: '[data-avatar-placeholder]',
    height: 36,
    display: { rows: 'two', avatars: true },
  },
] as const;

// Where the cover is off: not at the left edge of the part above it, not under that part, or over the words.
function coverFaults([part, height]: readonly [string, number]): string[] {
  const line = document.querySelector('[data-command-line]')!;
  const box = (inside: string) =>
    line.querySelector(inside)!.getBoundingClientRect();
  const cover = box('[data-link-preview-image]');
  const above = box(part);
  const words = box('[data-link-preview-title]');
  const end = line.getBoundingClientRect().bottom;

  return [
    { fault: `left ${cover.left}, above ${above.left}`, wrong: Math.abs(cover.left - above.left) > 1 },
    { fault: `top ${cover.top}, above starts ${above.top}`, wrong: cover.top < above.top + height },
    { fault: `right ${cover.right}, words ${words.left}`, wrong: cover.right + 4 > words.left },
    { fault: `bottom ${cover.bottom}, line ${end}`, wrong: cover.bottom > end },
  ].filter((check) => check.wrong).map((check) => check.fault);
}

// Stoney 2026-12-24: "can you make the cover part of the left side? this fits nicely under the time" and
// "also brand them youtuve or spotify please".
for (const brand of ['spotify', 'youtube']) {
  for (const width of [390, 1280]) {
    for (const { over, height, display } of LAYOUTS) {
      const shown = JSON.stringify(display);

      test(`chat ${width}px, ${shown}: a ${brand} song has its cover at the left`, async ({ page }) => {
        await page.route('https://i.scdn.co/**', (route) =>
          route.fulfill({ contentType: 'image/svg+xml', body: COVER }));

        await page.addInitScript((saved) => {
          localStorage.setItem('nnz.chat.display', saved);
        }, shown);

        await openChat(page, 'en', width, HEIGHT, `?song=${brand}`);

        await expect(page.locator('[data-link-preview-image]')).toBeVisible();
        await expect(page.locator('[data-song-brand]')).toBeInViewport({ ratio: 1 });
        expect(await page.evaluate(coverFaults, [over, height] as const)).toEqual([]);
      });
    }
  }
}

// How far the newest line ends from the bottom of the feed, or the last line drawn when the newest is not there.
function endOfFeed(newest: string): string {
  const feed = document.querySelector('[data-virtual-scroll]')!;
  const line = feed.querySelector(`[data-key="${newest}"]`);
  const drawn = [...feed.querySelectorAll('[data-key]')].map((row) => row.getAttribute('data-key'));

  if (!line)
    return `no ${newest}, the last line drawn is ${drawn.at(-1)}`;

  const below = line.getBoundingClientRect().bottom - feed.getBoundingClientRect().bottom;

  return below > 1
    ? `${newest} ends ${Math.round(below)}px under the feed`
    : 'in view';
}

const say = (page: Page, count: number): Promise<void> =>
  page.evaluate((detail) => {
    dispatchEvent(new CustomEvent('nnz:lines', { detail }));
  }, count);

// Stoney 2026-12-24, live: "my autoscroll is broken". His chat held 500 lines, all it keeps.
for (const path of ['/app/chat', '/popout/chat']) {
  for (const width of [390, 1280]) {
    test(`${path} ${width}px: a full chat follows its newest line, and waits for a reader`, async ({ page }) => {
      await page.addInitScript(() => {
        localStorage.setItem('nnz.chat.display', '{"rows":"two","avatars":true}');
      });

      await openChat(page, 'en', width, HEIGHT, `?full&path=${path}`);
      await expect.poll(() => page.evaluate(endOfFeed, 'line-500')).toBe('in view');

      for (const newest of [501, 502, 503, 504, 505, 506, 507, 508]) {
        await say(page, 1);
        await expect.poll(() => page.evaluate(endOfFeed, `line-${newest}`)).toBe('in view');
      }

      await say(page, 12);
      await expect.poll(() => page.evaluate(endOfFeed, 'line-520')).toBe('in view');
      await expect(page.locator('[data-new-below]')).toHaveCount(0);

      await page.locator('[data-virtual-scroll]').hover();
      await page.mouse.wheel(0, -1500);
      await expect.poll(() => page.evaluate(endOfFeed, 'line-520')).not.toBe('in view');
      await expect(page.locator('[data-new-below]')).toHaveText('Paused');
      await say(page, 3);
      await expect(page.locator('[data-new-below]')).toHaveText('Paused · 3 new messages');

      await page.locator('[data-new-below]').click();
      await page.locator('[data-composer]').hover();
      await expect.poll(() => page.evaluate(endOfFeed, 'line-523')).toBe('in view');

      await say(page, 1);
      await expect.poll(() => page.evaluate(endOfFeed, 'line-524')).toBe('in view');
    });
  }
}

// Stoney 2026-12-24: "when it doesn't it doesn't tell me it stopped autoscrolling".
for (const locale of LOCALES) {
  for (const width of [360, 1280]) {
    test(`/popout/chat ${locale} ${width}px: a paused chat says so on one line`, async ({ page }) => {
      await openChat(page, locale, width, HEIGHT, '?full&path=/popout/chat');
      await expect.poll(() => page.evaluate(endOfFeed, 'line-500')).toBe('in view');
      await page.locator('[data-virtual-scroll]').hover();
      await page.mouse.wheel(0, -900);

      const label = page.locator('[data-new-below]');

      await expect(label).toBeInViewport({ ratio: 1 });
      await say(page, 12);
      await expect(label).toContainText('12');
      await expect(label).toBeInViewport({ ratio: 1 });

      const box = await label.boundingBox();

      expect(box?.height).toBeLessThan(48);
    });
  }
}

// The pop-out and the dock hold still while the pointer is over them, and go on when it leaves.
for (const width of [390, 1280]) {
  test(`/popout/chat ${width}px: a full chat goes on after the pointer was over it`, async ({ page }) => {
    await openChat(page, 'en', width, HEIGHT, '?full&path=/popout/chat');
    await expect.poll(() => page.evaluate(endOfFeed, 'line-500')).toBe('in view');

    await page.locator('[data-virtual-scroll]').hover();
    await say(page, 6);
    await page.locator('[data-composer]').hover();
    await expect.poll(() => page.evaluate(endOfFeed, 'line-506')).toBe('in view');

    await say(page, 1);
    await expect.poll(() => page.evaluate(endOfFeed, 'line-507')).toBe('in view');
  });
}

// Stoney 2026-12-24, on a refused YouTube link: "why is the request not parsed as a youtube og embed like spotify?"
for (const locale of LOCALES) {
  for (const width of [390, 1280]) {
    test(`chat ${locale} ${width}px: a refused song shows its card and the reason`, async ({ page }) => {
      await page.route('https://i.scdn.co/**', (route) =>
        route.fulfill({ contentType: 'image/svg+xml', body: COVER }));

      await page.addInitScript(() => {
        localStorage.setItem('nnz.chat.display', '{"rows":"two","avatars":true}');
      });

      await openChat(page, locale, width, HEIGHT, '?song=youtube&refused=TRACK_NOT_MUSIC');

      const line = page.locator('[data-command-refused]');

      await expect(line.locator('[data-command-refusal]')).toBeInViewport({ ratio: 1 });
      await expect(line.locator('[data-link-preview-image]')).toBeInViewport({ ratio: 1 });
      await expect(line.locator('[data-song-brand]')).toBeInViewport({ ratio: 1 });
      await expect(line).not.toContainText('https://');
      expect(await page.evaluate(coverFaults, ['[data-avatar-placeholder]', 36] as const)).toEqual([]);
    });
  }
}

// The facts of the open emote card that take more than one line, as "words: height".
function brokenFacts(): string[] {
  const facts = document.querySelectorAll<HTMLElement>('[data-asset-card] dt, [data-asset-card] dd');

  return [...facts].flatMap((fact) => {
    const words = document.createRange();

    words.selectNodeContents(fact);

    const tops = [...words.getClientRects()].map((line) =>
      Math.round(line.top));

    return Math.max(...tops) - Math.min(...tops) > 8
      ? [`${fact.innerText}: lines at ${tops.join(', ')}`]
      : [];
  });
}

// Stoney 2026-12-24, on the card of iamame1Cozy: "this should not be squeezed, this should be wide enough to fit".
// The name is as long as a Twitch name can be.
for (const locale of LOCALES) {
  for (const width of [390, 1280]) {
    test(`chat ${locale} ${width}px: the emote card is wide enough for a long channel name`, async ({ page }) => {
      await openChat(page, locale, width, HEIGHT, '?emoteOf=TheLongestTwitchName_1234');
      await page.locator('[data-virtual-scroll] [data-asset-trigger]').first().click();
      await expect(page.locator('[data-asset-card]')).toBeInViewport({ ratio: 1 });

      expect(await page.evaluate(brokenFacts)).toEqual([]);
    });
  }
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
