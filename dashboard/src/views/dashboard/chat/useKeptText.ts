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

import { useEventListener } from '@vueuse/core';

import { keepWhenLeaving } from '@/composables/ownPermission';

const keyOf = (channel: string): string => `nnz.chat.typed.${channel}`;

// What a person typed survives the trip to Twitch for a permission: it is stored for this tab when the browser
// leaves, and handed back once. It only goes back into the box; nothing here sends it.
export function useKeptText(channel: () => string | null, typed: () => string) {
  function take(): string {
    const id = channel();

    if (id === null)
      return '';

    const kept = sessionStorage.getItem(keyOf(id)) ?? '';

    sessionStorage.removeItem(keyOf(id));

    return kept;
  }

  keepWhenLeaving(() => {
    const id = channel();
    const text = typed().trim();

    if (id === null || text === '') return;

    sessionStorage.setItem(keyOf(id), text);
  });

  // The back button can restore this page with its box still full; the stored copy would put the text in twice.
  useEventListener(window, 'pageshow', (event) => {
    if (event.persisted) {
      take();
    }
  });

  return { take };
}
