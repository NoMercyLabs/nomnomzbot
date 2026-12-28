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

import { useOptimisticSave } from '@/composables/useOptimisticSave';

import { channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import { massBanListsKey } from './massBanLists';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type ChatSettings = components['schemas']['ChatSettings'];
export type RaidAssessment = components['schemas']['RaidAssessment'];
export type OwnNameSpamRemoval = components['schemas']['OwnNameSpamRemoval'];

const version = '1';
const settingsPath = '/api/v{version}/channels/{channelId}/chat/settings';
const raidsPath = '/api/v{version}/channels/{channelId}/moderation/raid-assessments';
const massBanPath = '/api/v{version}/channels/{channelId}/moderation/actions/mass-ban';
const clearPath = '/api/v{version}/channels/{channelId}/moderation/chat/clear';
const ownNameRemovalPath = '/api/v{version}/channels/{channelId}/moderation/spam-defense/own-name-removal';

export const chatSettingsKey = (id: string | null): KeyParts => ['channels', id, 'chat-settings'];
export const ownNameSpamRemovalKey = (id: string | null): KeyParts => ['channels', id, 'own-name-spam-removal'];
export const raidAssessmentsKey = (id: string | null): KeyParts => ['channels', id, 'raid-assessments'];

async function readSettings(channelId: string): Promise<ChatSettings> {
  const { data, error, response } = await client.GET(settingsPath, {
    params: { path: { version, channelId } },
  });

  if (error !== undefined || !data?.data)
    throw failed('chat settings', response.status, error);

  return data.data;
}

export function useChatSettings(channelId: MaybeRefOrGetter<string | null>) {
  return channelQuery(channelId, chatSettingsKey, readSettings);
}

export function useSetChatSettings(channelId: MaybeRefOrGetter<string | null>) {
  return useOptimisticSave<ChatSettings, ChatSettings>({
    queryKey: () => chatSettingsKey(toValue(channelId)),
    describe: () => ({ key: 'saveChatModes' }),
    apply: (_current, settings) => settings,
    mutationFn: async (settings) => {
      const { data, error, response } = await client.PUT(settingsPath, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body: settings,
      });

      if (error !== undefined || !data?.data)
        throw refusal('chat settings', error, response.status);

      return data.data;
    },
  });
}

export type ChatModeChange = Partial<ChatSettings>;

// Changes only the named chat modes. The server merges them into Twitch's current settings, so a mode set
// elsewhere a moment ago is kept. The panel's cache takes the settings Twitch answers with.
export function usePatchChatSettings(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (change: ChatModeChange): Promise<ChatSettings> => {
      const { data, error, response } = await client.PATCH(settingsPath, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body: change,
      });

      if (error !== undefined || !data?.data)
        throw refusal('chat settings', error, response.status);

      return data.data;
    },
    onSuccess: (settings) => {
      const key = chatSettingsKey(toValue(channelId));

      queries.setQueryData(key, settings);
    },
  });
}

async function readOwnNameSpamRemoval(channelId: string): Promise<OwnNameSpamRemoval> {
  const { data, error, response } = await client.GET(ownNameRemovalPath, {
    params: { path: { version, channelId } },
  });

  if (error !== undefined || !data?.data)
    throw failed('spam removal', response.status, error);

  return data.data;
}

// The signed-in moderator's own switch: may the bot remove spam in their name in a channel without the bot.
export function useOwnNameSpamRemoval(channelId: MaybeRefOrGetter<string | null>) {
  return channelQuery(channelId, ownNameSpamRemovalKey, readOwnNameSpamRemoval);
}

export function useSetOwnNameSpamRemoval(channelId: MaybeRefOrGetter<string | null>) {
  return useOptimisticSave<OwnNameSpamRemoval, boolean>({
    queryKey: () => ownNameSpamRemovalKey(toValue(channelId)),
    describe: () => ({ key: 'saveOwnNameSpamRemoval' }),
    apply: (current, enabled) => ({
      applies: current?.applies ?? true,
      everywhere: current?.everywhere ?? false,
      enabled,
    }),
    mutationFn: async (enabled) => {
      const { data, error, response } = await client.PUT(ownNameRemovalPath, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body: { enabled },
      });

      if (error !== undefined || !data?.data)
        throw refusal('spam removal', error, response.status);

      return data.data;
    },
  });
}

async function readRaids(channelId: string): Promise<RaidAssessment[]> {
  const assessments: RaidAssessment[] = [];
  let page = 1;
  let hasMore = true;

  while (hasMore) {
    const { data, error, response } = await client.GET(raidsPath, {
      params: { path: { version, channelId }, query: { Page: page, PageSize: 100 } },
    });

    if (error !== undefined)
      throw failed('raid assessments', response.status, error);

    assessments.push(...data?.data ?? []);
    hasMore = data?.hasMore === true;
    page += 1;
  }

  return assessments;
}

export function useRaidAssessments(channelId: MaybeRefOrGetter<string | null>) {
  return channelQuery(channelId, raidAssessmentsKey, readRaids);
}

// The ids to ban and the number of different accounts the confirm showed; the server refuses a list that no longer matches it.
export type MassBanRequest = {
  ids: string[];
  confirmedCount: number;
};

export function useMassBanRaiders(
  channelId: MaybeRefOrGetter<string | null>,
) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ ids, confirmedCount }: MassBanRequest): Promise<void> => {
      const { error, response } = await client.POST(massBanPath, {
        params: { path: { version, channelId: toValue(channelId) as string } },
        body: {
          targets: ids.map((twitchUserId) => ({ twitchUserId })),
          confirmedCount,
        },
      });

      if (error !== undefined)
        throw failed('mass ban', response.status, error);
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: massBanListsKey(toValue(channelId)) });
    },
  });
}

export function useClearChat(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (): Promise<void> => {
      const { error, response } = await client.POST(clearPath, {
        params: { path: { version, channelId: toValue(channelId) as string } },
      });

      if (error !== undefined)
        throw failed('clear chat', response.status, error);
    },
  });
}
