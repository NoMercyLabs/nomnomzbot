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

// The sample settings and events that put each shipped overlay widget on screen. A sample is the widget file, extra
// settings, the events (type, data, wait after in ms) and when the still is taken (`stillAfter` ms after the last
// event). `served` widgets read files of the bot, so their frame is a served page.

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

function badge(setId, id = '1') {
  const file = (scale) => `${CDN}/badges/v1/${badgeSets[setId]}/${scale}`;

  return { setId, id, urls: { 1: file(1), 2: file(2), 4: file(4) } };
}

// Twitch draws a viewer's default picture in their chat color, so each sample viewer has one color for both: the
// picture's background is exactly that Twitch chat color. The bot speaks with its own picture, the app icon.
function viewer(color, uuid) {
  const avatarUrl = `${CDN}/user-default-pictures-uv/${uuid}-profile_image-300x300.png`;

  return { color, avatarUrl };
}

const song = (number, title, requestedBy, durationSec, code) =>
  ({ number, title, requestedBy, durationSec, code });

const EMOTE = `${CDN}/emoticons/v2/25/default/dark/2.0`;

/** The samples for a dev server at `address`, which serves the sample pictures. */
export function widgetSamples(address) {
  const people = {
    nite_owl22: viewer('#1E69FF', '998f01ae-def8-11e9-b95c-784f43822e80'),
    toast_goblin: viewer('#D2D2E6', 'ebe4cd89-b4f4-4cd9-adac-2f30151b4209'),
    crumb_tv: viewer('#41145F', 'cdd517fe-def4-11e9-948e-784f43822e80'),
    daisy_plays: viewer('#FA1ED2', 'ead5c8b2-a4c9-4724-b1dd-9f00b46cbd3d'),
    pixel_fox: viewer('#00C8AF', '13e5fa74-defa-11e9-809c-784f43822e80'),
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

  const holder = (name) => ({ id: `u-${name}`, displayName: name, avatarUrl: avatar(name), paint: {} });
  const moderator = { isModerator: true, badges: [badge('moderator')] };

  // The bot answers a command in chat as its own account (a moderator), so a reply line looks like any other line.
  const chatLines = [
    chat(1, 'daisy_plays', 'ok the new overlay looks so good', {
      isSubscriber: true,
      badges: [badge('subscriber')],
    }),
    chat(2, 'pixel_fox', '!socials'),
    chat(3, 'NomNomzBot', 'Find crumb_tv on Twitch, Discord and YouTube: nomnomz.bot/crumb_tv', moderator),
    chat(4, 'nite_owl22', '!roll', { isVip: true, badges: [badge('vip'), badge('bits', '100')] }),
    chat(5, 'NomNomzBot', 'nite_owl22 rolled a 17 (d20)', {
      ...moderator,
      replyParentUserName: 'nite_owl22',
      replyParentMessageBody: '!roll',
    }),
    chat(6, 'crumb_tv', 'welcome in everyone, new overlay is live', {
      isBroadcaster: true,
      badges: [badge('broadcaster')],
    }),
  ];
  // One line from each platform the chat box mixes.
  const platformLines = [
    chat(11, 'daisy_plays', 'hello from Twitch'),
    chat(12, 'pixel_fox', 'hello from Kick', { provider: 'kick' }),
    chat(13, 'nite_owl22', 'hello from YouTube', { provider: 'youtube' }),
  ];
  const chatEvents = (lines, gap) => lines.map((line) => ['ChatMessage', line, gap]);

  const nowPlaying = {
    engine: 'spotify',
    title: 'Moss Lullaby',
    artists: ['Toast Goblin'],
    albumArtUrl: cover('moss-lullaby'),
    durationMs: 214000,
    progressMs: 92000,
    isPlaying: true,
    requestedBy: 'pixel_fox',
  };
  const cheers = [
    ['nite_owl22', 500],
    ['daisy_plays', 300],
    ['pixel_fox', 150],
    ['moss_wizard', 100],
    ['toast_goblin', 50],
  ];
  const followers = ['tiny_comet', 'byte_baker', 'moss_wizard', 'late_lurker', 'pixel_moth'];
  const socialHandles = [
    { label: 'Twitch', handle: 'crumb_tv' },
    { label: 'Discord', handle: 'discord.gg/crumbs' },
  ];
  const queue = [
    song(1, 'Moss Lullaby', 'pixel_fox', 214, 'K7QM'),
    song(2, 'Night Bus Home', 'daisy_plays', 187, 'R2TX'),
    song(3, 'Toast and Thunder', 'nite_owl22', 242, 'B9LD'),
    song(4, 'Tiny Comet', 'moss_wizard', 163, 'F4NW'),
  ];
  const poll = {
    title: 'What should we build next?',
    choices: [
      { id: 'a', title: 'A new overlay', votes: 42 },
      { id: 'b', title: 'Chat games', votes: 27 },
      { id: 'c', title: 'Song requests', votes: 14 },
    ],
  };

  // The pictures of the home page.
  const basePictures = {
    chat_box: {
      file: 'chat_box.vue',
      settings: { hideCommands: false },
      events: chatEvents(chatLines, 500),
      stillAfter: 1500,
    },
    tts_caption: {
      file: 'tts_caption.vue',
      events: [['tts_speak', {
        text: 'welcome in crumb_tv, the new overlay looks amazing',
        voice: 'Nova',
        user: 'pixel_fox',
        durationMs: 20000,
      }, 0]],
      stillAfter: 1200,
    },
    redemption_alert: {
      file: 'redemption_alert.vue',
      events: [['reward_redeemed', {
        userDisplayName: 'nite_owl22',
        rewardTitle: 'Steal the Lucky Feather',
        cost: 500,
        userInput: '',
        avatarUrl: avatar('nite_owl22'),
      }, 0]],
      stillAfter: 1200,
    },
    top_cheerers: {
      file: 'top_cheerers.vue',
      events: cheers.map(([displayName, bits]) => ['cheer', { displayName, bits }, 100]),
      stillAfter: 1000,
    },
    recent_followers: {
      file: 'recent_followers.vue',
      events: followers.map((displayName) => ['follow', { displayName }, 100]),
      stillAfter: 1000,
    },
    countdown_timer: {
      file: 'countdown_timer.vue',
      settings: { durationSeconds: 1800, label: 'Starting soon' },
      events: [],
      stillAfter: 1000,
    },
    poll_prediction: {
      file: 'poll_prediction.vue',
      events: [['poll_progress', poll, 0]],
      stillAfter: 1500,
    },
    alerts: {
      file: 'alerts.vue',
      events: [['resub', { displayName: 'nite_owl22', months: 12, tier: '1000' }, 0]],
      stillAfter: 1200,
    },
    now_playing: {
      file: 'now_playing.vue',
      events: [['music.nowPlaying', nowPlaying, 0]],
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
      settings: { handles: socialHandles },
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
      events: [['sr_queue', { items: queue }, 0]],
      stillAfter: 1200,
    },
    lucky_feather: {
      file: 'lucky_feather.vue',
      events: [['steal', { newHolder: holder('nite_owl22'), previousHolder: holder('pixel_fox') }, 0]],
      stillAfter: 1500,
    },
  };

  const dropRound = { kind: 'round_open', gameType: 'parachute', target: 50, radius: 10, lobbySeconds: 30 };
  const drop = {
    kind: 'drop',
    dropId: 1,
    player: 'daisy_plays',
    landed: 0,
    landingX: 50,
    distance: 0,
    hit: true,
    score: 100,
    seed: '12345',
    spawnX: 20,
    path: null,
    flightMs: null,
  };
  const media = {
    command: 'load',
    requestId: 'sample-request',
    sourceType: 'twitch_clip',
    mediaRef: 'SampleClip',
    title: 'The best landing of the night',
    volume: 0,
  };
  const shoutout = { clipId: 'SampleClip', title: 'A very close finish', creatorName: 'pixel_fox' };
  const runner = { preset: 'run_across', text: 'GO crumb_tv GO', durationMs: 6000, intensity: 6, color: '' };

  // Widgets with text that the home page shows no picture of; only the checks play them.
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
    drop_game: {
      file: 'drop_game.vue',
      served: true,
      // The theme pack loads after the widget: a drop sent before it is on screen is not drawn.
      readyAfterFirst: '.scene',
      events: [['game.lobby', dropRound, 800], ['game.running', drop, 0]],
      stillAfter: 3000,
    },
    media_share: {
      file: 'media_share.vue',
      events: [['media_share_command', media, 0]],
      stillAfter: 1500,
    },
    shoutout_clip: {
      file: 'shoutout_clip.vue',
      events: [['shoutout_clip_play', shoutout, 0]],
      stillAfter: 1500,
    },
    stage: {
      file: 'stage.vue',
      events: [['stage_effect', runner, 0]],
      stillAfter: 2500,
    },
  };

  // Widgets without text of their own, so the contrast check skips them.
  const pictureOnly = {
    emote_wall: {
      file: 'emote_wall.vue',
      events: [['ChatMessage', chat(21, 'pixel_fox', 'Kappa', {
        fragments: [{ type: 'emote', text: 'Kappa', emote: { urls: { 1: EMOTE, 2: EMOTE, 4: EMOTE } } }],
      }), 0]],
      stillAfter: 500,
    },
    media_pop: {
      file: 'media_pop.vue',
      events: [['media_pop_show', {
        url: cover('moss-lullaby'),
        kind: 'image',
        width: 480,
        height: 270,
        durationMs: 60000,
        volume: 0,
        animation: 'fade',
      }, 0]],
      stillAfter: 500,
    },
  };

  return {
    basePictures,
    checkOnly,
    pictureOnly,
    platformEvents: chatEvents(platformLines, 100),
  };
}

const BLANK_PICTURE = `<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64">
<rect width="64" height="64" fill="#1E69FF"/></svg>`;

/** Answers what the widgets ask a bot or a picture host for. `dashboard` is the dashboard folder. */
export async function routeWidgetFiles(page, address, dashboard) {
  const cors = { 'Access-Control-Allow-Origin': '*' };
  const brand = `${dashboard}/public/brand`;
  const packs = `${dashboard}/../server/src/NomNomzBot.Infrastructure/Content/Widgets/DropPacks`;
  const fileName = (route) => new URL(route.request().url()).pathname.split('/').pop();

  // No bot is behind the page and none may be reached: the widget's image helper falls back to the original.
  await page.route(`${address}/api/**`, (route) => route.abort());
  // The widget asks for a cover with CORS from the sandboxed frame, whose origin is "null": the dev server would
  // refuse, so the files are served with the header a real image host sends.
  await page.route(`${address}/brand/covers/*`, (route) => {
    const path = `${brand}/covers/${fileName(route)}`;

    return route.fulfill({ path, contentType: 'image/svg+xml', headers: cors });
  });
  await page.route(`${address}/brand/appicon.webp`, (route) =>
    route.fulfill({ path: `${brand}/appicon.webp`, contentType: 'image/webp', headers: cors }));
  await page.route(`${address}/overlay/drop-packs/**`, (route) => {
    const parts = new URL(route.request().url()).pathname.split('/').slice(-2);

    return route.fulfill({ path: `${packs}/${parts.join('/')}` });
  });
  await page.route(`${address}/__widget-frame`, async (route) => {
    const body = await page.evaluate(() => window.__widgetDocument);

    return route.fulfill({ contentType: 'text/html', body });
  });
}

/** Stands in for Twitch's picture host, for a run that must not depend on the network. */
export async function routeBlankPictures(page) {
  await page.route(`${CDN}/**`, (route) =>
    route.fulfill({
      contentType: 'image/svg+xml',
      headers: { 'Access-Control-Allow-Origin': '*' },
      body: BLANK_PICTURE,
    }));
}
