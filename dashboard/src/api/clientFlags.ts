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

export type ClientFlag = components['schemas']['ClientFlag'];

// The platform flags the bot shows the dashboard. A key the bot does not list is off.
export type ClientFlagKey = 'visual-editor';

export type ClientFlags = {
  known: ComputedRef<boolean>;
  on: (key: ClientFlagKey) => boolean;
};

const version = '1';

export const clientFlagsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'client-flags',
];

async function readClientFlags(channelId: string): Promise<ClientFlag[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/client-flags',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined || !data?.data)
    throw failed('client flags', response.status, error);

  return data.data;
}

export function isOn(flags: readonly ClientFlag[], key: ClientFlagKey): boolean {
  return flags.some((flag) => flag.key === key && flag.enabled);
}

// The key and reader of one channel's flags: what a route guard awaits.
export function clientFlagsOptions(
  channelId: string,
): ReturnType<typeof channelOptions<ClientFlag[]>> {
  return channelOptions(clientFlagsKey, readClientFlags, channelId);
}

// Which client-visible flags are on in a channel. Until the bot has answered every flag is off, so an
// unfinished feature never shows for a moment.
export function useClientFlags(channelId: MaybeRefOrGetter<string | null>) {
  const query = channelQuery(channelId, clientFlagsKey, readClientFlags);

  return {
    known: computed(() => query.data.value !== undefined),
    on: (key) => isOn(query.data.value ?? [], key),
  } as const satisfies ClientFlags;
}
