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

import { useMutation, useQueryClient, type UseMutationReturnType, type UseQueryReturnType } from '@tanstack/vue-query';
import {
  computed,
  toValue,
  type ComputedRef,
  type MaybeRefOrGetter,
} from 'vue';

import { channelOptions, channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import type { components } from './schema';
import { useOptimisticSave } from '@/composables/useOptimisticSave';
import { chunk, rowName, type KeyParts } from '@/lib/array';

export type Reward = components['schemas']['RewardDetail'];
export type Redemption = components['schemas']['RedemptionListItem'];
export type RewardAvailability = components['schemas']['RewardAvailability'];
export type RewardChange = components['schemas']['UpdateRewardRequest'];

const version = '1';
const pageSize = 100;

export const rewardsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'rewards',
];

export const availabilityKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'rewards',
  'availability',
];

// The redemption queue sits under the rewards key, so one refresh of the rewards marks both stale.
export const redemptionsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'rewards',
  'redemptions',
];

async function readRewards(channelId: string): Promise<Reward[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/rewards',
    {
      params: { path: { version, channelId }, query: { PageSize: pageSize } },
    },
  );

  if (error !== undefined)
    throw failed('rewards', response.status, error);

  return [...(data?.data ?? [])];
}

// Only the waiting requests, every page of them: newer finished ones must not push an old one off the list.
async function readRedemptions(channelId: string): Promise<Redemption[]> {
  const rows: Redemption[] = [];

  for (let page = 1; ; page += 1) {
    const { data, error, response } = await client.GET(
      '/api/v{version}/channels/{channelId}/rewards/redemptions',
      {
        params: {
          path: { version, channelId },
          query: {
            status: 'unfulfilled',
            Page: page,
            PageSize: pageSize,
          },
        },
      },
    );

    if (error !== undefined)
      throw failed('redemptions', response.status, error);

    rows.push(...(data?.data ?? []));

    if (data?.hasMore !== true)
      return rows;
  }
}

async function readAvailability(channelId: string): Promise<RewardAvailability> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/rewards/availability',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined || !data?.data)
    throw failed('rewards', response.status, error);

  return data.data;
}

// Twitch gives channel points to Affiliates and Partners only; the page says so when the channel is neither.
export function useRewardAvailability(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<RewardAvailability, Error> {
  return channelQuery(channelId, availabilityKey, readAvailability);
}

// True only once Twitch answered that the channel is neither Affiliate nor Partner.
export function useIsNotAffiliate(
  channelId: MaybeRefOrGetter<string | null>,
): ComputedRef<boolean> {
  const availability = useRewardAvailability(channelId);

  return computed(() => availability.data.value?.channelPointsAvailable === false);
}

export function useRewards(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<Reward[], Error> {
  return channelQuery(channelId, rewardsKey, readRewards);
}

export function useRedemptions(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<Redemption[], Error> {
  return channelQuery(channelId, redemptionsKey, readRedemptions);
}

export const rewardsOptions = (id: string) => channelOptions(rewardsKey, readRewards, id);

export const redemptionsOptions = (id: string) =>
  channelOptions(redemptionsKey, readRedemptions, id);

export type RewardEdit = { rewardId: string; change: RewardChange };

function withChange(rewards: Reward[] | undefined, { rewardId, change }: RewardEdit): Reward[] {
  return (rewards ?? []).map((reward) => {
    if (reward.id !== rewardId)
      return reward;

    return {
      ...reward,
      title: change.title ?? reward.title,
      cost: change.cost ?? reward.cost,
      isEnabled: change.isEnabled ?? reward.isEnabled,
      isPaused: change.isPaused ?? reward.isPaused,
      prompt: change.prompt ?? reward.prompt,
      response: change.response ?? reward.response,
      replyDelivery: change.replyDelivery ?? reward.replyDelivery,
      isUserInputRequired: change.isUserInputRequired ?? reward.isUserInputRequired,
      backgroundColor: change.backgroundColor ?? reward.backgroundColor,
      maxPerStream: change.maxPerStream ?? reward.maxPerStream,
      maxPerUserPerStream: change.maxPerUserPerStream ?? reward.maxPerUserPerStream,
      globalCooldownSeconds: change.globalCooldownSeconds ?? reward.globalCooldownSeconds,
      timerDurationSeconds: change.timerDurationSeconds ?? reward.timerDurationSeconds,
      pipelineId: change.pipelineId ?? reward.pipelineId,
      speaksViaTts: change.speaksViaTts ?? reward.speaksViaTts,
    } as const satisfies Reward;
  });
}

// Only the changed fields travel in the PATCH; the list shows them at once and then holds what the bot returns.
export function useUpdateReward(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<Reward[], Error, RewardEdit, number> {
  return useOptimisticSave<Reward[], RewardEdit>({
    describe: ({ rewardId }, rewards) => ({
      key: 'updateReward',
      params: { name: rowName(rewards, rewardId, (reward) => reward.title) },
    }),
    queryKey: () => rewardsKey(toValue(channelId)),
    mutationFn: async ({ rewardId, change }: RewardEdit): Promise<Reward[]> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.PATCH(
        '/api/v{version}/channels/{channelId}/rewards/{rewardId}',
        {
          params: { path: {
            version,
            channelId: id,
            rewardId,
          } },
          body: change,
        },
      );

      if (error !== undefined)
        throw failed('update reward', response.status, error);

      return readRewards(id);
    },
    apply: withChange,
  });
}

export type NewReward = components['schemas']['CreateRewardRequest'];
export type RewardBlastRadius = components['schemas']['BlastRadius'];

// A new reward is made on Twitch first, so it is not shown before the bot accepts it.
// Resolves to the new reward's id.
export function useCreateReward(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<string | null, Error, NewReward, undefined> {
  const queries = useQueryClient();

  return useMutation<string | null, Error, NewReward, undefined>({
    mutationFn: async (reward: NewReward): Promise<string | null> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/rewards',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: reward,
        },
      );

      if (error !== undefined)
        throw refusal('create reward', error, response.status);

      return data?.data?.id ?? null;
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: rewardsKey(toValue(channelId)) });
    },
  });
}

// Reads the bot's rewards from Twitch again, and makes the rewards that are only saved here on Twitch.
export function useSyncRewards(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, undefined, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, undefined, undefined>({
    mutationFn: async (): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/rewards/sync',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw refusal('sync rewards', error, response.status);
    },
    onSettled: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: rewardsKey(toValue(channelId)) });
    },
  });
}

// Makes a bot-owned copy on Twitch of a reward another app made. The list is read again also after a refusal:
// a name that is still taken parks the take-over, and the reward then says what the streamer must do.
export function useTakeOverReward(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, string, undefined>({
    mutationFn: async (rewardId: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/rewards/{rewardId}/recreate',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          rewardId,
        } } },
      );

      if (error !== undefined)
        throw refusal('take over reward', error, response.status);
    },
    onSettled: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: rewardsKey(toValue(channelId)) });
    },
  });
}

// What a delete takes with it, counted by the bot: the redemptions and running timers of the reward.
export async function fetchRewardBlastRadius(
  channelId: string,
  rewardId: string,
): Promise<RewardBlastRadius> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/rewards/{rewardId}/blast-radius',
    { params: { path: {
      version,
      channelId,
      rewardId,
    } } },
  );

  if (error !== undefined || !data?.data)
    throw refusal('reward blast radius', error, response.status);

  return data.data;
}

// The blast radius is read again right before the delete: a reward whose impact cannot be read is not deleted.
export function useDeleteReward(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, string, undefined>({
    mutationFn: async (rewardId: string): Promise<void> => {
      const channel = toValue(channelId) as string;

      await fetchRewardBlastRadius(channel, rewardId);

      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/rewards/{rewardId}',
        { params: { path: {
          version,
          channelId: channel,
          rewardId,
        } } },
      );

      if (error !== undefined)
        throw refusal('delete reward', error, response.status);
    },
    onSuccess: (): void => {
      void queries.invalidateQueries({ queryKey: rewardsKey(toValue(channelId)) });
    },
  });
}

export type RedemptionAction = 'fulfill' | 'refund';
export type RedemptionDecision = { ids: string[]; action: RedemptionAction };

// Complete marks the redemptions done; reject refunds the viewers' points (Helix status CANCELED).
const decidedStatus = {
  fulfill: 'fulfilled',
  refund: 'canceled',
} as const satisfies Record<RedemptionAction, string>;

// The bot takes one redemption per call, so a bulk decision goes out in short runs of parallel calls.
const callsAtOnce = 10;

async function decide(
  channelId: string,
  redemptionId: string,
  action: RedemptionAction,
): Promise<void> {
  const path = action === 'fulfill'
    ? '/api/v{version}/channels/{channelId}/rewards/redemptions/{redemptionId}/fulfill'
    : '/api/v{version}/channels/{channelId}/rewards/redemptions/{redemptionId}/refund';
  const { error, response } = await client.POST(path, {
    params: { path: {
      version,
      channelId,
      redemptionId,
    } },
  });

  if (error !== undefined)
    throw failed(`${action} redemption`, response.status, error);
}

export function withDecision(
  rows: Redemption[] | undefined,
  { ids, action }: RedemptionDecision,
): Redemption[] {
  return (rows ?? []).map((row) =>
    ids.includes(row.redemptionId)
      ? { ...row, status: decidedStatus[action] } as const satisfies Redemption
      : row);
}

// The rows leave the pending list at once. A refusal puts them back and reaches the error inbox; the queue
// is then read again, because some of a bulk decision may have gone through.
export function useRedemptionDecision(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<Redemption[], Error, RedemptionDecision, number> {
  return useOptimisticSave<Redemption[], RedemptionDecision>({
    describe: ({ ids, action }: RedemptionDecision) => ({
      key: action === 'fulfill'
        ? 'completeRedemptions'
        : 'rejectRedemptions',
      params: { count: String(ids.length) },
    }),
    queryKey: () => redemptionsKey(toValue(channelId)),
    mutationFn: async ({ ids, action }: RedemptionDecision): Promise<Redemption[]> => {
      const id = toValue(channelId) as string;

      for (const run of chunk(ids, callsAtOnce)) {
        await Promise.all(run.map((redemptionId) =>
          decide(id, redemptionId, action)));
      }

      return readRedemptions(id);
    },
    apply: withDecision,
  });
}
