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
import { channelPath, get, minutesAgo, one, sampleChannelId } from './shape';

const day = 60 * 24;

const channel = {
  id: sampleChannelId,
  name: sampleChannel.handle,
  displayName: sampleChannel.handle,
  profileImageUrl: null,
  isLive: true,
  isOnboarded: true,
  title: 'Building a cozy bot, one crumb at a time',
  gameName: 'Software and Game Development',
  viewerCount: sampleChannel.viewers,
  botJoinedAt: minutesAgo(sampleChannel.installedMinutesAgo),
  subscriptionTier: 'base',
  language: 'en',
  createdAt: minutesAgo(sampleChannel.installedMinutesAgo),
} as const;

// What the bot would remove, counted per kind the way it counts them.
const removed = [
  {
    key: 'commands',
    count: 21,
    sample: ['!hug', '!slap', '!8ball'],
  },
  {
    key: 'timers',
    count: 4,
    sample: ['Hydrate', 'Follow reminder'],
  },
  {
    key: 'widgets',
    count: 6,
    sample: ['Chat overlay', 'Goal bar'],
  },
  {
    key: 'rewards',
    count: 5,
    sample: ['Hydrate!', 'Pick the next song'],
  },
] as const;

const blastRadius = {
  categories: removed.map((kind) => ({
    categoryKey: `blast_radius_category_${kind.key}`,
    count: kind.count,
    sample: kind.sample,
  })),
  isMinimum: false,
  totalReferences: removed.reduce((sum, kind) => sum + kind.count, 0),
} as const;

const deletePreview = {
  channelName: sampleChannel.handle,
  blastRadius,
  externalConsequences: [
    {
      consequenceKey: 'channel_external_twitch_rewards',
      count: 5,
      sample: [],
    },
    {
      consequenceKey: 'channel_external_eventsub_subscriptions',
      count: 12,
      sample: [],
    },
  ],
  restoreWindowDays: 30,
  permanentAfterUtc: minutesAgo(-day * 30),
} as const;

const resetPreview = {
  channelName: sampleChannel.handle,
  blastRadius,
} as const;

export const channelManagementReplies: FakeReply[] = [
  get(channelPath, one(channel)),
  get(`${channelPath}/delete-preview`, one(deletePreview)),
  get(`${channelPath}/reset-preview`, one(resetPreview)),
];
