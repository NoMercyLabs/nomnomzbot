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
import { channelPath, get, list, minutesAgo } from './shape';

const day = 60 * 24;

// Words the sample streamer says out loud that the bot counts and answers on screen.
const words = [
  {
    word: 'oops',
    heard: 14,
    cooldown: 30,
    ago: 12,
    enabled: true,
  },
  {
    word: 'let us go',
    heard: 9,
    cooldown: 60,
    ago: 95,
    enabled: true,
  },
  {
    word: 'pizza',
    heard: 6,
    cooldown: 120,
    ago: 2 * day,
    enabled: true,
  },
  {
    word: 'bonk',
    heard: 21,
    cooldown: 20,
    ago: 40,
    enabled: true,
  },
  {
    word: 'coffee',
    heard: 33,
    cooldown: 300,
    ago: 8,
    enabled: true,
  },
  {
    word: 'rubber duck',
    heard: 3,
    cooldown: 90,
    ago: 5 * day,
    enabled: false,
  },
] as const;

export const voiceTriggerIdOf = (position: number): string => `sample-voice-${position}`;

// A drawn sticker: a round face in one color.
function sticker(color: string): string {
  const drawing = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 60 60">
    <circle cx="30" cy="30" r="26" fill="${color}"/>
    <circle cx="21" cy="25" r="4" fill="#fff"/>
    <circle cx="39" cy="25" r="4" fill="#fff"/>
    <path d="M18 38q12 12 24 0" fill="none" stroke="#fff" stroke-width="4"/>
  </svg>`;

  return `data:image/svg+xml,${encodeURIComponent(drawing)}`;
}

const stickers = [
  { name: 'Happy face', color: '#f97316' },
  { name: 'Teal face', color: '#14b8a6' },
  { name: 'Plum face', color: '#a855f7' },
].map((entry, position) => ({
  id: `sample-sticker-${position}`,
  name: `sticker-${position}`,
  displayName: entry.name,
  kind: 'image',
  mimeType: 'image/svg+xml',
  sizeBytes: 600,
  createdAt: minutesAgo(10 * day),
  url: sticker(entry.color),
}));

const triggers = words.map((entry, position) => ({
  id: voiceTriggerIdOf(position),
  word: entry.word,
  isEnabled: entry.enabled,
  startingCount: 0,
  currentCount: entry.heard,
  cooldownSeconds: entry.cooldown,
  stickerAssetId: stickers[position % stickers.length]?.id ?? null,
  stickerImageUrl: stickers[position % stickers.length]?.url ?? null,
  lastFiredAt: minutesAgo(entry.ago),
  createdAt: minutesAgo(14 * day),
  updatedAt: minutesAgo(day),
}));

// The listener page the streamer opens beside the stream; a made-up address, no real token.
const listenerLink = 'https://nomnomz.bot/voice-listener/sample-listener';

export const voiceTriggerReplies: FakeReply[] = [
  get('/api/v1/assets', list(stickers)),
  get(`${channelPath}/voice-triggers`, list(triggers)),
  get(`${channelPath}/voice-triggers/listener-link`, { status: 'success', data: listenerLink }),
  get(`${channelPath}/voice-triggers/listener-state`, { status: 'success', data: true }),
];
