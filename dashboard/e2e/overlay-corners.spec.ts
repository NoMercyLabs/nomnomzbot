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

// Stoney, 2026-12-24: the corners inside an overlay do not follow the corner of their card. The rule measured
// here, on the drawn boxes: inner radius = max(0, outer radius - gap), with the same gap on both sides.
import { readFileSync } from 'node:fs';
import process from 'node:process';

import { expect, type Page, test } from '@playwright/test';

const widgets = `${process.cwd()}/../server/src/NomNomzBot.Infrastructure/Content/Widgets`;
const themeCss = readFileSync(`${widgets}/Theme/overlay-theme.css`, 'utf8');
const chatCss = readFileSync(`${widgets}/Assets/chat_box.vue`, 'utf8')
  .split(/<style scoped>|<\/style>/)[1];

type Look = 'sticker' | 'ink' | 'print' | 'classic';

/** Radius of the outer part and its gap to the first rounded part inside, in pixels of a 1080 canvas. */
interface Corner {
  radius: number;
  gap: number;
}

const FULL_PILL = 999;

const table: Record<Look, Record<'card' | 'pill' | 'line' | 'plain', Corner>> = {
  sticker: {
    card: { radius: 32, gap: 22 },
    pill: { radius: 32, gap: 22 },
    line: { radius: 22, gap: 14 },
    plain: { radius: 26, gap: 18 },
  },
  ink: {
    card: { radius: 36, gap: 19 },
    pill: { radius: FULL_PILL, gap: 14.5 },
    line: { radius: 36.8, gap: 14 },
    plain: { radius: 34, gap: 20 },
  },
  print: {
    card: { radius: 8.7, gap: 20 },
    pill: { radius: 8.7, gap: 20 },
    line: { radius: 6, gap: 14 },
    plain: { radius: 6, gap: 18 },
  },
  classic: {
    card: { radius: 22, gap: 16 },
    pill: { radius: 22, gap: 16 },
    line: { radius: 20, gap: 14 },
    plain: { radius: 20, gap: 14 },
  },
};

/** The corner radius of a position number in a list row. */
const numberRadius: Record<Look, number> = {
  sticker: 1.5,
  ink: 8.5,
  print: 0,
  classic: 0,
};

function markup(look: Look): string {
  // Ink draws an avatar as a full round on purpose, so its corner is measured on a square part.
  const corner = look === 'ink'
    ? 'nnz-num'
    : 'nnz-avatar';

  return `
    <div class="nnz-widget">
      <div class="nnz-card" id="card"><div class="${corner}" id="card-part"></div></div>
      <div class="nnz-pill" id="pill"><div class="nnz-face" id="pill-part"></div><b>Name</b></div>
      <div class="nnz-pill" id="words"><b>Name</b></div>
      <div class="nnz-card" id="list">
        <div class="nnz-row" id="row"><span class="nnz-num" id="number">1</span></div>
      </div>
      <div class="nnz-card" id="goal">
        <div class="nnz-track" id="track"><div class="nnz-fill" id="fill" style="width:60%"></div></div>
      </div>
      <div class="nnz-card" id="moved" style="--nnz-radius:3rem;--nnz-pad:1rem">
        <div class="nnz-avatar" id="moved-part"></div>
      </div>
    </div>
    <div class="nnz-widget nnz-plain">
      <div class="nnz-card" id="plain"><div class="${corner}" id="plain-part"></div></div>
    </div>
    <div class="nnz-widget nnz-chatbox" data-look="${look}" style="font-size:24px">
      <div class="line nnz-plain nnz-card" id="line">
        <span class="head">
          <img class="avatar" id="line-part" alt="" />
          <span class="tag"><span class="name">viewer</span></span>
        </span>
        <span class="body">Hello</span>
      </div>
    </div>`;
}

async function draw(page: Page, look: Look): Promise<void> {
  await page.setViewportSize({ width: 1920, height: 1080 });

  await page.setContent(`<!doctype html><html data-nnz-theme="${look}"><head>
    <style>${themeCss}</style><style>${chatCss}</style></head>
    <body>${markup(look)}</body></html>`);
}

/** The drawn corner of an outer box and of the part in its top left corner. */
async function measure(page: Page, outer: string, part: string) {
  return page.evaluate(
    ([outerId, partId]) => {
      function box(id: string) {
        const element = document.getElementById(id)!;
        const rect = element.getBoundingClientRect();
        const written = parseFloat(getComputedStyle(element).borderTopLeftRadius);

        return {
          rect,
          written,
          half: Math.min(rect.width, rect.height) / 2,
        };
      }

      const around = box(outerId);
      const inside = box(partId);
      const left = inside.rect.left - around.rect.left;
      const drawn = Math.min(around.written, around.half);

      return {
        radius: around.written,
        left,
        top: inside.rect.top - around.rect.top,
        inner: Math.min(inside.written, inside.half),
        follows: Math.min(Math.max(0, drawn - left), inside.half),
      };
    },
    [outer, part] as const,
  );
}

for (const look of ['sticker', 'ink', 'print', 'classic'] as const) {
  for (const [name, id] of [
    ['card', 'card'],
    ['pill', 'pill'],
    ['line', 'line'],
    ['plain', 'plain'],
  ] as const) {
    test(`${look}: the ${name} and the part in its corner`, async ({ page }) => {
      await draw(page, look);
      const corner = await measure(page, id, `${id}-part`);
      const wanted = table[look][name];

      expect.soft(Math.abs(corner.radius - wanted.radius)).toBeLessThanOrEqual(0.5);
      expect.soft(Math.abs(corner.left - wanted.gap)).toBeLessThanOrEqual(0.5);
      expect.soft(Math.abs(corner.top - corner.left)).toBeLessThanOrEqual(0.5);
      expect(Math.abs(corner.inner - corner.follows)).toBeLessThanOrEqual(0.5);
    });
  }

  test(`${look}: a pill with only text keeps its text room`, async ({ page }) => {
    await draw(page, look);
    const room = await page.evaluate(() => {
      const pill = document.getElementById('words')!;

      return parseFloat(getComputedStyle(pill).paddingLeft);
    });

    // 12 units of 1.45px, the room text had before the corners moved.
    expect(room).toBeGreaterThanOrEqual(17.3);
  });

  test(`${look}: the row follows the card and the number follows the row`, async ({ page }) => {
    await draw(page, look);
    const row = await measure(page, 'list', 'row');
    const number = await measure(page, 'row', 'number');

    expect.soft(Math.abs(row.inner - row.follows)).toBeLessThanOrEqual(0.5);
    expect.soft(Math.abs(number.left - number.top)).toBeLessThanOrEqual(0.5);
    expect.soft(Math.abs(number.inner - numberRadius[look])).toBeLessThanOrEqual(0.5);
    expect(Math.abs(number.inner - number.follows)).toBeLessThanOrEqual(0.5);
  });

  test(`${look}: the track follows the card and the fill follows the track`, async ({ page }) => {
    await draw(page, look);
    const track = await measure(page, 'goal', 'track');
    const fill = await measure(page, 'track', 'fill');

    expect.soft(Math.abs(track.inner - track.follows)).toBeLessThanOrEqual(0.5);
    expect(Math.abs(fill.inner - fill.follows)).toBeLessThanOrEqual(0.5);
  });

  test(`${look}: a moved card radius and padding move the inner corner`, async ({ page }) => {
    await draw(page, look);
    const corner = await measure(page, 'moved', 'moved-part');

    expect.soft(Math.abs(corner.radius - 48)).toBeLessThanOrEqual(0.5);
    expect(Math.abs(corner.inner - corner.follows)).toBeLessThanOrEqual(0.5);
  });
}
