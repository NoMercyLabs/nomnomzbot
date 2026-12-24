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
  useQueryClient,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import { merge, type KeyParts } from '@/lib/array';

import { channelQuery, failed } from './channelQuery';
import { client } from './client';
import { botStatusKey, type BotStatus } from './home';
import type { components } from './schema';

// The channel's own bot account: the account that speaks for the channel instead of the shared bot.
// The status itself is read by useBotStatus in home.ts; this file changes it and reads what was chosen.
export type BotDeviceLogin = components['schemas']['DeviceCodeStart'];
export type BotLoginPoll = components['schemas']['DeviceBotPoll'];
export type BotBrowserLogin = components['schemas']['OAuthStart'];
export type BotSetup = components['schemas']['ChannelBotSetup'];
export type BotAccountName = components['schemas']['BotAccountName'];

const version = '1';

// It sits under the status key, so whatever refreshes the status refreshes this too.
export function botSetupKey(channelId: string | null): KeyParts {
  const joined = merge(botStatusKey(channelId), ['setup']);

  return Array.from(joined);
}

async function readBotSetup(id: string): Promise<BotSetup> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/bot/setup',
    { params: { path: { version, channelId: id } } },
  );

  if (error !== undefined || !data?.data)
    throw failed('bot setup', response.status, error);

  return data.data;
}

// Who the streamer chose to speak in chat, what this channel may choose, and how the chosen account stands.
export function useBotSetup(
  channelId: MaybeRefOrGetter<string | null>,
  refetchInterval?: number,
): UseQueryReturnType<BotSetup, Error> {
  return channelQuery(channelId, botSetupKey, readBotSetup, refetchInterval);
}

// "own" is stored by the sign-in of the bot itself, so a person picks one of these two, or nobody (null).
export type BotPick = 'shared' | 'streamer' | null;

// Stores who speaks from now on. Null takes the shared bot out of chat.
export function useChooseBot(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, BotPick, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, BotPick, undefined>({
    mutationFn: async (choice: BotPick): Promise<void> => {
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/bot/choice',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { choice },
        },
      );

      if (error !== undefined)
        throw failed('choose bot', response.status, error);
    },
    onSuccess: () =>
      queries.invalidateQueries({ queryKey: botStatusKey(toValue(channelId)) }),
  });
}

// One fixed line in chat, typed by the channel's own bot.
export function useSayHello(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, void, undefined> {
  return useMutation<void, Error, void, undefined>({
    mutationFn: async (): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/bot/hello',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('say hello', response.status, error);
    },
  });
}

// The login is over when the poll says anything other than one of the two waiting answers.
export function isBotLoginWaiting(status: string | undefined): boolean {
  return status === 'pending' || status === 'slow_down';
}

export function useStartBotLogin(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<BotDeviceLogin, Error, void, undefined> {
  return useMutation<BotDeviceLogin, Error, void, undefined>({
    mutationFn: async (): Promise<BotDeviceLogin> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/auth/twitch/channels/{channelId}/bot/device',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      const started = data?.data;

      if (error !== undefined || started === undefined || started === null)
        throw failed('start bot login', response.status, error);

      return started;
    },
  });
}

// One poll of the device login. An authorized poll hands back the connected bot, which replaces the cached status.
export function usePollBotLogin(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<BotLoginPoll, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<BotLoginPoll, Error, string, undefined>({
    mutationFn: async (deviceCode: string): Promise<BotLoginPoll> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/auth/twitch/channels/{channelId}/bot/device/poll',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { deviceCode },
        },
      );

      const poll = data?.data;

      if (error !== undefined || poll === undefined || poll === null)
        throw failed('poll bot login', response.status, error);

      return poll;
    },
    onSuccess: (poll: BotLoginPoll): void => {
      if (poll.status === 'authorized' && poll.bot) {
        const id = toValue(channelId);

        queries.setQueryData<BotStatus | null>(botStatusKey(id), poll.bot);
        void queries.invalidateQueries({ queryKey: botSetupKey(id) });
      }
    },
  });
}

// The other way in: the Twitch authorize page in a browser tab, for a person who can not use the code.
export function useStartBotBrowserLogin(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<BotBrowserLogin, Error, void, undefined> {
  return useMutation<BotBrowserLogin, Error, void, undefined>({
    mutationFn: async (): Promise<BotBrowserLogin> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/bot/connect',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      const started = data?.data;

      if (error !== undefined || started === undefined || started === null)
        throw failed('start bot browser login', response.status, error);

      return started;
    },
  });
}

// The channel's own bot stops and nobody speaks until the streamer picks again, so the status is read again.
export function useDisconnectBot(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, void, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, void, undefined>({
    mutationFn: async (): Promise<void> => {
      const { error, response } = await client.DELETE('/api/v{version}/channels/{channelId}/bot', {
        params: { path: { version, channelId: toValue(channelId) as string } },
      });

      if (error !== undefined)
        throw failed('disconnect bot', response.status, error);
    },
    onSuccess: () =>
      queries.invalidateQueries({ queryKey: botStatusKey(toValue(channelId)) }),
  });
}
