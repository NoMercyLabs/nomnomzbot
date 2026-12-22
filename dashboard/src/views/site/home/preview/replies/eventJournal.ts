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
import { get, minutesAgo, one, sampleChannelId } from './shape';

// What the sample channel's last stream wrote into its journal, newest first. Only the kinds a streamer
// looks for are here; the bot's own housekeeping stays hidden on the page until asked.
const happenings = [
  {
    type: 'PollEndedEvent',
    source: 'eventsub',
    ago: 12,
  },
  {
    type: 'GiveawayDrawnEvent',
    source: 'domain',
    ago: 30,
  },
  {
    type: 'RaidEvent',
    source: 'eventsub',
    ago: 48,
  },
  {
    type: 'GiftSubscriptionEvent',
    source: 'eventsub',
    ago: 71,
  },
  {
    type: 'CommandExecutedEvent',
    source: 'domain',
    ago: 96,
  },
  {
    type: 'ChatMessageReceivedEvent',
    source: 'irc',
    ago: 118,
  },
  {
    type: 'FollowEvent',
    source: 'eventsub',
    ago: 122,
  },
  {
    type: 'ChannelOnlineEvent',
    source: 'eventsub',
    ago: 134,
  },
] as const;

const items = happenings.map((happening, index) => ({
  eventId: `sample-event-${index}`,
  streamPosition: happenings.length - index,
  eventType: happening.type,
  source: happening.source,
  occurredAt: minutesAgo(happening.ago),
  recordedAt: minutesAgo(happening.ago),
  actorUserId: null,
  actorExternalUserId: null,
  actorProvider: null,
  actorKind: null,
  actorTokenId: null,
}));

const journalPage = {
  items,
  page: 1,
  pageSize: 25,
  totalCount: items.length,
  hasMore: false,
  headPosition: items.length,
};

export const eventJournalReplies: FakeReply[] = [
  get(`/api/v1/event-store/channels/${sampleChannelId}/journal`, one(journalPage)),
];
