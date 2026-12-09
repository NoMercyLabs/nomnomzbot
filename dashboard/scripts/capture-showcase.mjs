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

// Takes the home page pictures again (public/showcase/README.md).
// node scripts/capture-showcase.mjs <dev server address> [output folder] [area ...]
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { chromium } from '@playwright/test';

const dashboard = fileURLToPath(new URL('..', import.meta.url));
const server = join(dashboard, '..', 'server', 'src');
const widgets = join(server, 'NomNomzBot.Infrastructure', 'Content', 'Widgets');
const [address = 'http://localhost:5173', output = join(dashboard, 'public', 'showcase'), ...areas] = process.argv.slice(2);

// The events the code editor fires into its live preview, in the shape of the bot's own test events: the type,
// the data, and the wait after it in milliseconds.
const round = { target: 50, radius: 12 };
const drop = (dropId, player, landed, spawnX) => ({
  kind: 'drop',
  dropId,
  player,
  landed,
  landingX: landed,
  distance: Math.abs(50 - landed),
  hit: Math.abs(50 - landed) <= 12,
  score: Math.max(0, Math.round(100 - Math.abs(50 - landed) * 8)),
  seed: String(9876543210 + dropId),
  spawnX,
});

const recap = {
  stream: {
    id: 'sample-stream',
    startedAt: '2026-01-01T18:00:00Z',
    endedAt: '2026-01-01T22:10:00Z',
    title: 'Building a new overlay with chat',
    game: 'Software and Game Development',
  },
  channel: { name: 'crumb_tv' },
  duration: 15000,
  peakViewers: 58,
  followers: 4,
  newFollowers: ['pixel_moth', 'byte_baker', 'moss_wizard', 'tiny_comet'],
  subs: { new: 2, resub: 3, gift: 5, total: 10 },
  gifters: [{ name: 'daisy_plays', count: 5 }],
  selfSubs: ['late_lurker', 'toast_goblin'],
  bits: { total: 650, top: [{ name: 'nite_owl22', count: 500 }] },
  raidsIn: [{ name: 'moss_wizard', viewers: 23 }],
  hypeTrain: { level: 3, trains: 1 },
  redemptions: { total: 41, top: [{ name: 'Steal the Lucky Feather', count: 9 }] },
  songRequesters: { total: 26, top: [{ name: 'daisy_plays', count: 8 }] },
  chat: { messages: 1312, uniqueChatters: 47 },
  topChatters: [{ name: 'toast_goblin', count: 164 }, { name: 'daisy_plays', count: 121 }],
  commandsRun: { total: 188, top: [{ name: '!hug', count: 37 }] },
};

const editors = {
  hero: {
    file: 'drop_game.vue',
    events: [
      ['game.lobby', { kind: 'round_open', lobbySeconds: 30, ...round }],
      ['game.running', drop(1, 'daisy_plays', 52.4, 18)],
      ['game.running', drop(2, 'toast_goblin', 27, 70)],
      ['game.running', drop(3, 'pixel_moth', 44.8, 85), 9000],
      // Still in the air on the picture.
      ['game.running', drop(4, 'moss_wizard', 58, 22), 1200],
      ['game.running', drop(5, 'byte_baker', 73, 78), 1200],
      ['game.running', drop(6, 'nite_owl22', 40, 52), 900],
    ],
  },
  group: {
    file: 'raid_recap.vue',
    events: [['raid_recap.show', recap, 6000]],
  },
};

const types = readFileSync(join(dashboard, 'src', 'api', 'nnz-widget.d.ts'), 'utf8');

// Each picture is a close-up: a smaller window, the part that shows the feature, scaled up to 1920x1080 so the
// text stays sharp. `window` is the browser size, `focus` the part (the page without the sidebar when left
// out, the whole window when null), `act` what a person does before the picture (a menu they open).
const views = {
  'editor-hero': { window: [1760, 990], focus: null, act: suggestSettings },
  'editor-group': { window: [1600, 900], focus: null },
  // The music page as a streamer sees it on a desktop: the song playing, the queue, the history and the thanks.
  'music-hero': { window: [1640, 922], focus: 'main' },
};
const defaultView = { window: [1440, 810], focus: 'main' };

// The editor's own suggestion list, opened on a line that compiles, so the preview keeps running.
async function suggestSettings(page) {
  const line = page.locator('.monaco-editor .view-line').filter({ hasText: /const\s+settings/ }).first();

  await line.click({ position: { x: 100, y: 8 } });
  await page.keyboard.press('Home');

  for (const _ of 'const settings = NomNomz.') await page.keyboard.press('ArrowRight');

  await page.keyboard.press('Control+Space');
  await page.waitForTimeout(1500);
}

// The smallest 16:9 box around the focus that stays inside the window.
async function clipOf(page, focus, [width, height]) {
  const box = focus === null
    ? { x: 0, y: 0, width, height }
    : await page.locator(focus).first().boundingBox();
  const wide = Math.min(width, Math.max(box.width, box.height * 16 / 9));
  const tall = wide * 9 / 16;
  const x = Math.min(Math.max(0, box.x + box.width - wide), width - wide);
  const y = Math.min(box.y, height - tall);

  return { x, y, width: wide, height: tall, scale: 1920 / wide };
}

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, colorScheme: 'dark' });

page.on('console', (message) => {
  if (message.text().includes('[preview]') || message.type() === 'error') console.log(message.text().slice(0, 300));
});

// The bot serves these files; the dev server has no bot behind it here.
await page.route('**/editor/preview-frame.*', (route) =>
  route.fulfill({ path: join(server, 'NomNomzBot.Api', 'Assets', 'editor', new URL(route.request().url()).pathname.split('/').pop()) }));

await page.route('**/overlay/drop-packs/**', (route) =>
  route.fulfill({
    path: join(widgets, 'DropPacks', new URL(route.request().url()).pathname.replace('/overlay/drop-packs/', '')),
    headers: { 'Access-Control-Allow-Origin': '*' },
  }));

// The whole editor: the files, the code and the preview; the problems and the minimap are closed.
await page.addInitScript(() => {
  localStorage.setItem('nnz.editor.tool.bottom', 'none');
  localStorage.setItem('nnz.editor.minimap', 'false');
  localStorage.setItem('nnz.editor.asideWidth', '560');
  localStorage.setItem('nnz.editor.preview.backdrop', 'game');
});

const devtools =await page.context().newCDPSession(page);

async function open() {
  await page.goto(`${address}/capture.html`);
  await page.locator('html[data-capture-ready="true"]').waitFor({ state: 'attached', timeout: 120_000 });
}

await open();

const pages = await page.evaluate(() => window.showcase.views);

for (const { area, kind } of pages) {
  if (areas.length > 0 && !areas.includes(area)) continue;

  const view = views[`${area}-${kind}`] ?? defaultView;

  await page.setViewportSize({ width: view.window[0], height: view.window[1] });
  await open();

  const editor = area === 'editor'
    ? editors[kind]
    : null;

  if (editor) {
    await page.evaluate((data) => window.showcase.useEditorData(data), {
      source: readFileSync(join(widgets, 'Assets', editor.file), 'utf8'),
      types,
      samples: Object.fromEntries(editor.events.map(([type, data]) => [type, data])),
    });
  }

  await page.evaluate(([name, view]) => window.showcase.draw(name, view), [area, kind]);

  if (editor) {
    await page.locator('[data-preview-frame]').waitFor({ timeout: 60_000 });
    // The first build of the widget and the type check of its code.
    await page.waitForTimeout(20_000);

    for (const [type, data, waitMs = 700] of editor.events) {
      // The message the editor's own fire button sends (useWidgetPreview.fire).
      await page.locator('iframe[data-preview-frame]').evaluate(
        (frame, fired) => frame.contentWindow.postMessage({ __nnzFire: fired }, '*'),
        { type, data },
      );
      await page.waitForTimeout(waitMs);
    }
  }

  await view.act?.(page);

  if (editor) {
    // The log of the preview names the address the overlay reads from; a streamer sees the bot's.
    await page.evaluate((local) => {
      const texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);

      while (texts.nextNode())
        texts.currentNode.data = texts.currentNode.data.replace(local, 'https://nomnomz.bot');
    }, address);
  }

  const clip = await clipOf(page, view.focus, view.window);
  const { data } = await devtools.send('Page.captureScreenshot', { format: 'webp', quality: 90, clip });

  writeFileSync(join(output, `${area}-${kind}.webp`), Buffer.from(data, 'base64'));
  console.log('taken', area, kind);
}

await browser.close();
