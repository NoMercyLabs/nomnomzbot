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

// Whether a timeout also takes the timed-out viewer's content off the stream. A ban always does.
export type ViewerContentPurgeSettings = components['schemas']['ViewerContentPurgeSettings'];

const version = '1';
const path = '/api/v{version}/channels/{channelId}/moderation/content-purge';

export const viewerContentPurgeKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'moderation',
  'content-purge',
];

async function readSettings(channelId: string): Promise<ViewerContentPurgeSettings> {
  const { data, error, response } = await client.GET(path, {
    params: { path: { version, channelId } },
  });

  const found = data?.data;

  if (error !== undefined || found === undefined || found === null)
    throw failed('content purge setting', response.status, error);

  return found;
}

export function useViewerContentPurge(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ViewerContentPurgeSettings, Error> {
  return channelQuery(channelId, viewerContentPurgeKey, readSettings);
}

export function useSaveViewerContentPurge(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<
  ViewerContentPurgeSettings | null,
  Error,
  ViewerContentPurgeSettings,
  undefined
> {
  const queries = useQueryClient();

  return useMutation<
    ViewerContentPurgeSettings | null,
    Error,
    ViewerContentPurgeSettings,
    undefined
  >({
    mutationFn: async (
      change: ViewerContentPurgeSettings,
    ): Promise<ViewerContentPurgeSettings | null> => {
      const { data, error, response } = await client.PUT(path, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body: change,
      });

      if (error !== undefined)
        throw refusal('save content purge setting', error, response.status);

      return data?.data ?? null;
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: viewerContentPurgeKey(toValue(channelId)) });
    },
  });
}
