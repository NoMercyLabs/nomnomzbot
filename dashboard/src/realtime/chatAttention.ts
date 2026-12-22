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

import { chatAttentionKey, keepAttention } from '@/api/chatAttention';
import { reviewQueueKey, type ReviewQueueItem } from '@/api/home';

import type { HubEventHandler } from './hubEvent';
import type { ChannelEventPayload } from './payloads';

// The server pushes every review-queue change as this ChannelEvent (ModerationQueueItemChangedBroadcastHandler).
export const queueItemEvent = 'moderation_queue_item';

// A hold joins the chat feed and the review queue; a verdict updates the feed line and leaves the queue.
export const chatAttentionHandlers: [HubEventHandler<ChannelEventPayload>] = [
  {
    event: 'ChannelEvent',
    handle: ({ queries }, event) => {
      if (event.type !== queueItemEvent) return;

      const item = event.data as ReviewQueueItem;
      const open = item.status === 'pending';

      queries.setQueryData<ReviewQueueItem[]>(chatAttentionKey(event.broadcasterId), (list) =>
        list && keepAttention(list, item));

      queries.setQueryData<ReviewQueueItem[]>(reviewQueueKey(event.broadcasterId), (list) => {
        const others = list?.filter((known) => known.id !== item.id);

        return open && others
          ? keepAttention(others, item)
          : others;
      });
    },
  },
];
