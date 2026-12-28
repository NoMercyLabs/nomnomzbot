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
import { ref, toValue, watch, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import { channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

// One channel's part of a mass ban. A list makes one batch per channel it reaches.
export type MassBanBatch = components['schemas']['MassBanBatch'];
export type MassBanTakeBack = components['schemas']['MassBanTakeBack'];

const version = '1';

// The bans and lifts run in the background and send no event, so the lists refresh on a timer: slowly, and faster
// while one is being taken back.
const listsRefreshMs = 60_000;
const takingBackRefreshMs = 5_000;

export const massBanListsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'mass-ban-lists',
];

async function readBatches(channelId: string): Promise<MassBanBatch[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/actions/mass-ban/batches',
    { params: { path: { version, channelId } } },
  );

  const batches = data?.data;

  if (error !== undefined || batches === undefined || batches === null)
    throw failed('mass ban lists', response.status, error);

  return batches;
}

function isTakingBack(batch: MassBanBatch): boolean {
  return batch.targets.some((target) => target.status === 'taking_back');
}

export function useMassBanBatches(channelId: MaybeRefOrGetter<string | null>) {
  const refreshMs = ref(listsRefreshMs);
  const batches = channelQuery(channelId, massBanListsKey, readBatches, refreshMs);

  watch(batches.data, (rows) => {
    refreshMs.value = rows?.some(isTakingBack) === true
      ? takingBackRefreshMs
      : listsRefreshMs;
  }, { immediate: true });

  return batches;
}

// Any batch of a list names the whole list. The bot queues the work and answers how much there is.
export function useTakeBackMassBan(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (batchId: string): Promise<MassBanTakeBack> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/actions/mass-ban/batches/{batchId}/revert',
        {
          params: {
            path: {
              version,
              channelId: toValue(channelId) as string,
              batchId,
            },
          },
        },
      );

      const answer = data?.data;

      if (error !== undefined || answer === undefined || answer === null)
        throw refusal('take back mass ban', error, response.status);

      return answer;
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: massBanListsKey(toValue(channelId)) });
    },
  });
}
