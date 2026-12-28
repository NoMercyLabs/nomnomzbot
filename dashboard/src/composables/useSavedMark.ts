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

import { VUE_QUERY_CLIENT, type QueryClient } from '@tanstack/vue-query';
import { useTimeoutFn } from '@vueuse/core';
import { inject, onScopeDispose } from 'vue';

export const savedMarkMs = 2_500;

// "Saved" beside a control that saves at once. `run` makes the change and looks which saves it started: the mark
// shows when all of them worked. A change that starts no save (a draft, a view filter) shows no mark, and a refused
// save shows none either: its toast says why.
export function useSavedMark() {
  // A control outside the app (a unit test of one part) has no query client.
  const client = inject<QueryClient | null>(VUE_QUERY_CLIENT, null);
  const { isPending: shown, start, stop } = useTimeoutFn(() => undefined, savedMarkMs, {
    immediate: false,
  });
  let unwatch: () => void = () => undefined;

  function run(change: () => void): void {
    unwatch();
    stop();

    if (client === null) {
      change();

      return;
    }

    const saves = client.getMutationCache();
    const before = new Set(saves.getAll());

    change();

    const started = saves.getAll().filter((save) => !before.has(save));

    if (started.length === 0) return;

    unwatch = saves.subscribe(() => {
      const states = started.map((save) => save.state.status);

      if (states.some((status) => status === 'idle' || status === 'pending')) return;

      unwatch();

      if (states.every((status) => status === 'success')) {
        start();
      }
    });
  }

  onScopeDispose(() => unwatch());

  return { shown, run };
}
