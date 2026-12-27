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
// is behind them, so the walk may press New, Delete and the like. DIALOG_FIT_SHOTS names a folder for the pictures.
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import process from 'node:process';
import { expect, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/phone-width.html';
const LOW = { width: 1280, height: 500 } as const;
const DIALOG = '[role="dialog"][data-state="open"], [role="alertdialog"][data-state="open"]';
// A button that says it opens a panel, or whose word opens one by habit.
const OPENING_WORD = '^(?:new|add|create|edit|rename|delete|remove|reset|import|invite|connect|start)\\b';
const MOST_PER_PAGE = 6;
const shots = process.env.DIALOG_FIT_SHOTS;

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

async function visit(page: Page, path: string): Promise<void> {
  await page.evaluate((target) => window.phoneWidth.go(target), path);
  await expect(page.locator('[aria-busy="true"]')).toHaveCount(0);
}

// Presses one button and measures what it opened; null when it opened nothing.
async function press(page: Page, path: string, index: number): Promise<string[] | null> {
  await visit(page, path);
  const opener = page.locator('main button').nth(index);

  // A page can remember an earlier press and draw fewer buttons.
  if (await opener.count() === 0 || await opener.isDisabled())
    return null;

  const words = await opener.innerText();
  const name = words.trim() || `button ${index + 1}`;

  await opener.click();
  const dialog = page.locator(DIALOG).last();
  const shown = await dialog.waitFor({ timeout: 1000 }).then(() => true, () => false);

  if (!shown)
    return null;

  const found = await page.evaluate(measure, DIALOG);

  await picture(page, `${path}-${name}`.replace(/[^a-z0-9]+/gi, '-'));
  await page.keyboard.press('Escape');
  await expect(page.locator(DIALOG)).toHaveCount(0);

  return found.map((fault) => `${path} "${name}": ${fault}`);
}

async function pressAll(page: Page, path: string): Promise<string[][]> {
  await visit(page, path);
  const openers = await page.evaluate(openersOf, OPENING_WORD);
  const opened: string[][] = [];

  for (const index of openers.slice(0, MOST_PER_PAGE)) {
    const found = await press(page, path, index);

    if (found !== null) {
      opened.push(found);
    }
  }

  return opened;
}

test('every dialog and pick list a page opens fits a window of 500 high', async ({ page }) => {
  test.setTimeout(900_000);
  await page.setViewportSize(LOW);
  await page.goto(PAGE_URL, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });

  const paths = await page.evaluate(() => window.phoneWidth.paths);
  const opened: string[][] = [];

  for (const path of paths) {
    opened.push(...await pressAll(page, path));
  }

  // The walk must really open panels, or a page that changed its buttons would pass unseen.
  expect(opened.length).toBeGreaterThan(30);
  expect(opened.flat()).toEqual([]);
});
