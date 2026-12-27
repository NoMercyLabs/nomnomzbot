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

import { useOptimisticSave } from '@/composables/useOptimisticSave';
import { personKey, type PersonRef } from '@/lib/person';

import { bansKey } from './bans';
import { client } from './client';
import { failed, problemError } from './errors';
import type { ChatEmoteEntry } from './chat';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type CommunityMember = components['schemas']['UserDetail'];
export type CommunityRow = components['schemas']['CommunityUser'];
export type ViewerOption = components['schemas']['ViewerOption'];
export type TwitchViewer = components['schemas']['PlatformViewer'];

const version = '1';

export const memberKey = (channelId: string | null, person: PersonRef | null): KeyParts => [
  'community',
  channelId,
  'member',
  personKey(person),
];

export const communityFirstPageKey = (channelId: string | null): KeyParts => [
  'community',
  channelId,
  'first-page',
];

// The id in the route is the id on the person's own platform (CommunityUserDto.id, UserDetailDto.id).
async function fetchMember(channelId: string, person: PersonRef): Promise<CommunityMember | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/community/{userId}',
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

  if (error !== undefined && response.status !== 404)
    throw problemError('community member', response.status, error);

  return data?.data ?? null;
}

export function communityMemberOptions(
  channelId: string,
  person: PersonRef,
) {
  return {
    queryKey: memberKey(channelId, person),
    queryFn: () => fetchMember(channelId, person),
  } as const satisfies { queryKey: KeyParts; queryFn: () => Promise<CommunityMember | null> };
}

export function useCommunityMember(
  channelId: MaybeRefOrGetter<string | null>,
  person: MaybeRefOrGetter<PersonRef | null>,
): UseQueryReturnType<CommunityMember | null, Error> {
  return useQuery({
    queryKey: computed(() => memberKey(toValue(channelId), toValue(person))),
    queryFn: () => fetchMember(toValue(channelId)!, toValue(person)!),
    enabled: computed(() => toValue(channelId) !== null && toValue(person) !== null),
  });
}

export type PersonEmote = ChatEmoteEntry;

// The emotes a person's own channel offers (Twitch, 7TV, BetterTTV, FrankerFaceZ), for the profile's Emotes tab.
export function usePersonEmotes(
  channelId: MaybeRefOrGetter<string | null>,
  userId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<PersonEmote[], Error> {
  return useQuery({
    queryKey: computed(() => personEmotesKey(toValue(channelId), toValue(userId))),
    queryFn: () => readPersonEmotes(toValue(channelId)!, toValue(userId)!),
    enabled: computed(() => toValue(channelId) !== null && toValue(userId) !== null),
    staleTime: personEmotesStaleMs,
  });
}

const personEmotesStaleMs = 5 * 60_000;

// The id is the internal one (CommunityRow.internalUserId), as in the route.
export const personEmotesKey = (channelId: string | null, userId: string | null): KeyParts => [
  'community',
  channelId,
  'emotes',
  userId,
];

async function readPersonEmotes(channelId: string, userId: string): Promise<PersonEmote[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/community/{userId}/emotes',
    { params: { path: {
      version,
      channelId,
      userId,
    } } },
  );

  if (!response.ok)
    throw failed('community emotes', response.status, error);

  return [...(data?.data ?? [])];
}

export function personEmotesOptions(channelId: string, userId: string) {
  return {
    queryKey: personEmotesKey(channelId, userId),
    queryFn: () => readPersonEmotes(channelId, userId),
    staleTime: personEmotesStaleMs,
  };
}

// The first page of the channel's community, as the catalog and any picker need it.
export function useCommunityFirstPage(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<CommunityRow[], Error> {
  return useQuery({
    queryKey: computed(() => communityFirstPageKey(toValue(channelId))),
    queryFn: async (): Promise<CommunityRow[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/community',
        {
          params: { path: { version, channelId: toValue(channelId)! }, query: { PageSize: 5 } },
        },
      );

      // A refusal is an error state, not an empty community.
      if (error !== undefined)
        throw problemError('community', response.status, error);

      return data?.data ?? [];
    },
    enabled: computed(() => toValue(channelId) !== null),
  });
}

// `name` is what the person is called, for the words of a failed save.
export type VipChange = {
  person: PersonRef;
  name: string;
  vip: boolean;
};

// Grant or revoke VIP. That member's record changes at once; a failed save rolls it back and reaches the error inbox.
export function useVipChange(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<CommunityMember | null, Error, VipChange, number> {
  return useOptimisticSave<CommunityMember | null, VipChange>({
    describe: ({ name, vip }) => ({ key: vip
      ? 'addVip'
      : 'removeVip', params: { name } }),
    queryKey: ({ person }: VipChange) => memberKey(toValue(channelId), person),
    mutationFn: async ({ person, vip }: VipChange): Promise<CommunityMember | null> => {
      const id = toValue(channelId) as string;
      const params = {
        params: {
          path: {
            version,
            channelId: id,
            userId: person.id,
          },
        },
      };
      const { error, response } = vip
        ? await client.POST('/api/v{version}/channels/{channelId}/community/{userId}/vip', params)
        : await client.DELETE(
            '/api/v{version}/channels/{channelId}/community/{userId}/vip',
            params,
          );

      if (error)
        throw problemError('vip change', response.status, error);

      return fetchMember(id, person);
    },
    apply: (
      current: CommunityMember | null | undefined,
      { vip }: VipChange,
    ) =>
      current
        ? { ...current, isVip: vip } as const satisfies CommunityMember
        : null,
  });
}

export type ModeratorChange = { person: PersonRef; moderator: boolean };

// Grant or revoke Twitch moderator. Twitch holds the roster, so the member is read again once Twitch has answered.
export function useModeratorChange(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ person, moderator }: ModeratorChange): Promise<void> => {
      const path = { version, channelId: toValue(channelId) as string };
      const { error, response } = moderator
        ? await client.POST('/api/v{version}/channels/{channelId}/moderation/moderators', {
            params: { path },
            body: { targetTwitchUserId: person.id },
          })
        : await client.DELETE('/api/v{version}/channels/{channelId}/moderation/moderators/{userId}', {
            params: { path: { ...path, userId: person.id } },
          });

      if (error)
        throw problemError('moderator change', response.status, error);
    },
    onSuccess: (_: void, { person }: ModeratorChange) =>
      queries.invalidateQueries({ queryKey: memberKey(toValue(channelId), person) }),
  });
}

export type BanInput = { person: PersonRef; reason: string };

export function useBanMember(
  channelId: MaybeRefOrGetter<string | null>,
) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ person, reason }: BanInput): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/community/{userId}/ban',
        {
          params: {
            path: {
              version,
              channelId: toValue(channelId)!,
              userId: person.id,
            },
          },
          body: { reason },
        },
      );

      if (error)
        throw problemError('community ban', response.status, error);
    },
    onSuccess: (_data: void, { person }: BanInput) =>
      Promise.all([
        queries.invalidateQueries({ queryKey: memberKey(toValue(channelId), person) }),
        queries.invalidateQueries({ queryKey: bansKey(toValue(channelId)) }),
      ]),
  });
}

const SEARCH_LIMIT = 25;

export const viewerSearchKey = (channelId: string | null, q: string): KeyParts => [
  'community',
  channelId,
  'viewer-search',
  q,
];

// Every user the bot knows, in any channel; each option says whether the person is known in this channel.
export function useViewerSearch(
  channelId: MaybeRefOrGetter<string | null>,
  q: MaybeRefOrGetter<string>,
): UseQueryReturnType<ViewerOption[], Error> {
  return useQuery({
    queryKey: computed(() => viewerSearchKey(toValue(channelId), toValue(q))),
    queryFn: async (): Promise<ViewerOption[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/community/search',
        {
          params: {
            path: { version, channelId: toValue(channelId)! },
            query: {
              q: toValue(q),
              scope: 'all',
              limit: SEARCH_LIMIT,
            },
          },
        },
      );

      if (error !== undefined)
        throw problemError('viewer search', response.status, error);

      return data?.data ?? [];
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(q).trim() !== ''),
  });
}

export class TwitchUserNotFoundError extends Error {}

// A live Helix lookup by login. The bot saves the person it finds, so the id opens a profile at once.
export function useTwitchLookup(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (login: string): Promise<TwitchViewer> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/community/lookup',
        {
          params: { path: { version, channelId: toValue(channelId)! }, query: { login } },
        },
      );

      if (response.status === 404)
        throw new TwitchUserNotFoundError('twitch user not found');

      if (error !== undefined || !data?.data)
        throw problemError('twitch lookup', response.status, error);

      return data.data;
    },
  });
}
