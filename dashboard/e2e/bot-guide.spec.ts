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

// A new streamer signs in and picks who speaks in chat, in a real browser with a mocked bot. BOT_GUIDE_SHOTS
// names a folder that gets a picture of every step.
import { join } from 'node:path';
import process from 'node:process';
import { expect, type Locator, type Page, test } from '@playwright/test';

const PAGE_URL = '/e2e/fixtures/bot-guide.html';
const shots = process.env.BOT_GUIDE_SHOTS;

test.use({ headless: true });

async function open(page: Page, width: number, query = ''): Promise<void> {
  await page.setViewportSize({ width, height: 900 });
  await page.goto(`${PAGE_URL}${query}`);
  await page.locator('body[data-ready="true"]').waitFor({ state: 'attached' });
}

const step = (page: Page, name: string): Locator => page.locator(`[data-step="${name}"]`);
const press = (page: Page, action: string): Promise<void> =>
  page.locator(`[data-action="${action}"]`).click();
const sent = (page: Page): Promise<string[]> => page.evaluate(() => window.botGuide.sent);

// The page scrolls inside its frame, so a picture of the whole step needs a tall window.
async function picture(page: Page, width: number, name: string): Promise<void> {
  if (shots) {
    await page.setViewportSize({ width, height: 1400 });
    await page.screenshot({ path: join(shots, `${name}-${width}.png`), animations: 'disabled' });
    await page.setViewportSize({ width, height: 900 });
  }
}

// Every step fits its width: nothing scrolls sideways, and the buttons stay inside their own row.
async function look(page: Page, width: number, name: string): Promise<void> {
  const outside = await page.evaluate(() => {
    const right = (item: Element): number => item.getBoundingClientRect().right;
    const parts = [...document.querySelectorAll('[data-view="bot-guide"], [data-view="bot-guide"] *')];
    const buttons = [...document.querySelectorAll('[data-slot="wizard-actions"] button')];

    return {
      page: parts.filter((item) => right(item) > window.innerWidth + 1).length,
      row: buttons.filter((item) => right(item) > right(item.closest('[data-slot="wizard-actions"]')!) + 1).length,
    };
  });

  expect(outside).toEqual({ page: 0, row: 0 });
  await picture(page, width, name);
}

for (const width of [1280, 360]) {
  test(`at ${width}px a new streamer ends with an own bot that is connected and moderator`, async ({ page }) => {
    await open(page, width);
    await expect(step(page, 'who')).toBeVisible();
    await look(page, width, '1-who');

    await page.locator('[data-choice="own"] label').click();
    await press(page, 'guide-next');
    await expect(step(page, 'connect')).toBeVisible();
    await look(page, width, '2-connect');

    await press(page, 'guide-sign-in-bot');
    await expect(page.getByText('ABCDEFGH')).toBeVisible();
    await look(page, width, '3-code');

    await page.evaluate(() => {
      window.botGuide.poll = 'authorized';
    });

    await expect(step(page, 'moderator')).toBeVisible();
    await look(page, width, '4-moderator');
    expect((await sent(page)).join()).not.toContain('/moderation/moderators');

    await press(page, 'guide-make-moderator');
    await expect(page.getByText('crumb_helper is a moderator')).toBeVisible();
    await look(page, width, '5-moderator-done');
    await press(page, 'guide-next');

    await expect(page.getByText('crumb_helper speaks in your chat')).toBeVisible();
    await expect(page.getByText('crumb_helper is a moderator')).toBeVisible();
    await look(page, width, '6-result-own');
    expect((await sent(page)).join()).not.toContain('/bot/hello');

    await press(page, 'guide-say-hi');
    await expect(page.getByText('Your bot said hello')).toBeVisible();

    await press(page, 'guide-done');
    await expect.poll(() => page.evaluate(() => window.botGuide.route())).toBe('dashboard-home');
    await expect(page.locator('[data-slot="bot-guide-card"]')).toHaveCount(0);
  });

  test(`at ${width}px a new streamer picks the shared bot after reading what it does`, async ({ page }) => {
    await open(page, width);
    await page.locator('[data-choice="shared"] label').click();
    await expect(page.getByText('Do not ban house_bot')).toBeInViewport({ ratio: 1 });
    await look(page, width, '1-who-shared');
    expect((await sent(page)).join()).not.toContain('/bot/choice');

    await press(page, 'guide-next');
    await expect(page.getByText('house_bot speaks in your chat')).toBeVisible();
    await look(page, width, '6-result-shared');
    expect((await sent(page)).join()).toContain('{"choice":"shared"}');
  });

  test(`at ${width}px a streamer without a bot confirms that their own name speaks`, async ({ page }) => {
    await open(page, width, '?plan=without');
    await expect(page.getByText('Your plan does not include an own bot')).toBeVisible();
    await look(page, width, '1-who-no-plan');

    await page.locator('[data-choice="streamer"] label').click();
    await press(page, 'guide-next');
    await expect(page.getByText('as if you typed it')).toBeVisible();
    await look(page, width, '2-own-name');

    await press(page, 'guide-confirm-name');
    await expect(page.getByText('crumb_tv speaks in your chat')).toBeVisible();
    await look(page, width, '6-result-own-name');
  });

  test(`at ${width}px "Later" leads home, where one card opens the guide again`, async ({ page }) => {
    await open(page, width);
    await press(page, 'guide-later');
    const card = page.locator('[data-slot="bot-guide-card"]');

    await expect(card).toBeVisible();

    await picture(page, width, '7-home-card');

    await card.getByRole('link').click();
    await expect(step(page, 'who')).toBeVisible();
  });

  test(`at ${width}px a refused account shows its cause and a way on`, async ({ page }) => {
    await open(page, width);

    await page.evaluate(() => {
      window.botGuide.poll = 'BOT_IS_STREAMER';
    });

    await page.locator('[data-choice="own"] label').click();
    await press(page, 'guide-next');
    await press(page, 'guide-sign-in-bot');
    await expect(page.getByText('That was your own streamer account.')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible();
    await look(page, width, '3-refused');
  });

  test(`at ${width}px an account that may not write in chat gets the sign-in first`, async ({ page }) => {
    await open(page, width, '?chat=refused');
    await page.locator('[data-choice="streamer"] label').click();
    await press(page, 'guide-next');
    await expect(page.locator('[data-action="guide-sign-in-again"]')).toBeVisible();
    await expect(page.locator('[data-action="guide-confirm-name"]')).toHaveCount(0);
    await look(page, width, '2-own-name-sign-in');
  });
}

const account = 'dashboard-settings-white-label-bot';
const openAccountPage = (page: Page): Promise<void> =>
  page.evaluate((name) => window.botGuide.open(name), account);

for (const width of [1280, 360]) {
  test(`at ${width}px the Kick chat gets its own answer from the home card`, async ({ page }) => {
    await open(page, width, '?twitch=done&kick=none');
    const card = page.locator('[data-slot="bot-guide-card"]');

    await expect(card).toContainText('Kick');
    await picture(page, width, 'k1-home-card');

    await openAccountPage(page);
    await expect(page.locator('[data-view="kick-voice"]')).toContainText('silent');
    await picture(page, width, 'k2-account-silent');

    await page.locator('[data-view="kick-voice"] a').click();
    await expect(step(page, 'who')).toBeVisible();
    await look(page, width, 'k3-who');

    await page.locator('[data-choice="shared"] label').click();
    await press(page, 'guide-next');
    await expect(page.getByText('NomNomz speaks in your Kick chat')).toBeVisible();
    await look(page, width, 'k4-result-shared');

    await openAccountPage(page);
    await expect(page.locator('[data-view="kick-voice"]')).toContainText('NomNomz');
    await picture(page, width, 'k5-account-shared');
  });

  test(`at ${width}px an own Kick bot is connected, and leaving it asks first`, async ({ page }) => {
    await open(page, width, '?twitch=done&kick=none');
    await page.locator('[data-slot="bot-guide-card"] a').click();
    await page.locator('[data-choice="own"] label').click();
    await press(page, 'guide-next');
    await expect(step(page, 'connect')).toBeVisible();
    await look(page, width, 'k6-connect');

    await open(page, width, '?twitch=done&kick=own');
    await openAccountPage(page);
    await expect(page.locator('[data-view="kick-voice"]')).toContainText('crumb_helper');
    await picture(page, width, 'k7-account-own');

    await page.locator('[data-view="kick-voice"] a').click();
    await expect(page.getByText('crumb_helper speaks in your Kick chat')).toBeVisible();
    await look(page, width, 'k8-result-own');

    await press(page, 'guide-again');
    await page.locator('[data-choice="streamer"] label').click();
    await press(page, 'guide-next');
    await press(page, 'guide-confirm-name');

    await expect(page.getByText('Sign out crumb_helper?')).toBeVisible();
    await picture(page, width, 'k9-sign-out');
  });

  test(`at ${width}px a Kick sign-in that may not write is renewed first`, async ({ page }) => {
    await open(page, width, '?twitch=done&kick=shared&kickChat=refused');
    await openAccountPage(page);
    await expect(page.locator('[data-view="kick-voice"]')).toContainText('Connect Kick again');
    await picture(page, width, 'k10-account-broken');

    await page.locator('[data-view="kick-voice"] a').click();
    await expect(page.locator('[data-action="guide-sign-in-again"]')).toBeVisible();
    await look(page, width, 'k11-sign-in-again');
  });
}

// The card on home shows that the open choice is known, so the guide had its chance to open.
test('while live the guide stays closed and only the card asks', async ({ page }) => {
  await open(page, 1280, '?live=yes');
  await expect(page.locator('[data-slot="bot-guide-card"]')).toBeVisible();

  expect(await page.evaluate(() => window.botGuide.route())).toBe('dashboard-home');
});

test('a moderator sees no guide and no card', async ({ page }) => {
  await open(page, 1280, '?role=moderator');
  await expect(page.getByRole('heading', { name: 'Review queue' })).toBeVisible();
  await expect(page.locator('[data-slot="bot-guide-card"]')).toHaveCount(0);

  expect(await page.evaluate(() => window.botGuide.route())).toBe('dashboard-home');
});
