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
import { sampleChannel } from '../sampleChannel';
import { channelPath, get, minutesAgo, one } from './shape';

const hour = 60;
const day = 24 * hour;

// A broadcast a few days ahead, on Twitch's own segment shape.
function segment(index: number, title: string, category: string, daysAhead: number) {
  return {
    id: `sample-segment-${index}`,
    startTime: minutesAgo(-daysAhead * day),
    endTime: minutesAgo(-daysAhead * day - 2 * hour),
    title,
    canceledUntil: null,
    category: {
      id: `sample-category-${index}`,
      name: category,
    },
    isRecurring: index === 0,
    timezone: 'Europe/Amsterdam',
  } as const;
}

const schedule = {
  segments: [
    segment(0, 'Cozy chat and cookies', 'Just Chatting', 1),
    segment(1, 'Build night', 'Minecraft', 3),
    segment(2, 'Viewer games', 'Jackbox Party Pack', 5),
  ],
  broadcasterId: 'sample-broadcaster',
  broadcasterName: sampleChannel.handle,
  broadcasterLogin: sampleChannel.handle,
  vacation: null,
  timezone: 'Europe/Amsterdam',
} as const;

// The neutral raid target rules a channel gets before it saves any of its own.
const raidRules = {
  preferredCategories: [
    {
      name: 'Just Chatting',
      weight: 30,
      label: 'Same kind of stream',
    },
    {
      name: 'Minecraft',
      weight: 20,
      label: 'A game you both play',
    },
  ],
  otherCategoryWeight: 5,
  otherCategoryLabel: 'Another category',
  keywords: [
    {
      label: 'Cozy',
      weight: 10,
      words: ['cozy', 'chill'],
      matchTags: true,
      matchTitle: true,
    },
  ],
  viewerBands: [
    {
      min: 0,
      max: 20,
      weight: 20,
      label: 'Small channel',
    },
    {
      min: 21,
      max: 100,
      weight: 10,
      label: 'Medium channel',
    },
  ],
  recency: {
    neverRaidedWeight: 25,
    steps: [
      {
        withinDays: 7,
        weight: 0,
        note: 'Raided this week',
      },
      {
        withinDays: 30,
        weight: 10,
        note: 'Raided this month',
      },
    ],
    olderWeight: 20,
    olderNote: 'Not raided for a while',
  },
  balance: {
    owedBaseWeight: 15,
    owedExtraWeight: 10,
    reciprocalWeight: 5,
  },
  followedWeight: 10,
} as const;

const clipTitles = ['The cookie drop', 'Chat takes over', 'Nobody saw that coming'] as const;

const clips = clipTitles.map((title, index) => ({
  id: `sample-clip-${index}`,
  title,
  url: 'about:blank',
  thumbnailUrl: '',
  creatorName: ['daisy_plays', 'toast_goblin', 'nite_owl22'][index] ?? sampleChannel.handle,
  createdAt: minutesAgo(day * (index + 1)),
  viewCount: 120 - index * 35,
  durationSeconds: 28 - index * 4,
}));

export const liveOpsReplies: FakeReply[] = [
  get(`${channelPath}/live-ops/schedule`, one(schedule)),
  get(`${channelPath}/live-ops/raids`, one(null)),
  get(`${channelPath}/live-ops/raids/scoring-rules`, one(raidRules)),
  get(
    `${channelPath}/clips`,
    one({
      clips,
      nextCursor: null,
      uploadsLeftToday: 6,
    }),
  ),
];
