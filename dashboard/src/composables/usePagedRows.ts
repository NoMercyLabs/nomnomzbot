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

import type { InfiniteData } from '@tanstack/vue-query';
import { computed } from 'vue';

import type { ChannelPage, ChannelPages } from '@/api/channelQuery';

import { usePanelState } from './usePanelState';

// What a list panel shows of a paged query: the rows loaded so far, the whole count and the panel's state.
export function usePagedRows<T>(query: ChannelPages<T>) {
  const rows = computed<T[]>(() => query.data.value?.pages.flatMap((page) => page.rows) ?? []);
  const total = computed<number>(() => query.data.value?.pages.at(-1)?.total ?? 0);
  const state = usePanelState(query, (data: InfiniteData<ChannelPage<T>, number>) =>
    data.pages[0]?.rows.length === 0);

  return {
    rows,
    total,
    state,
  };
}
