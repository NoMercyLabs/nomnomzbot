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
  useQuery,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useOptimisticSave } from '@/composables/useOptimisticSave';
import { i18n } from '@/i18n';
import { rowName, type KeyParts } from '@/lib/array';

import { attentionWords } from './actionRequiredText';
import { failed } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

export type ActionRequiredItem = components['schemas']['ActionRequiredItem'];

export const actionRequiredKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'action-required',
];

const version = '1';

async function readActionRequired(channelId: string): Promise<ActionRequiredItem[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/notifications/action-required',
    {
      params: { path: { version, channelId } },
    },
  );

  if (error !== undefined)
    throw failed('action required', response.status, error);

  return data?.data ?? [];
}

// The title the list shows for this notice.
function noticeTitle(item: ActionRequiredItem): string {
  const { t, te, locale } = i18n.global;

  return attentionWords(item, {
    t,
    te,
    locale,
  }).title;
}

// Dismisses one item by its stable id. The list drops it at once and takes the server's list after;
// the server hides a dismissed item until a new occurrence of it appears.
export function useDismissActionRequired(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<ActionRequiredItem[], Error, string, number> {
  return useOptimisticSave<ActionRequiredItem[], string>({
    describe: (itemId, items) => ({
      key: 'dismissActionRequired',
      params: { name: rowName(items, itemId, noticeTitle) },
    }),
    queryKey: () => actionRequiredKey(toValue(channelId)),
    mutationFn: async (itemId: string): Promise<ActionRequiredItem[]> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/notifications/action-required/dismiss',
        {
          params: { path: { version, channelId: id } },
          body: { ids: [itemId] },
        },
      );

      if (error !== undefined)
        throw failed('action-required-dismiss', response.status, error);

      return readActionRequired(id);
    },
    apply: (current: ActionRequiredItem[] | undefined, itemId: string): ActionRequiredItem[] =>
      (current ?? []).filter((item) => item.id !== itemId),
  });
}

// The items that need the person now (C9): the source of the error inbox in the frame.
export function useActionRequired(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ActionRequiredItem[], Error> {
  return useQuery({
    queryKey: computed(() => actionRequiredKey(toValue(channelId))),
    queryFn: (): Promise<ActionRequiredItem[]> => readActionRequired(toValue(channelId) as string),
    enabled: computed(() => toValue(channelId) !== null),
    refetchInterval: 60_000,
  });
}
