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

import { sampleChannel } from '../sampleChannel';
import type { FakeReply } from '../fakeApi';
import { channelPath, get, list, minutesAgo, sampleChannelId } from './shape';

const day = 60 * 24;

const broadcaster = {
  broadcasterId: sampleChannelId,
  broadcasterName: sampleChannel.handle,
  broadcasterLogin: sampleChannel.handle,
} as const;

const runningPoll = {
  ...broadcaster,
  id: 'sample-poll-running',
  title: 'Which game next?',
  choices: [
    {
      id: 'sample-choice-0',
      title: 'A cozy farming sim',
      votes: 31,
      channelPointsVotes: 8,
      bitsVotes: 0,
    },
    {
      id: 'sample-choice-1',
      title: 'The tiny roguelike',
      votes: 22,
      channelPointsVotes: 5,
      bitsVotes: 0,
    },
    {
      id: 'sample-choice-2',
      title: 'Keep coding the bot',
      votes: 14,
      channelPointsVotes: 2,
      bitsVotes: 0,
    },
  ],
  bitsVotingEnabled: false,
  bitsPerVote: 0,
  channelPointsVotingEnabled: true,
  channelPointsPerVote: 100,
  status: 'ACTIVE',
  duration: 300,
  startedAt: minutesAgo(2),
  endedAt: null,
};

const resolvedPrediction = {
  ...broadcaster,
  id: 'sample-prediction-resolved',
  title: 'Will the build pass on the first try?',
  winningOutcomeId: 'sample-outcome-1',
  outcomes: [
    {
      id: 'sample-outcome-0',
      title: 'Yes, green on the first run',
      users: 12,
      channelPoints: 4200,
      topPredictors: [],
      color: 'BLUE',
    },
    {
      id: 'sample-outcome-1',
      title: 'No, there is always one more fix',
      users: 29,
      channelPoints: 9100,
      topPredictors: [],
      color: 'PINK',
    },
  ],
  predictionWindow: 120,
  status: 'RESOLVED',
  createdAt: minutesAgo(day),
  endedAt: minutesAgo(day - 6),
  lockedAt: minutesAgo(day - 2),
};

const history = [
  {
    id: 'sample-poll-running',
    kind: 'poll',
    title: runningPoll.title,
    status: 'ACTIVE',
    startedAt: runningPoll.startedAt,
    endedAt: null,
    totalVotes: 67,
    options: [
      {
        id: 'sample-choice-0',
        title: 'A cozy farming sim',
        votes: 31,
        channelPoints: 800,
        sharePercent: 46,
      },
      {
        id: 'sample-choice-1',
        title: 'The tiny roguelike',
        votes: 22,
        channelPoints: 500,
        sharePercent: 33,
      },
      {
        id: 'sample-choice-2',
        title: 'Keep coding the bot',
        votes: 14,
        channelPoints: 200,
        sharePercent: 21,
      },
    ].map((option) => ({ ...option, isWinner: false })),
  },
  {
    id: resolvedPrediction.id,
    kind: 'prediction',
    title: resolvedPrediction.title,
    status: 'RESOLVED',
    startedAt: resolvedPrediction.createdAt,
    endedAt: resolvedPrediction.endedAt,
    totalVotes: 41,
    options: [
      {
        id: 'sample-outcome-0',
        title: 'Yes, green on the first run',
        votes: 12,
        channelPoints: 4200,
        sharePercent: 29,
        isWinner: false,
      },
      {
        id: 'sample-outcome-1',
        title: 'No, there is always one more fix',
        votes: 29,
        channelPoints: 9100,
        sharePercent: 71,
        isWinner: true,
      },
    ],
  },
  {
    id: 'sample-poll-done-0',
    kind: 'poll',
    title: 'Pick the next overlay color',
    status: 'COMPLETED',
    startedAt: minutesAgo(3 * day),
    endedAt: minutesAgo(3 * day - 5),
    totalVotes: 58,
    options: [
      {
        id: 'sample-color-0',
        title: 'Warm orange',
        votes: 34,
        channelPoints: 0,
        sharePercent: 59,
        isWinner: true,
      },
      {
        id: 'sample-color-1',
        title: 'Soft teal',
        votes: 17,
        channelPoints: 0,
        sharePercent: 29,
        isWinner: false,
      },
      {
        id: 'sample-color-2',
        title: 'Plum',
        votes: 7,
        channelPoints: 0,
        sharePercent: 12,
        isWinner: false,
      },
    ],
  },
  {
    id: 'sample-chat-poll-0',
    kind: 'chat-poll',
    title: 'Tabs or spaces?',
    status: 'COMPLETED',
    startedAt: minutesAgo(6 * day),
    endedAt: minutesAgo(6 * day - 2),
    totalVotes: 36,
    options: [
      {
        id: 'sample-chat-0',
        title: 'Tabs',
        votes: 21,
        channelPoints: 0,
        sharePercent: 58,
        isWinner: true,
      },
      {
        id: 'sample-chat-1',
        title: 'Spaces',
        votes: 15,
        channelPoints: 0,
        sharePercent: 42,
        isWinner: false,
      },
    ],
  },
  {
    id: 'sample-poll-done-1',
    kind: 'poll',
    title: 'Should the bot get a nickname?',
    status: 'COMPLETED',
    startedAt: minutesAgo(9 * day),
    endedAt: minutesAgo(9 * day - 5),
    totalVotes: 44,
    options: [
      {
        id: 'sample-nick-0',
        title: 'Crumbs',
        votes: 26,
        channelPoints: 0,
        sharePercent: 59,
        isWinner: true,
      },
      {
        id: 'sample-nick-1',
        title: 'Biscuit',
        votes: 18,
        channelPoints: 0,
        sharePercent: 41,
        isWinner: false,
      },
    ],
  },
];

export const pollReplies: FakeReply[] = [
  get(`${channelPath}/live-ops/polls`, list([runningPoll])),
  get(`${channelPath}/live-ops/predictions`, list([resolvedPrediction])),
  get(`${channelPath}/live-ops/history`, list(history)),
];
