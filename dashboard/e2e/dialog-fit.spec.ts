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

// Every dialog and every pick list that a page opens fits a window of 500 high: it stays inside the window, and a
// dialog keeps its title and its last button (Save, Close or Cancel) in view. The pages hold sample data and no bot
// is behind them, so the walk may press New, Delete and the like. A press that opens no panel changes the page itself:
// then nothing may be covered, cut or squeezed that was not before (Stoney, 2026-12-27: the connect question lay over
// the Kick row on Home). DIALOG_FIT_SHOTS names a folder for the pictures.
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import process from 'node:process';
import { expect, type Page, test } from '@playwright/test';

import { pageSettled } from './page-settled';
import { HEADER_LIMIT, measurePhoneRules, type PhoneFinding } from './phone-width-rules';

const PAGE_URL = '/e2e/fixtures/phone-width.html';
const LOW = { width: 1280, height: 500 } as const;
const PHONE = { width: 390, height: 844 } as const;
const IN_PLACE_RULES = new Set<PhoneFinding['rule']>([
  'a-wider',
  'e-cut-control',
  'f-covered-text',
  'g-squeezed-text',
]);
const DIALOG = '[role="dialog"][data-state="open"], [role="alertdialog"][data-state="open"]';
// A button that says it opens a panel, or whose word opens one by habit.
const OPENING_WORD = '^(?:new|add|create|edit|rename|delete|remove|reset|import|invite|connect|start)\\b';
const MOST_PER_PAGE = 6;
// One walk over all pages took longer than its limit on GitHub, so the pages are dealt out over these parts, and
// each part can run on a machine of its own.
const PARTS = [0, 1, 2, 3, 4, 5] as const;
const shots = process.env.DIALOG_FIT_SHOTS;

test.describe.configure({ mode: 'parallel', retries: 1 });

// Where the buttons that may open something stand in the list of all buttons of the page.
function openersOf(source: string): number[] {
  const word = new RegExp(source, 'iu');

  return [...document.querySelectorAll<HTMLButtonElement>('main button')].flatMap((button, index) => {
    const name = (button.getAttribute('aria-label') ?? button.textContent).trim();
    const opens = button.getAttribute('aria-haspopup') === 'dialog' || word.test(name);

    return opens && button.checkVisibility() && !button.disabled
      ? [index]
      : [];
  });
}

// What a person cannot reach in the open dialog, in words; an empty list means that it fits.
function measure(selector: string): string[] {
  const dialog = [...document.querySelectorAll(selector)].at(-1);

  if (!dialog)
    return [];

  const inView = (item: Element): boolean => {
    const { top, bottom, height } = item.getBoundingClientRect();

    return height === 0 || (top >= -1 && bottom <= window.innerHeight + 1);
  };

  const faults: string[] = [];

  if (!inView(dialog)) {
    faults.push('the panel is taller than the window');
  }

  // A pick list scrolls as a whole; only a dialog has a fixed head and foot.
  if (dialog.matches('[data-slot="popover-content"]'))
    return faults;

  const title = dialog.querySelector('[data-slot$="-title"], h2');
  const last = [...dialog.querySelectorAll('button')].at(-1);

  if (title && !inView(title)) {
    faults.push('the title is out of view');
  }

  if (last && !inView(last)) {
    faults.push(`the button "${last.textContent.trim()}" is out of view`);
  }

  return faults;
}

async function picture(page: Page, name: string): Promise<void> {
  if (shots === undefined) return;

  mkdirSync(shots, { recursive: true });

  await page.screenshot({
    path: join(shots, `${name}.png`),
    animations: 'disabled',
    style: '#__vue-devtools-container__ { display: none !important; }',
  });
}

// An earlier press can leave typed work behind, and then the page asks before it goes: the walk discards it. Without
// an answer the move waits forever, which hung this check on GitHub.
async function visit(page: Page, path: string): Promise<void> {
  const moved = page.evaluate((target) => window.phoneWidth.go(target), path).then(() => true);
  const discard = page.locator('[data-unsaved-discard]');
  const asked = discard.waitFor({ timeout: 30_000 }).then(() => false, () => true);

  if (!await Promise.race([moved, asked])) {
    await discard.click();
  }

  await moved;
  await pageSettled(page);
}

// The parts of the page itself that are covered, cut or squeezed now, in words.
async function inPlaceFaults(page: Page): Promise<string[]> {
  const findings = await page.evaluate(measurePhoneRules, HEADER_LIMIT);

  return findings
    .filter((finding) => IN_PLACE_RULES.has(finding.rule))
    .map((finding) => `${finding.rule} ${finding.part}: ${finding.measured}`);
}

type Pressed = {
  what: string;
  opened: boolean;
  faults: string[];
};

// Resolves when the part stands still for 100 ms, and after 2 s anyway.
function atRest(part: Element): Promise<void> {
  return new Promise((resolve) => {
    const start = performance.now();
    let since = start;
    let last = Number.NaN;

    const look = (): void => {
      const now = performance.now();
      const { top } = part.getBoundingClientRect();

      if (top !== last) {
        last = top;
        since = now;
      }

      if (now - since > 100 || now - start > 2000) {
        resolve();

        return;
      }

      requestAnimationFrame(look);
    };

    look();
  });
}

// Presses one button and measures what it opened, or the page itself when it opened nothing; null when the button
// is gone.
async function press(page: Page, path: string, index: number): Promise<Pressed | null> {
  await visit(page, path);
  const opener = page.locator('main button').nth(index);

  // A page can remember an earlier press and draw fewer buttons.
  if (await opener.count() === 0 || await opener.isDisabled())
    return null;

  const words = await opener.innerText();
  const name = words.trim().replace(/\s+/g, ' ') || `button ${index + 1}`;
  const shot = `${path}-${name}-${index}`.replace(/[^a-z0-9]+/gi, '-');
  const before = await inPlaceFaults(page);

  // On a phone a page can open with a side panel over it (a link to one item): what lies under it is not pressed.
  const reached = await opener.click({ timeout: 3000 }).then(() => true, () => false);

  if (!reached)
    return null;

  const dialog = page.locator(DIALOG).last();
  const opened = await dialog.waitFor({ timeout: 1000 }).then(() => true, () => false);

  // On a phone a panel slides in from under the window: measured halfway, it looks too tall.
  if (opened) {
    await dialog.evaluate(atRest);
  }

  await picture(page, shot);

  const found = opened
    ? await page.evaluate(measure, DIALOG)
    : (await inPlaceFaults(page)).filter((fault) => !before.includes(fault));

  if (opened) {
    await page.keyboard.press('Escape');
    await expect(page.locator(DIALOG)).toHaveCount(0);
  }

  const what = `${path} "${name}"`;

  return {
    what,
    opened,
    faults: found.map((fault) => `${what}: ${fault}`),
  };
}

async function pressAll(page: Page, path: string): Promise<Pressed[]> {
  await visit(page, path);
  const openers = await page.evaluate(openersOf, OPENING_WORD);
  const pressed: Pressed[] = [];

  for (const index of openers.slice(0, MOST_PER_PAGE)) {
    const outcome = await press(page, path, index);

    if (outcome !== null) {
      pressed.push(outcome);
    }
  }

  return pressed;
}

async function openApp(page: Page, size: typeof LOW | typeof PHONE, query = ''): Promise<void> {
  await page.setViewportSize(size);
  await page.goto(`${PAGE_URL}${query}`, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });
}

for (const size of [LOW, PHONE]) {
  // The sample channel has everything connected, so the Connect buttons show only on this one.
  test(`pressing Connect covers nothing at ${size.width} by ${size.height}`, async ({ page }) => {
    test.setTimeout(300_000);
    await openApp(page, size, '?connections=mixed');
    const pressed: Pressed[] = [];

    for (const path of ['/app?panel=connections', '/app/stream?panel=platforms']) {
      await visit(page, path);
      await expect(page.locator('main button', { hasText: /^\s*Connect\s*$/ }).first()).toBeVisible();
      pressed.push(...await pressAll(page, path));
    }

    expect(pressed.flatMap((outcome) => outcome.faults)).toEqual([]);
  });

  for (const part of PARTS) {
    const name = `part ${part + 1}: what a press opens or changes fits ${size.width} by ${size.height}`;

    test(name, async ({ page }) => {
      test.setTimeout(600_000);
      await openApp(page, size);
      const all = await page.evaluate(() => window.phoneWidth.paths);
      const pressed: Pressed[] = [];

      for (const path of all.filter((_, at) => at % PARTS.length === part)) {
        pressed.push(...await pressAll(page, path));
      }

      // The walk must really open panels, or a page that changed its buttons would pass unseen. A part holds a sixth
      // of the pages, and some of those open few.
      const walk = `walk: ${pressed.map((outcome) => `${outcome.what} opened ${outcome.opened}`).join(', ')}`;

      expect(pressed.length, walk).toBeGreaterThan(3);
      expect(pressed.filter((outcome) => outcome.opened).length, walk).toBeGreaterThan(0);
      expect(pressed.flatMap((outcome) => outcome.faults)).toEqual([]);
    });
  }
}
