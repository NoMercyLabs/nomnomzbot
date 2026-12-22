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

// Measures the area each homepage live widget draws in over one full loop of its scene, and saves it to
// src/views/site/components/widgetAreas.json. The homepage shows each widget at that fixed area, so a widget never
// zooms or jumps while its content grows (Stoney, 2026-12-09, video of the chat box zooming in the OBS window).
// It also takes the picture that stands in until the live widget runs (public/brand/live, posterOf in
// widgetArea.ts): the same page cut to the same area, at the moment the homepage swaps the two.
// Run it again after a widget, a scene or a look changes:
// node scripts/measure-widget-areas.mjs [dev server address] [key ...]
// With --pictures it keeps the saved areas and takes the pictures only.
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { chromium } from '@playwright/test';
import sharp from 'sharp';

const dashboard = fileURLToPath(new URL('..', import.meta.url));
const home = join(dashboard, 'src', 'views', 'site', 'components');
const output = join(home, 'widgetAreas.json');
const pictures = join(dashboard, 'public', 'brand', 'live');
const picturesOnly = process.argv.includes('--pictures');
const [address = 'http://localhost:5090', ...only] = process.argv.slice(2).filter((word) => word !== '--pictures');
const VIEW = { width: 1920, height: 1080 };
// Every widget is watched for one loop of its scene, at least long enough for a scrolling strip to cross the frame.
const SHORTEST = 15_000;
const LONGEST = 40_000;
const SETTLE = 1500;
const SAMPLE = 250;
// A little air around the painted pixels, so nothing sits on the edge of the area.
const AIR = 8;

// The box around every pixel the widget paints right now: a transparent screenshot, read for alpha.
async function painted(page) {
  const { data, info } = await sharp(await page.screenshot({ omitBackground: true }))
    .raw()
    .toBuffer({ resolveWithObject: true });
  let [left, top, right, bottom] = [Infinity, Infinity, -1, -1];

  for (let y = 0; y < info.height; y += 1) {
    for (let x = 0; x < info.width; x += 1) {
      if (data[((y * info.width) + x) * 4 + 3] <= 8) continue;
      left = Math.min(left, x);
      top = Math.min(top, y);
      right = Math.max(right, x + 1);
      bottom = Math.max(bottom, y + 1);
    }
  }

  return right < 0 ? null : { left, top, right, bottom };
}

function union(a, b) {
  if (!a || !b) return a ?? b;

  return {
    left: Math.min(a.left, b.left),
    top: Math.min(a.top, b.top),
    right: Math.max(a.right, b.right),
    bottom: Math.max(a.bottom, b.bottom),
  };
}

// Every live widget the homepage places: `name: 'key-look'` with an optional `scene: '...'` in the same object,
// `<LiveWidget name="...">` in a template, and the hero's `widget: '...'` floaters.
function placedWidgets() {
  const found = new Set();

  for (const file of readdirSync(home).filter((name) => name.endsWith('.vue'))) {
    const source = readFileSync(join(home, file), 'utf8');

    for (const [, body] of source.matchAll(/\{([^{}]*name: '[a-z_-]+'[^{}]*)\}/g)) {
      const name = body.match(/name: '([a-z_-]+)'/)[1];
      const scene = body.match(/scene: '([a-z_]+)'/)?.[1];

      if (body.includes('place')) found.add(`${name}|${scene ?? ''}`);
    }
    for (const [, name] of source.matchAll(/<LiveWidget[^>]*\sname="([a-z_-]+)"/g)) found.add(`${name}|`);
    for (const [, name] of source.matchAll(/widget: '([a-z_-]+)'/g)) found.add(`${name}|`);
  }

  return [...found].sort();
}

async function open(page, key) {
  const [name, scene] = key.split('|');
  const [widget, look = 'sticker'] = name.split('-');

  await page.goto(`${address}/widget-demo.html?widget=${widget}&scene=${scene || widget}&look=${look}`);
}

// Twice the stream's pixels, so the picture stays sharp on a dense screen.
async function takePicture(page, key, clip) {
  const [name, scene] = key.split('|');

  await open(page, key);
  await page.waitForFunction(() => 'settled' in document.documentElement.dataset, null, { timeout: 30_000 });
  const png = await page.screenshot({ omitBackground: true, clip });

  await sharp(png).webp({ quality: 88 }).toFile(join(pictures, `${scene ? `${name}.${scene}` : name}.webp`));
  console.log(key.padEnd(36), 'picture');
}

// BROWSER_CHANNEL=chrome uses the installed Chrome on a machine without Playwright's own browser.
const browser = await chromium.launch({ channel: process.env.BROWSER_CHANNEL });
const page = await browser.newPage({ viewport: VIEW });
// Named keys (`event_ticker|`) are measured again and the rest of the saved areas stay.
const areas = picturesOnly || only.length > 0 ? JSON.parse(readFileSync(output, 'utf8')) : {};
const wanted = (picturesOnly ? Object.keys(areas) : placedWidgets())
  .filter((placed) => only.length === 0 || only.includes(placed));

for (const key of picturesOnly ? [] : wanted) {
  await open(page, key);
  await page.waitForFunction(() => document.documentElement.dataset.loopMs, null, { timeout: 15_000 });
  const loop = Number(await page.evaluate(() => document.documentElement.dataset.loopMs));
  const end = Date.now() + Math.min(Math.max(loop + SETTLE, SHORTEST), LONGEST);
  let drawn = null;

  while (Date.now() < end) {
    drawn = union(drawn, await painted(page));
    await page.waitForTimeout(SAMPLE);
  }
  if (!drawn) throw new Error(`${key} drew nothing`);
  areas[key] = {
    x: Math.max(0, drawn.left - AIR),
    y: Math.max(0, drawn.top - AIR),
    width: Math.min(VIEW.width, drawn.right + AIR) - Math.max(0, drawn.left - AIR),
    height: Math.min(VIEW.height, drawn.bottom + AIR) - Math.max(0, drawn.top - AIR),
  };
  console.log(key.padEnd(36), JSON.stringify(areas[key]));
}

const sharpPage = await browser.newPage({ viewport: VIEW, deviceScaleFactor: 2 });

mkdirSync(pictures, { recursive: true });
for (const key of wanted) await takePicture(sharpPage, key, areas[key]);

await browser.close();
writeFileSync(output, `${JSON.stringify(areas, null, 2)}\n`);
console.log(`saved ${Object.keys(areas).length} areas to ${output}`);
