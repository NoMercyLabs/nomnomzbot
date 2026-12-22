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

import { sampleChannel } from '../sampleChannel';
import type { FakeReply } from '../fakeApi';
import { get, list, minutesAgo, sampleChannelId } from './shape';

type Recap = {
  title: string;
  game: string;
  daysAgo: number;
  hours: number;
  peakViewers: number;
  followers: number;
  newFollowers: readonly string[];
  messages: number;
  topChatters: readonly { name: string; count: number }[];
};

const recaps = [
  {
    title: 'Friday build night',
    game: 'Software and Game Development',
    daysAgo: 1,
    hours: 3,
    peakViewers: 74,
    followers: 1260,
    newFollowers: ['pixel_moth', 'late_lurker', 'tiny_comet'],
    messages: 912,
    topChatters: [
      { name: 'daisy_plays', count: 142 },
      { name: 'toast_goblin', count: 98 },
      { name: 'nite_owl22', count: 61 },
    ],
  },
  {
    title: 'Cozy bug hunt with chat',
    game: 'Just Chatting',
    daysAgo: 3,
    hours: 2,
    peakViewers: 58,
    followers: 1243,
    newFollowers: ['moss_wizard', 'byte_baker'],
    messages: 640,
    topChatters: [
      { name: 'toast_goblin', count: 120 },
      { name: 'mod_kris', count: 77 },
    ],
  },
  {
    title: 'Raid party and a new overlay',
    game: 'Software and Game Development',
    daysAgo: 6,
    hours: 4,
    peakViewers: 131,
    followers: 1225,
    newFollowers: ['viewer_204', 'chat_fan99', 'daisy_plays', 'nite_owl22'],
    messages: 1480,
    topChatters: [
      { name: 'nite_owl22', count: 210 },
      { name: 'daisy_plays', count: 175 },
      { name: 'chat_fan99', count: 88 },
    ],
  },
  {
    title: 'Learning to cook while coding',
    game: 'Food and Drink',
    daysAgo: 9,
    hours: 2,
    peakViewers: 46,
    followers: 1190,
    newFollowers: ['tiny_comet'],
    messages: 405,
    topChatters: [
      { name: 'byte_baker', count: 96 },
      { name: 'late_lurker', count: 44 },
    ],
  },
] as const satisfies readonly Recap[];

function named(row: { name: string; count: number }) {
  return { name: row.name, count: row.count } as const satisfies object;
}

function streamRecap(recap: Recap, index: number) {
  const startedAt = minutesAgo(recap.daysAgo * 24 * 60 + recap.hours * 60);

  return {
    streamId: `sample-stream-${index}`,
    fromAt: startedAt,
    toAt: minutesAgo(recap.daysAgo * 24 * 60),
    updatedAt: minutesAgo(recap.daysAgo * 24 * 60),
    outputWidth: 1920,
    outputHeight: 1080,
    stats: {
      stream: {
        id: `sample-stream-${index}`,
        startedAt,
        endedAt: minutesAgo(recap.daysAgo * 24 * 60),
        title: recap.title,
        game: recap.game,
      },
      channel: { name: sampleChannel.handle, avatarUrl: null },
      duration: recap.hours * 3600,
      peakViewers: recap.peakViewers,
      followers: recap.followers,
      newFollowers: recap.newFollowers,
      chat: { messages: recap.messages, uniqueChatters: recap.topChatters.length * 12 },
      topChatters: recap.topChatters.map(named),
    },
  } as const satisfies object;
}

const kept = recaps.map(streamRecap);

export const recapReplies: FakeReply[] = [
  get(`/api/v1/dashboard/${sampleChannelId}/stream-recaps`, list(kept)),
];
