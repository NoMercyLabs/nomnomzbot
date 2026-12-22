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
import { channelPath, get, minutesAgo, one } from './shape';

// The server's ad scheduler defaults (AdSchedulerDefaults.cs), in the mode that only warns before an ad.
const adSettings = {
  mode: 'WarnOnly',
  fullModeOptIn: false,
  busyMessagesPerMinute: 20,
  quietMessagesPerMinute: 5,
  holdOffMinutes: 10,
  maxSnoozesPerStream: 3,
  targetAdsPerHour: 2,
  holdOffOnRaid: true,
  holdOffOnHypeTrain: true,
  holdOffOnSubBurst: true,
  holdOffOnGoal: false,
} as const;

const adStatus = {
  settings: adSettings,
  signal: {
    messagesPerMinute: 14.5,
    uniqueChatters: 23,
    baselineMessagesPerMinute: 11.2,
  },
  nextAdAt: minutesAgo(-18),
  lastDecision: 'Warned',
  lastDecisionReason: 'Chat was quiet, so the ad break was announced five minutes ahead.',
  lastDecisionAt: minutesAgo(41),
  lastError: null,
  lastErrorAt: null,
  errorBlocked: false,
  platforms: [
    { platform: 'twitch', supported: true },
    { platform: 'youtube', supported: false },
  ],
} as const;

export const streamSettingReplies: FakeReply[] = [
  get(`${channelPath}/moderation/auto-shoutout`, one({ enabled: true })),
  get(
    `${channelPath}/moderation/shoutout-template`,
    one({
      template: 'Go follow {target.displayname}, a friendly streamer worth a visit!',
      target: null,
    }),
  ),
  get(`${channelPath}/ad-scheduler`, one(adStatus)),
];
