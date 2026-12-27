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

// The countdowns of timed rewards: what is running or paused now, and the buttons that change one.
import { useMutation, useQueryClient, type UseMutationReturnType, type UseQueryReturnType } from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import { channelQuery, failed } from './channelQuery';
import { client } from './client';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type RewardTimer = components['schemas']['RedemptionTimer'];
export type TimerAction = 'pause' | 'resume' | 'complete' | 'cancel';
export type TimerChange = { timerId: string; action: TimerAction };

const version = '1';
// A redeem starts a timer without anyone on this page doing something, so the list is read again on its own.
const readEveryMs = 15_000;

const timerPaths = {
  pause: '/api/v{version}/channels/{channelId}/rewards/redemption-timers/{timerId}/pause',
  resume: '/api/v{version}/channels/{channelId}/rewards/redemption-timers/{timerId}/resume',
  complete: '/api/v{version}/channels/{channelId}/rewards/redemption-timers/{timerId}/complete',
  cancel: '/api/v{version}/channels/{channelId}/rewards/redemption-timers/{timerId}/cancel',
} as const satisfies Record<TimerAction, string>;

export const rewardTimersKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'rewards',
  'timers',
];

// Finished countdowns come along from the bot; the page only shows the ones that can still be changed.
async function readTimers(channelId: string): Promise<RewardTimer[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/rewards/redemption-timers',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw failed('reward timers', response.status, error);

  return (data?.data ?? []).filter((timer) =>
    timer.status === 'running' || timer.status === 'paused');
}

export function useRewardTimers(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<RewardTimer[], Error> {
  return channelQuery(channelId, rewardTimersKey, readTimers, readEveryMs);
}

export function useRewardTimerChange(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, TimerChange, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, TimerChange, undefined>({
    mutationFn: async ({ timerId, action }: TimerChange): Promise<void> => {
      const { error, response } = await client.POST(timerPaths[action], {
        params: { path: {
          version,
          channelId: toValue(channelId) as string,
          timerId,
        } },
      });

      if (error !== undefined)
        throw failed('change reward timer', response.status, error);
    },
    onSettled: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: rewardTimersKey(toValue(channelId)) });
    },
  });
}
