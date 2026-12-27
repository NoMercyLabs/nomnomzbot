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

import type { KeyParts } from '@/lib/array';

import { channelQuery, failed } from './channelQuery';
import { client } from './client';
import { resourceLimitsKey } from './resourceLimits';
import type { components } from './schema';

// The channel's media files: the images and sounds its overlays use.
export type ChannelAsset = components['schemas']['ChannelAsset'];

export type NewAsset = {
  file: File;
  name: string;
  displayName: string;
};

const version = '1';
const PAGE_SIZE = 100;

export const assetsKey = (channelId: string | null): KeyParts => ['channels', channelId, 'assets'];

async function readAssets(): Promise<ChannelAsset[]> {
  const assets: ChannelAsset[] = [];

  for (let page = 1; ; page++) {
    const { data, error, response } = await client.GET('/api/v{version}/assets', {
      params: { path: { version }, query: { Page: page, PageSize: PAGE_SIZE } },
    });

    if (error !== undefined)
      throw failed('media files', response.status, error);

    assets.push(...(data?.data ?? []));

    if (data?.hasMore !== true)
      return assets;
  }
}

export function useAssets(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ChannelAsset[], Error> {
  return channelQuery(channelId, assetsKey, readAssets);
}

export type AssetBlastRadius = components['schemas']['BlastRadius'];

// What else shows or plays a file: the counted places a delete would break.
export async function fetchAssetBlastRadius(id: string): Promise<AssetBlastRadius> {
  const { data, error, response } = await client.GET('/api/v{version}/assets/{id}/blast-radius', {
    params: { path: { version, id } },
  });

  if (error !== undefined || !data?.data)
    throw failed('media file blast radius', response.status, error);

  return data.data;
}

// The blast radius is read again right before the delete: a file whose impact cannot be read stays.
export function useDeleteAsset(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<void, Error, string, void> {
  const queries = useQueryClient();

  return useMutation<void, Error, string, void>({
    mutationFn: async (id: string): Promise<void> => {
      await fetchAssetBlastRadius(id);

      const { error, response } = await client.DELETE('/api/v{version}/assets/{id}', {
        params: { path: { version, id } },
      });

      if (error !== undefined)
        throw failed('delete media file', response.status, error);
    },
    onSuccess: async () => {
      await queries.invalidateQueries({ queryKey: assetsKey(toValue(channelId)) });
      await queries.invalidateQueries({ queryKey: resourceLimitsKey(toValue(channelId)) });

      await queries.invalidateQueries({
        queryKey: ['channels', toValue(channelId), 'pipeline-options', 'asset'],
      });
    },
  });
}

// A file uploaded under a name that exists replaces that file; the caller picks a free name.
export function useUploadAsset(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<ChannelAsset, Error, NewAsset, void> {
  const queries = useQueryClient();

  return useMutation<ChannelAsset, Error, NewAsset, void>({
    mutationFn: async (asset: NewAsset): Promise<ChannelAsset> => {
      const form = new FormData();

      form.append('Name', asset.name);
      form.append('DisplayName', asset.displayName);
      form.append('File', asset.file);

      const { data, error, response } = await client.POST('/api/v{version}/assets', {
        params: { path: { version } },
        body: { Name: asset.name },
        bodySerializer: () => form,
      });

      if (error !== undefined || !data?.data)
        throw failed('upload media file', response.status, error);

      return data.data;
    },
    onSuccess: async () => {
      await queries.invalidateQueries({ queryKey: assetsKey(toValue(channelId)) });

      // A step's file picker lists the same files through the pipeline options.
      await queries.invalidateQueries({
        queryKey: ['channels', toValue(channelId), 'pipeline-options', 'asset'],
      });
    },
  });
}
