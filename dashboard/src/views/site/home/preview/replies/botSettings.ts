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

// The five tones of the server's PersonalityTone.All, Informative first. The sample channel picked Friendly.
const personality = {
  personality: 'friendly',
  available: ['informative', 'friendly', 'sassy', 'hype', 'chill'],
} as const;

// The channel basics: the server's defaults (prefix "!", activity steps 10 / 100 / 500) with a locale and timezone.
const basics = {
  prefix: '!',
  botLinePrefix: null,
  locale: 'en',
  autoJoin: true,
  timezone: 'Europe/Amsterdam',
  keepActiveWhileOffline: false,
  viewerCasualFrom: 10,
  viewerRegularFrom: 100,
  viewerVeteranFrom: 500,
} as const;

// What the engagement defaults endpoint sends: everything off, the server's 5 second burst limit.
const engagementDefaults = {
  firstTimeChatterEnabled: false,
  returningChatterEnabled: false,
  watchStreakEnabled: false,
  streakMilestones: [],
  greetCooldownSeconds: 5,
} as const;

// The sample channel switched all three moments on, with the streak milestones a streamer would set.
const engagement = {
  firstTimeChatterEnabled: true,
  returningChatterEnabled: true,
  watchStreakEnabled: true,
  streakMilestones: [3, 7, 14, 30],
  greetCooldownSeconds: 5,
} as const;

export const botSettingReplies: FakeReply[] = [
  get(`${channelPath}/settings/personality`, one(personality)),
  get(`${channelPath}/settings/basics`, one(basics)),
  get('/api/v1/engagement/config', one(engagement)),
  get('/api/v1/engagement/config/defaults', one(engagementDefaults)),
];
