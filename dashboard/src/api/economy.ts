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
  useQuery,
  useQueryClient,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import { problemError } from './errors';
import type { components } from './schema';
import type { ListSortState } from '@/composables/useListSort';
import type { KeyParts } from '@/lib/array';

export type CurrencyConfig = components['schemas']['CurrencyConfig'];

export const currencyConfigKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'economy',
  'config',
];

// The channel's own currency: its name and whether it is switched on. Null when the channel has none.
export function useCurrencyConfig(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<CurrencyConfig | null, Error> {
  return useQuery({
    queryKey: computed(() => currencyConfigKey(toValue(channelId))),
    queryFn: async (): Promise<CurrencyConfig | null> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/economy/config',
        { params: { path: { version: '1', channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw problemError('currency config', response.status, error);

      return data?.data ?? null;
    },
    enabled: computed(() => toValue(channelId) !== null),
  });
}

export type CurrencyChange = components['schemas']['UpsertCurrencyConfigRequest'];
export type EarningRule = components['schemas']['EarningRule'];
export type EarningRuleChange = components['schemas']['UpsertEarningRuleRequest'];
export type SavingsJar = components['schemas']['SavingsJar'];
export type NewSavingsJar = components['schemas']['CreateSavingsJarRequest'];
export type SavingsJarChange = Partial<components['schemas']['UpdateSavingsJarRequest']>;
export type PendingJarInvite = components['schemas']['PendingJarInvite'];

const version = '1';

export const earningRulesKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'economy',
  'earning-rules',
];

export const savingsJarsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'economy',
  'jars',
];

// The write hooks all end the same way: the bot accepted the change, so the list it changes is read again.
function useEconomyWrite<TVariables>(
  channelId: MaybeRefOrGetter<string | null>,
  key: (channelId: string | null) => KeyParts,
  send: (channelId: string, variables: TVariables) => Promise<void>,
): UseMutationReturnType<void, Error, TVariables, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, TVariables, undefined>({
    mutationFn: (variables: TVariables): Promise<void> =>
      send(toValue(channelId) as string, variables),
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: key(toValue(channelId)) });
    },
  });
}

export function useSaveCurrencyConfig(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, CurrencyChange, undefined> {
  return useEconomyWrite(
    channelId,
    currencyConfigKey,
    async (id: string, change: CurrencyChange): Promise<void> => {
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/economy/config',
        { params: { path: { version, channelId: id } }, body: change },
      );

      if (error !== undefined)
        throw refusal('save currency', error, response.status);
    },
  );
}

export function useEarningRules(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<readonly EarningRule[], Error> {
  return channelQuery(
    channelId,
    earningRulesKey,
    async (id: string): Promise<readonly EarningRule[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/economy/earning-rules',
        { params: { path: { version, channelId: id } } },
      );

      if (error !== undefined)
        throw failed('earning rules', response.status, error);

      return data?.data ?? [];
    },
  );
}

// The bot keeps one rule per source: saving a source that exists changes it, a new source adds a rule.
// A rule as the server takes it back: a save replaces the whole rule, so a change starts from all its fields.
export function ruleChange(rule: EarningRule) {
  return {
    source: rule.source,
    isEnabled: rule.isEnabled,
    rate: rule.rate,
    unitWindowSeconds: rule.unitWindowSeconds,
    perWindowCap: rule.perWindowCap,
    perStreamCap: rule.perStreamCap,
    minRoleLevel: rule.minRoleLevel,
    bonusConfig: rule.bonusConfig,
  } as const satisfies EarningRuleChange;
}

export function useSaveEarningRule(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, EarningRuleChange, undefined> {
  return useEconomyWrite(
    channelId,
    earningRulesKey,
    async (id: string, change: EarningRuleChange): Promise<void> => {
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/economy/earning-rules',
        { params: { path: { version, channelId: id } }, body: change },
      );

      if (error !== undefined)
        throw refusal('save earning rule', error, response.status);
    },
  );
}

export function useDeleteEarningRule(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  return useEconomyWrite(
    channelId,
    earningRulesKey,
    async (id: string, ruleId: string): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/economy/earning-rules/{ruleId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              ruleId,
            },
          },
        },
      );

      if (error !== undefined)
        throw refusal('delete earning rule', error, response.status);
    },
  );
}

export function useSavingsJars(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<readonly SavingsJar[], Error> {
  return channelQuery(
    channelId,
    savingsJarsKey,
    async (id: string): Promise<readonly SavingsJar[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/economy/jars',
        { params: { path: { version, channelId: id } } },
      );

      if (error !== undefined)
        throw failed('savings jars', response.status, error);

      return data?.data ?? [];
    },
  );
}

export function useCreateSavingsJar(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, NewSavingsJar, undefined> {
  return useEconomyWrite(
    channelId,
    savingsJarsKey,
    async (id: string, jar: NewSavingsJar): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/economy/jars',
        { params: { path: { version, channelId: id } }, body: jar },
      );

      if (error !== undefined)
        throw refusal('create savings jar', error, response.status);
    },
  );
}

export function useUpdateSavingsJar(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, { jarId: string; change: SavingsJarChange }, undefined> {
  return useEconomyWrite(
    channelId,
    savingsJarsKey,
    async (
      id: string,
      { jarId, change }: { jarId: string; change: SavingsJarChange },
    ): Promise<void> => {
      const { error, response } = await client.PATCH(
        '/api/v{version}/channels/{channelId}/economy/jars/{jarId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              jarId,
            },
          },
          body: {
            clearGoalAmount: false,
            clearMaxWithdrawalPerChannel: false,
            ...change,
          },
        },
      );

      if (error !== undefined)
        throw refusal('save savings jar', error, response.status);
    },
  );
}

export function useDeleteSavingsJar(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  return useEconomyWrite(
    channelId,
    savingsJarsKey,
    async (id: string, jarId: string): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/economy/jars/{jarId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              jarId,
            },
          },
        },
      );

      if (error !== undefined)
        throw refusal('delete savings jar', error, response.status);
    },
  );
}

// Under the jars key, so a change to the jars reads the invites again too.
export function usePendingJarInvites(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<readonly PendingJarInvite[], Error> {
  return channelQuery(
    channelId,
    (id: string | null): KeyParts => [...savingsJarsKey(id), 'invites'],
    async (id: string): Promise<readonly PendingJarInvite[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/economy/jars/invites',
        { params: { path: { version, channelId: id } } },
      );

      if (error !== undefined)
        throw failed('jar invites', response.status, error);

      return data?.data ?? [];
    },
  );
}

export function useAcceptJarInvite(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  return useEconomyWrite(
    channelId,
    savingsJarsKey,
    async (id: string, membershipId: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/economy/jars/memberships/{membershipId}/accept',
        {
          params: {
            path: {
              version,
              channelId: id,
              membershipId,
            },
          },
        },
      );

      if (error !== undefined)
        throw refusal('accept jar invite', error, response.status);
    },
  );
}

export type CatalogItem = components['schemas']['CatalogItem'];
export type NewCatalogItem = components['schemas']['CreateCatalogItemRequest'];
export type CatalogItemChange = Partial<components['schemas']['UpdateCatalogItemRequest']>;
export type LeaderboardConfig = components['schemas']['LeaderboardConfig'];
export type LeaderboardConfigChange = components['schemas']['UpsertLeaderboardConfigRequest'];
export type JarInvite = components['schemas']['InviteChannelRequest'];

export const catalogKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'economy',
  'catalog',
];

export const leaderboardConfigsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'economy',
  'leaderboards',
  'configs',
];

export function useCatalogItems(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<readonly CatalogItem[], Error> {
  return channelQuery(
    channelId,
    catalogKey,
    async (id: string): Promise<readonly CatalogItem[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/economy/catalog',
        { params: { path: { version, channelId: id }, query: { PageSize: 100 } } },
      );

      if (error !== undefined)
        throw failed('catalog items', response.status, error);

      return data?.data ?? [];
    },
  );
}

export function useCreateCatalogItem(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, NewCatalogItem, undefined> {
  return useEconomyWrite(
    channelId,
    catalogKey,
    async (id: string, item: NewCatalogItem): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/economy/catalog',
        { params: { path: { version, channelId: id } }, body: item },
      );

      if (error !== undefined)
        throw refusal('create catalog item', error, response.status);
    },
  );
}

export function useUpdateCatalogItem(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, { itemId: string; change: CatalogItemChange }, undefined> {
  return useEconomyWrite(
    channelId,
    catalogKey,
    async (
      id: string,
      { itemId, change }: { itemId: string; change: CatalogItemChange },
    ): Promise<void> => {
      const { error, response } = await client.PATCH(
        '/api/v{version}/channels/{channelId}/economy/catalog/{itemId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              itemId,
            },
          },
          body: {
            clearStockLimit: false,
            clearMaxPerViewerPerStream: false,
            ...change,
          },
        },
      );

      if (error !== undefined)
        throw refusal('save catalog item', error, response.status);
    },
  );
}

export function useDeleteCatalogItem(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  return useEconomyWrite(
    channelId,
    catalogKey,
    async (id: string, itemId: string): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/economy/catalog/{itemId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              itemId,
            },
          },
        },
      );

      if (error !== undefined)
        throw refusal('delete catalog item', error, response.status);
    },
  );
}

export function useLeaderboardConfigs(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<readonly LeaderboardConfig[], Error> {
  return channelQuery(
    channelId,
    leaderboardConfigsKey,
    async (id: string): Promise<readonly LeaderboardConfig[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/economy/leaderboards/configs',
        { params: { path: { version, channelId: id } } },
      );

      if (error !== undefined)
        throw failed('leaderboard configs', response.status, error);

      return data?.data ?? [];
    },
  );
}

export function useSaveLeaderboardConfig(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, LeaderboardConfigChange, undefined> {
  return useEconomyWrite(
    channelId,
    leaderboardConfigsKey,
    async (id: string, change: LeaderboardConfigChange): Promise<void> => {
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/economy/leaderboards/configs',
        { params: { path: { version, channelId: id } }, body: change },
      );

      if (error !== undefined)
        throw refusal('save leaderboard config', error, response.status);
    },
  );
}

export function useDeleteLeaderboardConfig(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  return useEconomyWrite(
    channelId,
    leaderboardConfigsKey,
    async (id: string, configId: string): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/economy/leaderboards/configs/{configId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              configId,
            },
          },
        },
      );

      if (error !== undefined)
        throw refusal('delete leaderboard config', error, response.status);
    },
  );
}

export function useInviteJarChannel(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, { jarId: string; invite: JarInvite }, undefined> {
  return useEconomyWrite(
    channelId,
    savingsJarsKey,
    async (id: string, { jarId, invite }: { jarId: string; invite: JarInvite }): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/economy/jars/{jarId}/invite',
        {
          params: {
            path: {
              version,
              channelId: id,
              jarId,
            },
          },
          body: invite,
        },
      );

      if (error !== undefined)
        throw refusal('invite jar channel', error, response.status);
    },
  );
}

export type CurrencyAccount = components['schemas']['CurrencyAccount'];

export type AccountAdjustment = {
  viewerUserId: string;
  amount: number;
  reason: string;
};

export type AccountFreeze = { viewerUserId: string; frozen: boolean };

// The wallet list is one query per search text; every search shares the prefix the writes invalidate.
export const accountsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'economy',
  'accounts',
];

const ACCOUNTS_TAKE = 100;

// The keys the server orders wallets by.
export type AccountSort = 'balance' | 'name';

export function useAccounts(
  channelId: MaybeRefOrGetter<string | null>,
  search: MaybeRefOrGetter<string>,
  sort: MaybeRefOrGetter<ListSortState<AccountSort>>,
): UseQueryReturnType<readonly CurrencyAccount[], Error> {
  return useQuery({
    queryKey: computed<KeyParts>(() => [
      ...accountsKey(toValue(channelId)),
      toValue(search).trim(),
      toValue(sort).key,
      toValue(sort).direction,
    ]),
    enabled: computed<boolean>(() => toValue(channelId) !== null),
    queryFn: async (): Promise<readonly CurrencyAccount[]> => {
      const text = toValue(search).trim();
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/economy/accounts',
        {
          params: {
            path: { version, channelId: toValue(channelId) as string },
            query: {
              Take: ACCOUNTS_TAKE,
              Sort: toValue(sort).key,
              Order: toValue(sort).direction,
              ...(text === ''
                ? {}
                : { Search: text }),
            },
          },
        },
      );

      if (error !== undefined)
        throw failed('wallets', response.status, error);

      return data?.data ?? [];
    },
  });
}

// The server binds the viewer to the route and the caller as the actor; the body carries the amount and the reason.
export function useAdjustAccount(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, AccountAdjustment, undefined> {
  return useEconomyWrite(
    channelId,
    accountsKey,
    async (id: string, { viewerUserId, amount, reason }: AccountAdjustment): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/economy/accounts/{viewerUserId}/adjust',
        {
          params: {
            path: {
              version,
              channelId: id,
              viewerUserId,
            },
          },
          body: { amount, reason } as components['schemas']['AdminAdjustCommand'],
        },
      );

      if (error !== undefined)
        throw refusal('adjust wallet', error, response.status);
    },
  );
}

export function useFreezeAccount(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, AccountFreeze, undefined> {
  return useEconomyWrite(
    channelId,
    accountsKey,
    async (id: string, { viewerUserId, frozen }: AccountFreeze): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/economy/accounts/{viewerUserId}/freeze',
        {
          params: {
            path: {
              version,
              channelId: id,
              viewerUserId,
            },
          },
          body: { frozen },
        },
      );

      if (error !== undefined)
        throw refusal('freeze wallet', error, response.status);
    },
  );
}
