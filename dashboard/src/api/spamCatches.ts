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

import type { KeyParts } from '@/lib/array';

import {
  channelPages,
  failed,
  listPageSize,
  type ChannelPage,
  type ChannelPages,
} from './channelQuery';
import { client } from './client';
import type { components } from './schema';

// What the spam defense caught in the channel: messages it judged, and follow bots it blocked during a follow spike.
export type SpamDetection = components['schemas']['SpamDetection'];
export type FollowBotBlock = components['schemas']['FollowBotBlock'];
export type FollowBotRestore = components['schemas']['FollowBotRestore'];

const version = '1';

// A new catch sends no live event, so an open page reads the list again by itself.
const REREAD_MS = 30_000;

// One follow spike can hold hundreds of accounts; the biggest page the server gives keeps a group in one piece.
const blocksPageSize = 200;

export const spamDetectionsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'spam-detections',
];

export const followBotBlocksKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'follow-bot-blocks',
];

// These lists carry no total: a full page means there can be another one.
function pageOf<T>(rows: readonly T[] | null | undefined, pageSize: number) {
  const loaded = [...(rows ?? [])];

  return {
    rows: loaded,
    total: loaded.length,
    hasMore: loaded.length === pageSize,
  } as const satisfies ChannelPage<T>;
}

async function readDetections(
  channelId: string,
  _search: string,
  page: number,
): Promise<ChannelPage<SpamDetection>> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/spam-defense/detections',
    { params: { path: { version, channelId }, query: { page, pageSize: listPageSize } } },
  );

  if (error !== undefined)
    throw failed('spam catches', response.status, error);

  return pageOf(data?.data, listPageSize);
}

async function readBlocks(
  channelId: string,
  _search: string,
  page: number,
): Promise<ChannelPage<FollowBotBlock>> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/spam-defense/follow-bot-blocks',
    { params: { path: { version, channelId }, query: { page, pageSize: blocksPageSize } } },
  );

  if (error !== undefined)
    throw failed('follow bot blocks', response.status, error);

  return pageOf(data?.data, blocksPageSize);
}

export function useSpamDetections(
  channelId: MaybeRefOrGetter<string | null>,
): ChannelPages<SpamDetection> {
  return channelPages(channelId, spamDetectionsKey, '', readDetections, REREAD_MS);
}

export function useFollowBotBlocks(
  channelId: MaybeRefOrGetter<string | null>,
): ChannelPages<FollowBotBlock> {
  return channelPages(channelId, followBotBlocksKey, '', readBlocks, REREAD_MS);
}

// Marks one catch as not spam. The bot lifts the punishment it gave; when the platform refuses that, nothing changes.
export function useOverturnDetection(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (detectionId: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/spam-defense/detections/{detectionId}/overturn',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          detectionId,
        } } },
      );

      if (error !== undefined)
        throw failed('undo spam catch', response.status, error);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: spamDetectionsKey(toValue(channelId)) }),
  });
}

// Lifts the block and the ban of every account of one follow spike. The answer says how many the platform refused.
export function useRestoreFollowBots(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (batchId: string): Promise<FollowBotRestore> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/spam-defense/follow-bot-blocks/{batchId}/restore',
        { params: { path: {
          version,
          channelId: toValue(channelId) as string,
          batchId,
        } } },
      );

      if (error !== undefined || !data?.data)
        throw failed('restore follow bots', response.status, error);

      return data.data;
    },
    onSuccess: () => {
      const queryKey = followBotBlocksKey(toValue(channelId));

      return queries.invalidateQueries({ queryKey });
    },
  });
}
