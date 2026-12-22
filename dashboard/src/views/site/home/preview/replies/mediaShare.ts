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
import { get, list, minutesAgo, one } from './shape';

type Request = {
  requester: string;
  sourceType: string;
  title: string;
  durationSeconds: number;
  status: string;
  queuePosition: number | null;
  minutesAgo: number;
};

const nowPlaying = {
  title: 'Cozy lo-fi stream beats',
  sharer: 'daisy_plays',
  durationSeconds: 212,
  positionSeconds: 74,
} as const;

const requests = [
  {
    requester: nowPlaying.sharer,
    sourceType: 'youtube',
    title: nowPlaying.title,
    durationSeconds: nowPlaying.durationSeconds,
    status: 'playing',
    queuePosition: 0,
    minutesAgo: 3,
  },
  {
    requester: 'toast_goblin',
    sourceType: 'youtube',
    title: 'Raccoon steals a whole pizza',
    durationSeconds: 48,
    status: 'pending',
    queuePosition: null,
    minutesAgo: 6,
  },
  {
    requester: 'pixel_moth',
    sourceType: 'twitch_clip',
    title: 'The best near miss of the week',
    durationSeconds: 27,
    status: 'pending',
    queuePosition: null,
    minutesAgo: 4,
  },
  {
    requester: 'nite_owl22',
    sourceType: 'youtube',
    title: 'Ten minute rain on a tin roof',
    durationSeconds: 600,
    status: 'approved',
    queuePosition: 1,
    minutesAgo: 11,
  },
  {
    requester: 'moss_wizard',
    sourceType: 'youtube',
    title: 'Tiny kitten learns the stairs',
    durationSeconds: 95,
    status: 'approved',
    queuePosition: 2,
    minutesAgo: 9,
  },
  {
    requester: 'byte_baker',
    sourceType: 'twitch_clip',
    title: 'Chat guessed the boss in one try',
    durationSeconds: 31,
    status: 'played',
    queuePosition: null,
    minutesAgo: 38,
  },
  {
    requester: 'late_lurker',
    sourceType: 'youtube',
    title: 'Loud video that was too long',
    durationSeconds: 1500,
    status: 'rejected',
    queuePosition: null,
    minutesAgo: 52,
  },
] as const satisfies readonly Request[];

function queued(request: Request, index: number) {
  return {
    id: `sample-media-${index}`,
    requesterUserId: `sample-viewer-${request.requester}`,
    requesterDisplayName: request.requester,
    requesterAvatarUrl: null,
    sourceType: request.sourceType,
    sourceUrl: `https://example.com/watch/${index}`,
    mediaRef: `sample-ref-${index}`,
    title: request.title,
    durationSeconds: request.durationSeconds,
    thumbnailUrl: null,
    status: request.status,
    queuePosition: request.queuePosition,
    requestedAt: minutesAgo(request.minutesAgo),
  } as const satisfies object;
}

const config = {
  isEnabled: true,
  requireApproval: true,
  allowTwitchClips: true,
  allowYouTube: true,
  maxDurationSeconds: 300,
  entryCost: 200,
  maxQueueLength: 25,
  perUserCooldownSeconds: 120,
  eligibilityJson: null,
  configSchemaVersion: 1,
} as const;

const player = {
  state: 'playing',
  requestId: 'sample-media-0',
  title: nowPlaying.title,
  sharerName: nowPlaying.sharer,
  thumbnailUrl: null,
  positionSeconds: nowPlaying.positionSeconds,
  durationSeconds: nowPlaying.durationSeconds,
  volume: 60,
} as const;

const queue = requests.map(queued);

export const mediaShareReplies: FakeReply[] = [
  get('/api/v1/media-share/queue', list(queue)),
  get('/api/v1/media-share/config', one(config)),
  get('/api/v1/media-share/player', one(player)),
];
