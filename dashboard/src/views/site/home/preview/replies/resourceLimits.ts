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

const day = 60 * 24;
const megabyte = 1_048_576;

// The limit names are the bot's own (LimitedResourceRegistry.cs). The sample channel is on the Base plan.
const usageRows = [
  {
    key: 'tts_monthly_characters',
    used: 18_400,
    limit: 100_000,
  },
  {
    key: 'sound_clip_storage_bytes',
    used: 46 * megabyte,
    limit: 200 * megabyte,
  },
  {
    key: 'channel_asset_storage_bytes',
    used: 12 * megabyte,
    limit: 100 * megabyte,
  },
  {
    key: 'custom_commands',
    used: 14,
    limit: 1500,
  },
] as const;

// Every limited resource of the bot, with its class number (0 costs money to serve, 1 is near free).
// The Base plan gives the sample channel script run time, so the scripts page shows no plan notice.
const limitRows = [
  ['custom_commands', 1, 'Custom commands', 14, 1500, 1500],
  ['timers', 1, 'Timers', 6, 200, 200],
  ['response_variations_per_trigger', 1, 'Response variations per trigger', 4, 100, 100],
  ['tts_max_characters', 0, 'TTS characters per line', 0, 300, 0],
  ['tts_monthly_characters', 0, 'TTS characters per month', 18_400, 100_000, 0],
  ['sandbox_exec_ms', 0, 'Script CPU time per month', 412_000, 1_800_000, 0],
  ['sound_clip_storage_bytes', 0, 'Sound clip storage', 46 * megabyte, 200 * megabyte, 0],
  ['channel_asset_storage_bytes', 0, 'Channel asset storage', 12 * megabyte, 100 * megabyte, 0],
] as const;

const limits = limitRows.map((row) => ({
  limitKey: row[0],
  class: row[1],
  displayName: row[2],
  currentCount: row[3],
  limit: row[4],
  safetyBaseline: row[5],
}));

const periodStart = minutesAgo(day * 9);
const periodEnd = minutesAgo(-day * 21);

const usage = usageRows.map((row) => ({
  metricKey: row.key,
  used: row.used,
  limit: row.limit,
  remaining: row.limit - row.used,
  periodStart,
  periodEnd,
}));

const entitlement = {
  tierKey: 'base',
  allowsCustomBotName: true,
  prioritySupport: false,
  limits: {},
} as const;

const tiers = [
  {
    id: 'sample-tier-base',
    key: 'base',
    displayName: 'Base',
    priceCents: 0,
    currency: 'USD',
    allowsCustomBotName: true,
    prioritySupport: false,
    sortOrder: 1,
    limits: [],
    isPublic: true,
  },
] as const;

// The page links to the plan page only on a hosted instance; the sample is a self-hosted one.
const instance = {
  onboardingComplete: true,
  checks: {},
  isSaas: false,
} as const;

export const resourceLimitReplies: FakeReply[] = [
  get('/api/v1/system/status', one(instance)),
  get(`${channelPath}/billing/limits`, one(limits)),
  get(`${channelPath}/billing/usage`, one(usage)),
  get(`${channelPath}/billing/entitlement`, one(entitlement)),
  get(`${channelPath}/billing/tiers`, one(tiers)),
];
