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

import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import { activeBot } from './activeBot';
import { client } from './client';
import { ApiError, failed, problemError } from './errors';
import { selfHandledMutation } from './queryClient';
import type { components } from './schema';

// The other bot servers this server knows. A server is connected with a one-time code, and nothing is exchanged
// with it until a person trusts it.
export type FederationServer = components['schemas']['FederationPeer'];
export type FederationServerKey = components['schemas']['FederationPeerKey'];
export type ServerConnectionStart = components['schemas']['FederationHandshakeStarted'];
export type ServerConnectionProgress = components['schemas']['FederationHandshakeProgress'];
export type ServerKeyTarget = { peerId: string; keyId: string };

// OfferTtl in FederationHandshakeOriginService.cs. The answer that holds the code does not name its end.
export const connectionCodeMs = 10 * 60_000;

const version = '1';
const pageSize = 100;
const progressRefreshMs = 5000;
const listRefreshMs = 30_000;

export const federationServersKey: KeyParts = ['federation', 'servers'];

async function readServerPage(page: number) {
  const { data, error, response } = await client.GET('/api/v{version}/federation/peers', {
    params: { path: { version }, query: { Page: page, Take: pageSize } },
  });

  if (error !== undefined)
    throw problemError('federation servers', response.status, error);

  return data;
}

// No push names a change to another server, so the list asks again by itself.
export function useFederationServers() {
  return useQuery({
    queryKey: federationServersKey,
    queryFn: async () => {
      const servers: FederationServer[] = [];
      let hasMore = true;

      for (let page = 1; hasMore; page += 1) {
        const answer = await readServerPage(page);

        servers.push(...(answer?.data ?? []));
        hasMore = answer?.hasMore === true;
      }

      return servers;
    },
    refetchInterval: listRefreshMs,
  });
}

// The fingerprint of this server's own key, from the page every server shows in public. Null: this server has no
// key yet, so it cannot connect.
export function useOwnServerFingerprint() {
  return useQuery({
    queryKey: ['federation', 'own-fingerprint'],
    queryFn: async () => {
      const response = await fetch(`${activeBot.value}/.well-known/federation-descriptor`);

      if (response.status === 404)
        return null;

      if (!response.ok)
        throw failed('own server fingerprint', response.status);

      const own: { fingerprint: string } = await response.json();

      return own.fingerprint;
    },
  });
}

export function useStartServerConnection() {
  return useMutation({
    meta: selfHandledMutation,
    mutationFn: async () => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/federation/handshake/start',
        { params: { path: { version } } },
      );

      if (error !== undefined || !data?.data)
        throw problemError('start server connection', response.status, error);

      return data.data;
    },
  });
}

// True when asking again cannot help: the code is over, or the other server was refused.
export function connectionEnded(error: Error | null): error is ApiError {
  return error instanceof ApiError &&
    error.status !== undefined &&
    error.status < 500 &&
    error.status !== 429;
}

// Asks whether the other server joined, until it did or the code is over. It also asks while the person is in
// another tab, where they send the code. The joined server is told only once, so a finished answer never refetches.
export function useServerConnectionProgress(handshakeCode: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useQuery({
    queryKey: computed(() => ['federation', 'connection', toValue(handshakeCode)]),
    queryFn: async () => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/federation/handshake/poll',
        {
          params: { path: { version } },
          body: { handshakeCode: toValue(handshakeCode) as string },
        },
      );

      if (error !== undefined || !data?.data)
        throw problemError('server connection progress', response.status, error);

      if (data.data.status === 'complete') {
        void queries.invalidateQueries({ queryKey: federationServersKey });
      }

      return data.data;
    },
    enabled: computed(() => toValue(handshakeCode) !== null),
    retry: false,
    staleTime: Infinity,
    gcTime: 0,
    refetchIntervalInBackground: true,
    refetchInterval: (query) =>
      query.state.data?.status === 'complete' || connectionEnded(query.state.error)
        ? false
        : progressRefreshMs,
  });
}

function useServersChanged() {
  const queries = useQueryClient();

  return () => queries.invalidateQueries({ queryKey: federationServersKey });
}

export function useJoinServer() {
  const changed = useServersChanged();

  return useMutation({
    meta: selfHandledMutation,
    mutationFn: async (userCode: string) => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/federation/handshake/join',
        { params: { path: { version } }, body: { userCode } },
      );

      if (error !== undefined || !data?.data)
        throw problemError('join server', response.status, error);

      return data.data;
    },
    onSuccess: changed,
  });
}

export function useTrustServer() {
  const changed = useServersChanged();

  return useMutation({
    mutationFn: async (peerId: string) => {
      const { error, response } = await client.POST(
        '/api/v{version}/federation/peers/{peerId}/trust',
        { params: { path: { version, peerId } } },
      );

      if (error !== undefined)
        throw problemError('trust server', response.status, error);
    },
    onSuccess: changed,
  });
}

// Retires the other server's keys here; it is not told. The route asks for a reason, and the page asks for none.
export function useRevokeServer() {
  const changed = useServersChanged();

  return useMutation({
    mutationFn: async (peerId: string) => {
      const { error, response } = await client.POST(
        '/api/v{version}/federation/peers/{peerId}/revoke',
        {
          params: { path: { version, peerId } },
          body: { reason: 'Stopped on the dashboard', blocked: false },
        },
      );

      if (error !== undefined)
        throw problemError('revoke server', response.status, error);
    },
    onSuccess: changed,
  });
}

export function useAcceptServerKey() {
  const changed = useServersChanged();

  return useMutation({
    mutationFn: async ({ peerId, keyId }: ServerKeyTarget) => {
      const { error, response } = await client.POST(
        '/api/v{version}/federation/peers/{peerId}/keys/{keyId}/accept',
        { params: { path: {
          version,
          peerId,
          keyId,
        } } },
      );

      if (error !== undefined)
        throw problemError('accept server key', response.status, error);
    },
    onSuccess: changed,
  });
}

// Refusing a waiting key puts it away; the keys in use stay.
export function useRefuseServerKey() {
  const changed = useServersChanged();

  return useMutation({
    mutationFn: async ({ peerId, keyId }: ServerKeyTarget) => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/federation/peers/{peerId}/keys/{keyId}',
        { params: { path: {
          version,
          peerId,
          keyId,
        } } },
      );

      if (error !== undefined)
        throw problemError('refuse server key', response.status, error);
    },
    onSuccess: changed,
  });
}
