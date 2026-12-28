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

// The channel's choices: shared chat bans both ways with everyone, the ban list accepted from anyone, and one
// trusted channel that also shares its trust list.
const choices = [
  {
    type: 'shared_chat_bans',
    direction: 'both',
    peer: null,
  },
  {
    type: 'shared_ban_list',
    direction: 'accept',
    peer: null,
  },
  {
    type: 'shared_trust_list',
    direction: 'share',
    peer: 'sample-peer-daisy_plays',
  },
] as const;

const optIns = choices.map((choice, index) => ({
  id: `sample-opt-in-${index}`,
  broadcasterId: 'sample-channel',
  peerId: choice.peer,
  optInType: choice.type,
  direction: choice.direction,
  isEnabled: true,
}));

// Accounts restricted from another channel: one with all its facts, one nobody knows the name of, and one from a
// list that is deleted.
const restrictions = [
  {
    twitchUserId: '900100201',
    displayName: 'follow_offer_77',
    requestedBy: 'daisy_plays',
    requestedAt: minutesAgo(45),
  },
  {
    twitchUserId: '900100202',
    displayName: null,
    requestedBy: 'daisy_plays',
    requestedAt: minutesAgo(3 * 24 * 60),
  },
  {
    twitchUserId: '900100203',
    displayName: 'cheap_views_now',
    requestedBy: null,
    requestedAt: null,
  },
] as const;

export const federationReplies: FakeReply[] = [
  get(`${channelPath}/moderation/shared-restrictions`, list(restrictions)),
  get(`${channelPath}/federation/opt-ins`, list(optIns)),
  get(`${channelPath}/moderation/mass-ban-opt-in`, one({ accepts: true })),
  get(`${channelPath}/moderation/network-block-opt-in`, one({ accepts: false })),
];
