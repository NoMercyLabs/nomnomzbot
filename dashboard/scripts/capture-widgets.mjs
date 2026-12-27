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

const dashboard = fileURLToPath(new URL('..', import.meta.url));
const assets = join(dashboard, '..', 'server', 'src', 'NomNomzBot.Infrastructure', 'Content', 'Widgets', 'Assets');
const contrast = process.argv.includes('--contrast');
const given = process.argv.slice(2).filter((word) => word !== '--contrast');
const [address = 'http://localhost:5173', ...rest] = given;
const output = rest[0] ?? join(dashboard, 'public', 'brand', 'widgets');
const wanted = contrast ? rest : rest.slice(1);
const VIEW = { width: 1920, height: 1080 };
const PAD = 24;

// Sample pictures. Badges and default avatars are Twitch's own public CDN images (the same global badge set the bot
// resolves into a chat message's `badges[].urls`: "1", "2" and "4" are the 1x, 2x and 4x files). The covers are
// pretend albums drawn for this page (public/brand/covers), served by the dev server.
const CDN = 'https://static-cdn.jtvnw.net';
const badgeSets = {
  broadcaster: '5527c58c-fb7d-422d-b71b-f309dcb85cc1',
  moderator: '3267646d-33f0-4b17-b3df-f923a41db1d0',
  vip: 'b817aba4-fad8-49e2-b88a-7cc744dfa6ec',
  subscriber: '5d9f2208-5dd8-11e7-8513-2ff4adfae661',
  bits: '73b5c3fb-24f9-4a82-a852-2f475b59411c',
};
const badge = (setId, id = '1') => ({ setId, id, urls: { 1: `${CDN}/badges/v1/${badgeSets[setId]}/1`, 2: `${CDN}/badges/v1/${badgeSets[setId]}/2`, 4: `${CDN}/badges/v1/${badgeSets[setId]}/3` } });
// Twitch draws a viewer's default picture in their chat colour, so each sample viewer has one colour for both: the
// picture's background is exactly that Twitch chat colour. The bot speaks with its own picture, the app icon.
const defaultPicture = (uuid) => `${CDN}/user-default-pictures-uv/${uuid}-profile_image-300x300.png`;
const people = {
  nite_owl22: { color: '#1E69FF', avatarUrl: defaultPicture('998f01ae-def8-11e9-b95c-784f43822e80') },
  toast_goblin: { color: '#D2D2E6', avatarUrl: defaultPicture('ebe4cd89-b4f4-4cd9-adac-2f30151b4209') },
  crumb_tv: { color: '#41145F', avatarUrl: defaultPicture('cdd517fe-def4-11e9-948e-784f43822e80') },
  daisy_plays: { color: '#FA1ED2', avatarUrl: defaultPicture('ead5c8b2-a4c9-4724-b1dd-9f00b46cbd3d') },
  pixel_fox: { color: '#00C8AF', avatarUrl: defaultPicture('13e5fa74-defa-11e9-809c-784f43822e80') },
  NomNomzBot: { color: '#FF2D6F', avatarUrl: `${address}/brand/appicon.webp` },
};
const avatar = (name) => people[name].avatarUrl;
const cover = (slug) => `${address}/brand/covers/${slug}.svg`;

const minutesAgo = (minutes) => new Date(Date.now() - minutes * 60_000).toISOString();
const chat = (id, name, text, extra = {}) => ({
  id: `m${id}`,
  channelId: 'sample',
  userId: `u-${name}`,
  displayName: name,
  username: name,
  message: text,
  fragments: [{ type: 'text', text }],
  userType: '',
  isSubscriber: false,
  isVip: false,
  isModerator: false,
  isBroadcaster: false,
  isCheer: false,
  isCommand: false,
  badges: [],
  bitsAmount: 0,
  color: people[name].color,
  messageType: 'text',
  timestamp: minutesAgo(1),
  avatarUrl: avatar(name),
  provider: 'twitch',
  isArtist: false,
  kind: 'chat',
  ...extra,
});

const recap = {
  stream: { id: 'sample-stream', startedAt: '2026-01-01T18:00:00Z', endedAt: '2026-01-01T22:10:00Z', title: 'Building a new overlay with chat', game: 'Software and Game Development' },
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

const song = (number, title, requestedBy, durationSec, code) => ({ number, title, requestedBy, durationSec, code });
const holder = (name) => ({ id: `u-${name}`, displayName: name, avatarUrl: avatar(name), paint: {} });

// Each picture: the widget file, extra settings, the events (type, data, wait after in ms), when the still is taken
// (`stillAfter` ms after the last event).
// The bot answers a command in chat as its own account (a moderator), so a reply line looks like any other line.
const chatLines = [
  chat(1, 'daisy_plays', 'ok the new overlay looks so good', { isSubscriber: true, badges: [badge('subscriber')] }),
  chat(2, 'pixel_fox', '!socials'),
  chat(3, 'NomNomzBot', 'Find crumb_tv on Twitch, Discord and YouTube: nomnomz.bot/crumb_tv', { isModerator: true, badges: [badge('moderator')] }),
  chat(4, 'nite_owl22', '!roll', { isVip: true, badges: [badge('vip'), badge('bits', '100')] }),
  chat(5, 'NomNomzBot', 'nite_owl22 rolled a 17 (d20)', { isModerator: true, badges: [badge('moderator')], replyParentUserName: 'nite_owl22', replyParentMessageBody: '!roll' }),
  chat(6, 'crumb_tv', 'welcome in everyone, new overlay is live', { isBroadcaster: true, badges: [badge('broadcaster')] }),
];
const chatEvents = (gap) => chatLines.map((line) => ['ChatMessage', line, gap]);

const nowPlaying = (title, artists, slug, requestedBy, durationMs, progressMs) => ['music.nowPlaying', { engine: 'spotify', title, artists, albumArtUrl: cover(slug), durationMs, progressMs, isPlaying: true, requestedBy }, 0];

// The sticker picture of each widget is `<key>`; the others are `<key>-<theme>` (see `themed` below).
const basePictures = {
  chat_box: {
    file: 'chat_box.vue',
    settings: { hideCommands: false },
    events: chatEvents(500),
    stillAfter: 1500,
  },
  tts_caption: {
    file: 'tts_caption.vue',
    events: [['tts_speak', { text: 'welcome in crumb_tv, the new overlay looks amazing', voice: 'Nova', user: 'pixel_fox', durationMs: 20000 }, 0]],
    stillAfter: 1200,
  },
  redemption_alert: {
    file: 'redemption_alert.vue',
    events: [['reward_redeemed', { userDisplayName: 'nite_owl22', rewardTitle: 'Steal the Lucky Feather', cost: 500, userInput: '', avatarUrl: avatar('nite_owl22') }, 0]],
    stillAfter: 1200,
  },
  top_cheerers: {
    file: 'top_cheerers.vue',
    events: [['cheer', { displayName: 'nite_owl22', bits: 500 }, 100], ['cheer', { displayName: 'daisy_plays', bits: 300 }, 100], ['cheer', { displayName: 'pixel_fox', bits: 150 }, 100], ['cheer', { displayName: 'moss_wizard', bits: 100 }, 100], ['cheer', { displayName: 'toast_goblin', bits: 50 }, 100]],
    stillAfter: 1000,
  },
  recent_followers: {
    file: 'recent_followers.vue',
    events: ['tiny_comet', 'byte_baker', 'moss_wizard', 'late_lurker', 'pixel_moth'].map((name) => ['follow', { displayName: name }, 100]),
    stillAfter: 1000,
  },
  countdown_timer: {
    file: 'countdown_timer.vue',
    settings: { durationMs: 1_800_000, label: 'Starting soon' },
    events: [],
    stillAfter: 1000,
  },
  poll_prediction: {
    file: 'poll_prediction.vue',
    events: [['poll_progress', { title: 'What should we build next?', choices: [{ id: 'a', title: 'A new overlay', votes: 42 }, { id: 'b', title: 'Chat games', votes: 27 }, { id: 'c', title: 'Song requests', votes: 14 }] }, 0]],
    stillAfter: 1500,
  },
  alerts: {
    file: 'alerts.vue',
    events: [['resub', { displayName: 'nite_owl22', months: 12, tier: '1000' }, 0]],
    stillAfter: 1200,
  },
  now_playing: {
    file: 'now_playing.vue',
    events: [nowPlaying('Moss Lullaby', ['Toast Goblin'], 'moss-lullaby', 'pixel_fox', 214000, 92000)],
    stillAfter: 1500,
  },
  goal_bar: {
    file: 'goal_bar.vue',
    settings: { metric: 'followers', target: 100, start: 0 },
    events: [['goal', { metric: 'followers', value: 72, target: 100 }, 0]],
    stillAfter: 1800,
  },
  raid_recap: {
    file: 'raid_recap.vue',
    stats: recap,
    events: [['raid_recap.show', recap, 0]],
    stillAfter: 2500,
  },
  socials: {
    file: 'socials.vue',
    settings: { handles: [{ label: 'Twitch', handle: 'crumb_tv' }, { label: 'Discord', handle: 'discord.gg/crumbs' }] },
    events: [],
    stillAfter: 1500,
  },
  event_ticker: {
    file: 'event_ticker.vue',
    settings: { fullWidth: false, width: 1500 },
    // The strip scrolls, so its ends always cut a card in half; the still keeps only the cards wholly inside it.
    wholeCardsIn: '.nnz-ticker',
    events: [
      ['follow', { displayName: 'pixel_fox' }, 150],
      ['subscription', { displayName: 'crumb_tv_fan' }, 150],
      ['cheer', { displayName: 'nite_owl22', bits: 500 }, 150],
      ['raid', { displayName: 'moss_wizard', viewerCount: 23 }, 150],
      ['gift', { displayName: 'daisy_plays', count: 5 }, 150],
    ],
    stillAfter: 5000,
  },
  sr_queue: {
    file: 'sr_queue.vue',
    events: [['sr_queue', { items: [song(1, 'Moss Lullaby', 'pixel_fox', 214, 'K7QM'), song(2, 'Night Bus Home', 'daisy_plays', 187, 'R2TX'), song(3, 'Toast and Thunder', 'nite_owl22', 242, 'B9LD'), song(4, 'Tiny Comet', 'moss_wizard', 163, 'F4NW')] }, 0]],
    stillAfter: 1200,
  },
  lucky_feather: {
    file: 'lucky_feather.vue',
    events: [['steal', { newHolder: holder('nite_owl22'), previousHolder: holder('pixel_fox') }, 0]],
    stillAfter: 1500,
  },
};

// Every widget that takes the theme setting is taken in all four themes (`<key>-ink`, ...). The widget code reads
// `overlayTheme` from its settings; raid_recap and the others in this list are taken once in sticker.
const THEMES = ['ink', 'print', 'classic'];
const themed = ['now_playing', 'sr_queue', 'tts_caption', 'chat_box', 'lucky_feather', 'redemption_alert', 'top_cheerers', 'recent_followers', 'socials', 'event_ticker', 'alerts', 'goal_bar', 'countdown_timer', 'poll_prediction'];
// Widgets with text that the home page shows no picture of; only the contrast check plays them.
const checkOnly = {
  scene_starting: {
    file: 'scene_starting.vue',
    events: [],
    stillAfter: 1000,
  },
  scene_brb: {
    file: 'scene_brb.vue',
    events: [],
    stillAfter: 1000,
  },
  scene_ending: {
    file: 'scene_ending.vue',
    settings: { where: 'discord.gg/crumbs' },
    events: [],
    stillAfter: 1000,
  },
  camera_frame: {
    file: 'camera_frame.vue',
    settings: { label: 'crumb_tv' },
    events: [],
    stillAfter: 1000,
  },
  labels: {
    file: 'labels.vue',
    events: [['follow', { displayName: 'pixel_moth' }, 0]],
    stillAfter: 1200,
  },
  custom_data: {
    file: 'custom_data.vue',
    settings: { label: 'Heart rate' },
    events: [['custom.heartrate', { fields: { bpm: 128 } }, 0]],
    stillAfter: 1200,
  },
  raffle: {
    file: 'raffle.vue',
    events: [
      ['game.lobby', { kind: 'round_open', lobbySeconds: 30 }, 100],
      [
        'game.lobby',
        {
          kind: 'join',
          pot: 900,
          entrants: [
            { player: 'daisy_plays', stake: 500 },
            { player: 'pixel_fox', stake: 400 },
          ],
        },
        0,
      ],
    ],
    stillAfter: 1200,
  },
  sub_train: {
    file: 'sub_train.vue',
    events: [['gift', { displayName: 'daisy_plays', count: 5 }, 0]],
    stillAfter: 1200,
  },
};

// No text to read: sound only, or pictures only.
const noText = ['audio.vue', 'music_player.vue', 'emote_wall.vue', 'media_pop.vue'];
// Text this check cannot play yet: a game round, an outside video player, a free-form effect.
const notPlayed = ['drop_game.vue', 'media_share.vue', 'shoutout_clip.vue', 'stage.vue'];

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

const harness = '<!doctype html><html><head><meta charset="utf-8"><style>html,body{margin:0;background:transparent;overflow:hidden}</style></head><body></body></html>';

// Runs in the page: builds the widget as the editor preview does and shows it in a sandboxed frame.
async function renderInPage({ source, entry, settings, stats }) {
  const base = '/src/components/code-editor/preview/';
  const [bundler, toolchain, previewSdk, frameDocument, overlayTheme] = await Promise.all([
    import(`${base}bundler.ts`),
    import(`${base}toolchain.ts`),
    import(`${base}preview-sdk.ts`),
    import(`${base}frame-document.ts`),
    import(`${base}overlay-theme.ts`),
  ]);
  const [esbuild, sfc, sdk, theme, vueRuntime] = await Promise.all([
    toolchain.loadEsbuild(),
    toolchain.loadVueSfc(),
    previewSdk.loadPreviewSdk(),
    overlayTheme.loadOverlayTheme(),
    toolchain.loadVueRuntime(),
  ]);
  const files = { [entry]: source };
  const bundle = await bundler.bundleWidget({ esbuild, sfc, files, entry, translate: (key) => key });
  const globals = {
    WIDGET_PREVIEW_STATS: stats,
    WIDGET_ID: 'preview',
    WIDGET_TOKEN: 'preview',
    WIDGET_NAME: 'Preview',
    WIDGET_SETTINGS: settings,
    WIDGET_EVENT_SUBSCRIPTIONS: [],
    WIDGET_ASSETS: {},
  };
  const { srcdoc } = frameDocument.bundleDocument({ globals, sdk, vueRuntime }, bundle.javascript, bundle.css, theme);

  window.__frameErrors = [];
  window.addEventListener('message', (event) => {
    const entry = event.data?.__nnzPreview;

    if (entry && (entry.kind === 'error' || (entry.kind === 'console' && entry.level === 'error')))
      window.__frameErrors.push(entry.message ?? entry.text);
  });
  document.querySelector('iframe')?.remove();

  const frame = document.createElement('iframe');

  frame.setAttribute('sandbox', 'allow-scripts');
  frame.style.cssText = `position:fixed;left:0;top:0;width:${innerWidth}px;height:${innerHeight}px;border:0;background:transparent;color-scheme:light`;
  frame.srcdoc = srcdoc;
  document.body.append(frame);
}

function fire(type, data) {
  document.querySelector('iframe').contentWindow.postMessage({ __nnzFire: { type, data } }, '*');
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
    await page.evaluate(([name, payload]) => fire(name, payload), [type, data]);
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
  const known = new Set(Object.values(samples).map((picture) => picture.file).concat(noText, notPlayed));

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
// The widget's image helper asks the bot's image endpoint first. No bot is behind this page, and none may be
// reached, so that request fails here and the helper falls back to the original picture.
await page.route(`${address}/api/**`, (route) => route.abort());
// The widget asks for a cover with CORS from the sandboxed frame, whose origin is "null": the dev server would
// refuse, so the cover files are served with the header a real image host sends.
await page.route(`${address}/brand/covers/*`, (route) =>
  route.fulfill({
    path: join(dashboard, 'public', 'brand', 'covers', new URL(route.request().url()).pathname.split('/').pop()),
    contentType: 'image/svg+xml',
    headers: { 'Access-Control-Allow-Origin': '*' },
  }));
// The bot's own chat picture, served the same way so the widget's frame may draw it.
await page.route(`${address}/brand/appicon.webp`, (route) =>
  route.fulfill({
    path: join(dashboard, 'public', 'brand', 'appicon.webp'),
    contentType: 'image/webp',
    headers: { 'Access-Control-Allow-Origin': '*' },
  }));
await page.goto(`${address}/__capture-widgets`);
await page.exposeFunction('__noop', () => {});
await page.evaluate(`window.fire = ${fire.toString()}`);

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

  console.log(`backdrop contrast: ${problems.length} problem(s); not played: ${notPlayed.join(', ')}`);
  process.exitCode = problems.length > 0 ? 1 : 0;
}
