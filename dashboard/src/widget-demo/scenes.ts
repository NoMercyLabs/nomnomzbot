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

// The made-up events each homepage demo plays. A widget shows the data of the dashboard page it floats on: the same
// viewers in the same chat colors (sampleChannel), the same songs (replies/music.ts), the same commands
// (replies/commands.ts). Stoney, 2026-12-09: "these chat bubbels do not show the command underneath".
// A viewer has no picture, so the widget draws the silhouette in their chat color, as it does on stream.
import type { JsonObject } from '@/lib/json';
import { items as storeItems } from '@/views/site/home/preview/replies/economy';
import { nowPlaying, tracks } from '@/views/site/home/preview/replies/music';
import { sampleChannel, sampleColor } from '@/views/site/home/sampleChannel';

const CDN = 'https://static-cdn.jtvnw.net';
const BOT = {
  name: 'NomNomzBot',
  color: '#FF2D6F',
  avatarUrl: '/brand/appicon.webp',
};
const badgeSets = {
  broadcaster: '5527c58c-fb7d-422d-b71b-f309dcb85cc1',
  moderator: '3267646d-33f0-4b17-b3df-f923a41db1d0',
  vip: 'b817aba4-fad8-49e2-b88a-7cc744dfa6ec',
  subscriber: '5d9f2208-5dd8-11e7-8513-2ff4adfae661',
} as const;

type Role = keyof typeof badgeSets;

const roles = {
  [sampleChannel.handle]: 'broadcaster',
  [BOT.name]: 'moderator',
  mod_kris: 'moderator',
  nite_owl22: 'vip',
  daisy_plays: 'subscriber',
} as const satisfies Record<string, Role>;

// Twitch's default profile picture: a white head and shoulders on the viewer's chat color. Drawn here, because
// Twitch only has it in its own colors and the sample viewers use the page's colors.
function silhouette(name: string): string {
  const color = sampleColor(name) ?? '#9147FF';
  const drawing = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 60 60">' +
    `<path fill="${color}" d="M0 0h60v60H0z"/>` +
    '<circle cx="30" cy="23" r="10" fill="none" stroke="#fff" stroke-width="4"/>' +
    '<path d="M13 49c2-9 9-13 17-13s15 4 17 13" fill="none" stroke="#fff" stroke-width="4"/></svg>';

  return `data:image/svg+xml,${encodeURIComponent(drawing)}`;
}

/** One step of a demo: an event the widget hears, then a wait in ms before the next. */
export type Step = {
  type: string;
  data: JsonObject;
  after: number;
};

let next = 0;

function badgeOf(role: Role | undefined) {
  if (!role)
    return [];

  const urls = { 1: `${CDN}/badges/v1/${badgeSets[role]}/1`, 2: `${CDN}/badges/v1/${badgeSets[role]}/2` };

  return [{
    setId: role,
    id: '1',
    urls,
  }];
}

type ReplyTo = { to: string; body: string };

function say(name: string, text: string, after: number, reply?: ReplyTo): Step {
  const role = roles[name];
  const isBot = name === BOT.name;

  next += 1;

  return {
    type: 'ChatMessage',
    after,
    data: {
      id: `demo-${next}`,
      channelId: 'demo',
      userId: `u-${name}`,
      displayName: name,
      username: name,
      message: text,
      fragments: [{ type: 'text', text }],
      badges: badgeOf(role),
      isModerator: role === 'moderator',
      isVip: role === 'vip',
      isSubscriber: role === 'subscriber',
      isBroadcaster: role === 'broadcaster',
      color: isBot
        ? BOT.color
        : sampleColor(name),
      avatarUrl: isBot
        ? BOT.avatarUrl
        : silhouette(name),
      timestamp: new Date().toISOString(),
      messageType: 'text',
      provider: 'twitch',
      kind: 'chat',
      ...(reply
        ? { replyParentUserName: reply.to, replyParentMessageBody: reply.body }
        : {}),
    },
  };
}

const bot = (text: string, to: string, body: string, after: number): Step =>
  say(BOT.name, text, after, { to, body });

// The page's four waiting songs, then requests that come in while the stream runs. Each has the short code a
// viewer can say to remove it.
const requests = [
  ...tracks.map((track, index) => ({
    title: track.name,
    by: track.by,
    minutes: track.minutes,
    code: ['K7QM', 'R2TX', 'B9LD', 'F4NW'][index] ?? '',
  })),
  {
    title: 'Night Bus Home',
    by: 'toast_goblin',
    minutes: 3.1,
    code: 'H3VP',
  },
  {
    title: 'Moss Lullaby',
    by: 'moss_wizard',
    minutes: 3.6,
    code: 'J8KC',
  },
];

// The queue as the widget hears it: the top song finishes, the rest move up, a new request joins at the end.
const songQueue = (): Step[] => [0, 1, 2].map((played) => ({
  type: 'sr_queue',
  after: 5000,
  data: {
    items: requests.slice(played, played + 4).map((song, index) => ({
      number: index + 1,
      title: song.title,
      requestedBy: song.by,
      durationSec: Math.round(song.minutes * 60),
      code: song.code,
    })),
  },
}));

const playing = (): Step => ({
  type: 'music.nowPlaying',
  after: 8000,
  data: {
    engine: 'spotify',
    title: nowPlaying.trackName,
    artists: [nowPlaying.artist],
    albumArtUrl: nowPlaying.imageUrl,
    durationMs: nowPlaying.durationMs,
    progressMs: nowPlaying.progressMs,
    isPlaying: true,
    requestedBy: nowPlaying.requestedBy,
  },
});

const step = (type: string, data: JsonObject, after: number) => ({
  type,
  data,
  after,
}) as const satisfies Step;
const holder = (name: string) => ({
  id: `u-${name}`,
  displayName: name,
  avatarUrl: silhouette(name),
  paint: {},
});
const poll = (votes: [number, number, number], after: number): Step => step('poll_progress', {
  title: 'What should we build next?',
  choices: [
    {
      id: 'a',
      title: 'A new overlay',
      votes: votes[0],
    },
    {
      id: 'b',
      title: 'Chat games',
      votes: votes[1],
    },
    {
      id: 'c',
      title: 'Song requests',
      votes: votes[2],
    },
  ],
}, after);
const goal = (value: number, after: number): Step =>
  step('goal', {
    metric: 'followers',
    value,
    target: 100,
  }, after);

/** One widget's demo: the settings it runs with, and the events of one round, played again and again. */
export type Scene = { settings?: JsonObject; steps: () => Step[] };

/**
 * A scene per widget key, used where a section names none, and the scenes that play one section's page data.
 * Each round builds its steps fresh, so every message has a new id.
 */
const chatSettings = {
  hideCommands: false,
  hideBots: false,
  maxMessages: 3,
};

export const scenes: Record<string, Scene> = {
  alerts: {
    steps: () => [
      step('follow', { displayName: 'pixel_moth' }, 4500),
      step('resub', {
        displayName: 'nite_owl22',
        months: 12,
        tier: '1000',
      }, 4500),
      step('gift', {
        displayName: 'daisy_plays',
        count: 5,
        tier: '1000',
      }, 4500),
      step('raid', { displayName: 'moss_wizard', viewerCount: 23 }, 4500),
    ],
  },
  countdown_timer: { settings: { durationMs: 1_800_000, label: 'Starting soon' }, steps: () => [step('noop', {}, 60_000)] },
  event_ticker: {
    // A full strip from the first second, as on a stream that has run a while: the five recent events land at once,
    // and the strip keeps the last five while it scrolls, so it never shows a lone card.
    settings: {
      fullWidth: false,
      width: 900,
      count: 5,
      // Brisk enough that the belt is full a few seconds after the strip comes into view.
      speed: 140,
    },
    steps: () => [
      step('follow', { displayName: 'pixel_moth' }, 300),
      step('subscription', { displayName: 'late_lurker' }, 300),
      step('cheer', { displayName: 'nite_owl22', bits: 500 }, 300),
      step('raid', { displayName: 'moss_wizard', viewerCount: 23 }, 300),
      step('gift', { displayName: 'daisy_plays', count: 5 }, 20_000),
    ],
  },
  goal_bar: {
    settings: {
      metric: 'followers',
      target: 100,
      start: 0,
    },
    steps: () => [goal(18, 1800), goal(46, 1800), goal(72, 1800), goal(91, 3000)],
  },
  lucky_feather: {
    steps: () => [
      step('steal', { newHolder: holder('nite_owl22'), previousHolder: holder('toast_goblin') }, 5000),
      step('steal', { newHolder: holder('daisy_plays'), previousHolder: holder('nite_owl22') }, 5000),
      step('steal', { newHolder: holder('toast_goblin'), previousHolder: holder('daisy_plays') }, 5000),
    ],
  },
  poll_prediction: {
    steps: () => [
      poll([4, 2, 1], 1500),
      poll([18, 11, 6], 1500),
      poll([31, 20, 9], 1500),
      poll([42, 27, 14], 4000),
    ],
  },
  recent_followers: {
    steps: () => ['tiny_comet', 'byte_baker', 'moss_wizard', 'late_lurker', 'pixel_moth']
      .map((name) => step('follow', { displayName: name }, 1600)),
  },
  // The loyalty page's own store items, bought by the page's viewers.
  redemption_alert: {
    steps: () => [
      ['nite_owl22', 0],
      ['daisy_plays', 1],
      ['pixel_moth', 3],
    ].map(([viewer, at]) => step('reward_redeemed', {
      userDisplayName: viewer as string,
      rewardTitle: storeItems[at as number]?.name ?? '',
      cost: storeItems[at as number]?.cost ?? 0,
      userInput: '',
    }, 5000)),
  },
  socials: {
    settings: { handles: [{ label: 'Twitch', handle: sampleChannel.handle }, { label: 'Discord', handle: 'discord.gg/crumbs' }] },
    steps: () => [step('noop', {}, 60_000)],
  },
  top_cheerers: {
    steps: () => [
      step('cheer', { displayName: 'toast_goblin', bits: 50 }, 1400),
      step('cheer', { displayName: 'moss_wizard', bits: 100 }, 1400),
      step('cheer', { displayName: 'daisy_plays', bits: 300 }, 1400),
      step('cheer', { displayName: 'nite_owl22', bits: 500 }, 4000),
    ],
  },
  tts_caption: {
    steps: () => [
      step('tts_speak', {
        text: 'welcome in, the new overlay looks amazing',
        voice: 'Nova',
        user: 'daisy_plays',
        durationMs: 4000,
      }, 6000),
      step('tts_speak', {
        text: 'one more round, then the boss',
        voice: 'Nova',
        user: 'nite_owl22',
        durationMs: 3500,
      }, 6000),
    ],
  },
  // The music page: the same four songs waiting, the same song playing.
  now_playing: { steps: () => [playing()] },
  sr_queue: { steps: songQueue },
  // Three messages at most, so a chat stays a short stack beside the page and the stream, never the full height.
  chat_box: { settings: chatSettings, steps: () => commandsChat() },
  // The commands page shows !trial selected, with !bonk and !8ball in the list.
  commands: { settings: chatSettings, steps: () => commandsChat() },
  // The moderation section's ladder (site.home.areas.moderation.scene.rows): the same four viewers, the same outcomes.
  moderation: { settings: chatSettings, steps: () => moderationChat() },
};

function commandsChat(): Step[] {
  return [
    say('toast_goblin', '!trial nite_owl22', 900),
    bot('The court finds nite_owl22 87% guilty. Evidence: "i did not eat the last cookie"', 'toast_goblin', '!trial nite_owl22', 1700),
    say('nite_owl22', '!bonk toast_goblin', 900),
    bot('nite_owl22 bonks toast_goblin! Bonks so far: 315', 'nite_owl22', '!bonk toast_goblin', 1700),
    say('daisy_plays', '!8ball will the overlay ship today?', 900),
    bot('Signs point to yes.', 'daisy_plays', '!8ball will the overlay ship today?', 2400),
  ];
}

function moderationChat(): Step[] {
  const link = say('viewer_204', 'check my channel bit.ly/totally-real', 900);

  return [
    say('chat_fan99', 'that boss fight was wild', 1100),
    link,
    {
      type: 'MessageDeleted',
      data: { messageId: link.data.id as string },
      after: 700,
    },
    bot('viewer_204 is timed out: the same link 6 times.', 'viewer_204', 'check my channel', 1500),
    say('nite_owl22', 'hi chat, first time here', 1100),
    // A spam bot is banned on its first message, with no ladder (Stoney, 2026-12-09: "spam bots get yeeted at first
    // attempt"). That message never reaches chat or the overlay, so it shows only in the bot's own report, with no quote.
    say(BOT.name, 'spam_bot_7 is banned. Its "FREE followers" link never reached chat.', 2400),
  ];
}
