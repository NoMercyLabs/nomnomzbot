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

import type { PersonRef } from '@/lib/person';

import { client } from './client';
import { failed } from './errors';
import { personChanged } from './people';

const version = '1';

// The one call that takes a permit back: the profile and the Permissions page both use it.
export async function revokePermit(
  channelId: string,
  userId: string,
  actionKeyOrRole: string,
): Promise<void> {
  const { error, response } = await client.DELETE(
    '/api/v{version}/channels/{channelId}/permits/{userId}',
    {
      params: {
        path: {
          version,
          channelId,
          userId,
        },
        query: { actionKeyOrRole },
      },
    },
  );

  if (error !== undefined)
    throw failed('revoke permit', response.status, error);
}

// One permit of one person: the person's internal id (the permit names it), what the permit grants (a role name or
// an action key, as the bot matches it) and the person's Twitch id, so their profile reads again.
export type RevokePermitInput = {
  userId: string;
  grants: string;
  person: PersonRef;
};

// A revoked permit is re-issuable, so there is no confirm.
export function useRevokePermit(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: ({ userId, grants }: RevokePermitInput) =>
      revokePermit(toValue(channelId) as string, userId, grants),
    onSuccess: (_data: void, { person }: RevokePermitInput) =>
      personChanged(queries, toValue(channelId) as string, person),
  });
}
