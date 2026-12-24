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

// Stoney 2026-12-23, on a saved recap: "This is not my personal stream recap. And the default one is not good for an
// image export." The picture is taken from the channel's own widget in its sandboxed frame, in a real browser.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import { unzipSync } from 'fflate';

import type { JsonObject } from '@/lib/json';
import { serveLikeTheBot, widgetFrame } from './preview-frame';

const PAGE_URL = '/e2e/fixtures/recap-export.html';
const BUILD_TIMEOUT = { timeout: 60_000 } as const;

const SHIPPED_URL = new URL(
  '../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/raid_recap.vue',
  import.meta.url,
);
const SHIPPED = readFileSync(fileURLToPath(SHIPPED_URL), 'utf8');

// A comment with two dashes and an avatar that is gone: neither may cost the streamer the picture.
const PERSONAL = `<script setup>
import { ref } from 'vue';
const stats = ref(null);
NomNomz.on('raid_recap.show', async () => { stats.value = await NomNomz.data.streamStats({ metrics: [] }); });
</script>
<template><div v-if="stats" class="mine">{{ stats.channel.name }} {{ stats.chat.messages }}
<!-- uses --nnz-accent --><img src="https://cdn.example/gone.png" alt=""></div></template>
<style scoped>.mine { position: fixed; inset: 0; background: rgb(200, 0, 100); color: white; }</style>`;

test.use({ headless: true });
test.describe.configure({ timeout: 90_000 });

async function openRecap(
  page: Page,
  source: string,
  query: Record<string, string> = {},
  avatarUrl = '',
): Promise<void> {
  await page.route((url) => url.hostname !== 'localhost', (route) =>
    avatarUrl && route.request().url().startsWith(avatarUrl)
      ? route.fulfill({
          contentType: 'image/svg+xml',
          headers: { 'Access-Control-Allow-Origin': '*' },
          body: '<svg xmlns="http://www.w3.org/2000/svg" width="9" height="9"><path fill="#c80000" d="M0 0H9V9H0Z"/></svg>',
        })
      : route.abort());

  await serveLikeTheBot(page, PAGE_URL);

  await page.route('**/widgets/w-recap/project', (route) =>
    route.fulfill({ json: { data: {
      files: { 'index.vue': source },
      manifest: { entry: 'index.vue', dependencies: {} },
    } } }));

  // No saved build here: the page then builds the same source itself.
  await page.route('**/widgets/w-recap/build', (route) =>
    route.fulfill({ status: 404, json: {} }));

  await page.goto(`${PAGE_URL}?${new URLSearchParams(query)}`);
}

// Saves the picture and reads its size and the color of its pixels at the given points (0 to 1).
async function savedPicture(page: Page, points: [number, number][]) {
  await expect(page.locator('#save')).toBeEnabled(BUILD_TIMEOUT);
  await page.locator('#save').click();
  // The page says why when the picture fails.
  await expect(page.locator('#outcome')).toHaveText(/./, { timeout: 40_000 });
  await expect(page.locator('#outcome')).toHaveText('saved');

  return page.locator('#saved').evaluate(async (img: HTMLImageElement, at) => {
    await img.decode();
    const canvas = document.createElement('canvas');

    canvas.width = img.naturalWidth;
    canvas.height = img.naturalHeight;
    const pen = canvas.getContext('2d')!;

    pen.drawImage(img, 0, 0);

    const colors = at.map(([x, y]) => {
      const left = Math.floor(x * (canvas.width - 1));
      const top = Math.floor(y * (canvas.height - 1));

      return [...pen.getImageData(left, top, 1, 1).data];
    });

    return {
      width: img.naturalWidth,
      height: img.naturalHeight,
      colors,
    };
  }, points);
}

// The stylesheet paints this logo, not an attribute of the drawing itself.
const LOGO = `<script setup>NomNomz.on('raid_recap.show', () => {});</script>
<template><div class="page">logo<svg viewBox="0 0 10 10" preserveAspectRatio="none">
<g><path class="front" d="M0 0H5V10H0Z" /></g><path class="line" d="M7.5 0V10" /></svg></div></template>
<style scoped>.page { position: fixed; inset: 0; background: rgb(0, 0, 0); --brand: rgb(0, 160, 220); }
svg { position: absolute; inset: 0; width: 100%; height: 100%; }
.front { fill: var(--brand); } .line { stroke: var(--brand); stroke-width: 4; }</style>`;

test('a logo colored by the stylesheet is in the saved picture', async ({ page }) => {
  await openRecap(page, LOGO);
  await expect(widgetFrame(page).locator('.front')).toBeAttached(BUILD_TIMEOUT);

  const picture = await savedPicture(page, [[0.25, 0.5], [0.75, 0.5]]);
  const brand = [0, 160, 220, 255];

  expect(picture.colors).toEqual([brand, brand]);
});

// Stoney 2026-12-23: "Don't forget that my personal recap needs my avatar in the bottom left card."
const AVATAR = `<script setup>
import { ref } from 'vue';
const url = ref('');
NomNomz.on('raid_recap.show', async () => {
  url.value = (await NomNomz.data.streamStats({ metrics: ['channel'] })).channel.avatarUrl;
});
</script>
<template><div class="page">avatar<img v-if="url" :src="url" crossorigin="anonymous" alt=""></div></template>
<style scoped>.page { position: fixed; inset: 0; background: rgb(0, 0, 0); }
img { position: absolute; bottom: 0; left: 0; width: 50%; height: 50%; opacity: 0.5; }</style>`;

test('the avatar of the channel is in the saved picture', async ({ page }) => {
  const avatarUrl = 'https://cdn.example/avatar.svg';

  await openRecap(page, AVATAR, {
    stats: JSON.stringify({ channel: { name: 'crumb_tv', avatarUrl } }),
  }, avatarUrl);

  await expect(widgetFrame(page).locator('img')).toBeVisible(BUILD_TIMEOUT);

  const picture = await savedPicture(page, [[0.1, 0.9], [0.9, 0.1]]);

  expect(picture.colors).toEqual([[100, 0, 0, 255], [0, 0, 0, 255]]);
});

test('the saved picture is the channel\'s own recap, edge to edge at the size of the stream', async ({ page }) => {
  await openRecap(page, PERSONAL);
  await expect(widgetFrame(page).locator('.mine')).toHaveText('crumb_tv 1312', BUILD_TIMEOUT);

  const picture = await savedPicture(page, [[0.5, 0.5], [1, 1]]);
  const mine = [200, 0, 100, 255];

  expect(picture).toEqual({
    width: 2560,
    height: 1440,
    colors: [mine, mine],
  });
});

// Stoney 2026-12-24: "can you add a download all button on the recaps?" The background tells which stream was drawn.
const COLORED = `<script setup>
import { ref } from 'vue';
const red = ref(0);
NomNomz.on('raid_recap.show', async () => {
  red.value = (await NomNomz.data.streamStats({ metrics: ['chat'] })).chat.messages;
});
</script>
<template><div v-if="red" class="mine" :style="{ background: 'rgb(' + red + ', 0, 0)' }">{{ red }}</div></template>
<style scoped>.mine { position: fixed; inset: 0; color: white; }</style>`;

// The size of a picture and how red its middle is; runs in the page.
async function redOf(base64: string): Promise<number[]> {
  const img = new Image();

  img.src = `data:image/png;base64,${base64}`;
  await img.decode();

  const pen = document.createElement('canvas').getContext('2d')!;

  pen.drawImage(img, -img.naturalWidth / 2, -img.naturalHeight / 2);

  return [img.naturalWidth, img.naturalHeight, pen.getImageData(0, 0, 1, 1).data[0]!];
}

test('download all gives one zip with the right picture of every recap', async ({ page }, info) => {
  const waiting = page.waitForEvent('download', { timeout: 80_000 });

  await openRecap(page, COLORED, { all: '1' });
  await expect(page.locator('[data-recap-progress]')).toContainText('of 3', BUILD_TIMEOUT);
  await page.screenshot({ path: info.outputPath('progress.png') });

  const download = await waiting;

  expect(download.suggestedFilename()).toBe('recaps.zip');

  const path = await download.path();
  const files = unzipSync(readFileSync(path));
  const drawn: Record<string, number[]> = {};

  for (const [name, bytes] of Object.entries(files)) {
    const base64 = Buffer.from(bytes).toString('base64');

    drawn[name] = await page.evaluate(redOf, base64);
  }

  expect(drawn).toEqual({
    'recap-2026-12-20-2.png': [1920, 1080, 30],
    'recap-2026-12-20.png': [1920, 1080, 20],
    'recap-2026-12-18.png': [2560, 1440, 10],
  });

  await expect(page.getByRole('dialog')).toBeHidden();
});

const SIZES = [
  { w: '2560', h: '1440' },
  { w: '1920', h: '1080' },
  { w: '1080', h: '1920' },
] as const;

for (const size of SIZES) {
  test(`the built-in credits fill a ${size.w} x ${size.h} picture and nothing is cut off`, async ({ page }, info) => {
    const settings: JsonObject = { layout: 'credits', roll: true };

    await openRecap(page, SHIPPED, { ...size, settings: JSON.stringify(settings) });
    const recap = widgetFrame(page).locator('.recap');

    await expect(recap).toHaveAttribute('data-layout', 'grid', BUILD_TIMEOUT);
    await expect(widgetFrame(page).locator('[data-block="chatters"]')).toBeVisible();

    const picture = await savedPicture(page, []);

    expect(picture).toMatchObject({ width: Number(size.w), height: Number(size.h) });

    const png = await page.locator('#saved').getAttribute('src');

    writeFileSync(info.outputPath('recap.png'), png!.split(',')[1]!, 'base64');

    const filled = await recap.evaluate((root) => {
      const cards = [...root.querySelectorAll('[data-block]')].map((card) => card.getBoundingClientRect());
      const left = Math.min(...cards.map((card) => card.left));
      const right = Math.max(...cards.map((card) => card.right));

      return {
        width: (right - left) / innerWidth,
        bottom: Math.max(...cards.map((card) => card.bottom)) / innerHeight,
        cut: [...root.querySelectorAll('[data-block]')]
          .filter((card) => card.scrollHeight > card.clientHeight + 1)
          .map((card) => card.getAttribute('data-block')),
        cutNames: [...root.querySelectorAll('[data-block] .n')]
          .filter((name) => name.scrollWidth > name.clientWidth)
          .map((name) => name.textContent),
      };
    });

    expect(filled.width).toBeGreaterThan(0.85);
    expect(filled.bottom).toBeGreaterThan(0.75);
    expect(filled.bottom).toBeLessThanOrEqual(1);
    expect(filled.cut).toEqual([]);
    expect(filled.cutNames).toEqual([]);
  });
}
