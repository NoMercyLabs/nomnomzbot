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

// Stoney 2026-12-24: "the notifications need to attract more attention, they are now hidden in the corner next to a
// bright green shield button". The sample channel has notices waiting.
import { expect, test, type Page } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/chat-frame.html';
const WIDTHS = [360, 768, 1280] as const;
const PATHS = ['/app', '/app/chat'] as const;

async function open(page: Page, width: number, path: string, shield: 'on' | 'off'): Promise<void> {
  await page.setViewportSize({
    width,
    height: 800,
  });

  await page.goto(`${PAGE_URL}?path=${path}&shield=${shield}`, { timeout: 300_000 });
  await page.locator('body[data-ready="true"]').waitFor({ timeout: 120_000 });
  await page.locator('[data-inbox-count]:visible').waitFor();
  await page.locator('[data-slot="shield-toggle"]:visible').waitFor();
}

type Look = {
  fill: string;
  edge: string;
  left: number;
  right: number;
};

function lookOf(selector: string): Look {
  const all = [...document.querySelectorAll<HTMLElement>(selector)];
  const button = all.find((one) => one.offsetWidth > 0)!;
  const box = button.getBoundingClientRect();
  const style = getComputedStyle(button);

  return {
    fill: style.backgroundColor,
    edge: style.borderTopColor,
    left: box.left,
    right: box.right,
  };
}

function tokenColor(name: string): string {
  const probe = document.body.appendChild(document.createElement('i'));

  probe.style.backgroundColor = `var(${name})`;

  const color = getComputedStyle(probe).backgroundColor;

  probe.remove();

  return color;
}

for (const path of PATHS) {
  for (const width of WIDTHS) {
    test(`${path} at ${width}px: the waiting notices are the loud button, the shield that is off is quiet`, async ({
      page,
    }) => {
      await open(page, width, path, 'off');

      const amber = await page.evaluate(tokenColor, '--warning');
      const green = await page.evaluate(tokenColor, '--success');

      // The count arrives after the page, so the button fades to amber: wait for the settled color.
      await expect(page.locator('[data-error-inbox]:visible'))
        .toHaveCSS('background-color', amber);

      const inbox = await page.evaluate(lookOf, '[data-error-inbox]');
      const shield = await page.evaluate(lookOf, '[data-slot="shield-toggle"]');

      expect([shield.fill, shield.edge]).not.toContain(green);
      expect(inbox.right).toBeLessThanOrEqual(shield.left);
      expect(shield.right).toBeLessThanOrEqual(width);
    });
  }
}

test('the shield that is on is filled red', async ({ page }) => {
  await open(page, 1280, '/app', 'on');

  const red = await page.evaluate(tokenColor, '--destructive');

  await expect(page.locator('[data-slot="shield-toggle"]:visible'))
    .toHaveCSS('background-color', red);
});
