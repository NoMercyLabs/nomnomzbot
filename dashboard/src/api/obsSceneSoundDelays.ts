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

import { channelQuery, failed } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

export type ObsSceneSoundDelay = components['schemas']['ObsSceneSoundDelay'];

const version = '1';

// Its own key, not under the obs key: the bot keeps these delays, so a change in OBS never makes them stale.
export const obsSceneSoundDelaysKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs-scene-sound-delays',
];

async function readSceneSoundDelays(channelId: string): Promise<ObsSceneSoundDelay[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/obs/scene-sound-delays',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw failed('obs scene sound delays', response.status, error);

  return [...(data?.data ?? [])];
}

// The sound delays the bot puts back when a scene goes live, for every scene and source of the channel.
export function useObsSceneSoundDelays(channelId: MaybeRefOrGetter<string | null>) {
  return channelQuery(channelId, obsSceneSoundDelaysKey, readSceneSoundDelays);
}

// Save the delay of one source for one scene, in place of an older one.
export function useObsSaveSceneSoundDelay(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (delay: ObsSceneSoundDelay): Promise<void> => {
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/obs/scene-sound-delays',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: delay,
        },
      );

      if (error !== undefined)
        throw failed('obs save scene sound delay', response.status, error);
    },
    onSuccess: () =>
      queries.invalidateQueries({ queryKey: obsSceneSoundDelaysKey(toValue(channelId)) }),
  });
}

// Forget the delay of one source for one scene. OBS keeps the delay that is playing.
export function useObsForgetSceneSoundDelay(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ sceneName, inputName }: ObsSceneSoundDelay): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/obs/scene-sound-delays',
        {
          params: {
            path: { version, channelId: toValue(channelId) as string },
            query: { sceneName, inputName },
          },
        },
      );

      if (error !== undefined)
        throw failed('obs forget scene sound delay', response.status, error);
    },
    onSuccess: () =>
      queries.invalidateQueries({ queryKey: obsSceneSoundDelaysKey(toValue(channelId)) }),
  });
}
