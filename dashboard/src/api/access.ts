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

import { computed, type ComputedRef, type MaybeRefOrGetter } from 'vue';

import { channelOptions, channelQuery, failed } from './channelQuery';
import { client } from './client';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type ResolvedAccess = components['schemas']['ResolvedAccess'];

export type ChannelAccess = {
  known: ComputedRef<boolean>;
  held: ComputedRef<ReadonlySet<string>>;
  can: (actionKey: string) => boolean;
};

const version = '1';

// The action keys a resolved access holds; empty until the bot has answered.
export function heldActionKeys(access: ResolvedAccess | undefined): ReadonlySet<string> {
  return new Set<string>(access?.heldActionKeys ?? []);
}

export const channelAccessKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'access',
];

async function readAccess(channelId: string): Promise<ResolvedAccess> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/roles/effective/me',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined || !data?.data)
    throw failed('channel access', response.status, error);

  return data.data;
}

// The key and reader of one channel's access: what the page runs and what a route guard awaits.
export function channelAccessOptions(
  channelId: string,
): ReturnType<typeof channelOptions<ResolvedAccess>> {
  return channelOptions(channelAccessKey, readAccess, channelId);
}

// What the signed-in person may do in a channel: the action keys the bot's own gate checks
// ([RequireAction] on every endpoint), the broadcaster's overrides included. Until the bot has
// answered, nothing is allowed, so no control offers a change that cannot save.
export function useChannelAccess(channelId: MaybeRefOrGetter<string | null>) {
  const query = channelQuery(channelId, channelAccessKey, readAccess);
  const keys = computed(() => heldActionKeys(query.data.value));

  return {
    known: computed(() => query.data.value !== undefined),
    held: keys,
    can: (actionKey) => keys.value.has(actionKey),
  } as const satisfies ChannelAccess;
}
