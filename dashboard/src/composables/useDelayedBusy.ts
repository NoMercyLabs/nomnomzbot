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

import { useTimeoutFn } from '@vueuse/core';
import { readonly, ref, toValue, watch, type MaybeRefOrGetter } from 'vue';

// The one wait before any loader shows: an answer that comes sooner never flashes one.
export const LOADER_DELAY_MS = 300;

// True once the wait has lasted LOADER_DELAY_MS, false again the moment it ends.
export function useDelayedBusy(busy: MaybeRefOrGetter<boolean>) {
  const shown = ref(false);
  const { start, stop } = useTimeoutFn(
    () => {
      shown.value = true;
    },
    LOADER_DELAY_MS,
    { immediate: false },
  );

  watch(
    () => toValue(busy),
    (isBusy: boolean) => {
      if (isBusy) {
        start();

        return;
      }

      stop();
      shown.value = false;
    },
    { immediate: true },
  );

  return readonly(shown);
}
