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
  queryOptions,
  useMutation,
  useQuery,
  useQueryClient,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useOptimisticSave } from '@/composables/useOptimisticSave';
import type { JsonObject } from '@/lib/json';
import { numberOrNull } from '@/lib/number';

import { channelOptions, channelQuery, failed, refusal } from './channelQuery';
import type { ApiOperation } from './errors';
import { client } from './client';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';
import { fetchWidgetProject, fetchWidgetSamples } from './widgetCode';

export type Widget = components['schemas']['WidgetDetail'];
export type RequiredOverlay = components['schemas']['RequiredOverlay'];
export type ObsBrowserSource = components['schemas']['ObsBrowserSource'];
export type WidgetSettingsSchema = components['schemas']['WidgetSettingsSchema'];
export type WidgetSettingsField = components['schemas']['WidgetSettingsField'];
export type WidgetSettings = Widget['settings'];

const version = '1';
const pageSize = 100;
const firstPage = 1;

export const widgetsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'widgets',
];

// Under the widgets key, so every widget change reads the settings form again too.
export const widgetSchemaKey = (channelId: string | null, widgetId: string | null): KeyParts => [
  'channels',
  channelId,
  'widgets',
  'schema',
  widgetId,
];

// A widget's saved source and the bot's stock event samples. The canvas, the preview and the code editor read them
// through these options, so the source loads once; a save or a roll back invalidates the project.
export const widgetProjectKey = (channelId: string | null, widgetId: string): KeyParts => [
  ...widgetsKey(channelId),
  widgetId,
  'project',
];

export const widgetSamplesKey = (channelId: string | null): KeyParts => [
  ...widgetsKey(channelId),
  'samples',
];

export const widgetProjectOptions = (channelId: string, widgetId: string) =>
  queryOptions({
    queryKey: widgetProjectKey(channelId, widgetId),
    queryFn: () => fetchWidgetProject(channelId, widgetId),
    staleTime: Infinity,
    retry: false,
  });

// The same read for the code editor, which must show what is saved now: a user who left by navigation and comes back
// has a cached source that another save may have replaced, and saving over it would overwrite that save.
export const currentWidgetProjectOptions = (channelId: string, widgetId: string) => ({
  ...widgetProjectOptions(channelId, widgetId),
  staleTime: 0,
});

export const widgetSamplesOptions = (channelId: string) =>
  queryOptions({
    queryKey: widgetSamplesKey(channelId),
    queryFn: () => fetchWidgetSamples(channelId),
    staleTime: Infinity,
    retry: false,
  });

// The same read as widgetSamplesOptions, for a component; it stays off until a channel is known. The call site
// would hit the compiler's depth limit on the recursive sample type, so the hook holds the typing.
export function useWidgetSamples(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<JsonObject, Error> {
  return useQuery({
    queryKey: computed(() => widgetSamplesKey(toValue(channelId))),
    queryFn: () => fetchWidgetSamples(toValue(channelId) as string),
    enabled: () => toValue(channelId) !== null,
    staleTime: Infinity,
    retry: false,
  });
}

// Pages are read one after the other until the bot says there are no more.
async function readWidgets(channelId: string): Promise<Widget[]> {
  const widgets: Widget[] = [];
  let page: number | null = firstPage;

  while (page !== null) {
    const current: number = page;
    const { data, error, response } = await client.GET(
      '/api/v{version}/channels/{channelId}/widgets',
      {
        params: { path: { version, channelId }, query: { Page: current, PageSize: pageSize } },
      },
    );

    if (error !== undefined)
      throw failed('widgets', response.status, error);

    widgets.push(...(data?.data ?? []));

    page = data?.hasMore
      ? (numberOrNull(data.nextPage) ?? current + 1)
      : null;
  }

  return widgets;
}

export function useWidgets(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<Widget[], Error> {
  return channelQuery(channelId, widgetsKey, readWidgets);
}

export const widgetsOptions = (id: string) => channelOptions(widgetsKey, readWidgets, id);

// Under the widgets key, so every widget change refreshes the required overlays too.
export const requiredOverlaysKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'widgets',
  'required',
];

// The raid recap is a personal overlay: it has its own address on the Overlays page, never in the shared list.
const PERSONAL_SURFACE_KEYS = new Set<string>(['raid_recap']);

export function sharedSurfaces(overlays: readonly RequiredOverlay[]): RequiredOverlay[] {
  return overlays.filter((overlay) => !PERSONAL_SURFACE_KEYS.has(overlay.key));
}

// The shared system surfaces (alerts, audio, ...) the bot makes for every channel. The OBS page is their one place.
async function readRequiredOverlays(channelId: string): Promise<RequiredOverlay[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/overlays/required',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw failed('required overlays', response.status, error);

  return sharedSurfaces(data?.data ?? []);
}

export const requiredOverlaysOptions = (id: string) =>
  channelOptions(requiredOverlaysKey, readRequiredOverlays, id);

export function useRequiredOverlays(
  channelId: MaybeRefOrGetter<string | null>,
  enabled: MaybeRefOrGetter<boolean> = true,
): UseQueryReturnType<RequiredOverlay[], Error> {
  return useQuery({
    queryKey: computed(() => requiredOverlaysKey(toValue(channelId))),
    queryFn: () => readRequiredOverlays(toValue(channelId) as string),
    enabled: computed(() => toValue(channelId) !== null && toValue(enabled)),
  });
}

// The user's own overlays: the list without the required ones, which only the OBS page shows.
export function withoutRequired(
  widgets: readonly Widget[],
  required: readonly RequiredOverlay[] | undefined,
): Widget[] {
  const ids = new Set((required ?? []).map((overlay) => overlay.widget.id));

  return widgets.filter((widget) => !ids.has(widget.id));
}

// The schema is read per widget; a widget without one returns an empty field list.
export function useWidgetSchema(
  channelId: MaybeRefOrGetter<string | null>,
  widgetId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<WidgetSettingsSchema | null, Error> {
  return useQuery({
    queryKey: computed(() => widgetSchemaKey(toValue(channelId), toValue(widgetId))),
    queryFn: async (): Promise<WidgetSettingsSchema | null> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/channels/{channelId}/widgets/{widgetId}/settings-schema',
        {
          params: {
            path: {
              version,
              channelId: toValue(channelId) as string,
              widgetId: toValue(widgetId) as string,
            },
          },
        },
      );

      if (error !== undefined)
        throw failed('widget settings', response.status, error);

      return data?.data ?? null;
    },
    enabled: computed(() => toValue(channelId) !== null && toValue(widgetId) !== null),
  });
}

// Ready means switched on and not failing on its last run.
export function isWidgetReady(widget: Widget): boolean {
  return widget.isEnabled && !widget.lastRuntimeError;
}

export type WidgetEnabledInput = { widgetId: string; isEnabled: boolean };
export type WidgetSettingsInput = { widgetId: string; settings: NonNullable<WidgetSettings> };

async function putWidget(
  channelId: string,
  widgetId: string,
  body: components['schemas']['UpdateWidgetRequest'],
  what: ApiOperation,
): Promise<Widget[]> {
  const { error, response } = await client.PUT(
    '/api/v{version}/channels/{channelId}/widgets/{widgetId}',
    {
      params: {
        path: {
          version,
          channelId,
          widgetId,
        },
      },
      body,
    },
  );

  if (error !== undefined)
    throw failed(what, response.status, error);

  return readWidgets(channelId);
}

function changed(
  current: Widget[] | undefined,
  widgetId: string,
  change: Partial<Widget>,
): Widget[] {
  return (current ?? []).map((row) =>
    row.id === widgetId
      ? { ...row, ...change } as const satisfies Widget
      : row,
  );
}

type WidgetRenameInput = { widgetId: string; name: string };

// The id stays; the bot refuses an empty or too long name with its reason, and the list reloads on success.
export function useRenameWidget(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<Widget[], Error, WidgetRenameInput, undefined> {
  const queries = useQueryClient();

  return useMutation<Widget[], Error, WidgetRenameInput, undefined>({
    mutationFn: ({ widgetId, name }: WidgetRenameInput): Promise<Widget[]> =>
      putWidget(toValue(channelId) as string, widgetId, { name }, 'rename widget'),
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: widgetsKey(toValue(channelId)) });
    },
  });
}

// The switch moves at once; a refused save puts it back and reaches the error inbox.
export function useSetWidgetEnabled(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<Widget[], Error, WidgetEnabledInput, number> {
  return useOptimisticSave<Widget[], WidgetEnabledInput>({
    describe: ({ widgetId, isEnabled }) => ({ key: isEnabled
      ? 'turnOnWidget'
      : 'turnOffWidget', params: { id: widgetId } }),
    queryKey: () => widgetsKey(toValue(channelId)),
    mutationFn: ({ widgetId, isEnabled }: WidgetEnabledInput): Promise<Widget[]> =>
      putWidget(toValue(channelId) as string, widgetId, { isEnabled }, 'switch widget'),
    apply: (current: Widget[] | undefined, { widgetId, isEnabled }: WidgetEnabledInput): Widget[] =>
      changed(current, widgetId, { isEnabled }),
  });
}

// The whole settings map travels in the PUT; the row shows it at once and then holds what the bot returns.
export function useSaveWidgetSettings(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<Widget[], Error, WidgetSettingsInput, number> {
  return useOptimisticSave<Widget[], WidgetSettingsInput>({
    describe: ({ widgetId }) => ({ key: 'saveWidgetSettings', params: { id: widgetId } }),
    queryKey: () => widgetsKey(toValue(channelId)),
    mutationFn: ({ widgetId, settings }: WidgetSettingsInput): Promise<Widget[]> =>
      putWidget(toValue(channelId) as string, widgetId, { settings }, 'save widget settings'),
    apply: (current: Widget[] | undefined, { widgetId, settings }: WidgetSettingsInput): Widget[] =>
      changed(current, widgetId, { settings }),
  });
}

export type NewWidget = components['schemas']['CreateWidgetRequest'];

// A new overlay is not shown before the bot accepts it: the name can be taken and the quota can be full.
// Resolves to the new overlay's id so the page can open it.
export function useCreateWidget(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<string | null, Error, NewWidget, undefined> {
  const queries = useQueryClient();

  return useMutation<string | null, Error, NewWidget, undefined>({
    mutationFn: async (widget: NewWidget): Promise<string | null> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/widgets',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: widget,
        },
      );

      if (error !== undefined)
        throw refusal('create widget', error, response.status);

      return data?.data?.id ?? null;
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: widgetsKey(toValue(channelId)) });
    },
  });
}

export type GalleryItem = components['schemas']['GalleryItemSummary'];

async function readGallery(): Promise<GalleryItem[]> {
  const items: GalleryItem[] = [];
  let page: number | null = firstPage;

  while (page !== null) {
    const current: number = page;
    const { data, error, response } = await client.GET('/api/v{version}/widget-gallery', {
      params: { path: { version }, query: { Page: current, PageSize: pageSize } },
    });

    if (error !== undefined)
      throw failed('widget gallery', response.status, error);

    items.push(...(data?.data ?? []));

    page = data?.hasMore
      ? (numberOrNull(data.nextPage) ?? current + 1)
      : null;
  }

  return items;
}

// The ready-made overlays a channel can add. Read only while the new-overlay dialog is open.
export function useWidgetGallery(
  enabled: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<GalleryItem[], Error> {
  return useQuery({
    queryKey: ['widget-gallery'],
    queryFn: readGallery,
    enabled: computed(() => toValue(enabled)),
  });
}

// An installed gallery overlay keeps its gallery link, so its settings form and updates come with it.
export function useInstallWidget(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<string | null, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<string | null, Error, string, undefined>({
    mutationFn: async (galleryItemId: string): Promise<string | null> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/widgets/install/{galleryItemId}',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          galleryItemId,
        } } },
      );

      if (error !== undefined)
        throw refusal('install widget', error, response.status);

      return data?.data?.id ?? null;
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: widgetsKey(toValue(channelId)) });
    },
  });
}

// A copy of an overlay the channel owns, code included. Resolves to the copy's id so the page can open it.
export function useDuplicateWidget(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<string | null, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<string | null, Error, string, undefined>({
    mutationFn: async (widgetId: string): Promise<string | null> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/widgets/clone',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { installedWidgetId: widgetId },
        },
      );

      if (error !== undefined)
        throw refusal('duplicate widget', error, response.status);

      return data?.data?.id ?? null;
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: widgetsKey(toValue(channelId)) });
    },
  });
}

// An edited built-in overlay never takes a new system version by itself. This takes it on the owner's
// word: the bot saves the system code as a new version, keeps the settings, and the old code stays in
// the version history.
export function useUpdateWidgetFromGallery(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, string, undefined>({
    mutationFn: async (widgetId: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/widgets/{widgetId}/update-from-gallery',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          widgetId,
        } } },
      );

      if (error !== undefined)
        throw refusal('update widget from gallery', error, response.status);
    },
    onSuccess: async (): Promise<void> => {
      await queries.invalidateQueries({ queryKey: widgetsKey(toValue(channelId)) });
    },
  });
}

// Every overlay address carries a key. These two make a new one; the lists that hold addresses reload.
async function reloadAddresses(
  queries: ReturnType<typeof useQueryClient>,
  channelId: string | null,
): Promise<void> {
  await Promise.all([
    queries.invalidateQueries({ queryKey: widgetsKey(channelId) }),
    queries.invalidateQueries({ queryKey: requiredOverlaysKey(channelId) }),
    queries.invalidateQueries({ queryKey: overlayKeyKey(channelId) }),
  ]);
}

const overlayKeyKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'overlay-token',
];

async function readOverlayKey(channelId: string): Promise<string | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/overlay-token',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw refusal('read overlay key', error, response.status);

  return data?.data ?? null;
}

// The channel's one overlay key, for an address another program opens without a sign-in.
export function useOverlayKey(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<string | null, Error> {
  return channelQuery(channelId, overlayKeyKey, readOverlayKey);
}

// A new key for the whole channel: every overlay address stops working at once.
export function useRotateOverlayKey(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, void, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, void, undefined>({
    mutationFn: async (): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/overlay-token/rotate',
        { params: { path: { version, channelId: toValue(channelId) as string } } },
      );

      if (error !== undefined)
        throw refusal('rotate overlay key', error, response.status);
    },
    onSuccess: async (): Promise<void> => {
      await reloadAddresses(queries, toValue(channelId));
    },
  });
}

export type WidgetAddressRotation = components['schemas']['WidgetTokenRotationResult'];

// A new address for one overlay: the old one keeps working until graceExpiresAt.
export function useRotateWidgetAddress(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<WidgetAddressRotation | null, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<WidgetAddressRotation | null, Error, string, undefined>({
    mutationFn: async (widgetId: string): Promise<WidgetAddressRotation | null> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/widgets/{widgetId}/overlay-token/rotate',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          widgetId,
        } } },
      );

      if (error !== undefined)
        throw refusal('rotate widget address', error, response.status);

      return data?.data ?? null;
    },
    onSuccess: async (): Promise<void> => {
      await reloadAddresses(queries, toValue(channelId));
    },
  });
}

export type WidgetBlastRadius = components['schemas']['BlastRadius'];

// What else uses the overlay, counted by the bot. The confirm shows it before anything is deleted.
export async function fetchWidgetBlastRadius(
  channelId: string,
  widgetId: string,
): Promise<WidgetBlastRadius> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/widgets/{widgetId}/blast-radius',
    { params: { path: {
      version,
      channelId,
      widgetId,
    } } },
  );

  if (error !== undefined || !data?.data)
    throw refusal('widget blast radius', error, response.status);

  return data.data;
}

// The blast radius is read again right before the delete: an overlay whose impact cannot be read is not deleted.
export function useDeleteWidget(
  channelId: MaybeRefOrGetter<string | null>,
  onDeleted?: () => void,
): UseMutationReturnType<void, Error, string, undefined> {
  const queries = useQueryClient();

  return useMutation<void, Error, string, undefined>({
    mutationFn: async (widgetId: string): Promise<void> => {
      const channel = toValue(channelId) as string;

      await fetchWidgetBlastRadius(channel, widgetId);

      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/widgets/{widgetId}',
        { params: { path: {
          version,
          channelId: channel,
          widgetId,
        } } },
      );

      if (error !== undefined)
        throw refusal('delete widget', error, response.status);
    },
    // The caller hears "deleted" before the list refreshes: the refreshed list unmounts the overlay's pane, and
    // the page must drop the id from its address first.
    onSuccess: (): void => {
      onDeleted?.();
      void queries.invalidateQueries({ queryKey: widgetsKey(toValue(channelId)) });
    },
  });
}

export type WidgetTestInput = { widgetId: string; eventType: string };

export type WidgetTestResult = components['schemas']['WidgetTestEventResult'];

// The sample goes to the one overlay named; the answer says if it was sent and if a browser source had it open.
export function useTestWidgetEvent(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async ({ widgetId, eventType }: WidgetTestInput): Promise<WidgetTestResult> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/widgets/{widgetId}/test-event',
        {
          params: { path: {
            version,
            channelId: toValue(channelId) as string,
            widgetId,
          } },
          // Without data the bot sends its own sample payload.
          body: { eventType } as components['schemas']['WidgetTestEventRequest'],
        },
      );

      if (error !== undefined)
        throw refusal('widget test', error, response.status);

      return data?.data ?? { delivered: false, attached: false };
    },
  });
}
