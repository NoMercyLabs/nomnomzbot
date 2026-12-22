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

// The values the bot ships with (server/src/NomNomzBot.Domain/Trust/TrustPolicyDefaults.cs).
const defaults = {
  requestCountWeight: 0.25,
  accountAgeWeight: 0.25,
  contentAgeWeight: 0.3,
  contentPopularityWeight: 0.2,
  requestCountDecay: 0.599,
  accountAgeDecay: 0.499,
  contentAgeDecay: 0.999,
  contentPopularityDecay: 0.0003,
  notFollowingFactor: 0.75,
  reputationBoostEnabled: true,
  affiliateBoost: 5,
  partnerBoost: 10,
  verifiedYouTubeBoost: 10,
  youTubeQualityPenaltyFactor: 0.75,
  skipPenalty: 5,
  timeoutPenalty: 10,
  banPenalty: 30,
  untrustedMax: 25,
  lowMax: 50,
  standardMax: 75,
  heatHalfLifeHours: 24,
  heatDeltaBan: 40,
  heatDeltaTimeout: 15,
  heatDeltaReportValidated: 10,
  heatDeltaAutoModDenied: 5,
  heatDeltaFilterHit: 5,
  isPinned: false,
} as const;

// The sample channel tuned a few of them: a little less weight on how many songs a viewer asked for, a firmer
// cut for viewers who do not follow, and a harder penalty for a ban.
const tuned = {
  ...defaults,
  requestCountWeight: 0.2,
  contentPopularityWeight: 0.25,
  notFollowingFactor: 0.5,
  banPenalty: 40,
} as const;

export const trustReplies: FakeReply[] = [
  get(`${channelPath}/trust/policy`, one(tuned)),
  get(`${channelPath}/trust/policy/defaults`, one(defaults)),
];
