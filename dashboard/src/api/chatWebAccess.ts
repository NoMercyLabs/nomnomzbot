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

// Chat extras that only Twitch's own web page API has. The owner opts in with their Twitch web session token;
// each extra is a named capability with a health state, and a broken one is hidden until a re-check brings it back.
import {
  useMutation,
  useQueryClient,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import { channelQuery, failed } from './channelQuery';
import { client } from './client';
import type { ApiError } from './errors';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type TwitchWebAccess = components['schemas']['TwitchWebAccess'];
export type TwitchBadgeChoice = components['schemas']['TwitchBadgeChoice'];
export type SelectTwitchBadge = components['schemas']['SelectTwitchBadge'];

// The capability names the server's fixed list of calls holds.
export const wornBadgeCapability = 'worn_badge';

const version = '1';

export const chatWebAccessKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'chat-web-access',
];

export const badgeChoiceKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'chat-badge-choice',
];

async function readAccess(channelId: string): Promise<TwitchWebAccess | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/chat-identity/web-access',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw failed('chat identity', response.status, error);

  return data?.data ?? null;
}

async function readBadgeChoice(channelId: string): Promise<TwitchBadgeChoice | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/chat-identity/badge-choice',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw failed('chat identity', response.status, error);

  return data?.data ?? null;
}

// Whether a token is saved, and the health of every capability.
export function useChatWebAccess(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<TwitchWebAccess | null, Error> {
  return channelQuery(channelId, chatWebAccessKey, readAccess);
}

// The badges the owner may wear and the one they wear now. Only read while the capability works.
export function useBadgeChoice(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<TwitchBadgeChoice | null, Error> {
  return channelQuery(channelId, badgeChoiceKey, readBadgeChoice);
}

// Saving or removing the token answers the new access state; the badge choice is read again.
function useAccessChange<TInput>(
  channelId: MaybeRefOrGetter<string | null>,
  send: (channelId: string, input: TInput) => Promise<TwitchWebAccess | null>,
) {
  const queries = useQueryClient();

  return useMutation<TwitchWebAccess | null, ApiError, TInput>({
    mutationFn: (input: TInput) => send(toValue(channelId) as string, input),
    onSuccess: (access) => {
      const id = toValue(channelId);

      queries.setQueryData(chatWebAccessKey(id), access);
      void queries.invalidateQueries({ queryKey: badgeChoiceKey(id) });
    },
  });
}

export function useSaveWebToken(channelId: MaybeRefOrGetter<string | null>) {
  return useAccessChange<string>(channelId, async (id, token) => {
    const { data, error, response } = await client.PUT(
      '/api/v{version}/channels/{channelId}/chat-identity/web-access',
      { params: { path: { version, channelId: id } }, body: { token } },
    );

    if (!response.ok)
      throw failed('chat identity', response.status, error);

    return data?.data ?? null;
  });
}

export function useRemoveWebToken(channelId: MaybeRefOrGetter<string | null>) {
  return useAccessChange<void>(channelId, async (id) => {
    const { data, error, response } = await client.DELETE(
      '/api/v{version}/channels/{channelId}/chat-identity/web-access',
      { params: { path: { version, channelId: id } } },
    );

    if (!response.ok)
      throw failed('chat identity', response.status, error);

    return data?.data ?? null;
  });
}

// Wear another badge. A failure re-reads the access state: the capability may have just broken.
export function useSelectBadge(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation<TwitchBadgeChoice | null, ApiError, SelectTwitchBadge>({
    mutationFn: async (badge: SelectTwitchBadge): Promise<TwitchBadgeChoice | null> => {
      const id = toValue(channelId) as string;
      const { data, error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/chat-identity/badge-choice',
        { params: { path: { version, channelId: id } }, body: badge },
      );

      if (!response.ok)
        throw failed('chat identity', response.status, error);

      return data?.data ?? null;
    },
    onSuccess: (choice) => {
      const queryKey = badgeChoiceKey(toValue(channelId));

      queries.setQueryData(queryKey, choice);
    },
    onError: () => {
      const queryKey = chatWebAccessKey(toValue(channelId));

      void queries.invalidateQueries({ queryKey });
    },
  });
}
