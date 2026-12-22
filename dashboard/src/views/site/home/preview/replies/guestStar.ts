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

const settings = {
  isModeratorSendLiveEnabled: true,
  slotCount: 4,
  isBrowserSourceAudioEnabled: true,
  groupLayout: 'TILED',
  browserSourceToken: 'sample-guest-star-source',
} as const;

const media = {
  isHostEnabled: true,
  isGuestEnabled: true,
  isAvailable: true,
} as const;

const guestsOnAir = [
  {
    login: 'daisy_plays',
    slot: '1',
    isLive: true,
    volume: 80,
  },
  {
    login: 'toast_goblin',
    slot: '2',
    isLive: true,
    volume: 65,
  },
  {
    login: 'pixel_moth',
    slot: '3',
    isLive: false,
    volume: 100,
  },
] as const;

const guests = guestsOnAir.map((guest, index) => ({
  slotId: guest.slot,
  isLive: guest.isLive,
  userId: guest.login,
  userDisplayName: guest.login,
  userLogin: guest.login,
  volume: guest.volume,
  assignedAt: minutesAgo(25 - index * 6),
  audioSettings: media,
  videoSettings: media,
}));

const sessionId = 'sample-guest-star-session';

const invitedGuests = [
  {
    login: 'nite_owl22',
    status: 'INVITED',
    ago: 4,
  },
  {
    login: 'moss_wizard',
    status: 'ACCEPTED',
    ago: 9,
  },
] as const;

const invites = invitedGuests.map((guest) => ({
  userId: guest.login,
  invitedAt: minutesAgo(guest.ago),
  status: guest.status,
  isVideoEnabled: true,
  isAudioEnabled: true,
  isVideoAvailable: true,
  isAudioAvailable: true,
}));

export const guestStarReplies: FakeReply[] = [
  get(`${channelPath}/guest-star/settings`, one(settings)),
  get(`${channelPath}/guest-star/session`, one({ id: sessionId, guests })),
  get(`${channelPath}/guest-star/sessions/*/invites`, list(invites)),
];
