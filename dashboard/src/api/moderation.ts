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
  useInfiniteQuery,
  useQuery,
  useQueryClient,
  type InfiniteData,
  type UseInfiniteQueryReturnType,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useOptimisticSave } from '@/composables/useOptimisticSave';
import { numberOrNull } from '@/lib/number';
import { personKey, type PersonRef } from '@/lib/person';

import { failed } from './channelQuery';
import { client } from './client';
import { userNotesKey } from './people';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type ModerationHistoryEntry = components['schemas']['ModerationHistoryEntry'];
export type ModerationStanding = components['schemas']['ModerationStanding'];

// The bot-side standings, mildest first. Normal is no standing at all.
export const STANDING_LEVELS = ['muted', 'shadowbanned', 'blacklisted'] as const satisfies string[];
export type StandingLevel = (typeof STANDING_LEVELS)[number];

export type ModerationHistoryPage = {
  entries: ModerationHistoryEntry[];
  hasMore: boolean;
  nextPage: number | null;
};

const version = '1';
const pageSize = 25;
const firstPage = 1;

export const moderationHistoryKey = (
  channelId: string | null,
  userId: string | null,
): KeyParts => ['moderation', channelId, 'history', userId];

async function readHistoryPage(
  channelId: string,
  userId: string,
  page: number,
): Promise<ModerationHistoryPage> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/history/{userId}',
    {
      params: {
        path: {
          version,
          channelId,
          userId,
        },
        query: { Page: page, PageSize: pageSize },
      },
    },
  );

  if (error !== undefined)
    throw failed('moderation history', response.status, error);

  return {
    entries: data?.data ?? [],
    hasMore: data?.hasMore ?? false,
    nextPage: numberOrNull(data?.nextPage),
  };
}

// One person's moderation history in this channel, newest first. The id is the internal one
// (CommunityRow.internalUserId); a null id, such as a caller without the read right, reads nothing.
export function useModerationHistory(
  channelId: MaybeRefOrGetter<string | null>,
  userId: MaybeRefOrGetter<string | null>,
): UseInfiniteQueryReturnType<InfiniteData<ModerationHistoryPage, number>, Error> {
  return useInfiniteQuery({
    queryKey: computed(() => moderationHistoryKey(toValue(channelId), toValue(userId))),
    queryFn: ({ pageParam }: { pageParam: number }): Promise<ModerationHistoryPage> =>
      readHistoryPage(toValue(channelId) as string, toValue(userId) as string, pageParam),
    initialPageParam: firstPage,
    getNextPageParam: (
      last: ModerationHistoryPage,
      all: ModerationHistoryPage[],
    ): number | undefined =>
      last.hasMore
        ? (last.nextPage ?? all.length + 1)
        : undefined,
    enabled: computed(() => toValue(channelId) !== null && toValue(userId) !== null),
  });
}

export const standingKey = (channelId: string | null, person: PersonRef | null): KeyParts => [
  'moderation',
  channelId,
  'standing',
  personKey(person),
];

async function readStanding(
  channelId: string,
  person: PersonRef,
): Promise<ModerationStanding | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/users/{userId}/context',
    {
      params: {
        path: {
          version,
          channelId,
          userId: person.id,
        },
        query: { platform: person.platform },
      },
    },
  );

  if (error !== undefined)
    throw failed('moderation standing', response.status, error);

  const standings = data?.data?.standings ?? [];

  return standings.find((standing) =>
    standing.provider === person.platform) ?? null;
}

// Null (a caller without the read right) reads nothing.
export function useStanding(
  channelId: MaybeRefOrGetter<string | null>,
  person: MaybeRefOrGetter<PersonRef | null>,
): UseQueryReturnType<ModerationStanding | null, Error> {
  return useQuery({
    queryKey: computed(() => standingKey(toValue(channelId), toValue(person))),
    queryFn: () => readStanding(toValue(channelId)!, toValue(person)!),
    enabled: computed(() => toValue(channelId) !== null && toValue(person) !== null),
  });
}

// level null puts the person back to normal.
export type StandingChange = {
  person: PersonRef;
  name: string;
  level: StandingLevel | null;
  reason: string | null;
};

async function writeStanding(channelId: string, change: StandingChange): Promise<void> {
  const path = {
    version,
    channelId,
    userId: change.person.id,
  };
  const { error, response } = change.level === null
    ? await client.DELETE('/api/v{version}/channels/{channelId}/moderation/users/{userId}/standing', {
        params: { path, query: { provider: change.person.platform } },
      })
    : await client.POST('/api/v{version}/channels/{channelId}/moderation/users/{userId}/standing', {
        params: { path },
        body: {
          provider: change.person.platform,
          standing: change.level,
          reason: change.reason,
        },
      });

  if (error !== undefined)
    throw failed('moderation standing', response.status, error);
}

// The new standing shows at once. The server notes every change on the person, so the notes reload after it.
export function useSetStanding(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<ModerationStanding | null, Error, StandingChange, number> {
  const queries = useQueryClient();

  return useOptimisticSave<ModerationStanding | null, StandingChange>({
    describe: ({ name, level }) => ({ key: level === null
      ? 'clearStanding'
      : 'setStanding', params: { name } }),
    queryKey: ({ person }: StandingChange) => standingKey(toValue(channelId), person),
    mutationFn: async (change: StandingChange): Promise<ModerationStanding | null> => {
      const id = toValue(channelId) as string;

      await writeStanding(id, change);
      void queries.invalidateQueries({ queryKey: userNotesKey(id, change.person) });

      return readStanding(id, change.person);
    },
    apply: (
      _current: ModerationStanding | null | undefined,
      { person, level, reason }: StandingChange,
    ) => {
      if (level === null)
        return null;

      return {
        userId: person.id,
        provider: person.platform,
        standing: level,
        reason,
        updatedAt: new Date().toISOString(),
      } as const satisfies ModerationStanding;
    },
  });
}

// Twitch's own suspicious-user flag, not the bot standing above: watch a chatter, hold their messages, or clear it.
export const SUSPICIOUS_STATUSES = ['active_monitoring', 'restricted'] as const satisfies string[];
export type SuspiciousStatusKind = (typeof SUSPICIOUS_STATUSES)[number];

export const suspiciousFlagKey = (channelId: string | null, userId?: string | null): KeyParts =>
  userId === undefined
    ? ['channels', channelId, 'suspicious-flag']
    : ['channels', channelId, 'suspicious-flag', userId];

// The flag the server names, or null for a person without one.
const flagOf = (status: string | undefined): SuspiciousStatusKind | null =>
  SUSPICIOUS_STATUSES.find((kind) => kind === status) ?? null;

// The id is the Twitch user id; null (a caller without the right) reads nothing.
export function useSuspiciousFlag(
  channelId: MaybeRefOrGetter<string | null>,
  userId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<SuspiciousStatusKind | null, Error> {
  return useQuery({
    queryKey: computed(() => suspiciousFlagKey(toValue(channelId), toValue(userId))),
    queryFn: async (): Promise<SuspiciousStatusKind | null> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/moderation/suspicious/{userId}',
        {
          params: {
            path: {
              version,
              channelId: toValue(channelId) as string,
              userId: toValue(userId) as string,
            },
          },
        },
      );

      if (error !== undefined)
        throw failed('suspicious status', response.status, error);

      return flagOf(data?.data?.status);
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(userId) !== null),
  });
}

// A status sets the flag; null clears it. Twitch answers with the flag it now holds.
export type SuspiciousChange = {
  userId: string;
  name: string;
  status: SuspiciousStatusKind | null;
};

export function useSuspiciousChange(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<SuspiciousStatusKind | null, Error, SuspiciousChange, number> {
  return useOptimisticSave<SuspiciousStatusKind | null, SuspiciousChange>({
    describe: ({ name, status }) => ({
      key: status === null
        ? 'clearSuspiciousFlag'
        : 'setSuspiciousFlag',
      params: { name },
    }),
    queryKey: ({ userId }: SuspiciousChange) => suspiciousFlagKey(toValue(channelId), userId),
    apply: (
      _current: SuspiciousStatusKind | null | undefined,
      { status }: SuspiciousChange,
    ) => status,
    mutationFn: async ({
      userId,
      status,
    }: SuspiciousChange): Promise<SuspiciousStatusKind | null> => {
      const path = { version, channelId: toValue(channelId) as string };
      const { data, error, response } = status === null
        ? await client.DELETE('/api/v{version}/channels/{channelId}/moderation/suspicious/{userId}', {
            params: { path: { ...path, userId } },
          })
        : await client.POST('/api/v{version}/channels/{channelId}/moderation/suspicious', {
            params: { path },
            body: { targetUserId: userId, status },
          });

      if (error !== undefined)
        throw failed('suspicious status', response.status, error);

      return flagOf(data?.data?.status);
    },
  });
}
