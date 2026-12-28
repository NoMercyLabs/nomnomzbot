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
  useQuery,
  type InfiniteData,
  type QueryKey,
  type UseInfiniteQueryReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';
import { merge, type KeyParts } from '@/lib/array';

import { failed, problemError, type ApiError, type ApiOperation } from './errors';

export { failed };

// A refusal carries the bot's own reason in its body (`detail` or `message`); without one, the status stands in.
// eslint-disable-next-line no-restricted-syntax -- every endpoint's error body has a different generated type, so the input must accept any of them
export function refusal(what: ApiOperation, error: unknown, status: number): ApiError {
  return problemError(what, status, error);
}

// The key and reader of a channel query for one known channel id: what the page runs and what a prefetch warms.
export function channelOptions<T>(
  key: (channelId: string | null) => KeyParts,
  fetch: (channelId: string) => Promise<T>,
  channelId: string,
) {
  return {
    queryKey: key(channelId),
    queryFn: () => fetch(channelId),
  } as const satisfies { queryKey: KeyParts; queryFn: () => Promise<T> };
}

// A query that waits for a channel id and keeps one cache entry per channel. Each entry's reader holds the id of
// its own key: a refetch that runs after the page changed channel still asks for the channel it caches.
export function channelQuery<T>(
  channelId: MaybeRefOrGetter<string | null>,
  key: (channelId: string | null) => KeyParts,
  fetch: (channelId: string) => Promise<T>,
  refetchInterval?: MaybeRefOrGetter<number | undefined>,
): UseQueryReturnType<T, Error> {
  return useQuery(computed(() => {
    const id = toValue(channelId);

    return {
      queryKey: key(id),
      queryFn: () => fetch(id as string),
      enabled: id !== null,
      refetchInterval: toValue(refetchInterval),
    };
  }));
}

// The placeholderData of a channel list: its old rows stay while a new search, order or page loads, and never after
// a switch to another channel. Every channel key holds the channel id in its second place.
// Per channel it is another function on purpose: the query library reuses the rows on screen without asking while
// the function stays the same, so one shared function would carry them into the next channel.
export function keepChannelRows(channelId: MaybeRefOrGetter<string | null>) {
  return computed(() => {
    const id = toValue(channelId);

    return <T>(rows: T | undefined, query: { queryKey: QueryKey } | undefined): T | undefined =>
      id !== null && query?.queryKey[1] === id
        ? rows
        : undefined;
  });
}

// One page of a list the bot pages and searches.
export type ChannelPage<T> = {
  rows: T[];
  total: number;
  hasMore: boolean;
};

export type ChannelPages<T> =
  UseInfiniteQueryReturnType<InfiniteData<ChannelPage<T>, number>, Error>;

export const listPageSize = 50;

type PagedAnswer<T> = {
  data?: readonly T[] | null;
  total?: number | string | null;
  hasMore?: boolean;
};

export function channelPage<T>(answer: PagedAnswer<T> | undefined) {
  const rows = [...(answer?.data ?? [])];

  return {
    rows,
    total: Number(answer?.total ?? rows.length),
    hasMore: answer?.hasMore === true,
  } as const satisfies ChannelPage<T>;
}

// The channel's list that matches the search text, one cache entry per search; pages are appended on request.
export function channelPages<T>(
  channelId: MaybeRefOrGetter<string | null>,
  key: (channelId: string | null) => KeyParts,
  search: MaybeRefOrGetter<string>,
  fetch: (channelId: string, search: string, page: number) => Promise<ChannelPage<T>>,
  refetchInterval?: number,
): ChannelPages<T> {
  const queryKey = computed(() => {
    const channelKey = key(toValue(channelId));

    return merge(channelKey, [toValue(search)]);
  });

  // The type of a row is open here, so the types of the query are named instead of inferred.
  return useInfiniteQuery<
    ChannelPage<T>,
    Error,
    InfiniteData<ChannelPage<T>, number>,
    Readonly<KeyParts>,
    number
  >({
    queryKey,
    queryFn: ({ pageParam }: { pageParam: number }): Promise<ChannelPage<T>> =>
      fetch(toValue(channelId) as string, toValue(search), pageParam),
    initialPageParam: 1,
    getNextPageParam: (last: ChannelPage<T>, all: ChannelPage<T>[]): number | undefined =>
      last.hasMore
        ? all.length + 1
        : undefined,
    enabled: computed(() => toValue(channelId) !== null),
    placeholderData: keepChannelRows(channelId),
    refetchInterval,
  });
}
