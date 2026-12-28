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
import { sampleChannel, sampleColor } from '../sampleChannel';
import { badgeUrls } from '../sampleViewers';
import { channelPath, get, list, minutesAgo, one } from './shape';

const day = 24 * 60;

const chatModes = {
  slowMode: false,
  slowModeDelay: 30,
  subscriberOnly: false,
  emotesOnly: false,
  followersOnly: true,
  followersOnlyDuration: 10,
  uniqueChatMode: false,
  nonModeratorChatDelay: false,
  nonModeratorChatDelayDuration: 2,
} as const;

const raiders = [
  {
    login: 'daisy_plays',
    viewers: 41,
    earlier: 2,
    verdict: 'known',
    banned: false,
  },
  {
    login: 'moss_wizard',
    viewers: 17,
    earlier: 0,
    verdict: 'unknown',
    banned: false,
  },
  {
    login: 'late_lurker',
    viewers: 63,
    earlier: 0,
    verdict: 'hostile',
    banned: true,
  },
] as const;

const raidAssessments = raiders.map((raider, index) => ({
  id: `sample-raid-${index}`,
  raiderTwitchUserId: `sample-raider-${index}`,
  raiderLogin: raider.login,
  raiderDisplayName: raider.login,
  viewerCount: raider.viewers,
  accountCreatedAt: minutesAgo(day * 400),
  earlierRaidCount: raider.earlier,
  isBanned: raider.banned,
  isNetworkBlocked: raider.banned,
  verdict: raider.verdict,
  occurredAt: minutesAgo(day * (index + 1)),
}));

// One check per thing protection relies on; all of them pass in the sample.
const protectionKeys = [
  'bot_moderator',
  'spam_defense_mode',
  'automatic_action',
  'eventsub_moderation',
] as const;

const protectionChecks = protectionKeys.map((key) => ({
  key,
  state: 'ok',
  platform: 'twitch',
  reason: '',
}));

const namedColors = ['Blue', 'Coral', 'GoldenRod', 'HotPink', 'SpringGreen'] as const;

const chatIdentity = {
  displayName: sampleChannel.handle,
  color: sampleColor(sampleChannel.handle),
  canManageColor: true,
  colorScope: 'user:manage:chat_color',
  namedColors: namedColors.map((name) => ({
    name,
    hex: '#9147FF',
  })),
  badges: [
    {
      setId: 'broadcaster',
      id: '1',
      info: null,
      urls: badgeUrls('broadcaster'),
    },
  ],
} as const;

// The own channel, one whose streamer switched mass bans on, and one that is off.
const massBanChannels = [
  {
    broadcasterId: 'sample-twitch-own',
    broadcasterLogin: sampleChannel.handle,
    status: 'banning',
    optIn: 'own',
    isOwnChannel: true,
    isAttacked: false,
    isLive: true,
    usesBot: true,
  },
  {
    broadcasterId: 'sample-twitch-daisy',
    broadcasterLogin: 'daisy_plays',
    status: 'banning',
    optIn: 'owner',
    isOwnChannel: false,
    isAttacked: false,
    isLive: false,
    usesBot: true,
  },
  {
    broadcasterId: 'sample-twitch-nite',
    broadcasterLogin: 'nite_owl22',
    status: 'not_opted_in',
    isOwnChannel: false,
    isAttacked: false,
    isLive: false,
    usesBot: true,
  },
] as const;

export const chatSettingReplies: FakeReply[] = [
  get(`${channelPath}/chat/settings`, one(chatModes)),
  get(`${channelPath}/moderation/raid-assessments`, list(raidAssessments)),
  get(`${channelPath}/moderation/raid-waves`, list([])),
  get(`${channelPath}/moderation/actions/mass-ban/channels`, list(massBanChannels)),
  get(`${channelPath}/moderation/actions/mass-ban/batches`, list([])),
  get(
    `${channelPath}/moderation/spam-defense/own-name-removal`,
    one({
      enabled: true,
      applies: true,
      everywhere: false,
    }),
  ),
  get(`${channelPath}/moderation/protection-status`, one({ checks: protectionChecks })),
  get(`${channelPath}/spam-defense/lockdown`, list([])),
  get(`${channelPath}/chat-identity`, one(chatIdentity)),
];
