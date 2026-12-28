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

// Takes real pictures of the shipped overlay widgets for the home page (public/brand/widgets).
// The widget code is the file in server/.../Widgets/Assets, built by the code editor's own preview pipeline
// (bundler, Vue SFC compiler, preview SDK, overlay theme, frame document) and run with sample events. Nothing
// reaches the bot or any channel: the preview SDK has no hub behind it.
// node scripts/capture-widgets.mjs [dev server address] [output folder] [picture name ...]
// A picture name is a key such as chat_box, or a variant such as alerts-print.
//
// node scripts/capture-widgets.mjs [dev server address] --contrast [picture name ...]
// Writes no picture. Plays the same samples in every theme and exits 1 when a viewer cannot read a widget's text
// over a light or a busy stream picture.
import { mkdirSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { chromium } from '@playwright/test';
import sharp from 'sharp';

import { BACKDROPS, MOST_UNREADABLE, unreadableShare } from './lib/backdropContrast.mjs';
import { routeWidgetFiles, widgetSamples } from './lib/widgetSamples.mjs';
import { fire, harness, renderInPage } from './lib/widgetStage.mjs';

const dashboard = fileURLToPath(new URL('..', import.meta.url));
const assets = join(dashboard, '..', 'server', 'src', 'NomNomzBot.Infrastructure', 'Content', 'Widgets', 'Assets');
const contrast = process.argv.includes('--contrast');
const given = process.argv.slice(2).filter((word) => word !== '--contrast');
const [address = 'http://localhost:5173', ...rest] = given;
const output = rest[0] ?? join(dashboard, 'public', 'brand', 'widgets');
const wanted = contrast ? rest : rest.slice(1);
const VIEW = { width: 1920, height: 1080 };
const PAD = 24;

const { basePictures, checkOnly, pictureOnly } = widgetSamples(address);

// Every widget that takes the theme setting is taken in all four themes (`<key>-ink`, ...). The widget code reads
// `overlayTheme` from its settings; raid_recap and the others in this list are taken once in sticker.
const THEMES = ['ink', 'print', 'classic'];
const themed = ['now_playing', 'sr_queue', 'tts_caption', 'chat_box', 'lucky_feather', 'redemption_alert', 'top_cheerers', 'recent_followers', 'socials', 'event_ticker', 'alerts', 'goal_bar', 'countdown_timer', 'poll_prediction'];

// No text to read: sound only, or pictures only.
const noText = ['audio.vue', 'music_player.vue', ...Object.values(pictureOnly).map((picture) => picture.file)];

// A picture asked for by name can be any of them; without names only the home page's own are taken.
const every = contrast || wanted.length > 0;
const samples = every ? { ...basePictures, ...checkOnly } : basePictures;
const inThemes = every ? themed.concat('raid_recap', Object.keys(checkOnly)) : themed;
const pictures = { ...samples };

for (const key of inThemes) {
  for (const theme of THEMES) {
    pictures[`${key}-${theme}`] = { ...samples[key], settings: { ...samples[key].settings, overlayTheme: theme } };
  }
}

const wait = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

// The box that holds every visible pixel, in CSS pixels, from a transparent screenshot.
async function visibleBox(png) {
  const { data, info } = await sharp(png).raw().toBuffer({ resolveWithObject: true });
  let [left, top, right, bottom] = [info.width, info.height, -1, -1];

  for (let y = 0; y < info.height; y++) {
    for (let x = 0; x < info.width; x++) {
      if (data[(y * info.width + x) * 4 + 3] <= 8) continue;
      left = Math.min(left, x);
      right = Math.max(right, x);
      top = Math.min(top, y);
      bottom = Math.max(bottom, y);
    }
  }

  if (right < 0) return null;

  const scale = info.width / VIEW.width;

  return { left: left / scale, top: top / scale, right: (right + 1) / scale, bottom: (bottom + 1) / scale };
}

function clipOf(box) {
  const x = Math.max(0, Math.floor(box.left - PAD));
  const y = Math.max(0, Math.floor(box.top - PAD));

  return { x, y, width: Math.min(VIEW.width, Math.ceil(box.right + PAD)) - x, height: Math.min(VIEW.height, Math.ceil(box.bottom + PAD)) - y };
}

async function playEvents(page, events) {
  for (const [type, data, after = 0] of events) {
    await page.evaluate(fire, [type, data]);
    await wait(after);
  }
}

async function open(page, name, picture, extraSettings = {}) {
  await page.evaluate(renderInPage, {
    source: readFileSync(join(assets, picture.file), 'utf8'),
    entry: picture.file,
    // A widget sits 60px in from its edge, so its outline and shadow stay inside the window the picture is cut from.
    settings: { overlayTheme: 'sticker', edgeOffset: 60, ...picture.settings, ...extraSettings },
    stats: picture.stats ?? null,
    frameAddress: picture.served ? `${address}/__widget-frame` : null,
  });
  // The widget builds and mounts; fonts and images load.
  await wait(2500);
}

// Stops the widget's animation frame loop and hides every child of the clipping box that sticks out of it.
async function keepWholeCards(page, selector) {
  for (const frame of page.frames()) {
    await frame.evaluate((boxSelector) => {
      const box = document.querySelector(boxSelector);

      if (!box) return;

      window.requestAnimationFrame = () => 0;
      const edge = box.getBoundingClientRect();

      // The cards that stay are whole, so the box may show its overflow: a look's ring or shadow drawn outside a
      // card would otherwise be cut by the strip's clip.
      box.style.overflow = 'visible';

      for (const card of box.children) {
        const own = card.getBoundingClientRect();

        if (own.left < edge.left || own.right > edge.right) card.style.visibility = 'hidden';
      }
    }, selector);
  }
}

async function takeStill(page, name, picture) {
  await open(page, name, picture);
  await playEvents(page, picture.events);
  await wait(picture.stillAfter);

  if (picture.wholeCardsIn) await keepWholeCards(page, picture.wholeCardsIn);

  const full = await page.screenshot({ omitBackground: true });
  const box = await visibleBox(full);

  if (!box) throw new Error(`${name}: nothing visible`);

  const clip = clipOf(box);
  const png = await page.screenshot({ omitBackground: true, clip });
  const target = join(output, `${name}.webp`);

  await sharp(png).webp({ quality: 92, alphaQuality: 100, effort: 5 }).toFile(target);

  const { width, height } = await sharp(target).metadata();
  const errors = await page.evaluate(() => window.__frameErrors);

  console.log(`still ${name}.webp ${width}x${height}${errors.length ? ` frame errors: ${errors.slice(0, 2).join(' | ')}` : ''}`);

  return clip;
}

// Holds the frame still, so the shots below differ only in the text fill.
function freeze() {
  document.getAnimations().forEach((animation) => animation.pause());
  window.requestAnimationFrame = () => 0;
  const last = window.setTimeout(() => {}, 0);

  for (let id = 0; id <= last; id++) window.clearTimeout(id);
}

function paintText(color) {
  const style = document.getElementById('nnz-text-probe') ?? document.head.appendChild(document.createElement('style'));

  style.id = 'nnz-text-probe';
  style.textContent = `*, *::before, *::after {
    -webkit-text-fill-color: ${color} !important;
    transition: none !important;
  }`;
}

// Where each line of text is drawn, in CSS pixels, with its words. A line that rolls through a fade at the edge of
// its box (the credits of the raid recap) is left out: it is meant to be unreadable there, and it was readable before.
function textRects() {
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  const found = [];
  const fading = [...document.querySelectorAll('*')]
    .map((box) => ({ box, mask: getComputedStyle(box).maskImage }))
    .filter(({ mask }) => mask.includes('to bottom') || /^linear-gradient\((?:rgba?|#|transparent)/u.test(mask))
    .map(({ box, mask }) => {
      const depth = Math.max(...[...mask.matchAll(/(\d+(?:\.\d+)?)px/gu)].map((match) => Number(match[1])));

      return { box, depth, edge: box.getBoundingClientRect() };
    });
  const isFading = (node, rect) => fading.some(({ box, depth, edge }) =>
    box.contains(node) && (rect.top < edge.top + depth || rect.bottom > edge.bottom - depth));

  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const words = node.textContent.trim();

    if (!words || node.parentElement.closest('style, script')) continue;

    const range = document.createRange();

    range.selectNodeContents(node);

    for (const rect of range.getClientRects()) {
      if (isFading(node, rect)) continue;

      // A DOMRect does not cross the frame boundary whole, so its edges are copied.
      found.push({
        words,
        left: rect.left,
        top: rect.top,
        right: rect.right,
        bottom: rect.bottom,
      });
    }
  }

  return found;
}

async function rawShot(page) {
  const png = await page.screenshot({ omitBackground: true });
  const { data, info } = await sharp(png).ensureAlpha().raw().toBuffer({ resolveWithObject: true });

  return { data, info };
}

// The lines of text nobody can read, one message for each line and backdrop.
async function unreadableLines(page, name, picture) {
  await open(page, name, picture);
  await playEvents(page, picture.events);
  await wait(picture.stillAfter);

  if (picture.wholeCardsIn) await keepWholeCards(page, picture.wholeCardsIn);

  const frame = page.frames().find((one) => one !== page.mainFrame());

  await frame.evaluate(freeze);
  const rects = await frame.evaluate(textRects);
  const { data: shown, info } = await rawShot(page);
  const shots = { shown };

  const fills = [
    ['hidden', 'transparent'],
    ['black', '#000000'],
    ['white', '#ffffff'],
  ];

  for (const [shot, color] of fills) {
    await frame.evaluate(paintText, color);
    shots[shot] = (await rawShot(page)).data;
  }

  const scale = info.width / VIEW.width;
  const found = [];
  let measured = 0;

  for (const rect of rects) {
    const box = {
      left: Math.max(0, Math.floor(rect.left * scale)),
      top: Math.max(0, Math.floor(rect.top * scale)),
      right: Math.min(info.width, Math.ceil(rect.right * scale)),
      bottom: Math.min(info.height, Math.ceil(rect.bottom * scale)),
    };

    for (const [backdrop, colorAt] of Object.entries(BACKDROPS)) {
      const share = unreadableShare(shots, info.width, box, colorAt);

      if (share === null) continue;
      measured++;

      if (share <= MOST_UNREADABLE) continue;
      const percent = Math.round(share * 100);

      found.push(`${name}: "${rect.words}" on a ${backdrop} backdrop (${percent}% unreadable)`);
    }
  }

  if (measured === 0) found.push(`${name}: no text was drawn`);

  return found;
}

// A widget added without a sample would pass unseen.
function unsampledWidgets() {
  const known = new Set(Object.values(samples).map((picture) => picture.file).concat(noText));

  return readdirSync(assets).filter((file) => file.endsWith('.vue') && !known.has(file));
}

if (!contrast) mkdirSync(output, { recursive: true });

const problems = contrast ? unsampledWidgets().map((file) => `${file}: has no sample, so it is not checked`) : [];

const browser = await chromium.launch();
const context = await browser.newContext({ viewport: VIEW, deviceScaleFactor: 2 });
const page = await context.newPage();

page.on('requestfailed', (request) => {
  if (!request.url().includes('/api/')) console.log('request failed:', request.url().slice(0, 140), request.failure()?.errorText);
});
page.on('pageerror', (error) => console.log('page error:', error.message.slice(0, 300)));
await page.route(`${address}/__capture-widgets`, (route) => route.fulfill({ contentType: 'text/html', body: harness }));
await routeWidgetFiles(page, address, dashboard);
await page.goto(`${address}/__capture-widgets`);

for (const [name, picture] of Object.entries(pictures)) {
  if (wanted.length > 0 && !wanted.includes(name)) continue;

  try {
    if (contrast) problems.push(...(await unreadableLines(page, name, picture)));
    else await takeStill(page, name, picture);
  } catch (error) {
    console.log(`FAILED ${name}: ${error.message.slice(0, 400)}`);

    if (contrast) problems.push(`${name}: did not render`);
  }
}

await browser.close();

if (contrast) {
  for (const problem of problems) console.log(problem);

  console.log(`backdrop contrast: ${problems.length} problem(s)`);
  process.exitCode = problems.length > 0 ? 1 : 0;
}
