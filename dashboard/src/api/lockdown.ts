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

export type LockdownWindow = components['schemas']['LockdownWindowStatus'];

// The server's LockdownControl values: ShieldMode, FollowersOnly, SlowMode, UniqueChat.
const shieldControls = [0, 1, 2, 3];

const version = '1';
const lockdownPath = '/api/v{version}/channels/{channelId}/spam-defense/lockdown';
const endPath = '/api/v{version}/channels/{channelId}/spam-defense/lockdown/end';
const extendPath = '/api/v{version}/channels/{channelId}/spam-defense/lockdown/extend';

export const lockdownKey = (id: string | null): KeyParts => ['channels', id, 'lockdown'];

async function readLockdown(channelId: string): Promise<LockdownWindow[]> {
  const { data, error, response } = await client.GET(lockdownPath, {
    params: { path: { version, channelId } },
  });

  if (error !== undefined)
    throw failed('lockdown', response.status, error);

  return data?.data ?? [];
}

// The windows a moderator has not ended: the room is still tightened.
export function openWindows(windows: readonly LockdownWindow[] | undefined): LockdownWindow[] {
  return (windows ?? []).filter((window) =>
    !window.endedAt);
}

// Every window not yet fully restored; an empty list means the room is back to normal.
export function useLockdown(channelId: MaybeRefOrGetter<string | null>) {
  return channelQuery(channelId, lockdownKey, readLockdown);
}

export function useStartLockdown(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (platform: string): Promise<void> => {
      const { error, response } = await client.POST(lockdownPath, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body: {
          platform,
          reason: 'started from the dashboard',
          controls: shieldControls,
        },
      });

      if (error !== undefined)
        throw refusal('lockdown', error, response.status);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: lockdownKey(toValue(channelId)) }),
  });
}

// A change to the running window: both calls name only the platform.
function useWindowChange(
  channelId: MaybeRefOrGetter<string | null>,
  path: typeof endPath | typeof extendPath,
) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (platform: string): Promise<void> => {
      const { error, response } = await client.POST(path, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body: { platform },
      });

      if (error !== undefined)
        throw refusal('lockdown', error, response.status);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: lockdownKey(toValue(channelId)) }),
  });
}

export function useEndLockdown(channelId: MaybeRefOrGetter<string | null>) {
  return useWindowChange(channelId, endPath);
}

export function useExtendLockdown(channelId: MaybeRefOrGetter<string | null>) {
  return useWindowChange(channelId, extendPath);
}
