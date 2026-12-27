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

import { useQuery, type UseQueryReturnType } from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';
import { personKey, type PersonRef } from '@/lib/person';

import { channelQuery, failed } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

export type ViewerChannel = components['schemas']['SongRequestPage'];
export type ViewerSummary = components['schemas']['ViewerSelfSummary'];
export type ViewerQueue = components['schemas']['ViewerQueue'];
export type ViewerQueuedSong = components['schemas']['ViewerQueuedSong'];

const version = '1';

export const viewerChannelKey = (name: string): KeyParts => ['viewer', 'channel', name];

export const viewerSummaryKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'viewer',
  'summary',
];

export const viewerQueueKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'viewer',
  'queue',
];

// The channel a viewer link names, looked up by its Twitch name the way the public song-request page does.
export function useViewerChannel(
  name: MaybeRefOrGetter<string>,
): UseQueryReturnType<ViewerChannel, Error> {
  return useQuery({
    queryKey: computed(() => viewerChannelKey(toValue(name))),
    queryFn: async (): Promise<ViewerChannel> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/public/sr/by-channel/{channelName}',
        { params: { path: { version, channelName: toValue(name) } } },
      );

      if (error !== undefined || !data?.data)
        throw failed('viewer channel', response.status, error);

      return data.data;
    },
    retry: false,
  });
}

// The signed-in viewer's own tiles in one channel.
export function useViewerSummary(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ViewerSummary, Error> {
  return channelQuery(
    channelId,
    viewerSummaryKey,
    async (id: string): Promise<ViewerSummary> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/viewer/me',
        { params: { path: { version, channelId: id } } },
      );

      if (error !== undefined || !data?.data)
        throw failed('viewer summary', response.status, error);

      return data.data;
    },
  );
}

// Only the viewer's own songs in the channel's queue, with their place in line.
export function useViewerQueue(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ViewerQueue, Error> {
  return channelQuery(
    channelId,
    viewerQueueKey,
    async (id: string): Promise<ViewerQueue> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/viewer/me/queue',
        { params: { path: { version, channelId: id } } },
      );

      if (error !== undefined || !data?.data)
        throw failed('viewer queue', response.status, error);

      return data.data;
    },
  );
}

export type ViewerMessage = components['schemas']['ViewerMessage'];

export const viewerMessagesKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'viewer',
  'messages',
];

const recentMessageCount = 20;

// The viewer's own newest chat lines in the channel: the bot keys the read on the signed-in caller.
export function useViewerMessages(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ViewerMessage[], Error> {
  return channelQuery(
    channelId,
    viewerMessagesKey,
    async (id: string): Promise<ViewerMessage[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/viewer/me/messages',
        { params: { path: { version, channelId: id }, query: { PageSize: recentMessageCount } } },
      );

      if (error !== undefined)
        throw failed('viewer messages', response.status, error);

      return data?.data ?? [];
    },
  );
}

export type ViewerCommand = components['schemas']['ViewerCommand'];
export type CommandArgument = components['schemas']['CommandArgument'];
export type CommandArgumentOption = components['schemas']['CommandArgumentOption'];

export const viewerCommandsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'viewer',
  'commands',
];

// The enabled commands the signed-in person may run in the channel, by name: the bot filters by their level.
export function useViewerCommands(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ViewerCommand[], Error> {
  return channelQuery(
    channelId,
    viewerCommandsKey,
    async (id: string): Promise<ViewerCommand[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/viewer/me/commands',
        { params: { path: { version, channelId: id } } },
      );

      if (error !== undefined)
        throw failed('commands', response.status, error);

      return data?.data ?? [];
    },
  );
}

export type WatchedChannel = components['schemas']['WatchedChannel'];

export const watchedChannelsKey: KeyParts = ['viewer', 'watched-channels'];

// The channels where the signed-in person has viewer activity, newest first. Never their own channel.
export function useWatchedChannels(): UseQueryReturnType<WatchedChannel[], Error> {
  return useQuery({
    queryKey: watchedChannelsKey,
    queryFn: async (): Promise<WatchedChannel[]> => {
      const { data, error, response } = await client.GET('/api/v{version}/me/watched-channels', {
        params: { path: { version } },
      });

      if (error !== undefined)
        throw failed('watched channels', response.status, error);

      return data?.data ?? [];
    },
    retry: false,
  });
}

export type PublicProfile = components['schemas']['PublicProfile'];

export const publicProfileKey = (channelId: string | null, person: PersonRef | null): KeyParts => [
  'channels',
  channelId,
  'viewer',
  'profile',
  personKey(person),
];

async function readPublicProfile(channelId: string, person: PersonRef): Promise<PublicProfile> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/chat/viewer/users/{userId}/profile',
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

  if (error !== undefined || !data?.data)
    throw failed('public profile', response.status, error);

  return data.data;
}

// A search finds a person by their platform id; the bot stores a role or a permit under its own id.
export async function internalUserId(channelId: string, person: PersonRef): Promise<string> {
  const profile = await readPublicProfile(channelId, person);

  return profile.internalUserId;
}

// What any signed-in person may see of another person in a channel: no notes, no moderation, no bot standing.
export function usePublicProfile(
  channelId: MaybeRefOrGetter<string | null>,
  person: MaybeRefOrGetter<PersonRef | null>,
): UseQueryReturnType<PublicProfile, Error> {
  return useQuery({
    queryKey: computed(() => publicProfileKey(toValue(channelId), toValue(person))),
    queryFn: () => readPublicProfile(toValue(channelId)!, toValue(person)!),
    enabled: computed(() => toValue(channelId) !== null && toValue(person) !== null),
  });
}
