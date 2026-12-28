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
import type { components } from './schema';

// The accounts a shared ban list or a network ban restricted here.
export type SharedRestriction = components['schemas']['SharedRestriction'];

const version = '1';

export const sharedRestrictionsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'shared-restrictions',
];

async function readSharedRestrictions(
  channelId: string,
  _search: string,
  page: number,
): Promise<ChannelPage<SharedRestriction>> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/shared-restrictions',
    { params: { path: { version, channelId }, query: { Page: page, PageSize: listPageSize } } },
  );

  if (error !== undefined)
    throw failed('suspicious status', response.status, error);

  return channelPage<SharedRestriction>(data);
}

// The list has no search box, so every read asks for all of it.
export function useSharedRestrictions(
  channelId: MaybeRefOrGetter<string | null>,
): ChannelPages<SharedRestriction> {
  return channelPages(channelId, sharedRestrictionsKey, '', readSharedRestrictions);
}

export function useLiftSharedRestriction(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (restriction: SharedRestriction): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/moderation/shared-restrictions/{userId}',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          userId: restriction.twitchUserId,
        } } },
      );

      if (error !== undefined)
        throw failed('suspicious status', response.status, error);
    },
    onSuccess: () =>
      queries.invalidateQueries({ queryKey: sharedRestrictionsKey(toValue(channelId)) }),
  });
}
