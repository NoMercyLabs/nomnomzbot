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

import { useMutation, useQueryClient, type UseQueryReturnType } from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import { channelQuery } from './channelQuery';
import { client } from './client';
import { failed } from './errors';
import type { components } from './schema';

const version = '1';

// The raid that is going out of the channel, or how it just ended.
export type OutgoingRaid = components['schemas']['OutgoingRaid'];

export const outgoingRaidKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'outgoing-raid',
];

async function readOutgoingRaid(channelId: string): Promise<OutgoingRaid | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/live-ops/raids',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw failed('outgoing raid', response.status, error);

  return data?.data ?? null;
}

// The hub says when the raid changes (liveSync.ts), so this reads again by itself.
export function useOutgoingRaid(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<OutgoingRaid | null, Error> {
  return channelQuery(channelId, outgoingRaidKey, readOutgoingRaid);
}

// Sends the channel's viewers to another channel at the end of the stream. Twitch starts the raid after a short
// countdown, so it can still be canceled until then.
export function useStartRaid(channelId: MaybeRefOrGetter<string | null>) {
  return useMutation({
    mutationFn: async (targetTwitchBroadcasterId: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/live-ops/raids',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { targetTwitchBroadcasterId },
        },
      );

      if (error !== undefined)
        throw failed('start raid', response.status, error);
    },
  });
}

export function useCancelRaid(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    // Also after a refusal: the raid can have left just before the click.
    onSettled: () => {
      void queries.invalidateQueries({ queryKey: outgoingRaidKey(toValue(channelId)) });
    },
    mutationFn: async (): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/live-ops/raids',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('cancel raid', response.status, error);
    },
  });
}
