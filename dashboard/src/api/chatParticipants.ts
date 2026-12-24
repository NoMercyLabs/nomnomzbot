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

import { useQuery } from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { client } from './client';
import { failed } from './errors';

const REREAD_MS = 60_000;

// Who is in chat now. It reads only while `open`, and again every minute.
export function useChatParticipants(
  channelId: MaybeRefOrGetter<string | null>,
  open: MaybeRefOrGetter<boolean>,
) {
  return useQuery({
    queryKey: computed(() => ['channels', toValue(channelId), 'chatParticipants']),
    queryFn: async () => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/chat/chatters',
        { params: { path: { version: '1', channelId: toValue(channelId) ?? '' } } },
      );

      if (!response.ok || !data?.data)
        throw failed('chat participants', response.status, error);

      return data.data;
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(open)),
    refetchInterval: REREAD_MS,
  });
}
