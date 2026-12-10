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

// The accounts a channel names as relay bots: they copy chat from another platform, so their lines are
// shown as relayed and never run commands or count.
import {
  useMutation,
  useQueryClient,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import { channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

export type ChatRelayAccount = components['schemas']['ChatRelayAccount'];

const version = '1';
const path = '/api/v{version}/channels/{channelId}/chat/relay-accounts';

export const chatRelayAccountsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'chat-relay-accounts',
];

async function readRelayAccounts(channelId: string): Promise<ChatRelayAccount[]> {
  const { data, error, response } = await client.GET(path, {
    params: { path: { version, channelId } },
  });

  if (error !== undefined)
    throw failed('relay accounts', response.status, error);

  return [...(data?.data ?? [])];
}

export function useChatRelayAccounts(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ChatRelayAccount[], Error> {
  return channelQuery(channelId, chatRelayAccountsKey, readRelayAccounts);
}

export type MarkRelayAccount = ChatRelayAccount & { isRelay: boolean };

export function useMarkRelayAccount(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (body: MarkRelayAccount): Promise<ChatRelayAccount[]> => {
      const { data, error, response } = await client.PUT(path, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body,
      });

      if (error !== undefined)
        throw refusal('mark relay account', error, response.status);

      return [...(data?.data ?? [])];
    },
    onSuccess: (accounts) => {
      const key = chatRelayAccountsKey(toValue(channelId));

      queries.setQueryData(key, accounts);
    },
  });
}
