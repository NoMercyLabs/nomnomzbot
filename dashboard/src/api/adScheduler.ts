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

import {
  useMutation,
  useQueryClient,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import { channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

export type AdSchedulerStatus = components['schemas']['AdSchedulerStatus'];
export type AdSchedulerSettings = components['schemas']['AdSchedulerSettings'];
export type AdSchedulerMode = AdSchedulerSettings['mode'];

// The signal and the last decision move while the stream runs, so the page refreshes every 15 seconds.
const REFRESH_MS = 15_000;

export const adSchedulerKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'ad-scheduler',
];

async function readStatus(channelId: string): Promise<AdSchedulerStatus> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/ad-scheduler',
    { params: { path: { version: '1', channelId } } },
  );

  const found = data?.data;

  if (error !== undefined || found === undefined || found === null)
    throw failed('ad scheduler', response.status, error);

  return found;
}

export function useAdScheduler(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<AdSchedulerStatus, Error> {
  return channelQuery(channelId, adSchedulerKey, readStatus, REFRESH_MS);
}

// The whole policy goes up. The bot refuses full mode without the opt-in and values out of range, with its reason.
export function useSaveAdScheduler(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, AdSchedulerSettings, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, AdSchedulerSettings, undefined>({
    mutationFn: async (body: AdSchedulerSettings): Promise<void> => {
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/ad-scheduler',
        {
          params: { path: { version: '1', channelId: toValue(channelId) as string } },
          body,
        },
      );

      if (error !== undefined)
        throw refusal('save ad scheduler', error, response.status);
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: adSchedulerKey(toValue(channelId)) });
    },
  });
}
