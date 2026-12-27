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

import { sampleColor } from '../sampleChannel';
import type { FakeReply } from '../fakeApi';
import { channelPath, get, list, minutesAgo, one } from './shape';

type SampleReward = {
  title: string;
  prompt: string;
  response: string;
  cost: number;
  color: string;
  input?: true;
};

// The kinds of rewards a channel that runs on the bot really offers. The prices are sample prices.
const offered = [
  {
    title: 'Steal the Lucky Feather',
    prompt: 'Take the feather from whoever holds it. The price goes up with every steal.',
    response: '{user} snatched the Lucky Feather and ran!',
    cost: 1789,
    color: '#ff2d6f',
  },
  {
    title: 'Voice Swap',
    prompt: 'Name a viewer. You two swap text-to-speech voices for 5 minutes.',
    response: '{user} speaks with a borrowed voice now.',
    cost: 5000,
    color: '#9b59b6',
    input: true,
  },
  {
    title: 'Windows Says Nope',
    prompt: 'Crash the stream with a blue screen. Tell us what happened.',
    response: '{user} broke Windows again.',
    cost: 7500,
    color: '#0078d7',
    input: true,
  },
  {
    title: 'DJ Voice',
    prompt: 'Your message, read like a radio DJ.',
    response: 'DJ {user} is on the air.',
    cost: 2000,
    color: '#f59e0b',
    input: true,
  },
  {
    title: 'Text-to-Speech Message',
    prompt: 'Your message, read in your own voice.',
    response: 'Listen up, {user} has something to say.',
    cost: 690,
    color: '#ec044a',
    input: true,
  },
  {
    title: 'Song Request',
    prompt: 'Paste a Spotify link.',
    response: 'Good pick, {user}.',
    cost: 100,
    color: '#1db954',
    input: true,
  },
  {
    title: 'Hydrate!',
    prompt: 'Time for a sip.',
    response: 'Cheers, {user}!',
    cost: 100,
    color: '#38bdf8',
  },
  {
    title: 'First',
    prompt: 'One per stream, for the fastest viewer.',
    response: '{user} was first today.',
    cost: 1,
    color: '#22c55e',
  },
] as const satisfies readonly SampleReward[];

const rewards = offered.map((reward, index) => ({
  id: `sample-reward-${index}`,
  title: reward.title,
  prompt: reward.prompt,
  response: reward.response,
  cost: reward.cost,
  isEnabled: true,
  isManageable: true,
  isUserInputRequired: 'input' in reward,
  isPaused: false,
  isOnTwitch: true,
  isMigrationPending: false,
  backgroundColor: reward.color,
  createdAt: minutesAgo(60 * 24 * 60),
  updatedAt: minutesAgo(60 * 24 * 2),
  speaksViaTts: false,
  autoAccept: false,
}));

export const featherRewardId = 'sample-reward-0';

const redeemed = [
  {
    reward: 0,
    by: 'daisy_plays',
    ago: 4,
  },
  {
    reward: 2,
    by: 'toast_goblin',
    ago: 11,
  },
  {
    reward: 1,
    by: 'nite_owl22',
    ago: 18,
  },
  {
    reward: 6,
    by: 'pixel_moth',
    ago: 26,
  },
  {
    reward: 3,
    by: 'late_lurker',
    ago: 41,
  },
] as const;

const redemptions = redeemed.map((entry, index) => ({
  redemptionId: `sample-redemption-${index}`,
  rewardId: `sample-reward-${entry.reward}`,
  rewardTitle: rewards[entry.reward]?.title ?? '',
  platform: 'twitch',
  userId: `sample-viewer-${index}`,
  userDisplayName: entry.by,
  userAvatarUrl: null,
  cost: rewards[entry.reward]?.cost ?? 0,
  status: 'unfulfilled',
  redeemedAt: minutesAgo(entry.ago),
  userColor: sampleColor(entry.by),
}));

export const rewardReplies: FakeReply[] = [
  get(`${channelPath}/rewards`, list(rewards)),
  get(`${channelPath}/rewards/redemptions`, list(redemptions)),
  get(`${channelPath}/rewards/availability`, one({ channelPointsAvailable: true, broadcasterType: 'affiliate' })),
];
