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

// The features page's catalog: what the bot does, grouped by what a streamer wants to do, not by the dashboard's
// menu (Stoney, 2026-12-22: "organize all the features into something that is easy to digest"). The groups follow
// a streamer's road from the first stream to their own builds; in a group the ready features come first.

// `ready` works out of the box; `more` is for a streamer who wants to go further.
export type FeatureLevel = 'ready' | 'more';

export type FeatureLook = 'print' | 'sticker' | 'ink';

export type CatalogFeature = {
  key: string;
  level: FeatureLevel;
};

export type CatalogGroup = {
  key: string;
  // The overlay look the group's label wears, and the live overlay that floats on it.
  look: FeatureLook;
  widget: string;
  scene?: string;
  features: CatalogFeature[];
};

const ready = (key: string): CatalogFeature => ({ key, level: 'ready' });
const more = (key: string): CatalogFeature => ({ key, level: 'more' });

export const featureCatalog: CatalogGroup[] = [
  {
    key: 'live',
    look: 'print',
    widget: 'alerts',
    features: [
      ready('overlays'),
      ready('obs'),
      ready('streamInfo'),
      ready('platforms'),
      ready('livePage'),
      ready('adScheduler'),
      more('vtube'),
      more('guestStar'),
    ],
  },
  {
    key: 'chat',
    look: 'sticker',
    widget: 'chat_box-classic',
    scene: 'commands',
    features: [
      ready('builtins'),
      ready('commands'),
      ready('eventReplies'),
      ready('timers'),
      ready('quotes'),
      ready('polls'),
      more('pickLists'),
      more('voiceTriggers'),
    ],
  },
  {
    key: 'welcome',
    look: 'print',
    widget: 'recent_followers-ink',
    features: [
      ready('greetings'),
      ready('shoutouts'),
      ready('lurk'),
      ready('people'),
      more('personality'),
    ],
  },
  {
    key: 'safe',
    look: 'ink',
    widget: 'chat_box',
    scene: 'moderation',
    features: [
      ready('spam'),
      ready('trust'),
      ready('automod'),
      ready('blockedTerms'),
      more('chatFilters'),
      // The ladder ships switched off; a streamer turns it on and sets the steps.
      more('steps'),
      more('massBan'),
    ],
  },
  {
    key: 'mods',
    look: 'sticker',
    widget: 'event_ticker-print',
    features: [
      ready('chatConsole'),
      ready('queue'),
      ready('reports'),
      ready('banned'),
      ready('history'),
      more('roles'),
      more('permits'),
      more('whitelist'),
    ],
  },
  {
    key: 'loyalty',
    look: 'print',
    widget: 'lucky_feather',
    features: [
      ready('rewards'),
      ready('games'),
      ready('giveaways'),
      ready('leaderboards'),
      more('currency'),
      more('store'),
    ],
  },
  {
    key: 'sound',
    look: 'sticker',
    widget: 'now_playing-print',
    scene: 'music',
    features: [
      ready('songRequests'),
      ready('tts'),
      ready('sounds'),
      more('voices'),
      more('mediaShare'),
    ],
  },
  {
    key: 'build',
    look: 'ink',
    widget: 'countdown_timer',
    features: [
      ready('gallery'),
      more('visualEditor'),
      more('codeEditor'),
      more('pipelines'),
      more('scripts'),
      more('webhooks'),
      more('customFeeds'),
    ],
  },
  {
    key: 'numbers',
    look: 'print',
    widget: 'top_cheerers-print',
    features: [
      ready('streamStats'),
      ready('chatStats'),
      ready('recap'),
      ready('eventJournal'),
    ],
  },
  {
    key: 'connect',
    look: 'sticker',
    widget: 'socials-classic',
    features: [
      ready('discord'),
      ready('spotify'),
      more('streamDeck'),
      more('supporters'),
      more('ownBot'),
      more('federation'),
    ],
  },
  {
    key: 'yours',
    look: 'ink',
    widget: 'goal_bar-classic',
    features: [
      ready('basics'),
      ready('featureSwitches'),
      ready('yourData'),
      more('channelManagement'),
      more('resourceLimits'),
    ],
  },
];
