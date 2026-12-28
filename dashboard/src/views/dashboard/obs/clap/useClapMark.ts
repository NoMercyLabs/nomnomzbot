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

import { useLocalStorage } from '@vueuse/core';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import type { ClapMark } from './clapDrift';

// The clap test that a later one of the same source is compared with, kept in this browser. Null forgets it.
export function useClapMark(channelId: MaybeRefOrGetter<string | null>, inputName: () => string) {
  const marks = useLocalStorage<Record<string, ClapMark>>('nnz.obs.claps', {});
  const key = computed(() => `${toValue(channelId)}:${inputName()}`);

  return computed<ClapMark | null>({
    get: () => marks.value[key.value] ?? null,
    set: (mark) => {
      const { [key.value]: _, ...others } = marks.value;

      marks.value = mark === null
        ? others
        : { ...others, [key.value]: mark };
    },
  });
}
