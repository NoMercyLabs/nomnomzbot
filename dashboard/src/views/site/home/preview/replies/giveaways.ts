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
import { get, list, minutesAgo } from './shape';

type Sample = {
  title: string;
  status: string;
  entryMode: string;
  keyword: string | null;
  winnerCount: number;
  entryCount: number;
  openedMinutesAgo: number;
};

const samples = [
  {
    title: 'Spring emote raffle',
    status: 'open',
    entryMode: 'keyword',
    keyword: '!enter',
    winnerCount: 1,
    entryCount: 34,
    openedMinutesAgo: 42,
  },
  {
    title: 'Sticker pack for subscribers',
    status: 'drawn',
    entryMode: 'active_viewers',
    keyword: null,
    winnerCount: 3,
    entryCount: 57,
    openedMinutesAgo: 60 * 24 * 6,
  },
  {
    title: 'Cozy desk mat',
    status: 'closed',
    entryMode: 'keyword',
    keyword: '!deskmat',
    winnerCount: 1,
    entryCount: 21,
    openedMinutesAgo: 60 * 24 * 2,
  },
  {
    title: 'Next stream game pick',
    status: 'draft',
    entryMode: 'keyword',
    keyword: '!pick',
    winnerCount: 2,
    entryCount: 0,
    openedMinutesAgo: 60,
  },
  {
    title: 'Birthday stream mug',
    status: 'drawn',
    entryMode: 'keyword',
    keyword: '!mug',
    winnerCount: 1,
    entryCount: 88,
    openedMinutesAgo: 60 * 24 * 19,
  },
] as const satisfies readonly Sample[];

function giveaway(sample: Sample, index: number): object {
  return {
    id: `sample-giveaway-${index}`,
    title: sample.title,
    entryMode: sample.entryMode,
    keyword: sample.keyword,
    entryCost: null,
    maxEntriesPerUser: 1,
    eligibilityJson: null,
    weightingJson: null,
    winnerCount: sample.winnerCount,
    excludeModerators: true,
    claimWindowMinutes: 10,
    prizeMode: 'manual',
    prizeCurrencyAmount: null,
    prizeFromPot: false,
    prizePipelineId: null,
    target: null,
    prizeCodePoolId: null,
    requires18Plus: false,
    status: sample.status,
    openedAt: minutesAgo(sample.openedMinutesAgo),
    closesAt: null,
    scheduledCloseAt: null,
    drawnAt: sample.status === 'drawn'
      ? minutesAgo(sample.openedMinutesAgo - 30)
      : null,
    entryCount: sample.entryCount,
    createdAt: minutesAgo(sample.openedMinutesAgo + 120),
  };
}

// Who entered the opened giveaway, newest first.
const entrants = [
  'daisy_plays',
  'toast_goblin',
  'nite_owl22',
  'pixel_moth',
  'late_lurker',
  'tiny_comet',
  'byte_baker',
  'moss_wizard',
] as const;

function entries(url: URL): object {
  const giveawayId = url.pathname.split('/').at(-2) ?? '';

  return list(entrants.map((name, index) => ({
    id: `${giveawayId}-entry-${index}`,
    giveawayId,
    viewerUserId: `sample-viewer-${name}`,
    viewerDisplayName: name,
    ticketCount: 1,
    enteredAt: minutesAgo(3 + index * 4),
  })));
}

const giveaways = samples.map(giveaway);

export const giveawayReplies: FakeReply[] = [
  get('/api/v1/giveaways', list(giveaways)),
  get('/api/v1/giveaways/code-pools', list([])),
  get('/api/v1/giveaways/*/entries', entries),
  // The sample opens a giveaway that is still open: nobody is drawn yet.
  get('/api/v1/giveaways/*/winners', list([])),
];
