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

// Nothing in the chat page is cut, covered or misaligned: each test measures the rectangles of one edge, on the
// crowded sample chat, in Dutch (the longer words).
import { expect, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/chat-composer.html';
const WIDTHS = [360, 390, 768, 1280] as const;
const NARROW = [360, 390] as const;
const WIDE = [768, 1280] as const;
const VIEWER = '?crowd&chat=viewer&path=/me/crumb_tv/chat';

async function open(page: Page, width: number, query = '?crowd'): Promise<void> {
  await page.addInitScript(() => {
    localStorage.setItem('nnz.locale', 'nl');
  });

  await page.setViewportSize({ width, height: 844 });
  await page.goto(`${PAGE_URL}${query}`, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });
  await page.locator('[data-line-id]').first().waitFor();
  await page.locator('[data-composer]').waitFor();
  await page.evaluate(() => document.fonts.ready);
}

// The words another part covers: every text rectangle of the feed that `selector` lies over.
function coveredWords(selector: string): string[] {
  const cover = [...document.querySelectorAll<HTMLElement>(selector)].find((part) =>
    getComputedStyle(part).visibility === 'visible' && part.getBoundingClientRect().height > 0);

  if (!cover)
    return [`${selector} is not open`];

  const box = cover.getBoundingClientRect();
  const feed = document.querySelector('[data-virtual-scroll]')!;
  const room = feed.getBoundingClientRect();
  const walker = document.createTreeWalker(feed, NodeFilter.SHOW_TEXT);
  const covered: string[] = [];

  while (walker.nextNode()) {
    const text = walker.currentNode;

    if (cover.contains(text) || text.parentElement?.closest('.sr-only')) continue;

    const range = document.createRange();

    range.selectNodeContents(text);

    const hit = [...range.getClientRects()].some((part) =>
      part.width > 1 &&
      Math.min(part.bottom, room.bottom) > box.top + 1 &&
      Math.max(part.top, room.top) < box.bottom - 1 &&
      part.right > box.left + 1 && part.left < box.right - 1);

    if (hit) {
      covered.push(text.textContent!.trim().slice(0, 40));
    }
  }

  return covered;
}

// The parts whose content is wider than they are, so an ellipsis or an edge cuts it.
function cutParts(selector: string): string[] {
  return [...document.querySelectorAll<HTMLElement>(selector)]
    .filter((part) =>
      part.clientWidth > 0 && part.scrollWidth > part.clientWidth)
    .map((part) =>
      `${part.textContent!.trim()}: ${part.scrollWidth}px in ${part.clientWidth}px`);
}

function iconSizes(selector: string): number[] {
  const sizes = [...document.querySelectorAll(selector)].map((icon) =>
    icon.getBoundingClientRect().width);

  return [...new Set(sizes)];
}

// The parts of the chat that lie on its red alarm frame, and the frame itself when it is thinner than 2px.
function partsOnFrame(): string[] {
  const card = document.querySelector<HTMLElement>('[data-slot="panel-card"]:has([data-chat-alarm])')!;
  const style = getComputedStyle(card);
  const outline = style.outlineStyle === 'none'
    ? 0
    : Number.parseFloat(style.outlineWidth);
  const frame = Math.max(Number.parseFloat(style.borderLeftWidth), outline);
  const box = card.getBoundingClientRect();
  const parts = [...card.querySelectorAll<HTMLElement>('[data-line-id], [data-slot="panel-card-footer"]')];

  const onFrame = parts
    .filter((part) => {
      const { left, right } = part.getBoundingClientRect();

      return left < box.left + frame - 0.5 || right > box.right - frame + 0.5;
    })
    .map((part) => part.dataset.lineId ?? 'message box');

  return frame < 2
    ? [`frame of ${frame}px`, ...onFrame]
    : onFrame;
}

for (const width of WIDTHS) {
  test(`chat ${width}px in shield mode: nothing lies on the alarm frame`, async ({ page }) => {
    await open(page, width, '?crowd&shield');
    await page.locator('[data-chat-alarm]').waitFor();

    expect(await page.evaluate(partsOnFrame)).toEqual([]);
  });
}

for (const width of WIDE) {
  test(`chat ${width}px with a mouse: no message tray covers a word`, async ({ page }) => {
    await open(page, width);

    // By id: the list draws other rows while it scrolls, so a position does not stay on its line.
    const ids = await page.locator('[data-line-id]:has([data-tray])').evaluateAll((lines) =>
      lines.slice(-5).map((line) =>
        line.getAttribute('data-line-id')));

    expect(ids).toHaveLength(5);

    for (const id of ids.reverse()) {
      const line = page.locator(`[data-line-id="${id}"]`);

      await line.scrollIntoViewIfNeeded();
      await line.hover();
      await expect(line.locator('[data-tray]')).toBeVisible();
      await expect.poll(() => page.evaluate(coveredWords, '[data-tray]')).toEqual([]);
    }

    expect(await page.locator('[data-tray]').last().evaluate((tray) =>
      [...new Set([...tray.querySelectorAll('svg')].map((icon) =>
        icon.getBoundingClientRect().width))])).toEqual([20]);
  });
}

for (const width of WIDTHS) {
  test(`chat ${width}px: the suggestion list covers no chat line`, async ({ page }) => {
    await open(page, width);
    await page.locator('[data-composer]').pressSequentially('/ti');
    await page.locator('[data-suggestions]').waitFor();

    await expect.poll(() => page.evaluate(coveredWords, '[data-suggestions]')).toEqual([]);
  });

  test(`chat ${width}px: no line is cut under the header`, async ({ page }) => {
    await open(page, width);

    const cut = () => {
      const feed = document.querySelector('[data-virtual-scroll]')!;
      const { top, height } = feed.getBoundingClientRect();

      // A long message that fills a third of the view stays: without it the view would be mostly empty.
      return [...feed.querySelectorAll<HTMLElement>('[role="listitem"]')]
        .filter((row) => {
          const box = row.getBoundingClientRect();
          const visible = box.bottom - top;
          const shown = Number(getComputedStyle(row).opacity) > 0;

          return shown && box.top < top - 1 && visible > 1 && visible < height / 3;
        })
        .map((row) => row.textContent!.trim().slice(0, 40));
    };

    await expect.poll(() => page.evaluate(cut)).toEqual([]);
  });

  test(`chat ${width}px: no message ends with one or two words alone on a line`, async ({ page }) => {
    await open(page, width);

    const lonely = await page.evaluate(() =>
      [...document.querySelectorAll('[data-line-id] p')].flatMap((message) => {
        const text = message.textContent!.trimEnd();
        const words = text.split(/\s+/u);
        const walker = document.createTreeWalker(message, NodeFilter.SHOW_TEXT);
        const tops: number[] = [];

        while (walker.nextNode()) {
          for (const found of walker.currentNode.textContent!.matchAll(/\S+/gu)) {
            const range = document.createRange();

            range.setStart(walker.currentNode, found.index);
            range.setEnd(walker.currentNode, found.index + found[0].length);
            tops.push(range.getClientRects()[0]?.top ?? 0);
          }
        }

        const last = tops.at(-1)!;
        const onLast = tops.filter((top) =>
          Math.abs(top - last) < 8).length;

        return words.length > 5 && onLast < 3
          ? [words.slice(-4).join(' ')]
          : [];
      }));

    expect([...new Set(lonely)]).toEqual([]);
  });

  test(`chat ${width}px: the message box shows whole lines of a long text`, async ({ page }) => {
    await open(page, width);
    await page.locator('[data-composer]').fill('een lang bericht '.repeat(40));

    const cut = await page.locator('[data-composer]').evaluate((box) => {
      const style = getComputedStyle(box);
      const padding = Number.parseFloat(style.paddingTop) + Number.parseFloat(style.paddingBottom);

      return (box.clientHeight - padding) % Number.parseFloat(style.lineHeight);
    });

    expect(cut).toBe(0);
  });

  test(`chat ${width}px: emote and inbox icons have the toolbar size`, async ({ page }) => {
    await open(page, width);

    expect(await page.evaluate(iconSizes, '[data-emote-picker] svg, [data-error-inbox] svg')).toEqual([20]);
  });

  test(`chat ${width}px: a command keeps a space after its name`, async ({ page }) => {
    await open(page, width);

    const line = page.locator('[data-command-line] p').first();

    await expect(line).toContainText('!sr https://');
  });

  test(`viewer chat ${width}px: the message box is in the window under the newest line`, async ({ page }) => {
    await open(page, width, VIEWER);

    await expect.poll(() => page.evaluate(() =>
      document.documentElement.scrollHeight - window.innerHeight)).toBe(0);

    await expect(page.locator('[data-line-id]').last()).toBeInViewport({ ratio: 1 });
    await expect(page.locator('[data-composer]')).toBeInViewport({ ratio: 1 });
  });

  test(`viewer chat ${width}px: the top bar stays inside and its parts do not touch`, async ({ page }) => {
    await open(page, width, VIEWER);

    const faults = await page.evaluate(() => {
      const bar = document.querySelector('header')!;
      const parts = [...bar.querySelectorAll<HTMLElement>(':scope img, :scope > span > svg, :scope a, :scope button')]
        .map((part) => part.getBoundingClientRect())
        .filter((box) => box.width > 1)
        .sort((a, b) =>
          a.left - b.left);

      return parts.flatMap((box, at) => {
        const before = parts[at - 1];
        const found: string[] = [];

        if (box.right > document.documentElement.clientWidth) {
          found.push(`a part ends at ${box.right}`);
        }

        // A picture inside its own link shares the link's box.
        const beside = before && box.left >= before.left + 1 && box.right > before.right;

        if (beside && box.left - before.right < 7) {
          found.push(`a gap of ${box.left - before.right}px`);
        }

        return found;
      });
    });

    expect(faults).toEqual([]);
  });
}

for (const width of WIDTHS) {
  test(`chat ${width}px with a mouse: the emote picker shows its last category and its whole hint`, async ({ page }) => {
    await open(page, width);
    await page.locator('[data-emote-picker]').click();
    await page.locator('[data-picker-jump]').last().waitFor();

    expect(await page.evaluate(cutParts, '[data-picker-preview] > span')).toEqual([]);

    // At rest no category is half shown, and scrolled to the end the last one is whole.
    for (const end of [false, true]) {
      const cut = () =>
        page.locator('[data-picker-rail] nav').evaluate((nav, toEnd) => {
          nav.scrollTop = toEnd
            ? nav.scrollHeight
            : 0;

          const room = nav.getBoundingClientRect();
          const icons = [...nav.children].map((icon) =>
            icon.getBoundingClientRect());
          const half = icons.filter((icon) =>
            icon.top < room.bottom - 1 && icon.bottom > room.bottom + 1);

          return half.length + (toEnd && icons.at(-1)!.bottom > room.bottom + 1
            ? 1
            : 0);
        }, end);

      expect(await cut()).toBe(0);
    }
  });
}

test('chat 1280px: the More button has the border of its siblings', async ({ page }) => {
  await open(page, 1280);

  const edges = await page.locator('[data-chat-controls] button:visible').evaluateAll((buttons) =>
    [...new Set(buttons.filter((button) => !button.closest('[data-slot="search-field"]')).map((button) =>
      getComputedStyle(button).borderColor))]);

  expect(edges).toHaveLength(1);
});

test('chat 1280px dark: the chosen suggestion stands out from the list', async ({ page }) => {
  await open(page, 1280);
  await page.locator('[data-composer]').pressSequentially('/ti');

  const chosen = page.locator('[data-suggestion][aria-selected="true"]');

  await chosen.waitFor();

  const lightness = await chosen.evaluate((row) => {
    const canvas = document.createElement('canvas').getContext('2d')!;

    return [row, row.parentElement!].map((part) => {
      canvas.fillStyle = getComputedStyle(part).backgroundColor;
      canvas.fillRect(0, 0, 1, 1);

      return canvas.getImageData(0, 0, 1, 1).data[0]!;
    });
  });

  expect(Math.abs(lightness[0]! - lightness[1]!)).toBeGreaterThan(24);
});

test('chat 1280px nl: the help of a slash command is Dutch', async ({ page }) => {
  await open(page, 1280);
  await page.locator('[data-composer]').pressSequentially('/timeo');

  await expect(page.locator('[data-suggestion="/timeout"]')).toContainText('<gebruiker> [seconden] [reden]');
});

// Runs in the page: the text of the line a finger touches where the top edge hides one.
function lineUnderHiddenPlace(): string {
  const feed = document.querySelector('[data-virtual-scroll]')!;
  const { top } = feed.getBoundingClientRect();
  const hidden = [...feed.querySelectorAll('[role="listitem"]')].find((row) =>
    getComputedStyle(row).opacity === '0' && row.getBoundingClientRect().bottom > top + 8);

  if (!hidden) {
    const left = feed.scrollHeight - feed.clientHeight - feed.scrollTop;
    const lines = [...feed.querySelectorAll('[role="listitem"]')].map((row) => {
      const box = row.getBoundingClientRect();

      return `${Math.round(box.top - top)}+${Math.round(box.height)}`;
    });

    return `no line is hidden: view ${feed.clientHeight}, ${left} from the end, lines ${lines.join(' ')}`;
  }

  const finger = (top + hidden.getBoundingClientRect().bottom) / 2;

  return document.elementFromPoint(260, finger)?.closest('[data-line-id]')?.textContent ?? '';
}

// Runs in the page: how much lower the window gets to put the top edge in the middle of a short line.
function pixelsToMiddleOfLine(): number {
  const feed = document.querySelector('[data-virtual-scroll]')!;
  const { top } = feed.getBoundingClientRect();
  const middles = [...feed.querySelectorAll('[role="listitem"]')]
    .map((row) => row.getBoundingClientRect())
    .filter((box) => box.height < feed.clientHeight / 5)
    .map((box) => Math.round(box.top + box.height / 2 - top))
    .filter((middle) => middle > 0);

  return Math.min(...middles);
}

// The list measures its rows in one frame and draws them in the next.
async function resizeWindow(page: Page, height: number): Promise<void> {
  await page.setViewportSize({ width: 390, height });

  await page.evaluate(() => new Promise((done) => {
    requestAnimationFrame(() => requestAnimationFrame(done));
  }));
}

// The height of a line differs per font, so the lines on screen decide the height of the window.
async function putEdgeInLine(page: Page): Promise<void> {
  await resizeWindow(page, 844);
  await resizeWindow(page, 844 - await page.evaluate(pixelsToMiddleOfLine));
}

test.describe('on a touch phone', () => {
  test.use({
    hasTouch: true,
    isMobile: true,
  });

  // The list hides the line its top edge cuts: a tap there opened the menu, with Ban, of a message nobody sees.
  test('chat 390px: a finger on the place of a hidden line touches no line', async ({ page }) => {
    await open(page, 390);

    // The list hides the line a few frames after the resize, so each try resizes once and then waits.
    await expect(async () => {
      await putEdgeInLine(page);
      await expect.poll(() => page.evaluate(lineUnderHiddenPlace), { timeout: 2000 }).toBe('');
    }).toPass({ timeout: 20_000 });
  });

  for (const width of NARROW) {
    test(`chat ${width}px: the feed opens at its newest line`, async ({ page }) => {
      await open(page, width);

      // The rows are measured after the first scroll, so the end moves once more.
      await expect.poll(() => page.locator('[data-virtual-scroll]').evaluate((feed) =>
        feed.scrollHeight - feed.clientHeight - feed.scrollTop)).toBeLessThan(8);
    });

    // The lengths open from the menu, so they may not come up under the finger that pressed "time out" either.
    test(`chat ${width}px: the time-out lengths open inside the window and time nobody out`, async ({ page }) => {
      await open(page, width);
      await page.locator('[data-line-id]:has([data-line-menu]) p').last().tap({ position: { x: width / 2, y: 12 } });
      await page.locator('[data-line-action="timeout"]').tap();

      const lengths = page.locator('[data-slot="dropdown-menu-sub-content"]');

      await expect(lengths).toBeVisible();

      await expect.poll(() => lengths.evaluate((menu) => {
        const box = menu.getBoundingClientRect();
        const wide = box.left >= 0 && box.right <= innerWidth;
        const high = box.top >= 0 && box.bottom <= innerHeight;

        return wide && high;
      })).toBe(true);
    });

    test(`chat ${width}px: the bottom bar cuts no label`, async ({ page }) => {
      await open(page, width);
      await expect(page.locator('[data-slot="bottom-bar"]')).toContainText('Commando');

      expect(await page.evaluate(cutParts, '[data-slot="bottom-bar"] span')).toEqual([]);
    });

    test(`viewer chat ${width}px: the connection line is whole`, async ({ page }) => {
      await open(page, width, VIEWER);
      await page.locator('[data-status-text]').waitFor();

      expect(await page.evaluate(cutParts, '[data-status-text]')).toEqual([]);
    });

    test(`chat ${width}px: the emote tray shows its last category whole`, async ({ page }) => {
      await open(page, width);
      await page.locator('[data-emote-picker]').tap();

      const rail = page.locator('[data-picker-rail] nav');

      await rail.waitFor();

      const cut = await rail.evaluate((nav) => {
        nav.scrollLeft = nav.scrollWidth;

        const last = nav.lastElementChild!.getBoundingClientRect();
        const room = nav.getBoundingClientRect();

        return Math.max(last.right - room.right, room.left - last.left);
      });

      expect(cut).toBeLessThan(1);
    });
  }
});
