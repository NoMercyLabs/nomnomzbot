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
  type QueryClient,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';

import { channelOptions, channelQuery, failed } from './channelQuery';
import { client } from './client';
import type { components } from './schema';

export type ObsConnection = components['schemas']['ObsConnection'];
export type ObsConnectionStatus = components['schemas']['ObsConnectionStatus'];
export type ObsBridgeStatus = components['schemas']['ObsBridgeStatus'];
export type ObsBridgeSetup = components['schemas']['ObsBridgeSetup'];
export type ObsProbe = components['schemas']['ObsProbe'];
export type ObsState = components['schemas']['ObsState'];
export type ObsScene = components['schemas']['ObsScene'];
export type ObsSceneLayout = components['schemas']['ObsSceneLayout'];
export type ObsLayoutItem = components['schemas']['ObsLayoutItem'];
export type ObsItemTransform = components['schemas']['ObsItemTransform'];

const version = '1';

export const obsConnectionKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'connection',
];

export const obsConnectionStatusKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'connection',
  'status',
];

// Under the connection key, so a change of the connection asks OBS again.
export const obsProbeKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'connection',
  'probe',
];

export const obsBridgeKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'bridge',
];

export const obsStateKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'state',
];

export const obsScenesKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'scenes',
];

// The channel's saved OBS connection; a channel with none stored reads back the defaults.
export function useObsConnection(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ObsConnection | null, Error> {
  return channelQuery(channelId, obsConnectionKey, readObsConnection);
}

async function readObsConnection(id: string): Promise<ObsConnection | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/obs/connection',
    { params: { path: { version, channelId: id }, query: { view: 'Full' } } },
  );

  if (error !== undefined)
    throw failed('obs connection', response.status, error);

  return (data?.data as ObsConnection | null | undefined) ?? null;
}

// Whether OBS is switched on, and nothing of its configuration; the moderator panels run on this (obs:control).
export function useObsConnectionStatus(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ObsConnectionStatus | null, Error> {
  return channelQuery(channelId, obsConnectionStatusKey, readObsConnectionStatus);
}

async function readObsConnectionStatus(id: string): Promise<ObsConnectionStatus | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/obs/connection',
    { params: { path: { version, channelId: id }, query: { view: 'Status' } } },
  );

  if (error !== undefined)
    throw failed('obs connection status', response.status, error);

  return data?.data ?? null;
}

export const obsConnectionOptions = (id: string) =>
  channelOptions(obsConnectionKey, readObsConnection, id);

// How many browser-source bridges are open in OBS, and whether one of them leads.
export function useObsBridge(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ObsBridgeStatus | null, Error> {
  return channelQuery(channelId, obsBridgeKey, readObsBridge);
}

async function readObsBridge(id: string): Promise<ObsBridgeStatus | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/obs/bridge/status',
    { params: { path: { version, channelId: id } } },
  );

  if (error !== undefined)
    throw failed('obs bridge', response.status, error);

  return data?.data ?? null;
}

export function obsBridgeOptions(id: string) {
  return channelOptions(obsBridgeKey, readObsBridge, id);
}

// The address of the bridge browser source. It holds the channel's bridge token, so it is read when asked for and never cached.
// The full address comes once, when the token is made; every later read is masked (isRevealed false) and never copied.
export async function readObsBridgeSetup(id: string): Promise<ObsBridgeSetup> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/obs/bridge/setup',
    { params: { path: { version, channelId: id } } },
  );

  if (error !== undefined || !data?.data)
    throw failed('obs bridge', response.status, error);

  return data.data;
}

// A new bridge address; the old one keeps working for 15 minutes. The full address comes back once.
export function useObsRotateBridgeAddress(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (): Promise<ObsBridgeSetup> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/bridge/rotate-token',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined || !data?.data)
        throw failed('obs bridge', response.status, error);

      return data.data;
    },
    onSettled: () => queries.invalidateQueries({ queryKey: obsConnectionKey(toValue(channelId)) }),
  });
}

// Whether OBS answers right now, by the bridge or by the direct link. The other live reads answer empty while OBS is away.
export function useObsProbe(
  channelId: MaybeRefOrGetter<string | null>,
  wanted: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ObsProbe | null, Error> {
  return useQuery({
    queryKey: computed(() => obsProbeKey(toValue(channelId))),
    queryFn: async (): Promise<ObsProbe | null> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/probe',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('obs probe', response.status, error);

      return data?.data ?? null;
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(wanted)),
    retry: false,
    // OBS can close without telling anyone, so the answer is asked again while a page shows it.
    refetchInterval: 15_000,
  });
}

// OBS answers the live reads only while the connection is switched on; a refusal is the "not reachable" state.
export function useObsState(
  channelId: MaybeRefOrGetter<string | null>,
  connected: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ObsState | null, Error> {
  return useQuery({
    queryKey: computed(() => obsStateKey(toValue(channelId))),
    queryFn: async (): Promise<ObsState | null> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/state',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('obs state', response.status, error);

      return data?.data ?? null;
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(connected)),
    retry: false,
  });
}

export function useObsScenes(
  channelId: MaybeRefOrGetter<string | null>,
  connected: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ObsScene[], Error> {
  return useQuery({
    queryKey: computed(() => obsScenesKey(toValue(channelId))),
    queryFn: async (): Promise<ObsScene[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/scenes',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('obs scenes', response.status, error);

      return [...(data?.data ?? [])];
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(connected)),
    retry: false,
  });
}

// Its own key, not under the scenes key: a scene switch only moves its current-scene mark (realtime/obs.ts),
// so it never pays for a full layout read.
export const obsSceneLayoutKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'scene-layout',
];

// Every scene with its items placed as OBS draws them, groups with their own items, and the canvas size.
export function useObsSceneLayout(
  channelId: MaybeRefOrGetter<string | null>,
  connected: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ObsSceneLayout, Error> {
  return useQuery({
    queryKey: computed(() => obsSceneLayoutKey(toValue(channelId))),
    queryFn: async (): Promise<ObsSceneLayout> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/scene-layout',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      const layout = data?.data;

      if (error !== undefined || !layout)
        throw failed('obs scene layout', response.status, error);

      return layout;
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(connected)),
    retry: false,
  });
}

export type ObsOverlayInstallRequest = components['schemas']['ObsOverlayInstallRequest'];
export type ObsOverlayInstallResult = components['schemas']['ObsOverlayInstallResult'];
export type ObsOverlayInstallEntry = components['schemas']['ObsOverlayInstallEntry'];

// Put the picked overlays into OBS in one call: the server makes the nested scene, one browser source per overlay
// and adds the scene to the picked one. It answers one result per overlay; the overlay addresses never come back.
export function useObsInstallOverlays(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (request: ObsOverlayInstallRequest): Promise<ObsOverlayInstallResult> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/overlays/install',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: request,
        },
      );

      if (error !== undefined || !data?.data)
        throw failed('obs install overlays', response.status, error);

      return data.data;
    },
    onSettled: () => queries.invalidateQueries({ queryKey: ['channels', toValue(channelId)] }),
  });
}

export type ObsSourceStreamState = components['schemas']['ObsSourceStreamState'];

export const obsStreamStateKey = (
  channelId: string | null,
  sourceName: string | null,
): KeyParts => ['channels', channelId, 'obs', 'stream-state', sourceName];

// Whether one overlay source reaches the stream. Read on window focus and after a Send to stream, never on a timer.
export function useObsOverlayStreamState(
  channelId: MaybeRefOrGetter<string | null>,
  sourceName: MaybeRefOrGetter<string | null>,
  enabled: MaybeRefOrGetter<boolean> = true,
): UseQueryReturnType<ObsSourceStreamState | null, Error> {
  return useQuery({
    queryKey: computed(() => obsStreamStateKey(toValue(channelId), toValue(sourceName))),
    queryFn: async (): Promise<ObsSourceStreamState | null> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/overlays/stream-state',
        {
          params: {
            path: { version, channelId: toValue(channelId) as string },
            query: { sourceName: toValue(sourceName) as string },
          },
        },
      );

      if (error !== undefined)
        throw failed('obs overlay stream state', response.status, error);

      return data?.data ?? null;
    },
    enabled: computed(
      () => toValue(channelId) !== null && !!toValue(sourceName) && toValue(enabled),
    ),
    refetchOnWindowFocus: true,
    retry: false,
  });
}

// The Send to stream button: runs the Studio Mode transition on the person's say-so and answers whether the source is
// on stream now. The bot never does this by itself.
export function useObsSendToStream(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (sourceName: string): Promise<ObsSourceStreamState> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/overlays/send-to-stream',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { sourceName },
        },
      );

      if (error !== undefined || !data?.data)
        throw failed('obs send to stream', response.status, error);

      return data.data;
    },
    onSettled: () =>
      queries.invalidateQueries({ queryKey: ['channels', toValue(channelId), 'obs'] }),
  });
}

export type ObsTransition = components['schemas']['ObsTransition'];
export type ObsInput = components['schemas']['ObsInput'];

export const obsInputsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'inputs',
];

export const obsStudioKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'studio-mode',
];

export const obsTransitionsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'obs',
  'transitions',
];

// Whether OBS is in studio mode (a preview scene next to the program scene).
export function useObsStudioMode(
  channelId: MaybeRefOrGetter<string | null>,
  connected: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<boolean, Error> {
  return useQuery({
    queryKey: computed(() => obsStudioKey(toValue(channelId))),
    queryFn: async (): Promise<boolean> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/studio-mode',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('obs studio mode', response.status, error);

      return data?.data?.enabled === true;
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(connected)),
    retry: false,
  });
}

// The transitions OBS knows, with the active one flagged.
export function useObsTransitions(
  channelId: MaybeRefOrGetter<string | null>,
  connected: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ObsTransition[], Error> {
  return useQuery({
    queryKey: computed(() => obsTransitionsKey(toValue(channelId))),
    queryFn: async (): Promise<ObsTransition[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/scene-transitions',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('obs transitions', response.status, error);

      return [...(data?.data ?? [])];
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(connected)),
    retry: false,
  });
}

export type Rollback<T> = { key: KeyParts; previous: T | undefined };

// Writes a new value into a cached read right away and hands back the old one for the rollback.
export async function applyOptimistic<T>(
  queries: QueryClient,
  key: KeyParts,
  update: (old: T) => T,
): Promise<Rollback<T>> {
  await queries.cancelQueries({ queryKey: key });

  const previous = queries.getQueryData<T>(key);

  if (previous !== undefined) {
    queries.setQueryData<T>(key, update(previous));
  }

  return { key, previous };
}

const scenesKey = (channelId: MaybeRefOrGetter<string | null>): KeyParts =>
  obsScenesKey(toValue(channelId));
const studioKey = (channelId: MaybeRefOrGetter<string | null>): KeyParts =>
  obsStudioKey(toValue(channelId));
const transitionsKey = (channelId: MaybeRefOrGetter<string | null>): KeyParts =>
  obsTransitionsKey(toValue(channelId));

// The same list with exactly one entry flagged as the current one.
function markCurrent<T extends { name: string; isCurrent: boolean }>(
  list: readonly T[],
  name: string,
): T[] {
  return list.map((item) => ({ ...item, isCurrent: item.name === name }));
}

export function rollBack<T>(queries: QueryClient, context: Rollback<T> | undefined): void {
  if (context?.previous !== undefined) {
    queries.setQueryData<T>(context.key, context.previous);
  }
}

// Switch the program scene. The list marks the new scene at once; a refusal puts the old mark back.
export function useObsSwitchScene(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (scene: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/scene',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { scene },
        },
      );

      if (error !== undefined)
        throw failed('obs switch scene', response.status, error);
    },
    onMutate: (scene: string) =>
      applyOptimistic<ObsScene[]>(queries, scenesKey(channelId), (old) =>
        markCurrent(old, scene)),
    onError: (_error, _scene, context) => rollBack(queries, context),
    onSettled: () => queries.invalidateQueries({ queryKey: obsScenesKey(toValue(channelId)) }),
  });
}

// Studio mode on or off.
export function useObsSetStudioMode(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (enabled: boolean): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/studio-mode',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { enabled },
        },
      );

      if (error !== undefined)
        throw failed('obs studio mode', response.status, error);
    },
    onMutate: (enabled: boolean) =>
      applyOptimistic<boolean>(queries, studioKey(channelId), () => enabled),
    onError: (_error, _enabled, context) => rollBack(queries, context),
    onSettled: () => queries.invalidateQueries({ queryKey: obsStudioKey(toValue(channelId)) }),
  });
}

// Queue a scene as the studio preview.
export function useObsSetPreviewScene(channelId: MaybeRefOrGetter<string | null>) {
  return useMutation({
    mutationFn: async (scene: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/scene/preview',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { scene },
        },
      );

      if (error !== undefined)
        throw failed('obs preview scene', response.status, error);
    },
  });
}

// Cut the preview scene to program. A null duration keeps the transition's own length.
export function useObsStudioTransition(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (durationMs: number | null): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/studio-mode/transition',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { durationMs },
        },
      );

      if (error !== undefined)
        throw failed('obs studio transition', response.status, error);
    },
    onSettled: () => queries.invalidateQueries({ queryKey: obsScenesKey(toValue(channelId)) }),
  });
}

// Make one transition the active one.
export function useObsSetTransition(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ transitionName }: { transitionName: string }): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/scene-transitions/current',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { transitionName },
        },
      );

      if (error !== undefined)
        throw failed('obs set transition', response.status, error);
    },
    onMutate: ({ transitionName }: { transitionName: string }) =>
      applyOptimistic<ObsTransition[]>(queries, transitionsKey(channelId), (old) =>
        markCurrent(old, transitionName)),
    onError: (_error, _name, context) => rollBack(queries, context),
    onSettled: () => queries.invalidateQueries({ queryKey: obsTransitionsKey(toValue(channelId)) }),
  });
}

// The OBS inputs with their live mute and level. An input without audio reads back null for both.
export function useObsInputs(
  channelId: MaybeRefOrGetter<string | null>,
  connected: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ObsInput[], Error> {
  return useQuery({
    queryKey: computed(() => obsInputsKey(toValue(channelId))),
    queryFn: async (): Promise<ObsInput[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/obs/inputs',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw failed('obs inputs', response.status, error);

      return [...(data?.data ?? [])];
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(connected)),
    retry: false,
  });
}

const inputsKey = (channelId: MaybeRefOrGetter<string | null>): KeyParts =>
  obsInputsKey(toValue(channelId));

// The same list with one input changed.
function changeInput(
  list: readonly ObsInput[],
  name: string,
  change: Partial<ObsInput>,
): ObsInput[] {
  return list.map((item) =>
    item.name === name
      ? { ...item, ...change }
      : item);
}

// Mute or unmute one input. The row flips at once; a refusal flips it back.
export function useObsSetInputMute(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (input: { inputName: string; muted: boolean }): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/inputs/mute',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: input,
        },
      );

      if (error !== undefined)
        throw failed('obs input mute', response.status, error);
    },
    onMutate: (input: { inputName: string; muted: boolean }) =>
      applyOptimistic<ObsInput[]>(queries, inputsKey(channelId), (old) =>
        changeInput(old, input.inputName, { muted: input.muted })),
    onError: (_error, _input, context) => rollBack(queries, context),
  });
}

// Set one input's level in dB. The slider keeps the new level; a refusal puts the old one back.
export function useObsSetInputVolume(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (input: { inputName: string; volumeDb: number }): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/inputs/volume',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: input,
        },
      );

      if (error !== undefined)
        throw failed('obs input volume', response.status, error);
    },
    onMutate: (input: { inputName: string; volumeDb: number }) =>
      applyOptimistic<ObsInput[]>(queries, inputsKey(channelId), (old) =>
        changeInput(old, input.inputName, { volumeDb: input.volumeDb })),
    onError: (_error, _input, context) => rollBack(queries, context),
  });
}

// Set one input's sound delay in ms; a positive delay plays the sound later. A refusal puts the old one back.
export function useObsSetInputSyncOffset(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (input: { inputName: string; syncOffsetMs: number }): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/inputs/sync-offset',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: input,
        },
      );

      if (error !== undefined)
        throw failed('obs input sync offset', response.status, error);
    },
    onMutate: (input: { inputName: string; syncOffsetMs: number }) =>
      applyOptimistic<ObsInput[]>(queries, inputsKey(channelId), (old) =>
        changeInput(old, input.inputName, { syncOffsetMs: input.syncOffsetMs })),
    onError: (_error, _input, context) => rollBack(queries, context),
  });
}
