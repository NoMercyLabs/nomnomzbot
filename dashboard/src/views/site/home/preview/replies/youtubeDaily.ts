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
import { channelPath, get, one } from './shape';

const dayInMilliseconds = 86_400_000;

// One week of the sample channel's YouTube numbers, oldest first.
const week = [
  {
    views: 212,
    minutesWatched: 640,
    subscribersGained: 3,
    subscribersLost: 0,
  },
  {
    views: 187,
    minutesWatched: 512,
    subscribersGained: 2,
    subscribersLost: 1,
  },
  {
    views: 301,
    minutesWatched: 980,
    subscribersGained: 6,
    subscribersLost: 0,
  },
  {
    views: 254,
    minutesWatched: 771,
    subscribersGained: 4,
    subscribersLost: 1,
  },
  {
    views: 176,
    minutesWatched: 433,
    subscribersGained: 1,
    subscribersLost: 0,
  },
  {
    views: 342,
    minutesWatched: 1104,
    subscribersGained: 7,
    subscribersLost: 0,
  },
  {
    views: 289,
    minutesWatched: 902,
    subscribersGained: 5,
    subscribersLost: 2,
  },
] as const;

function dayOf(index: number): string {
  const daysAgo = week.length - index;

  return new Date(Date.now() - daysAgo * dayInMilliseconds).toISOString().slice(0, 10);
}

const days = week.map((figures, index) => ({
  ...figures,
  day: dayOf(index),
  estimatedRevenue: null,
}));

export const youtubeDailyReplies: FakeReply[] = [
  get(`${channelPath}/analytics/youtube/daily`, one({
    access: 'allowed',
    days,
    revenueAvailable: false,
  })),
];
