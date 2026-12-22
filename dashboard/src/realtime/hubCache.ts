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

import { useQuery } from '@tanstack/vue-query';
import { computed, type Ref } from 'vue';

import type { KeyParts } from '@/lib/array';

// A cache entry only the hub writes. It never asks the server, so it holds what arrived while the page is open.
export function useHubCache<T>(
  key: (channelId: string | null) => KeyParts,
  channelId: Ref<string | null>,
) {
  return useQuery<T | null>({
    queryKey: computed(() =>
      key(channelId.value)),
    queryFn: () =>
      null,
    staleTime: Infinity,
    enabled: computed(() =>
      channelId.value !== null),
  });
}
