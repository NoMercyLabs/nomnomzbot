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
import { twitchIdOf } from './viewers';

const day = 60 * 24;

// Mild, clearly invented spam phrases a channel would block.
const blockedTerms = [
  'free-followers-here',
  'buy-cheap-viewers',
  'discount-gold-shop',
  'crypto-giveaway-now',
  'click-my-profile-link',
  'win-a-free-phone',
] as const;

const filterBase = {
  isEnabled: true,
  isCaseSensitive: false,
  exemptMinRoleLevel: 50,
  pattern: null,
  terms: [],
  timeoutSeconds: null,
  linkPolicy: null,
  target: null,
} as const;

const chatFilters = [
  {
    ...filterBase,
    id: 'sample-filter-links',
    filterType: 'LinkPolicy',
    name: 'Links',
    action: 'Delete',
    matchCount: 38,
    createdAt: minutesAgo(30 * day),
    updatedAt: minutesAgo(6 * day),
    linkPolicy: {
      allowedDomains: ['twitch.tv', 'youtube.com', 'github.com'],
      matchBareDomains: true,
    },
  },
  {
    ...filterBase,
    id: 'sample-filter-spam',
    filterType: 'Blocklist',
    name: 'Spam phrases',
    action: 'Timeout',
    timeoutSeconds: 60,
    matchCount: 112,
    createdAt: minutesAgo(30 * day),
    updatedAt: minutesAgo(2 * day),
    terms: ['free followers', 'cheap viewers', 'discount gold'],
  },
  {
    ...filterBase,
    id: 'sample-filter-letters',
    filterType: 'Regex',
    name: 'Stretched letters',
    action: 'Flag',
    matchCount: 17,
    createdAt: minutesAgo(21 * day),
    updatedAt: minutesAgo(21 * day),
    pattern: String.raw`(.)\1{9,}`,
  },
  {
    ...filterBase,
    id: 'sample-filter-spoilers',
    filterType: 'Blocklist',
    name: 'Spoilers',
    action: 'Hold',
    matchCount: 5,
    isEnabled: false,
    createdAt: minutesAgo(14 * day),
    updatedAt: minutesAgo(9 * day),
    terms: ['final boss reveal', 'ending spoiler'],
  },
  {
    ...filterBase,
    id: 'sample-filter-shouting',
    filterType: 'Regex',
    name: 'Long shouting',
    action: 'Escalate',
    matchCount: 9,
    createdAt: minutesAgo(10 * day),
    updatedAt: minutesAgo(3 * day),
    pattern: '[A-Z ]{30,}',
  },
] as const;

const bannedViewers = [
  {
    login: 'best_viewers_bot',
    reason: 'Advertises a follower shop',
    bannedBy: 'mod_kris',
    days: 12,
  },
  {
    login: 'spam_bot_7',
    reason: 'Posts the same link again and again',
    bannedBy: 'crumb_tv',
    days: 9,
  },
  {
    login: 'cheap_gold_seller',
    reason: 'Sells in-game gold in chat',
    bannedBy: 'mod_kris',
    days: 5,
  },
  {
    login: 'raid_troll_41',
    reason: 'Posted rude messages during a raid',
    bannedBy: 'mod_kris',
    days: 3,
  },
  {
    login: 'link_dropper_3',
    reason: 'Dropped links to a giveaway scam',
    bannedBy: 'crumb_tv',
    days: 1,
  },
] as const;

const reports = [
  {
    login: 'spam_bot_7',
    reason: 'Keeps pasting a link to a follower shop',
    reporter: 'daisy_plays',
    minutes: 14,
    status: 'open',
  },
  {
    login: 'raid_troll_41',
    reason: 'Rude messages toward other viewers',
    reporter: 'toast_goblin',
    minutes: 95,
    status: 'open',
  },
  {
    login: 'link_dropper_3',
    reason: 'Posted a giveaway link that looks fake',
    reporter: 'pixel_moth',
    minutes: 230,
    status: 'open',
  },
  {
    login: 'cheap_gold_seller',
    reason: 'Advertises gold for sale',
    reporter: 'nite_owl22',
    minutes: 2 * day,
    status: 'escalated',
  },
  {
    login: 'late_lurker',
    reason: 'Reported by mistake, they only said hello',
    reporter: 'tiny_comet',
    minutes: 3 * day,
    status: 'dismissed',
  },
  {
    login: 'moss_wizard',
    reason: 'A joke about the boss fight that was taken wrong',
    reporter: 'chat_fan99',
    minutes: 6 * day,
    status: 'dismissed',
  },
] as const;

const reportRow = (report: (typeof reports)[number], position: number) => ({
  id: `sample-report-${position}`,
  reportedTwitchUserId: twitchIdOf(report.login),
  reportedUsername: report.login,
  reason: report.reason,
  status: report.status,
  reporterName: report.reporter,
  createdAt: minutesAgo(report.minutes),
  resolvedAt: report.status === 'open'
    ? null
    : minutesAgo(report.minutes - 30),
  resolvedByName: report.status === 'open'
    ? null
    : 'mod_kris',
}) as const satisfies object;

// The server's AutoMod policy, switched on the way an owner who set it up would have it.
const automod = {
  linkFilter: { enabled: true, whitelist: ['twitch.tv', 'youtube.com'] },
  capsFilter: { enabled: true, threshold: 70 },
  bannedPhrases: { enabled: true, phrases: ['free followers', 'cheap viewers'] },
  emoteSpam: { enabled: true, maxEmotes: 10 },
  heatTimeoutThreshold: 80,
  autoTimeoutOnHeat: false,
  heatTimeoutSeconds: 600,
} as const;

// Twitch's own AutoMod: every category at a level from 0 (off) to 4 (strictest).
const twitchAutomod = {
  overallLevel: null,
  aggression: 2,
  bullying: 2,
  disability: 1,
  misogyny: 2,
  raceEthnicityOrReligion: 2,
  sexBasedTerms: 1,
  sexualitySexOrGender: 1,
  swearing: 0,
} as const;

const bans = bannedViewers.map((viewer) => ({
  userId: twitchIdOf(viewer.login),
  username: viewer.login,
  reason: viewer.reason,
  bannedBy: viewer.bannedBy,
  bannedAt: minutesAgo(viewer.days * day),
  platform: 'twitch',
}));

export const moderationListReplies: FakeReply[] = [
  get(`${channelPath}/moderation/blocked-terms`, one([...blockedTerms])),
  get(`${channelPath}/moderation/chat-filters`, list(chatFilters)),
  get(`${channelPath}/moderation/bans`, list(bans)),
  get(`${channelPath}/moderation/reports`, (url) => {
    const status = url.searchParams.get('status');
    const rows = reports
      .map((report, position) => ({ report, position }))
      .filter(({ report }) => report.status === status)
      .map(({ report, position }) => reportRow(report, position));

    return list(rows);
  }),
  get(`${channelPath}/moderation/automod`, one(automod)),
  get(`${channelPath}/moderation/automod/twitch`, one(twitchAutomod)),
];
