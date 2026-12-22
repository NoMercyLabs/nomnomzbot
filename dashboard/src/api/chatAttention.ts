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

// The review-queue items the chat feed shows to moderators: the open ones from the queue on load, then every
// hold and verdict from the hub. A resolved item stays in the list, so its line shows who resolved it.
import { useQuery, useQueryClient, type UseQueryReturnType } from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import type { ChatLine } from './chat';
import { reviewQueueOptions, type ReviewQueueItem } from './home';
import type { KeyParts } from '@/lib/array';

export const chatAttentionKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'chat-attention',
];

// Puts one item in the list, replacing the older state of the same item.
export function keepAttention(
  list: readonly ReviewQueueItem[],
  item: ReviewQueueItem,
): ReviewQueueItem[] {
  return [...list.filter((known) => known.id !== item.id), item];
}

export function useChatAttention(
  channelId: MaybeRefOrGetter<string | null>,
  enabled: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ReviewQueueItem[], Error> {
  const queries = useQueryClient();

  return useQuery(computed(() => {
    const id = toValue(channelId);
    const queryKey = chatAttentionKey(id);

    return {
      queryKey,
      queryFn: async () => {
        const open = await reviewQueueOptions(id as string).queryFn();
        const resolved = (queries.getQueryData<ReviewQueueItem[]>(queryKey) ?? [])
          .filter((item) => item.status !== 'pending');

        return resolved.reduce(keepAttention, open);
      },
      enabled: id !== null && toValue(enabled),
    };
  }));
}

// The item as a line of the feed, at the moment it was held.
export function attentionLine(item: ReviewQueueItem, channelId: string): ChatLine {
  const name = item.targetUsernameSnapshot ?? '';

  return {
    id: `attention:${item.id}`,
    channelId,
    userId: item.targetTwitchUserId ?? '',
    displayName: name,
    username: name.toLowerCase(),
    message: item.messageContentSnapshot ?? '',
    fragments: [],
    userType: 'viewer',
    isSubscriber: false,
    isVip: false,
    isArtist: false,
    isModerator: false,
    isBroadcaster: false,
    isCheer: false,
    isCommand: false,
    badges: [],
    bitsAmount: 0,
    color: null,
    messageType: 'attention',
    replyToMessageId: null,
    replyParentMessageBody: null,
    replyParentUserName: null,
    timestamp: item.createdAt,
    provider: 'twitch',
    attention: item,
  };
}
