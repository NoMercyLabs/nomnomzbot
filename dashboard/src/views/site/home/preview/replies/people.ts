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

import type { UserNote } from '@/api/people';

import type { FakeReply } from '../fakeApi';
import { avatarOf } from '../sampleViewers';
import { sampleColor } from '../sampleChannel';
import { channelPath, get, list, minutesAgo, one } from './shape';
import {
  communityRow,
  internalIdOf,
  memberRole,
  sampleViewerTable,
  twitchIdOf,
  type SampleViewer,
} from './viewers';

const day = 60 * 24;
const ROLE_GRANT = 0;
const ACTION_GRANT = 1;
const MODERATOR_ROLE = 0;

// Two individual permissions on one person: a role for a few days and a single action with no end.
const permitsOf = (viewer: SampleViewer) =>
  viewer.login === 'toast_goblin'
    ? {
      activePermits: [
        {
          id: 'sample-permit-role',
          userId: internalIdOf(viewer.login),
          username: viewer.login,
          grantType: ROLE_GRANT,
          grantedRole: MODERATOR_ROLE,
          capabilityActionKey: null,
          grantedByUserId: 'sample-owner',
          expiresAt: minutesAgo(-3 * day),
          revokedAt: null,
          reason: 'Helps out while the mods are away',
          createdAt: minutesAgo(2 * day),
        },
        {
          id: 'sample-permit-action',
          userId: internalIdOf(viewer.login),
          username: viewer.login,
          grantType: ACTION_GRANT,
          grantedRole: null,
          capabilityActionKey: 'moderation:shoutout',
          grantedByUserId: 'sample-owner',
          expiresAt: null,
          revokedAt: null,
          reason: 'Shouts out friends',
          createdAt: minutesAgo(5 * day),
        },
      ],
      ageConsentGranted: true,
      ageConsentConfirmedUtc: minutesAgo(40 * day),
    } as const satisfies object
    : {
      activePermits: [],
      ageConsentGranted: null,
      ageConsentConfirmedUtc: null,
    } as const satisfies object;

function profileOf(viewer: SampleViewer) {
  const subscriber = memberRole(viewer, 'subscriber');

  return {
    identity: {
      userId: internalIdOf(viewer.login),
      twitchUserId: twitchIdOf(viewer.login),
      username: viewer.login,
      displayName: viewer.login,
      profileImageUrl: avatarOf(viewer.login),
      pronoun: null,
      altPronoun: null,
      linkedIdentities: [],
      communityStanding: memberRole(viewer, 'regular')
        ? 'Regular'
        : 'Everyone',
      subTier: subscriber
        ? '1000'
        : null,
      managementRole: memberRole(viewer, 'moderator')
        ? 'Moderator'
        : null,
      memberSinceUtc: null,
      firstSeenUtc: minutesAgo(viewer.firstSeenDays * day),
      accountCreatedAtUtc: minutesAgo(900 * day),
      description: 'A friendly sample viewer of the invented channel crumb_tv.',
      broadcasterType: '',
      userType: '',
      chatColor: sampleColor(viewer.login),
      nickname: null,
      timezone: null,
      isLurking: false,
      pronounIsManualOverride: false,
      followedAtUtc: minutesAgo((viewer.firstSeenDays - 1) * day),
      trustTier: viewer.trust,
    },
    moderationHistory: {
      timeoutCount: 0,
      banCount: 0,
      warningCount: 0,
      messagesDeletedCount: 0,
      firstSeenAt: minutesAgo(viewer.firstSeenDays * day),
      lastActionAt: null,
      lastActionType: null,
      lastWarningAt: null,
      lastWarningAcknowledgedAt: null,
    },
    trust: {
      trustScore: 82,
      heatScore: 4,
      computedAt: minutesAgo(30),
    },
    activity: {
      viewerUserId: internalIdOf(viewer.login),
      viewerTwitchUserId: twitchIdOf(viewer.login),
      displayName: viewer.login,
      firstSeenAt: minutesAgo(viewer.firstSeenDays * day),
      lastSeenAt: minutesAgo(viewer.lastSeenMinutes),
      totalWatchSeconds: Math.round(viewer.watchHours * 3600),
      totalMessages: viewer.messages,
      totalCommandsUsed: viewer.commands,
      totalRedemptions: 12,
      totalSongRequests: 5,
      isFollower: true,
      isSubscriber: subscriber,
      subTier: subscriber
        ? '1000'
        : null,
      isAnalyticsOptedOut: false,
      totalBitsCheered: 300,
    },
    streak: {
      currentStreak: 6,
      maxStreak: 14,
      lastSeenDate: minutesAgo(viewer.lastSeenMinutes),
    },
    economy: {
      wallet: {
        id: `sample-wallet-${viewer.login}`,
        viewerUserId: internalIdOf(viewer.login),
        viewerTwitchUserId: twitchIdOf(viewer.login),
        viewerDisplayName: viewer.login,
        viewerAvatarUrl: avatarOf(viewer.login),
        balance: 1850,
        lifetimeEarned: 5200,
        lifetimeSpent: 3350,
        isFrozen: false,
        lastActivityAt: minutesAgo(viewer.lastSeenMinutes),
      },
      giveawayEntryCount: 4,
      giveawayWinCount: 1,
      leaderboardOptedOut: false,
    },
    permits: permitsOf(viewer),
    overrides: { shoutoutMessageTemplate: null, ttsVoice: null },
    commandUsage: {
      totalCommandsUsed: viewer.commands,
      lastUsedUtc: minutesAgo(viewer.lastSeenMinutes + 3),
    },
    raids: { timesRaidedThisChannel: 1, timesThisChannelRaidedThem: 0 },
    freeFormData: [],
    recentQuotes: [],
    totalQuoteCount: 0,
  } as const satisfies object;
}

function memberOf(viewer: SampleViewer) {
  return {
    ...communityRow(viewer),
    recentActivity: [],
    banHistory: [],
    isVip: memberRole(viewer, 'vip'),
    isModerator: memberRole(viewer, 'moderator'),
    isArtist: false,
    isSubscriber: memberRole(viewer, 'subscriber'),
  } as const satisfies object;
}

function viewersOfRole(url: URL): readonly SampleViewer[] {
  const role = url.searchParams.get('role');
  const search = (url.searchParams.get('Search') ?? '').toLowerCase();
  const inRole = sampleViewerTable.filter((viewer) =>
    role === null || memberRole(viewer, role));

  return inRole.filter((viewer) => viewer.login.includes(search));
}

function viewerOf(path: string, position: number): SampleViewer | undefined {
  const id = path.split('/')[position] ?? '';

  return sampleViewerTable.find((viewer) =>
    twitchIdOf(viewer.login) === id || internalIdOf(viewer.login) === id);
}

const idPosition = channelPath.split('/').length + 1;

// The bot's own standing record of a person who behaves: no actions, no standing, nothing held back.
const calmContext = {
  userId: 'sample-viewer',
  username: null,
  banCount: 0,
  timeoutCount: 0,
  warnCount: 0,
  unbanCount: 0,
  lastActionType: null,
  lastActionAt: null,
  recentActions: [],
  standings: [],
  history: null,
  trust: null,
  lowTrustStatus: 'none',
} as const;

const note = {
  id: 1,
  subjectUserId: 'sample-viewer',
  platform: 'twitch',
  content: 'Helped a new viewer set up their first command. Friendly.',
  pinned: true,
  authorName: 'mod_kris',
  createdAt: minutesAgo(12 * day),
  updatedAt: minutesAgo(12 * day),
} as const satisfies UserNote;

export const peopleReplies: FakeReply[] = [
  get(`${channelPath}/community/youtube/members`, one({
    access: 'allowed',
    members: [],
    levels: [],
    total: 0,
    nextPageToken: null,
  })),
  get(`${channelPath}/community/*/emotes`, list([])),
  get(`${channelPath}/moderation/users/*/notes`, list([note])),
  get(`${channelPath}/moderation/users/*/context`, one(calmContext)),
  get(`${channelPath}/moderation/history/*`, list([])),
  get(`${channelPath}/moderation/suspicious/*`, one({ userId: 'sample-viewer', status: 'none' })),
  get(`${channelPath}/tts/users/*/voice`, one({ userId: 'sample-viewer', voiceId: 'en-NG-AbeoNeural' })),
  get(`${channelPath}/community`, (url) =>
    list(viewersOfRole(url).map((viewer) => communityRow(viewer)))),
  get(`${channelPath}/community/*`, (url) => {
    const viewer = viewerOf(url.pathname, idPosition);

    return one(viewer
      ? memberOf(viewer)
      : null);
  }),
  get(`${channelPath}/community/*/profile`, (url) => {
    const viewer = viewerOf(url.pathname, idPosition);

    return one(viewer
      ? profileOf(viewer)
      : null);
  }),
];
