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

import { channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

// A wave of strangers that looked like a hate raid, with the accounts the bot holds back (or only saw).
export type RaidWave = components['schemas']['RaidWaveReview'];
export type RaidWaveAccount = components['schemas']['RaidWaveAccount'];

const version = '1';

// The server names this list in its ConfigChanged event (domain `raid-waves`), so it needs no timer.
export const raidWavesKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'raid-waves',
];

async function readWaves(channelId: string): Promise<RaidWave[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/raid-waves',
    { params: { path: { version, channelId } } },
  );

  const waves = data?.data;

  if (error !== undefined || waves === undefined || waves === null)
    throw failed('raid waves', response.status, error);

  return waves;
}

export function useRaidWaves(channelId: MaybeRefOrGetter<string | null>) {
  return channelQuery(channelId, raidWavesKey, readWaves);
}

// Frees every account of one wave; answers how many. A refusal can come after some were freed, so the list is read
// again either way.
export function useReleaseRaidWave(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (waveId: string): Promise<number> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/raid-waves/{waveId}/release',
        {
          params: {
            path: {
              version,
              channelId: toValue(channelId) as string,
              waveId,
            },
          },
        },
      );

      if (error !== undefined)
        throw refusal('release raid wave', error, response.status);

      return Number(data?.data ?? 0);
    },
    onSettled: () => queries.invalidateQueries({ queryKey: raidWavesKey(toValue(channelId)) }),
  });
}

export type RaidWaveMember = { waveId: string; platformUserId: string };

export function useReleaseRaidWaveMember(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ waveId, platformUserId }: RaidWaveMember): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/raid-waves/{waveId}/members/{platformUserId}/release',
        {
          params: {
            path: {
              version,
              channelId: toValue(channelId) as string,
              waveId,
              platformUserId,
            },
          },
        },
      );

      if (!response.ok)
        throw refusal('release raid wave', error, response.status);
    },
    onSettled: () => queries.invalidateQueries({ queryKey: raidWavesKey(toValue(channelId)) }),
  });
}
