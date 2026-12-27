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

import { merge } from '@/lib/array';

import { sampleChannel, sampleColor } from '../sampleChannel';
import type { FakeReply } from '../fakeApi';
import { channelPath, get, list, minutesAgo, one, sampleChannelId } from './shape';
import { streamGame, streamTitle } from './streamInfo';

const hour = 60;
const secondsPerMinute = 60;
const dashboard = `/api/v1/dashboard/${sampleChannelId}`;

const stats = {
  isLive: true,
  streamTitle,
  gameName: streamGame,
  viewerCount: sampleChannel.viewers,
  followerCount: 1260,
  subscriberCount: 86,
  youTubeQuotaRemaining: null,
  youTubeSubscribers: 214,
  chattersToday: 41,
  supporterEventsToday: 2,
  supporterAmountMinorToday: 1500,
  platformsLive: ['twitch'],
  commandsUsed: 63,
  messagesCount: 912,
  uptime: sampleChannel.uptimeMinutes * secondsPerMinute,
};

type Activity = {
  type: string;
  name: string;
  data: object;
  ago: number;
};

// Twitch's own event types and data keys, as the home page and the events page read them.
const thisStream = [
  {
    type: 'channel.follow',
    name: 'tiny_comet',
    data: { userDisplayName: 'tiny_comet' },
    ago: 4,
  },
  {
    type: 'channel.raid',
    name: 'late_lurker',
    data: { userDisplayName: 'late_lurker', viewerCount: 14 },
    ago: 9,
  },
  {
    type: 'channel.channel_points_custom_reward_redemption.add',
    name: 'pixel_moth',
    data: { userDisplayName: 'pixel_moth', rewardTitle: 'Steal the Lucky Feather' },
    ago: 15,
  },
  {
    type: 'channel.subscribe',
    name: 'toast_goblin',
    data: { userDisplayName: 'toast_goblin', tier: '1000' },
    ago: 22,
  },
  {
    type: 'channel.cheer',
    name: 'daisy_plays',
    data: { userDisplayName: 'daisy_plays', bits: 500 },
    ago: 40,
  },
  {
    type: 'engagement.first_time_chatter',
    name: 'chat_fan99',
    data: { userDisplayName: 'chat_fan99' },
    ago: 52,
  },
  {
    type: 'channel.subscription.message',
    name: 'nite_owl22',
    data: {
      userDisplayName: 'nite_owl22',
      tier: '1000',
      cumulativeMonths: 14,
    },
    ago: 75,
  },
  {
    type: 'channel.cheer',
    name: 'byte_baker',
    data: { userDisplayName: 'byte_baker', bits: 1000 },
    ago: 130,
  },
  {
    type: 'channel.subscription.gift',
    name: 'pixel_moth',
    data: {
      userDisplayName: 'pixel_moth',
      tier: '1000',
      giftCount: 5,
    },
    ago: 190,
  },
  {
    type: 'channel.cheer',
    name: 'tiny_comet',
    data: { userDisplayName: 'tiny_comet', bits: 100 },
    ago: 5 * hour,
  },
] as const satisfies readonly Activity[];

const earlierStream = [
  {
    type: 'channel.follow',
    name: 'moss_wizard',
    data: { userDisplayName: 'moss_wizard' },
    ago: 20 * hour,
  },
  {
    type: 'channel.subscribe',
    name: 'moss_wizard',
    data: { userDisplayName: 'moss_wizard', tier: '2000' },
    ago: 20 * hour,
  },
  {
    type: 'channel.raid.out',
    name: 'crumb_tv',
    data: { user: 'daisy_plays', viewerCount: 41 },
    ago: 21 * hour,
  },
  {
    type: 'channel.moderator.add',
    name: 'mod_kris',
    data: { userDisplayName: 'mod_kris' },
    ago: 23 * hour,
  },
  {
    type: 'engagement.watch_streak',
    name: 'late_lurker',
    data: { userDisplayName: 'late_lurker' },
    ago: 24 * hour,
  },
] as const satisfies readonly Activity[];

function activityEvent(entry: Activity, index: number) {
  return {
    id: `sample-activity-${index}`,
    type: entry.type,
    userId: null,
    username: entry.name,
    data: JSON.stringify(entry.data),
    timestamp: minutesAgo(entry.ago),
    twitchUserId: `sample-viewer-${entry.name}`,
    color: sampleColor(entry.name),
    platform: 'twitch',
  } as const satisfies object;
}

// The home feed is the current stream; the events page asks for the stream before it as well.
function activityOf(url: URL): object {
  const streams = Number(url.searchParams.get('streams') ?? 1);
  const events = streams > 1
    ? merge(thisStream, earlierStream)
    : thisStream;

  return list(events.map(activityEvent));
}

const held = [
  {
    name: 'spam_bot_7',
    message: 'buy followers and viewers cheap, link in my bio',
    category: 'spam',
    ago: 6,
  },
  {
    name: 'viewer_204',
    message: 'you all are the worst chat ever, quit now',
    category: 'aggression',
    ago: 18,
  },
  {
    name: 'best_viewers_bot',
    message: 'get 1000 free viewers today, click here',
    category: 'spam',
    ago: 31,
  },
] as const;

const reviewQueue = held.map((entry, position) => ({
  id: `sample-held-${position}`,
  source: 'automod',
  status: 'pending',
  targetTwitchUserId: `sample-viewer-${entry.name}`,
  targetUsernameSnapshot: entry.name,
  messageContentSnapshot: entry.message,
  autoModCategory: entry.category,
  createdAt: minutesAgo(entry.ago),
}));

const attention = [
  {
    id: 'sample-attention-held',
    kind: 'held_messages',
    severity: 'warning',
    titleKey: 'attention_held_title',
    messageKey: 'attention_held_many_message',
    parameters: {},
    detectedAt: minutesAgo(6),
    deepLinkRoute: 'chat/one-channel',
    sourceUserId: null,
    sourceUserName: null,
    count: held.length,
    queueItemIds: reviewQueue.map((item) => item.id),
  },
  {
    id: 'sample-attention-unban',
    kind: 'unban_request',
    severity: 'info',
    titleKey: 'attention_unban_request_title',
    messageKey: 'attention_unban_request_message',
    parameters: {
      username: 'moss_wizard',
      text: 'My cat walked on the keyboard. Sorry, chat!',
    },
    detectedAt: minutesAgo(35),
    deepLinkRoute: 'unban-requests',
    sourceUserId: 'sample-viewer-moss_wizard',
    sourceUserName: 'moss_wizard',
    count: 1,
    queueItemIds: [],
  },
  {
    id: 'operator-notice:sample',
    kind: 'operator_notice',
    severity: 'info',
    titleKey: 'attention_operator_notice_title',
    messageKey: 'attention_operator_notice_message',
    parameters: {
      text: 'Your bot account is banned in your own chat.\nUnban it on Twitch, then it can talk again.',
    },
    detectedAt: minutesAgo(50),
    deepLinkRoute: '',
    sourceUserId: null,
    sourceUserName: null,
    count: 1,
    queueItemIds: [],
  },
];

// Channels that raided or that the sample streamer knows well, to shout out while they are in chat.
const suggestions = [
  {
    login: 'daisy_plays',
    category: 'Just Chatting',
    streams: 12,
  },
  {
    login: 'toast_goblin',
    category: 'Software and Game Development',
    streams: 9,
  },
  {
    login: 'pixel_moth',
    category: 'Art',
    streams: 5,
  },
].map((entry) => ({
  twitchUserId: `sample-viewer-${entry.login}`,
  login: entry.login,
  displayName: entry.login,
  color: sampleColor(entry.login),
  lastCategory: entry.category,
  streamsLast30Days: entry.streams,
  lastShoutoutAt: null,
  profileImageUrl: null,
}));

export const homePageReplies: FakeReply[] = [
  get(`${dashboard}/stats`, one(stats)),
  get(`${dashboard}/activity`, (url) =>
    activityOf(url)),
  get(`${channelPath}/moderation/automod/queue`, list(reviewQueue)),
  get(`${channelPath}/notifications/action-required`, list(attention)),
  get(`${channelPath}/moderation/shoutout-suggestions`, list(suggestions)),
];
