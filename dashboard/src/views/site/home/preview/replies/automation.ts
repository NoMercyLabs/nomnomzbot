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

type Device = {
  name: string;
  tokenPrefix: string;
  scopes: readonly string[];
  usedMinutesAgo: number | null;
  createdDaysAgo: number;
};

const devices = [
  {
    name: 'Stream Deck on the desk',
    tokenPrefix: 'nnz_sd_4f9a',
    scopes: ['invoke', 'read'],
    usedMinutesAgo: 3,
    createdDaysAgo: 18,
  },
  {
    name: 'Touch Portal on the phone',
    tokenPrefix: 'nnz_tp_81c2',
    scopes: ['invoke', 'read', 'events'],
    usedMinutesAgo: 140,
    createdDaysAgo: 9,
  },
  {
    name: 'Stream Deck pedal for scenes',
    tokenPrefix: 'nnz_sd_c07e',
    scopes: ['invoke'],
    usedMinutesAgo: 60 * 26,
    createdDaysAgo: 4,
  },
  {
    name: 'Chat reminder script',
    tokenPrefix: 'nnz_sc_72d5',
    scopes: ['read', 'chat'],
    usedMinutesAgo: null,
    createdDaysAgo: 1,
  },
] as const satisfies readonly Device[];

function token(device: Device, index: number): object {
  return {
    id: `sample-token-${index}`,
    name: device.name,
    tokenPrefix: device.tokenPrefix,
    scopes: device.scopes,
    allowedPipelineIds: [],
    allowedTargets: [],
    lastUsedAt: device.usedMinutesAgo === null
      ? null
      : minutesAgo(device.usedMinutesAgo),
    expiresAt: null,
    revokedAt: null,
    createdAt: minutesAgo(device.createdDaysAgo * 24 * 60),
  };
}

// The public event names the bot streams to a token with the events scope, as the server lists them.
const events = [
  { publicName: 'Twitch.ChatMessage', description: 'A chat message was received in the channel.' },
  { publicName: 'Stream.Online', description: 'The channel\'s stream went live.' },
  { publicName: 'Stream.Offline', description: 'The channel\'s stream ended.' },
  { publicName: 'Twitch.RaidReceived', description: 'Another channel raided this channel.' },
  {
    publicName: 'Supporter.Received',
    description: 'A supporter event (tip / membership / merch / charity) was received.',
  },
] as const;

const automation = `${channelPath}/automation`;

const tokens = devices.map(token);

export const automationReplies: FakeReply[] = [
  get(`${automation}/tokens`, list(tokens)),
  get(`${automation}/events/catalog`, one(events)),
];
