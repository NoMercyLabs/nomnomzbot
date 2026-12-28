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
  useMutation,
  useQuery,
  type InfiniteData,
  type UseInfiniteQueryReturnType,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useOptimisticSave } from '@/composables/useOptimisticSave';
import { personKey, type PersonRef } from '@/lib/person';

import { channelOptions, channelQuery, failed, keepChannelRows, refusal } from './channelQuery';
import { client } from './client';
import type { components } from './schema';
import { oneOf, type KeyParts } from '@/lib/array';

export type TtsConfig = components['schemas']['TtsConfig'];
export type TtsVoice = components['schemas']['TtsVoice'];
export type TtsSampleResult = components['schemas']['TtsTestResult'];
export type TtsVoiceFilters = { q: string };

export type TtsHistoryEntry = components['schemas']['TtsHistoryEntry'];
export type TtsHistoryPage = components['schemas']['TtsHistoryPage'];

export type TtsVoicePage = {
  voices: TtsVoice[];
  hasMore: boolean;
  nextPage: number | null;
  total: number | null;
};

// `name` is what the voice is called, for the words of a failed save.
export type TtsVoicePick = {
  voiceId: string;
  name: string;
  provider: string;
};

// No text: the bot speaks the voice's own introduction.
export type TtsSampleRequest = { voiceId: string; text?: string };

const version = '1';
// The server clamps a voices page to 200 rows.
const voicePageSize = 200;
const historyPageSize = 50;
const firstVoicePage = 1;
const languageFamilies = ['en', 'nl', 'de', 'fr', 'es'] as const satisfies readonly string[];

// The order the voice list and its chips show the language families in.
export const voiceFamilyOrder = [...languageFamilies, 'other'] as const satisfies readonly string[];

// The realtime layer writes into these entries, so the keys are part of the module's surface.
export const ttsConfigKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'tts-config',
];

export const ttsVoicesKey = (channelId: string | null, filters: TtsVoiceFilters): KeyParts => [
  'channels',
  channelId,
  'tts-voices',
  filters,
];

// The language part of a locale such as en-US or nl_BE; a language the page has no chip for is "other".
export function voiceFamily(locale: string): (typeof voiceFamilyOrder)[number] {
  const language = locale.split(/[-_]/)[0]?.toLowerCase();

  return oneOf(languageFamilies, language) ?? 'other';
}

export function useTtsConfig(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<TtsConfig | null, Error> {
  return channelQuery(channelId, ttsConfigKey, readTtsConfig);
}

async function readTtsConfig(id: string): Promise<TtsConfig | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/tts/config',
    {
      params: { path: { version, channelId: id } },
    },
  );

  // A refusal without a body (a 429 from the rate limiter) carries no error object: the missing data is the refusal.
  if (error !== undefined || data === undefined)
    throw failed('tts config', response.status, error);

  return data.data ?? null;
}

export const ttsConfigOptions = (id: string) => channelOptions(ttsConfigKey, readTtsConfig, id);

// The dashboard reads the catalog by role; a viewer picking their own voice has a self-scoped list.
type VoiceList = 'catalog' | 'own';

function requestVoices(list: VoiceList, channelId: string, q: string, page: number) {
  const params = {
    path: { version, channelId },
    query:
      q === ''
        ? { page, pageSize: voicePageSize }
        : {
            q,
            page,
            pageSize: voicePageSize,
          },
  };

  return list === 'own'
    ? client.GET('/api/v{version}/channels/{channelId}/tts/me/voices', { params })
    : client.GET('/api/v{version}/channels/{channelId}/tts/voices', { params });
}

async function readVoicePage(
  channelId: string,
  q: string,
  page: number,
  list: VoiceList = 'catalog',
): Promise<TtsVoicePage> {
  const { data, error, response } = await requestVoices(list, channelId, q, page);

  if (error !== undefined)
    throw failed('tts voices', response.status, error);

  const nextPage = Number(data?.nextPage);
  const total = Number(data?.total ?? Number.NaN);

  return {
    voices: data?.data ?? [],
    hasMore: data?.hasMore ?? false,
    nextPage: Number.isFinite(nextPage)
      ? nextPage
      : null,
    total: Number.isFinite(total)
      ? total
      : null,
  };
}

// The catalog can hold thousands of voices; pages are appended while the bot says there are more.
export function useTtsVoices(
  channelId: MaybeRefOrGetter<string | null>,
  filters: MaybeRefOrGetter<TtsVoiceFilters>,
  list: VoiceList = 'catalog',
): UseInfiniteQueryReturnType<InfiniteData<TtsVoicePage, number>, Error> {
  return useInfiniteQuery({
    queryKey: computed(() => {
      const key = ttsVoicesKey(toValue(channelId), toValue(filters));

      return list === 'own'
        ? [...key, list]
        : key;
    }),
    queryFn: ({ pageParam }: { pageParam: number }): Promise<TtsVoicePage> =>
      readVoicePage(toValue(channelId) as string, toValue(filters).q.trim(), pageParam, list),
    initialPageParam: firstVoicePage,
    getNextPageParam: (last: TtsVoicePage, all: TtsVoicePage[]): number | undefined =>
      last.hasMore
        ? (last.nextPage ?? all.length + 1)
        : undefined,
    enabled: computed(() => toValue(channelId) !== null),
    placeholderData: keepChannelRows(channelId),
  });
}

export const ttsHistoryKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'tts-history',
];

async function readHistoryPage(
  channelId: string,
  before: number | null,
): Promise<TtsHistoryPage> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/tts/history',
    {
      params: {
        path: { version, channelId },
        query: before === null
          ? { limit: historyPageSize }
          : { limit: historyPageSize, before },
      },
    },
  );

  if (error !== undefined)
    throw failed('tts history', response.status, error);

  return data?.data ?? { items: [] };
}

// What the bot read aloud, newest first; the cursor of each page fetches the rows older than it.
export function useTtsHistory(
  channelId: MaybeRefOrGetter<string | null>,
): UseInfiniteQueryReturnType<InfiniteData<TtsHistoryPage, number | null>, Error> {
  return useInfiniteQuery({
    queryKey: computed(() => ttsHistoryKey(toValue(channelId))),
    queryFn: ({ pageParam }: { pageParam: number | null }): Promise<TtsHistoryPage> =>
      readHistoryPage(toValue(channelId) as string, pageParam),
    initialPageParam: null as number | null,
    getNextPageParam: (last: TtsHistoryPage): number | undefined =>
      last.nextBefore === null || last.nextBefore === undefined
        ? undefined
        : Number(last.nextBefore),
    enabled: computed(() => toValue(channelId) !== null),
  });
}

// A picked voice shows as the channel voice at once and rolls back when the bot refuses it.
export function useSetTtsVoice(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<TtsConfig | null, Error, TtsVoicePick, number> {
  return useOptimisticSave<TtsConfig | null, TtsVoicePick>({
    describe: ({ name }) => ({ key: 'setTtsVoice', params: { name } }),
    queryKey: () => ttsConfigKey(toValue(channelId)),
    mutationFn: async ({ voiceId, provider }: TtsVoicePick): Promise<TtsConfig | null> => {
      const { data, error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/tts/config',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: {
            defaultVoiceId: voiceId,
            defaultProvider: provider,
            followPlatformDefaultVoice: false,
          },
        },
      );

      if (error !== undefined)
        throw refusal('tts config', error, response.status);

      return data?.data ?? null;
    },
    apply: (
      current: TtsConfig | null | undefined,
      { voiceId, provider }: TtsVoicePick,
    ): TtsConfig | null =>
      current
        ? {
            ...current,
            defaultVoiceId: voiceId,
            defaultProvider: provider,
            followsPlatformDefaultVoice: false,
          }
        : null,
  });
}

// A person's own voice, with the catalog entry that names it. null means they use the channel voice.
export type PersonVoice = { voiceId: string; voice: TtsVoice | null };

export const personVoiceKey = (channelId: string | null, person: PersonRef | null): KeyParts => [
  'channels',
  channelId,
  'tts-person-voice',
  personKey(person),
];

async function readPersonVoice(channelId: string, person: PersonRef): Promise<PersonVoice | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/tts/users/{userId}/voice',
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

  // The bot answers 404 for a person without their own voice.
  if (response.status === 404)
    return null;

  if (error !== undefined || !data?.data)
    throw failed('person voice', response.status, error);

  const voiceId = data.data.voiceId;
  const matches = await readVoicePage(channelId, voiceId, firstVoicePage);
  const voice = matches.voices.find((entry) => entry.id === voiceId) ?? null;

  return { voiceId, voice };
}

// Null (a caller without the read right) reads nothing.
export function usePersonVoice(
  channelId: MaybeRefOrGetter<string | null>,
  person: MaybeRefOrGetter<PersonRef | null>,
): UseQueryReturnType<PersonVoice | null, Error> {
  return useQuery({
    queryKey: computed(() => personVoiceKey(toValue(channelId), toValue(person))),
    queryFn: () => readPersonVoice(toValue(channelId)!, toValue(person)!),
    enabled: computed(() => toValue(channelId) !== null && toValue(person) !== null),
  });
}

// voice null puts the person back on the channel voice.
export type PersonVoiceChange = {
  person: PersonRef;
  name: string;
  voice: TtsVoice | null;
};

async function writePersonVoice(
  channelId: string,
  { person, voice }: PersonVoiceChange,
): Promise<void> {
  const params = {
    path: {
      version,
      channelId,
      userId: person.id,
    },
    query: { platform: person.platform },
  };
  const { error, response } =
    voice === null
      ? await client.DELETE('/api/v{version}/channels/{channelId}/tts/users/{userId}/voice', { params })
      : await client.PUT('/api/v{version}/channels/{channelId}/tts/users/{userId}/voice', {
          params,
          body: { voiceId: voice.id },
        });

  if (error !== undefined)
    throw refusal('person voice', error, response.status);
}

export function useSetPersonVoice(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<PersonVoice | null, Error, PersonVoiceChange, number> {
  return useOptimisticSave<PersonVoice | null, PersonVoiceChange>({
    describe: ({ name, voice }) => ({
      key: voice
        ? 'setPersonVoice'
        : 'clearPersonVoice',
      params: { name },
    }),
    queryKey: ({ person }: PersonVoiceChange) => personVoiceKey(toValue(channelId), person),
    mutationFn: async (change: PersonVoiceChange): Promise<PersonVoice | null> => {
      await writePersonVoice(toValue(channelId) as string, change);

      return change.voice
        ? { voiceId: change.voice.id, voice: change.voice }
        : null;
    },
    apply: (_current: PersonVoice | null | undefined, { voice }: PersonVoiceChange) =>
      voice
        ? ({ voiceId: voice.id, voice } as const satisfies PersonVoice)
        : null,
  });
}

export function useTtsSample(channelId: MaybeRefOrGetter<string | null>) {
  return useMutation<TtsSampleResult, Error, TtsSampleRequest>({
    mutationFn: async ({ voiceId, text }: TtsSampleRequest): Promise<TtsSampleResult> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/tts/test',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { text, voiceId },
        },
      );

      if (error !== undefined || !data?.data)
        throw refusal('tts sample', error, response.status);

      return data.data;
    },
  });
}
