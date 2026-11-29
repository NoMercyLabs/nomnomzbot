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

import { useQuery, type UseQueryReturnType } from '@tanstack/vue-query';

import { useOptimisticSave } from '@/composables/useOptimisticSave';

import { failed, refusal } from './channelQuery';
import { client } from './client';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type OwnNameSpamRemovalEverywhere = components['schemas']['OwnNameSpamRemovalEverywhere'];

const path = '/api/v{version}/users/me/own-name-spam-removal';
const params = { path: { version: '1' } } as const;

export const ownNameSpamEverywhereKey: KeyParts = ['users', 'me', 'own-name-spam-removal'];

async function read(): Promise<OwnNameSpamRemovalEverywhere> {
  const { data, error, response } = await client.GET(path, { params });

  if (error !== undefined || !data?.data)
    throw failed('spam removal', response.status, error);

  return data.data;
}

// The signed-in moderator's one switch for every channel they moderate. It belongs to the person, not a channel.
type EverywhereQuery = UseQueryReturnType<OwnNameSpamRemovalEverywhere, Error>;

export function useOwnNameSpamEverywhere(): EverywhereQuery {
  return useQuery<OwnNameSpamRemovalEverywhere, Error>({
    queryKey: ownNameSpamEverywhereKey,
    queryFn: read,
  });
}

export function useSetOwnNameSpamEverywhere() {
  return useOptimisticSave<OwnNameSpamRemovalEverywhere, boolean>({
    queryKey: ownNameSpamEverywhereKey,
    describe: () => ({ key: 'saveOwnNameSpamEverywhere' }),
    apply: (_current, enabled) => ({ enabled }),
    mutationFn: async (enabled) => {
      const { data, error, response } = await client.PUT(path, { params, body: { enabled } });

      if (error !== undefined || !data?.data)
        throw refusal('spam removal', error, response.status);

      return data.data;
    },
  });
}
