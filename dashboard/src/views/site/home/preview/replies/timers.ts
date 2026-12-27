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

import type { FakeReply } from '../fakeApi';
import { channelPath, get, list, minutesAgo, one } from './shape';

const day = 60 * 24;

// The reminders the sample channel runs in its chat while it is live.
const timers = [
  {
    name: 'Hydrate',
    minutes: 20,
    minChatActivity: 3,
    ranAgo: 11,
    messages: [
      'Water break, chat! Your future self says thanks.',
      'Quick check: shoulders down, jaw loose, water in hand.',
    ],
  },
  {
    name: 'Follow reminder',
    minutes: 30,
    minChatActivity: 5,
    ranAgo: 24,
    messages: ['Enjoying the stream? A follow helps crumb_tv more than you think.'],
  },
  {
    name: 'Socials',
    minutes: 45,
    minChatActivity: 5,
    ranAgo: 38,
    messages: [
      'Come hang out in the Discord: the link is in the panels below the stream.',
      'Clips from today go up on the channel page, so ask me for the link.',
    ],
  },
  {
    name: 'Stretch break',
    minutes: 60,
    minChatActivity: 2,
    ranAgo: 52,
    messages: ['Stand up, stretch, look out of a window for ten seconds.'],
  },
  {
    name: 'Bot commands',
    minutes: 40,
    minChatActivity: 8,
    ranAgo: 17,
    messages: ['Type !commands to see everything the bot can do for you.'],
  },
  {
    name: 'Subscriber thanks',
    minutes: 90,
    minChatActivity: 10,
    ranAgo: 63,
    messages: ['Thank you to every Twitch sub: you keep the lights on and the snacks stocked.'],
  },
] as const;

export const timerIdOf = (position: number): string => `sample-timer-${position}`;

const rows = timers.map((timer, position) => ({
  id: timerIdOf(position),
  name: timer.name,
  intervalMinutes: timer.minutes,
  isEnabled: true,
  fireOnce: false,
  lastFiredAt: minutesAgo(timer.ranAgo),
  messageCount: timer.messages.length,
  createdAt: minutesAgo(30 * day),
}));

const details = timers.map((timer, position) => ({
  id: timerIdOf(position),
  name: timer.name,
  messages: timer.messages,
  intervalMinutes: timer.minutes,
  minChatActivity: timer.minChatActivity,
  isEnabled: true,
  fireOnce: false,
  lastFiredAt: minutesAgo(timer.ranAgo),
  nextMessageIndex: 0,
  createdAt: minutesAgo(30 * day),
  updatedAt: minutesAgo(2 * day),
  speakWithTts: false,
  categories: [],
}));

// Chat words the bot answers on its own, with no command typed.
const triggers = [
  {
    pattern: 'good bot',
    matchType: 'contains',
    response: 'Thank you, @{user}! I try my best.',
    cooldownSeconds: 30,
    minPermissionLevel: 'Everyone',
  },
  {
    pattern: 'what are you playing',
    matchType: 'contains',
    response: 'Right now: {game}. Ask away if you want to know more!',
    cooldownSeconds: 60,
    minPermissionLevel: 'Everyone',
  },
  {
    pattern: 'lurk',
    matchType: 'exact',
    response: 'Enjoy the lurk, @{user}! Snacks are on the house.',
    cooldownSeconds: 20,
    minPermissionLevel: 'Everyone',
  },
  {
    pattern: 'gg',
    matchType: 'exact',
    response: 'GG! Well played, chat.',
    cooldownSeconds: 120,
    minPermissionLevel: 'Subscriber',
  },
] as const;

const triggerRows = triggers.map((trigger, position) => ({
  id: `sample-trigger-${position}`,
  pattern: trigger.pattern,
  matchType: trigger.matchType,
  caseSensitive: false,
  isEnabled: true,
  response: trigger.response,
  target: null,
  cooldownSeconds: trigger.cooldownSeconds,
  minPermissionLevel: trigger.minPermissionLevel,
  createdAt: minutesAgo(20 * day),
  updatedAt: minutesAgo(3 * day),
}));

export const timerReplies: FakeReply[] = [
  get(`${channelPath}/timers`, list(rows)),
  get(`${channelPath}/timers/*`, (url) =>
    one(details.find((detail) => url.pathname.endsWith(detail.id)) ?? null)),
  // The sample streamer made every timer, so no timer has a default to go back to.
  get(`${channelPath}/timers/*/platform-default`, one(null)),
  get(`${channelPath}/chat-triggers`, list(triggerRows)),
];
