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
// node scripts/capture-showcase.mjs <dev server address> [output folder] [area or area-kind ...]
import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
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

// The overlay the home page's code editor picture shows: short enough that all of it is in view, and with no file
// header (Stoney, 2026-12-22: "the whole code fits within the 35 lines and without copyright header"). It is real
// overlay code: the editor builds its settings form and the preview runs it on the recap below.
const shortRecap = `<script setup lang="ts">
import { ref } from 'vue';

const settings = NomNomz.defineSettings({
  title: field.text('Thanks for watching!', { label: 'Title' }),
  showChatters: field.toggle(true, { label: 'Top chatters' }),
  accentColor: field.color('#ff2d6f', { label: 'Accent color' }),
});
const recap = ref<NnzStreamStatsDto>();

NomNomz.on('raid_recap.show', (stats) => {
  recap.value = stats;
});
</script>

<template>
  <section v-if="recap" class="nnz-widget nnz-card recap">
    <h1>{{ settings.title }}</h1>
    <p>{{ recap.peakViewers }} peak viewers</p>
    <p>{{ recap.followers }} new followers</p>
    <ol v-if="settings.showChatters && recap.topChatters">
      <li v-for="chatter in recap.topChatters" :key="chatter.name">
        {{ chatter.name }}: {{ chatter.count }} messages
      </li>
    </ol>
  </section>
</template>

<style scoped>
.recap {
  width: 28rem;
  zoom: 2.4;
}
</style>
`;
// The settings form of that code, as the bot answers it once the code is saved.
const plain = (text) => ({ key: '', text });
const shortRecapForm = {
  widgetKey: 'raid_recap',
  name: 'Raid Recap',
  fields: [
    { key: 'title', label: plain('Title'), type: 'text', group: plain('Settings'), default: 'Thanks for watching!' },
    { key: 'showChatters', label: plain('Top chatters'), type: 'bool', group: plain('Settings'), default: true },
    { key: 'accentColor', label: plain('Accent color'), type: 'color', group: plain('Settings'), default: '#ff2d6f' },
  ],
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
    source: shortRecap,
    schema: shortRecapForm,
    events: [['raid_recap.show', recap, 6000]],
  },
};

const types = readFileSync(join(dashboard, 'src', 'api', 'nnz-widget.d.ts'), 'utf8');

// Each picture is a staged close-up: the page body tells the story without the app frame around it, and a peek
// card beside it shows one more thing the feature can do. `window` is the browser size, `main` the part shown
// ('body' is the page under its header, null the whole window, else a selector), `act` what a person does first,
// `peek` a second part shown as a floating card (`open` brings it up, `part` is its selector).
// One desktop window for every picture, so each page draws the layout a streamer sees on a desktop. Below about
// 1640 px the music board, among others, falls back to its narrow layout (Stoney, 2026-12-09: "can you get some
// consistency please").
const desktop = [1640, 922];
const views = {
  'editor-hero': {
    main: null,
    act: showSettingsForm,
    peek: { open: (page) => openTool(page, 'sdk'), part: '[data-tool-window="sdk"]' },
  },
  'editor-group': { main: null, act: (page) => openTool(page, 'settings') },
  'music-hero': {
    main: 'body',
    peek: { open: openRequestRules, part: '[data-slot="side-panel"]' },
  },
  // The one click the home page promises: the overlay's OBS dialog with a scene picked, so "Add to OBS" puts it on
  // stream (Stoney, 2026-12-09: "use the REAL one click showcase").
  'widgets-group': { main: null, act: openAddToObs },
  // One card on a tall page: show the card, not the empty page under it.
  'platforms-hero': { main: 'main [data-slot="panel-card"]' },
};
const defaultView = { main: 'body' };

async function openTool(page, tool) {
  await page.locator(`[data-tool="${tool}"]`).first().click();
  await page.locator(`[data-tool-window="${tool}"]`).waitFor();
  await page.waitForTimeout(800);
}

// The settings form the editor builds from the code, beside the code that declares it.
async function showSettingsForm(page) {
  await openTool(page, 'settings');
  await suggestSettings(page);
}

async function openAddToObs(page) {
  // The overlay the page has open (Event Ticker), so the dialog and the page tell one story.
  await page.locator('[data-overlay-row]').filter({ hasText: 'Event Ticker' }).locator('[data-obs-setup-open]').click();
  await page.locator('[data-obs-add-to-scene]').waitFor();
  await page.locator('[data-obs-add-scene]').click();
  await page.getByRole('option').first().click();
  await page.waitForTimeout(800);
}

async function openRequestRules(page) {
  await page.getByRole('button', { name: 'Request rules' }).click();
  await page.locator('[data-slot="side-panel"]').waitFor();
  await page.waitForTimeout(800);
}

// The editor's own suggestion list, opened on a line that compiles, so the preview keeps running.
async function suggestSettings(page) {
  const line = page.locator('.monaco-editor .view-line').filter({ hasText: /const\s+settings/ }).first();

  await line.click({ position: { x: 100, y: 8 } });
  await page.keyboard.press('Home');

  for (const _ of 'const settings = NomNomz.') await page.keyboard.press('ArrowRight');

  await page.keyboard.press('Control+Space');
  await page.waitForTimeout(1500);
}

// The box of a part: the whole window, the page under its header, or one element.
async function boxOf(page, main, [width, height]) {
  if (main === null) return { x: 0, y: 0, width, height };

  const target = main === 'body' ? 'main' : main;
  const measure = () => page.locator(target).first().evaluate(paddedContent, { pad: PAD, skipHeader: main === 'body' });
  const box = await measure();

  // The page scrolls inside its own panel, so cards below the window are never painted: grow the window to them.
  if (box.y + box.height <= height) return box;

  await page.setViewportSize({ width, height: Math.ceil(box.y + box.height) });
  await page.waitForTimeout(600);

  return measure();
}

// Every picture has the same rim on all four sides (Stoney, 2026-12-09: "they need to have a uniform padding"):
// the box is the union of the painted cards under the part, grown by one pad, whatever the page's own padding is.
// Painted means a background or a border of its own; plain layout wrappers span the window and do not count.
const PAD = 24;

function paddedContent(element, { pad, skipHeader }) {
  const header = skipHeader ? element.firstElementChild : null;
  const below = header ? header.getBoundingClientRect().bottom : -Infinity;
  // The rim above the cards reaches into the header strip; hide it so the rim is plain page.
  if (header) header.style.visibility = 'hidden';
  const painted = (node) => {
    const style = getComputedStyle(node);
    const fill = style.backgroundColor !== 'rgba(0, 0, 0, 0)' && style.backgroundColor !== 'transparent';

    return fill || parseFloat(style.borderTopWidth) > 0 || parseFloat(style.borderLeftWidth) > 0;
  };
  const cards = [...element.querySelectorAll('*')].filter(
    (node) => !header?.contains(node) && painted(node),
  );
  const shown = (box) => box.width && box.height && box.right > 0 && box.left < innerWidth;
  const under = (cards.length ? cards : [element])
    .map((node) => node.getBoundingClientRect())
    .filter((box) => shown(box) && box.top >= below);
  // A page whose first part is the page itself has nothing under a header: the picture is the whole part.
  if (under.length === 0 && header) header.style.visibility = '';
  const boxes = under.length ? under : [element.getBoundingClientRect()];
  const left = Math.min(...boxes.map((box) => box.left));
  const top = Math.min(...boxes.map((box) => box.top));
  const right = Math.max(...boxes.map((box) => box.right));
  const bottom = Math.max(...boxes.map((box) => box.bottom));

  return { x: left - pad, y: top - pad, width: right - left + pad * 2, height: bottom - top + pad * 2 };
}

async function shot(page, box) {
  const png = await page.screenshot({ clip: box, type: 'png' });

  return { src: `data:image/png;base64,${png.toString('base64')}`, ratio: box.width / box.height, width: box.width };
}

// The stage: a quiet dark backdrop with one soft glow of the brand color, the main part as a large card and the
// peek as a smaller card over its lower right corner. One radius per layer, the inner card smaller (concentric).
function stageHtml(main, peek) {
  const card = 'position:absolute;overflow:hidden;border:1px solid rgb(255 255 255 / .09);background:#111113;';
  // The main card keeps the shape of its part, as large as the stage allows.
  const room = peek
    ? [1500, 936]
    : [1680, 936];
  const mainWidth = Math.min(room[0], room[1] * main.ratio);
  const mainHeight = mainWidth / main.ratio;
  const mainLeft = peek
    ? 72
    : (1920 - mainWidth) / 2;
  const mainBox = `left:${mainLeft}px;top:${(1080 - mainHeight) / 2}px;width:${mainWidth}px;height:${mainHeight}px;`
    + 'border-radius:20px;box-shadow:0 40px 120px rgb(0 0 0 / .55)';
  // The peek uses the main card's scale, lifted a little, so its text never looks twice as large as the page.
  const scale = mainWidth / main.width;
  const peekWidth = Math.min(560, (peek?.width ?? 0) * scale * 1.2);
  const peekFull = peekWidth / (peek?.ratio ?? 1);
  const peekHeight = Math.min(700, peekFull);
  const peekBox = `right:72px;bottom:72px;width:${peekWidth}px;height:${peekHeight}px;border-radius:16px;`
    + 'box-shadow:0 30px 90px rgb(0 0 0 / .7),0 0 0 1px rgb(0 0 0 / .4)';
  const image = 'width:100%;height:100%;object-fit:cover;object-position:left top;display:block';
  // A peek taller than its card fades out, so the cut reads as "there is more", not as a broken picture.
  const fade = peekFull > peekHeight
    ? ';mask-image:linear-gradient(#000 78%,transparent)'
    : '';

  return `<!doctype html><html><body style="margin:0;width:1920px;height:1080px;overflow:hidden;
    background:radial-gradient(1200px 700px at 12% 0%,rgb(255 45 111 / .16),transparent 70%),#09090b">
    <div style="${card}${mainBox}"><img style="${image}" src="${main.src}"></div>
    ${peek ? `<div style="${card}${peekBox}"><img style="${image}${fade}" src="${peek.src}"></div>` : ''}
  </body></html>`;
}

// The visual editor draws each overlay in a closed frame; its sample pictures come from this dev server, which the
// browser otherwise refuses a closed frame as a local address.
const browser = await chromium.launch({
  args: ['--disable-features=LocalNetworkAccessChecks,PrivateNetworkAccessChecks,BlockInsecurePrivateNetworkRequests'],
});
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 2, colorScheme: 'dark' });
const stage = await browser.newPage({ viewport: { width: 1920, height: 1080 } });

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
  // The pictures are English, whatever language the machine that takes them speaks.
  localStorage.setItem('nnz.locale', 'en');
  localStorage.setItem('nnz.editor.tool.bottom', 'none');
  localStorage.setItem('nnz.editor.minimap', 'false');
  localStorage.setItem('nnz.editor.asideWidth', '560');
  localStorage.setItem('nnz.editor.preview.backdrop', 'game');
});


// The page part on its own, at its own shape, with no staged backdrop: the home page shows it as it is, since the
// page is its own frame (Stoney, 2026-12-09: "They don't need another frame").
async function writePage(area, main, name = `${area}-page`) {
  const width = Math.round(main.width);
  const height = Math.round(main.width / main.ratio);

  await stage.setViewportSize({ width, height });
  await stage.setContent(`<!doctype html><body style="margin:0;background:#000"><img style="display:block;width:${width}px;height:${height}px" src="${main.src}"></body>`);
  await stage.waitForFunction(() => [...document.images].every((image) => image.complete));
  const session = await stage.context().newCDPSession(stage);
  const { data } = await session.send('Page.captureScreenshot', {
    format: 'webp',
    quality: 90,
    clip: { x: 0, y: 0, width, height, scale: 2 },
  });

  writeFileSync(join(output, `${name}.webp`), Buffer.from(data, 'base64'));
  await stage.setViewportSize({ width: 1920, height: 1080 });
  console.log('taken', area, 'page', `${width}x${height}`);
}

async function open() {
  // A fresh dev server prepares its packages on the first load, which can take minutes.
  await page.goto(`${address}/capture.html`, { timeout: 300_000 });
  await page.locator('html[data-capture-ready="true"]').waitFor({ state: 'attached', timeout: 120_000 });
}

await open();

const pages = await page.evaluate(() => window.showcase.views);

for (const { area, kind, frame } of pages) {
  // An area names all its pictures; "editor-group" names one, and "commands-frames" the area's frames.
  const asked = frame ? `${area}-frames` : `${area}-${kind}`;

  if (areas.length > 0 && !areas.includes(area) && !areas.includes(asked)) continue;

  const view = views[`${area}-${kind}`] ?? defaultView;

  await page.setViewportSize({ width: desktop[0], height: desktop[1] });
  await open();

  const editor = area === 'editor'
    ? editors[kind]
    : null;

  if (editor) {
    await page.evaluate((data) => window.showcase.useEditorData(data), {
      source: editor.source ?? readFileSync(join(widgets, 'Assets', editor.file), 'utf8'),
      types,
      schema: editor.schema,
      samples: Object.fromEntries(editor.events.map(([type, data]) => [type, data])),
    });
  }

  await page.evaluate(([name, view, state]) => window.showcase.draw(name, view, state), [area, kind, frame]);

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

  const main = await shot(page, await boxOf(page, view.main, desktop));

  // A frame is the page part alone, beside the area's own page picture.
  if (frame) {
    await writePage(`${area}-${frame}`, main);
    continue;
  }

  // boxOf hid the page header for the rim; the peek may need a button in it.
  await page.evaluate(() => {
    const header = document.querySelector('main')?.firstElementChild;
    if (header instanceof HTMLElement) header.style.visibility = '';
  });
  let peek = null;

  if (view.peek) {
    await page.keyboard.press('Escape');
    await view.peek.open(page);
    peek = await shot(page, await page.locator(view.peek.part).first().boundingBox());
  }

  await stage.setContent(stageHtml(main, peek));
  await stage.waitForFunction(() => [...document.images].every((image) => image.complete));
  const staged = await stage.context().newCDPSession(stage);
  const { data } = await staged.send('Page.captureScreenshot', { format: 'webp', quality: 90 });

  writeFileSync(join(output, `${area}-${kind}.webp`), Buffer.from(data, 'base64'));
  console.log('taken', area, kind);

  // The page picture is the group view, except music: its group view is the TTS page, and the home page shows the
  // music player, which is its hero view.
  const pageKind = area === 'music'
    ? 'hero'
    : 'group';

  if (kind === pageKind) {
    await writePage(area, main);
  }
}

// The features page: one picture per feature, the page under its header ("features" names them all,
// "feature-quotes" one). They land in the folder `features` of the output folder.
const features = await page.evaluate(() => window.showcase.features);
// A long page shows its top: the features page frames every picture alike, 16 wide and 10 high.
const tallest = Math.round(desktop[0] / 1.6);
// The size of the live frame on the features page (FRAME in src/views/site/features/preview/featureFrame.ts).
const liveFrame = [1640, 1025];
// The same on a narrow screen (PHONE_FRAME there). SHOWCASE_PHONE_ONLY=1 takes only these.
const phoneFrame = [390, 700];
const phoneOnly = process.env.SHOWCASE_PHONE_ONLY === '1';
// The pictures that exist, with their sizes: the features page shows a picture only when it is listed here.
const listed = join(dashboard, 'src', 'views', 'site', 'features', 'components', 'featurePictures.json');
const sizes = JSON.parse(readFileSync(listed, 'utf8'));

// A feature that lives in a dialog: the buttons that open it, in order; the picture is the dialog.
const inDialog = {
  gallery: (shown) => [
    shown.locator('[data-slot="page-create"] button').first(),
    shown.getByRole('button', { name: 'Choose from the catalog' }),
  ],
  recap: (shown) => [shown.locator('[data-recap-open]').first()],
};

async function featureBox(feature) {
  const openers = inDialog[feature];

  if (!openers) return boxOf(page, 'body', desktop);

  for (const opener of openers(page)) {
    await opener.click();
    await page.waitForTimeout(1500);
  }

  return page.locator('[role="dialog"]').first().boundingBox();
}

mkdirSync(join(output, 'features'), { recursive: true });

for (const feature of features) {
  if (areas.length > 0 && !areas.includes('features') && !areas.includes(`feature-${feature}`)) continue;

  // The dev server loads the page again when a source file changes under it; such a picture is taken once more.
  for (const attempt of [1, 2, 3]) {
    try {
      // A feature with a live page: the picture is that page's own first sight, at the frame's size, so the live
      // page takes over without a jump and no picture is ever stretched.
      if (!inDialog[feature] && feature !== 'codeEditor') {
        // Two pictures: the frame of a wide screen (<key>.webp) and the frame of a phone (<key>.phone.webp).
        for (const [kind, [width, height]] of [['', liveFrame], ['.phone', phoneFrame]]) {
          if (phoneOnly && kind === '') continue;

          await page.setViewportSize({ width, height });
          await page.goto(`${address}/feature-preview.html?feature=${feature}`, { waitUntil: 'load', timeout: 300_000 });
          await page.waitForTimeout(3000);
          // A slow first load still shows its loading rows here; a picture of those shows nothing of the feature.
          await page.waitForFunction(() => document.querySelector('[aria-busy="true"]') === null, null, { timeout: 60_000 });
          await page.evaluate(() => document.activeElement?.blur?.());

          await writePage(feature, await shot(page, { x: 0, y: 0, width, height }), join('features', `${feature}${kind}`));
        }

        sizes[feature] = [...liveFrame];
        break;
      }

      await page.setViewportSize({ width: desktop[0], height: desktop[1] });
      await open();
      await page.evaluate((key) => window.showcase.drawFeature(key), feature);
      const box = await featureBox(feature);
      const height = Math.min(box.height, tallest);

      await writePage(feature, await shot(page, { ...box, height }), join('features', feature));
      sizes[feature] = [Math.round(box.width), Math.round(height)];
      break;
    } catch (error) {
      console.log('again', feature, attempt, String(error).slice(0, 120));
    }
  }
}

// The code editor's feature picture is the home page's own editor picture: one editor, one picture of it.
copyFileSync(join(output, 'editor-page.webp'), join(output, 'features', 'codeEditor.webp'));
sizes.codeEditor = [1640, 922];

writeFileSync(listed, `${JSON.stringify(sizes, null, 2)}\n`);

await browser.close();
