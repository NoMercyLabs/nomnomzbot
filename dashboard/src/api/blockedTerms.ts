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

import { useMutation, useQueryClient } from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import {
  channelPage,
  channelPages,
  failed,
  listPageSize,
  type ChannelPage,
  type ChannelPages,
} from './channelQuery';
import { client } from './client';

// The channel's blocked terms: Twitch holds the list, so every read is live and every write reads it again.
export const blockedTermsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'blocked-terms',
];

const version = '1';

async function fetchBlockedTerms(
  channelId: string,
  search: string,
  page: number,
): Promise<ChannelPage<string>> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/blocked-terms',
    { params: {
      path: { version, channelId },
      query: {
        search: search === ''
          ? undefined
          : search,
        page,
        pageSize: listPageSize,
      },
    } },
  );

  if (error !== undefined)
    throw failed('blocked terms', response.status, error);

  return channelPage<string>(data);
}

export function useBlockedTerms(
  channelId: MaybeRefOrGetter<string | null>,
  search: MaybeRefOrGetter<string>,
): ChannelPages<string> {
  return channelPages(channelId, blockedTermsKey, search, fetchBlockedTerms);
}

export function useAddBlockedTerm(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (term: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/blocked-terms',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { term },
        },
      );

      if (!response.ok)
        throw failed('add blocked term', response.status, error);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: blockedTermsKey(toValue(channelId)) }),
  });
}

export function useRemoveBlockedTerm(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (term: string): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/moderation/blocked-terms/{term}',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          term,
        } } },
      );

      if (!response.ok)
        throw failed('remove blocked term', response.status, error);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: blockedTermsKey(toValue(channelId)) }),
  });
}
