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
import { computed, type Ref } from 'vue';

import { useFits, useTouchScreen } from '@/composables/useLayout';

import type { ChatDisplay } from './chatDisplay';

// Whether a press on a line opens its menu instead of a tray beside the text: under a finger, in a feed too
// narrow to keep a free strip, and with tight rows, which are lower than the buttons.
export function useMenuOnPress(feed: MaybeComputedElementRef, display: Ref<ChatDisplay>) {
  const touch = useTouchScreen();
  const { fits } = useFits(feed, 'lineTray');

  return computed(() =>
    touch.value || !fits.value || display.value.spacing === 'tight');
}
