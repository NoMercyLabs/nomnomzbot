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

// The shipped overlay widgets as the editor preview draws them: where each one stands, that it
// keeps its corner when the screen changes size, and what it says about other platforms.
import { readFileSync } from 'node:fs';
import process from 'node:process';

import { expect, type Frame, type Page, test } from '@playwright/test';

import {
  routeBlankPictures,
  routeWidgetFiles,
  type SampleValue,
  type WidgetSample,
  widgetSamples,
} from '../scripts/lib/widgetSamples.mjs';
import { fire, harness, renderInPage } from '../scripts/lib/widgetStage.mjs';

const content = `${process.cwd()}/../server/src/NomNomzBot.Infrastructure/Content`;
const assets = `${content}/Widgets/Assets`;

const WIDE = { width: 1920, height: 1080 };
const SMALL = { width: 1280, height: 900 };

type Settings = Record<string, SampleValue>;

interface Row {
  /** The drawn part that the place setting moves. */
  part: string;
  /** The widget's own default place. */
  anchor: string;
  /** At the default place: the gap to the named edges, or the distance from the middle, in px. */
  at: [x: number, y: number];
  /** The same at the small size, for a part that is placed in per cent of the screen. */
  atSmall?: [x: number, y: number];
  settings?: Settings;
  /** The place setting moves this widget up and down only. */
  vertical?: boolean;
}

const PLACED = '.nnz-placed';
const SCENE = '.nnz-scene-card';

// One row per widget with a place setting: every shipped widget except audio and music_player.
const table: Record<string, Row> = {
  alerts: {
    part: PLACED,
    anchor: 'top',
    at: [0, 19],
  },
  camera_frame: {
    part: PLACED,
    anchor: 'center',
    at: [0, 0],
  },
  chat_box: {
    part: '.line',
    anchor: 'bottom-left',
    at: [18, 18],
  },
  countdown_timer: {
    part: PLACED,
    anchor: 'center',
    at: [0, 0],
  },
  custom_data: {
    part: PLACED,
    anchor: 'bottom-right',
    at: [18, 18],
  },
  drop_game: {
    part: '.stage',
    anchor: 'center',
    at: [0, 0],
  },
  emote_wall: {
    part: '.nnz-emotewall',
    anchor: 'top',
    at: [0, 0],
    settings: { maxHeight: 300 },
    vertical: true,
  },
  event_ticker: {
    part: '.nnz-ticker',
    anchor: 'center',
    at: [0, -20],
    settings: { fullWidth: false, width: 900 },
  },
  goal_bar: {
    part: PLACED,
    anchor: 'bottom',
    at: [0, 18],
  },
  labels: {
    part: PLACED,
    anchor: 'bottom-left',
    at: [18, 18],
  },
  lucky_feather: {
    part: PLACED,
    anchor: 'bottom',
    at: [0, 18],
  },
  media_pop: {
    part: '.pop',
    anchor: 'center',
    at: [0, 0],
  },
  media_share: {
    part: PLACED,
    anchor: 'center',
    at: [0, 0],
  },
  now_playing: {
    part: PLACED,
    anchor: 'bottom-left',
    at: [14, 14],
  },
  poll_prediction: {
    part: PLACED,
    anchor: 'left',
    at: [18, 0],
  },
  raffle: {
    part: PLACED,
    anchor: 'bottom',
    at: [0, 18],
  },
  raid_recap: {
    part: '.recap',
    anchor: 'top',
    at: [0, 0],
    settings: { maxHeight: 400 },
    vertical: true,
  },
  recent_followers: {
    part: PLACED,
    anchor: 'top-left',
    at: [18, 18],
  },
  redemption_alert: {
    part: PLACED,
    anchor: 'top',
    at: [0, 18],
  },
  scene_brb: {
    part: SCENE,
    anchor: 'center',
    at: [0, 0],
  },
  scene_ending: {
    part: SCENE,
    anchor: 'center',
    at: [0, 0],
  },
  scene_starting: {
    part: SCENE,
    anchor: 'center',
    at: [0, 0],
  },
  shoutout_clip: {
    part: PLACED,
    anchor: 'center',
    at: [0, 0],
  },
  socials: {
    part: PLACED,
    anchor: 'bottom-right',
    at: [18, 18],
  },
  sr_queue: {
    part: PLACED,
    anchor: 'top-right',
    at: [14, 14],
  },
  // The runner's top edge is at 55% of the height.
  stage: {
    part: '.runner',
    anchor: 'center',
    at: [0, 107],
    atSmall: [0, 98],
    vertical: true,
  },
  sub_train: {
    part: PLACED,
    anchor: 'top',
    at: [0, 18],
  },
  top_cheerers: {
    part: PLACED,
    anchor: 'top-right',
    at: [18, 18],
  },
  tts_caption: {
    part: PLACED,
    anchor: 'bottom',
    at: [0, 18],
  },
};

async function openStage(page: Page, origin: string) {
  const address = `${origin}/__overlay-stage`;

  await page.route(address, (route) =>
    route.fulfill({ contentType: 'text/html', body: harness }));

  await routeWidgetFiles(page, origin, process.cwd());
  await routeBlankPictures(page);
  await page.setViewportSize(WIDE);
  await page.goto(address);

  const samples = widgetSamples(origin);
  const all = {
    ...samples.basePictures,
    ...samples.checkOnly,
    ...samples.pictureOnly,
  };

  return { all, platformEvents: samples.platformEvents };
}

async function show(page: Page, origin: string, sample: WidgetSample, settings: Settings) {
  const source = readFileSync(`${assets}/${sample.file}`, 'utf8');
  const frameAddress = sample.served
    ? `${origin}/__widget-frame`
    : null;

  await page.evaluate(renderInPage, {
    source,
    entry: sample.file,
    settings: { overlayTheme: 'sticker', ...settings },
    stats: sample.stats as object | undefined ?? null,
    frameAddress,
  });

  const frame = page.frames().find((one) =>
    one !== page.mainFrame())!;

  for (const [index, [type, data]] of sample.events.entries()) {
    if (index === 1 && sample.readyAfterFirst) {
      await frame.locator(sample.readyAfterFirst).first().waitFor({ state: 'attached' });
    }

    const sent: Parameters<typeof fire>[0] = [type, data as object];

    await page.evaluate(fire, sent);
  }

  return frame;
}

/** Waits until the drawn part has stood still for twenty frames, then says where it is. */
async function place(frame: Frame, part: string, anchor: string, vertical = false) {
  const found = await frame.waitForFunction(
    ([selector, side, upright]) => {
      // A bob or a pulse never ends: it is held at its start.
      for (const animation of document.getAnimations()) {
        if (animation.effect?.getTiming().iterations !== Infinity) continue;

        animation.pause();
        animation.currentTime = 0;
      }

      const rects = [...document.querySelectorAll(selector)].map((one) =>
        one.getBoundingClientRect());
      const drawn = rects.filter((rect) => rect.width > 0 && rect.height > 0);

      if (document.fonts.status !== 'loaded' || drawn.length === 0)
        return null;

      const lefts = drawn.map((rect) => rect.left);
      const tops = drawn.map((rect) => rect.top);
      const rights = drawn.map((rect) => rect.right);
      const bottoms = drawn.map((rect) => rect.bottom);
      const left = Math.min(...lefts);
      const top = Math.min(...tops);
      const right = Math.max(...rights);
      const bottom = Math.max(...bottoms);
      let x = (left + right) / 2 - window.innerWidth / 2;
      let y = (top + bottom) / 2 - window.innerHeight / 2;

      if (side.endsWith('left')) {
        x = left;
      }

      if (side.endsWith('right')) {
        x = window.innerWidth - right;
      }

      if (side.startsWith('top')) {
        y = top;
      }

      if (side.startsWith('bottom')) {
        y = window.innerHeight - bottom;
      }

      // A runner crosses the screen all the time: only its height on the screen is a place.
      if (upright) {
        x = 0;
      }

      const spot = {
        // `|| 0` writes a rounded "-0" as 0.
        x: Math.round(x) || 0,
        y: Math.round(y) || 0,
        box: `left ${Math.round(left)}, top ${Math.round(top)}, ` +
          `right ${Math.round(right)}, bottom ${Math.round(bottom)}`,
        coversMiddle:
          left < window.innerWidth / 2 &&
          right > window.innerWidth / 2 &&
          top < window.innerHeight / 2 &&
          bottom > window.innerHeight / 2,
        // A part that fills the screen sits in the middle: that counts for both sides.
        rightHalf: left + right >= window.innerWidth - 2,
        lowerHalf: top + bottom >= window.innerHeight - 2,
        leftHalf: left + right <= window.innerWidth + 2,
        upperHalf: top + bottom <= window.innerHeight + 2,
        // Half a pixel is rounding, not a part off the screen.
        inside:
          left >= -0.5 &&
          top >= -0.5 &&
          right <= window.innerWidth + 0.5 &&
          bottom <= window.innerHeight + 0.5,
      };
      const boxSize = `${Math.round(right - left)}x${Math.round(bottom - top)}`;
      const screen = `${window.innerWidth}x${window.innerHeight}`;
      const seen = `${selector} ${side} ${spot.x} ${spot.y} ${boxSize} ${screen}`;
      const state = window as Window & { seen?: string; stillFor?: number };

      state.stillFor = state.seen === seen
        ? state.stillFor! + 1
        : 0;

      state.seen = seen;

      return state.stillFor >= 20
        ? spot
        : null;
    },
    [part, anchor, vertical] as const,
    { polling: 'raf' },
  );

  return (await found.jsonValue())!;
}

function otherPlace(row: Row): string {
  if (row.vertical)
    return 'bottom';

  if (row.anchor === 'bottom-right')
    return 'top-left';

  return 'bottom-right';
}

/** At its own default place the widget stands where the table says, on the canvas and resized. */
async function checkDefaultPlace(page: Page, frame: Frame, row: Row) {
  for (const size of [WIDE, SMALL]) {
    await page.setViewportSize(size);
    const spot = await place(frame, row.part, row.anchor, row.vertical);
    const label = `default place at ${size.width}x${size.height}`;
    const wanted = size === SMALL && row.atSmall
      ? row.atSmall
      : row.at;

    expect.soft([spot.x, spot.y], label).toEqual(wanted);

    // The middle is kept free on the stream canvas; the small size only probes the resize.
    if (row.anchor !== 'center' && size === WIDE) {
      expect.soft(spot.coversMiddle, `${label} leaves the middle free`).toBe(false);
    }
  }
}

/** In another corner: checks the side it is on and answers its place before and after a resize. */
async function resizedInCorner(page: Page, frame: Frame, row: Row, corner: string) {
  const before = await place(frame, row.part, corner, row.vertical);

  await page.setViewportSize(SMALL);
  const after = await place(frame, row.part, corner, row.vertical);
  const drawn = `${corner} at ${SMALL.width}x${SMALL.height} (${after.box})`;
  const vertically = corner.startsWith('bottom')
    ? after.lowerHalf
    : after.upperHalf;
  const sideways = corner.endsWith('left')
    ? after.leftHalf
    : after.rightHalf;

  expect.soft(vertically, `${drawn}: on its side of the screen, up and down`).toBe(true);

  if (!row.vertical) {
    expect.soft(sideways, `${drawn}: on its side of the screen, left and right`).toBe(true);
  }

  return { before, after };
}

for (const [name, row] of Object.entries(table)) {
  test(`${name}: stands at its place and keeps its corner`, async ({ page, baseURL }) => {
    const { all } = await openStage(page, baseURL!);
    const sample = all[name];
    const settings = { ...sample.settings, ...row.settings };
    const frame = await show(page, baseURL!, sample, settings);

    await checkDefaultPlace(page, frame, row);

    const corner = otherPlace(row);

    await page.setViewportSize(WIDE);
    const moved = await show(page, baseURL!, sample, { ...settings, anchor: corner });

    const { before, after } = await resizedInCorner(page, moved, row, corner);

    expect.soft(Math.abs(after.x - before.x), `${corner}: x kept`).toBeLessThanOrEqual(1);
    expect.soft(Math.abs(after.y - before.y), `${corner}: y kept`).toBeLessThanOrEqual(1);
  });
}

const NARROW = { width: 480, height: 800 };
const FLAT = { width: 480, height: 270 };

const clipPlaces: Settings[] = [
  { anchor: 'center' },
  { anchor: 'left', marginLeft: 60 },
  { anchor: 'top', marginLeft: 60 },
  { anchor: 'top-left' },
  { anchor: 'bottom-right' },
];

for (const placeSettings of clipPlaces) {
  const named = Object.values(placeSettings).join(' ');

  test(`media_share, ${named}: never sticks out of its source`, async ({ page, baseURL }) => {
    const { all } = await openStage(page, baseURL!);
    const frame = await show(page, baseURL!, all.media_share, placeSettings);

    await expect(frame.locator('.nnz-mediashare .title')).toBeVisible();

    for (const size of [WIDE, SMALL, NARROW, FLAT]) {
      await page.setViewportSize(size);
      const spot = await place(frame, PLACED, String(placeSettings.anchor));
      const label = `${named} at ${size.width}x${size.height} (${spot.box})`;

      expect.soft(spot.inside, label).toBe(true);
    }
  });
}

const clipTitles: Array<[widget: string, title: string]> = [
  ['media_share', 'The best landing of the night'],
  ['shoutout_clip', 'A very close finish'],
];

for (const [widget, title] of clipTitles) {
  test(`${widget}: a clip shows its card without an outside host`, async ({ page, baseURL }) => {
    const { all } = await openStage(page, baseURL!);
    const outside: string[] = [];

    page.on('request', (request) => {
      const address = request.url();

      if (/^https?:/.test(address) && !address.startsWith(baseURL!)) {
        outside.push(address);
      }
    });

    const frame = await show(page, baseURL!, all[widget], {});

    await expect(frame.getByText(title)).toBeVisible();
    expect(outside).toEqual([]);
  });
}

for (const look of ['sticker', 'ink', 'print', 'classic']) {
  test(`chat box, ${look}: a line from Twitch, Kick and YouTube`, async ({ page, baseURL }) => {
    const { all, platformEvents } = await openStage(page, baseURL!);
    const sample = { ...all.chat_box, events: platformEvents };

    await show(page, baseURL!, sample, { overlayTheme: look });
    const frame = page.frameLocator('iframe');
    const lines = frame.locator('.line');

    await expect(frame.locator('.nnz-chatbox')).toHaveAttribute('data-look', look);
    await expect(lines).toHaveCount(3);
    await expect(frame.locator('.platform')).toHaveText(['Kick', 'YouTube']);
    await expect(lines.nth(0).locator('.platform')).toHaveCount(0);

    for (const [index, platform] of ['Twitch', 'Kick', 'YouTube'].entries()) {
      await expect(lines.nth(index)).toContainText(`hello from ${platform}`);
      await expect(lines.nth(index)).toBeInViewport({ ratio: 1 });
    }

    const boxes = await lines.evaluateAll((found) =>
      found.map((line) => line.getBoundingClientRect().toJSON()));

    expect(boxes[1].top).toBeGreaterThanOrEqual(boxes[0].bottom);
    expect(boxes[2].top).toBeGreaterThanOrEqual(boxes[1].bottom);
  });
}

interface Wording {
  widget: string;
  event: string;
  data: Settings;
  has: string;
  not: string[];
}

const kickCheer = {
  displayName: 'pixel_fox',
  bits: 150,
  provider: 'kick',
};
// A Super Chat's `bits` holds the amount in cents, so the number is never shown.
const superChat = {
  displayName: 'nite_owl22',
  bits: 2500,
  provider: 'youtube',
};
// A YouTube tier is the name the streamer gave the membership level.
const member = {
  displayName: 'nite_owl22',
  months: 12,
  tier: 'Super fan',
  provider: 'youtube',
};
const gifted = {
  displayName: 'daisy_plays',
  count: 5,
  tier: 'Super fan',
  provider: 'youtube',
};
const noBits = ['bits', '2500'];

// What a widget says about a viewer of another platform. Change the words here with the texts.
const wording: Wording[] = [
  {
    widget: 'alerts',
    event: 'cheer',
    data: kickCheer,
    has: 'Kicks',
    not: ['bits'],
  },
  {
    widget: 'alerts',
    event: 'cheer',
    data: superChat,
    has: 'Super Chat',
    not: noBits,
  },
  {
    widget: 'alerts',
    event: 'resub',
    data: member,
    has: 'member',
    not: ['Tier'],
  },
  {
    widget: 'alerts',
    event: 'gift',
    data: gifted,
    has: 'membership',
    not: ['Tier'],
  },
  {
    widget: 'event_ticker',
    event: 'cheer',
    data: kickCheer,
    has: 'Kicks',
    not: ['bits'],
  },
  {
    widget: 'event_ticker',
    event: 'cheer',
    data: superChat,
    has: 'Super Chat',
    not: noBits,
  },
];

for (const row of wording) {
  const title = `${row.widget}: a ${row.data.provider} ${row.event} says ${row.has}`;

  test(title, async ({ page, baseURL }) => {
    const { all } = await openStage(page, baseURL!);
    const sample: WidgetSample = { ...all[row.widget], events: [[row.event, row.data]] };

    const frame = await show(page, baseURL!, sample, { ...sample.settings });
    const shown = frame.locator('.nnz-widget').first();
    const asRead = { useInnerText: true, ignoreCase: true };

    await expect(shown).toContainText(row.has, asRead);

    for (const word of row.not) {
      await expect.soft(shown).not.toContainText(word, asRead);
    }
  });
}

const boards: Array<[widget: string, settings: Settings]> = [
  ['labels', { label: 'top_cheerer' }],
  ['top_cheerers', {}],
];
const twitchCheer = {
  displayName: 'pixel_fox',
  bits: 100,
  provider: 'twitch',
};

for (const [widget, settings] of boards) {
  test(`${widget}: a Super Chat never counts as bits`, async ({ page, baseURL }) => {
    const { all } = await openStage(page, baseURL!);
    // The bits come last: once they show, the Super Chat before them has been handled.
    const events: WidgetSample['events'] = [['cheer', superChat], ['cheer', twitchCheer]];
    const sample: WidgetSample = { ...all[widget], events };
    const frame = await show(page, baseURL!, sample, { ...sample.settings, ...settings });
    const shown = frame.locator('.nnz-widget').first();

    await expect(shown).toContainText(twitchCheer.displayName);
    await expect(shown).not.toContainText(superChat.displayName);
  });
}
