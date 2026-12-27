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
import { channelPath, get, list, minutesAgo, one, sampleChannelId } from './shape';

type Activity = {
  type: string;
  name: string;
  data: object;
  minutesAgo: number;
};

// Twitch's own activity types and data keys, as the supporters page reads them (supporterRows.ts).
const activity = [
  {
    type: 'channel.subscribe',
    name: 'toast_goblin',
    data: { userDisplayName: 'toast_goblin', tier: '1000' },
    minutesAgo: 22,
  },
  {
    type: 'channel.subscription.message',
    name: 'nite_owl22',
    data: {
      userDisplayName: 'nite_owl22',
      tier: '1000',
      cumulativeMonths: 14,
    },
    minutesAgo: 75,
  },
  {
    type: 'channel.subscription.gift',
    name: 'pixel_moth',
    data: {
      userDisplayName: 'pixel_moth',
      tier: '1000',
      giftCount: 5,
    },
    minutesAgo: 190,
  },
  {
    type: 'channel.subscribe',
    name: 'moss_wizard',
    data: { userDisplayName: 'moss_wizard', tier: '2000' },
    minutesAgo: 60 * 20,
  },
  {
    type: 'channel.cheer',
    name: 'daisy_plays',
    data: { userDisplayName: 'daisy_plays', bits: 500 },
    minutesAgo: 40,
  },
  {
    type: 'channel.cheer',
    name: 'byte_baker',
    data: { userDisplayName: 'byte_baker', bits: 1000 },
    minutesAgo: 130,
  },
  {
    type: 'channel.cheer',
    name: 'tiny_comet',
    data: { userDisplayName: 'tiny_comet', bits: 100 },
    minutesAgo: 60 * 5,
  },
] as const satisfies readonly Activity[];

function activityEvent(entry: Activity, index: number) {
  return {
    id: `sample-activity-${index}`,
    type: entry.type,
    userId: null,
    username: entry.name,
    data: JSON.stringify(entry.data),
    timestamp: minutesAgo(entry.minutesAgo),
    twitchUserId: `sample-viewer-${entry.name}`,
    color: null,
    platform: 'twitch',
  } as const satisfies object;
}

type Tip = {
  sourceKey: string;
  kind: string;
  name: string;
  amountMinor: number | null;
  tier: string | null;
  message: string | null;
  isRecurring: boolean;
  minutesAgo: number;
};

const tips = [
  {
    sourceKey: 'kofi',
    kind: 'tip',
    name: 'late_lurker',
    amountMinor: 500,
    tier: null,
    message: 'Thanks for the cozy streams!',
    isRecurring: false,
    minutesAgo: 55,
  },
  {
    sourceKey: 'patreon',
    kind: 'membership',
    name: 'daisy_plays',
    amountMinor: 800,
    tier: 'Crumb Club',
    message: null,
    isRecurring: true,
    minutesAgo: 60 * 6,
  },
  {
    sourceKey: 'streamlabs',
    kind: 'tip',
    name: 'chat_fan99',
    amountMinor: 1000,
    tier: null,
    message: 'For the next coffee.',
    isRecurring: false,
    minutesAgo: 60 * 30,
  },
  {
    sourceKey: 'fourthwall',
    kind: 'merch',
    name: 'mod_kris',
    amountMinor: 2400,
    tier: null,
    message: null,
    isRecurring: false,
    minutesAgo: 60 * 52,
  },
] as const satisfies readonly Tip[];

function supporterEvent(tip: Tip, index: number) {
  return {
    id: `sample-supporter-${index}`,
    sourceKey: tip.sourceKey,
    kind: tip.kind,
    supporterDisplayName: tip.name,
    amountMinor: tip.amountMinor,
    currency: 'USD',
    tier: tip.tier,
    quantity: 1,
    messageText: tip.message,
    isRecurring: tip.isRecurring,
    receivedAt: minutesAgo(tip.minutesAgo),
  } as const satisfies object;
}

const stats = {
  isLive: true,
  streamTitle: 'Cozy build night',
  gameName: 'Software and Game Development',
  viewerCount: 58,
  followerCount: 1260,
  subscriberCount: 86,
  youTubeQuotaRemaining: null,
  youTubeSubscribers: 214,
  chattersToday: 41,
  supporterEventsToday: 2,
  supporterAmountMinorToday: 1500,
} as const;

const activityEvents = activity.map(activityEvent);
const supporterEvents = tips.map(supporterEvent);

export const supporterReplies: FakeReply[] = [
  get(`/api/v1/dashboard/${sampleChannelId}/activity`, list(activityEvents)),
  get(`/api/v1/dashboard/${sampleChannelId}/stats`, one(stats)),
  get('/api/v1/supporters/events', list(supporterEvents)),
  get(`${channelPath}/community/youtube/members/count`, one({ count: 12 })),
];
