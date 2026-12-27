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

import { channelQuery, failed, refusal } from './channelQuery';
import { client } from './client';
import { connectionsKey } from './home';
import type { components } from './schema';
import { supporterConnectionsKey } from './supporters';

// One external service of the channel: what it is, whether it is connected and as whom.
export type ChannelIntegration = components['schemas']['Integration'];
export type BlastRadius = components['schemas']['BlastRadius'];
export type SpotifyCredentials = components['schemas']['ChannelSpotifyCredentials'];
export type NewSpotifyCredentials = components['schemas']['SetChannelSpotifyCredentials'];

const version = '1';

// The scope set each provider asks for when the streamer connects (server OAuthProviderRegistry).
// Spotify asks for the playlists too (!banger and the playlist pickers write to them) and for streaming,
// which the Music Player in OBS needs to play at all.
export const connectScopeSets = {
  spotify: 'spotify.playback+spotify.library+spotify.streaming',
  kick: 'kick.chat',
  kick_bot: 'kick_bot.chat',
  youtube: 'youtube.manage',
  patreon: 'patreon.supporters',
  treatstream: 'treatstream.treats',
  shopify: 'shopify.orders',
} as const satisfies Record<string, string>;

export const integrationsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'integrations',
];

export const spotifyCredentialsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'integrations',
  'spotify-credentials',
];

async function readIntegrations(channelId: string): Promise<ChannelIntegration[]> {
  const { data, error, response } = await client.GET('/api/v{version}/channels/{channelId}/integrations', {
    params: { path: { channelId, version } },
  });

  const rows = data?.data?.integrations;

  if (error !== undefined || rows === undefined)
    throw failed('integrations', response.status, error);

  return rows;
}

async function readSpotifyCredentials(channelId: string): Promise<SpotifyCredentials> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/integrations/spotify/credentials',
    { params: { path: { channelId, version } } },
  );

  const row = data?.data;

  if (error !== undefined || row === undefined || row === null)
    throw failed('spotify credentials', response.status, error);

  return row;
}

export function useIntegrations(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ChannelIntegration[], Error> {
  return channelQuery(channelId, integrationsKey, readIntegrations);
}

export function useSpotifyCredentials(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<SpotifyCredentials, Error> {
  return channelQuery(channelId, spotifyCredentialsKey, readSpotifyCredentials);
}

// What stops working when the provider is disconnected: the real counts, read right before the confirm.
export function useDisconnectBlastRadius(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<BlastRadius, Error, string, undefined> {
  return useMutation<BlastRadius, Error, string, undefined>({
    mutationFn: async (integrationId: string): Promise<BlastRadius> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/integrations/{integrationId}/blast-radius',
        { params: { path: {
          channelId: toValue(channelId) as string,
          integrationId,
          version,
        } } },
      );

      const row = data?.data;

      if (error !== undefined || row === undefined || row === null)
        throw failed('disconnect impact', response.status, error);

      return row;
    },
  });
}

export function useDisconnectIntegration(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, string, undefined>({
    mutationFn: async (integrationId: string): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/integrations/{integrationId}',
        { params: { path: {
          channelId: toValue(channelId) as string,
          integrationId,
          version,
        } } },
      );

      if (error !== undefined)
        throw refusal('disconnect integration', error, response.status);
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: integrationsKey(toValue(channelId)) });
      await queries.invalidateQueries({ queryKey: connectionsKey(toValue(channelId)) });
    },
  });
}

// Takes one chat platform off the channel. The server refuses it for the only platform (LAST_PLATFORM).
export function useDisconnectPlatform(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, string, undefined>({
    mutationFn: async (provider: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/integrations/{provider}/disconnect',
        { params: { path: {
          channelId: toValue(channelId) as string,
          provider,
          version,
        } } },
      );

      if (error !== undefined)
        throw refusal('disconnect integration', error, response.status);
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: integrationsKey(toValue(channelId)) });
      await queries.invalidateQueries({ queryKey: connectionsKey(toValue(channelId)) });
    },
  });
}

// What the streamer still has to do after all access is taken back: the ids of services and parts, not words.
export type AccessLeft = {
  // Ended here, but the service refused or could not be reached.
  refused: string[];
  // Ended here, and the service offers no way to tell it.
  removeByHand: string[];
  // Could not be ended here, so it may still be on.
  notEnded: string[];
};

// The kill switch: every link and key of the channel ends here, and at the service where that is possible.
export function useRevokeAllIntegrations(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<AccessLeft, Error, void, undefined> {
  const queries = useQueryClient();

  return useMutation<AccessLeft, Error, void, undefined>({
    mutationFn: async (): Promise<AccessLeft> => {
      const { data, error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/integrations',
        { params: { path: { channelId: toValue(channelId) as string, version } } },
      );

      if (error !== undefined)
        throw refusal('revoke all integrations', error, response.status);

      const left = data?.data;

      return {
        refused: left?.providerRevokeFailures ?? [],
        removeByHand: left?.removeByHand ?? [],
        notEnded: left?.notEnded ?? [],
      };
    },
    // It reaches OBS, webhooks, keys, voices and more, so everything read for this channel is read again.
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: ['channels', toValue(channelId)] });
      await queries.invalidateQueries({ queryKey: supporterConnectionsKey(toValue(channelId)) });
    },
  });
}

// The permissions a connected service can add later, each asked for on its own (server OAuthProviderRegistry).
// The bot asks again for what the channel already allowed, so adding one never takes another away.
export const extraScopeSets: Record<string, readonly string[]> = {
  // Connections made before the first connect asked for it: Reconnect adds it.
  spotify: ['spotify.streaming'],
  youtube: ['youtube.members', 'youtube.analytics'],
};

// A reconnect is a new consent page, so it asks for the base set and every extra one in one go.
// The streamer can still untick one on the service's own page.
export function reconnectScopeSet(provider: string): string | undefined {
  const base = (connectScopeSets as Record<string, string>)[provider];

  if (!base)
    return undefined;

  const asked = merge(base.split('+'), extraScopeSets[provider] ?? []);
  const unique = new Set(asked);

  return [...unique].join('+');
}

export interface ConnectRequest {
  provider: string;
  shopDomain?: string;
  scopeSetKey?: string;
}

// Starts a connect: the bot answers with the page of the service where the streamer says yes.
export function useConnectProvider(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<string, Error, ConnectRequest, undefined> {
  return useMutation<string, Error, ConnectRequest, undefined>({
    mutationFn: async (request: ConnectRequest): Promise<string> => {
      const scopeSetKey = request.scopeSetKey ??
        (connectScopeSets as Record<string, string>)[request.provider] as string;

      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/integrations/{provider}/connect',
        {
          params: { path: {
            channelId: toValue(channelId) as string,
            provider: request.provider,
            version,
          } },
          body: {
            scopeSetKey,
            returnUrl: window.location.href,
            shopDomain: request.shopDomain ?? null,
          },
        },
      );

      if (error !== undefined)
        throw refusal('connect integration', error, response.status);

      const url = data?.data?.authorizeUrl;

      if (!url)
        throw failed('connect integration', response.status);

      return url;
    },
  });
}

export function useSaveSpotifyCredentials(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<SpotifyCredentials, Error, NewSpotifyCredentials, undefined> {
  const queries = useQueryClient();

  return useMutation<SpotifyCredentials, Error, NewSpotifyCredentials, undefined>({
    mutationFn: async (credentials: NewSpotifyCredentials): Promise<SpotifyCredentials> => {
      const { data, error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/integrations/spotify/credentials',
        {
          params: { path: { channelId: toValue(channelId) as string, version } },
          body: credentials,
        },
      );

      const row = data?.data;

      if (error !== undefined)
        throw refusal('save spotify credentials', error, response.status);

      if (row === undefined || row === null)
        throw failed('save spotify credentials', response.status);

      return row;
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: spotifyCredentialsKey(toValue(channelId)) });
    },
  });
}
