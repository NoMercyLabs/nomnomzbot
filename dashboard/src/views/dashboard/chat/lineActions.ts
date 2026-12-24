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

import type { MaybeComputedElementRef } from '@vueuse/core';
import { computed } from 'vue';

import { useFits, useTouchScreen } from '@/composables/useLayout';

// How a chat line offers its actions. A mouse can hover, so it always gets buttons (Stoney 2026-12-24: "why did you
// change desktop? it has room and hover abilities?"): all of them, or Reply and More in a narrow feed. A finger
// cannot hover, so a press opens the menu.
export type LineActions = 'full' | 'short' | 'menu';

export function useLineActions(feed: MaybeComputedElementRef) {
  const touch = useTouchScreen();
  const { fits } = useFits(feed, 'lineTray');

  return computed<LineActions>(() => {
    if (touch.value)
      return 'menu';

    return fits.value
      ? 'full'
      : 'short';
  });
}
