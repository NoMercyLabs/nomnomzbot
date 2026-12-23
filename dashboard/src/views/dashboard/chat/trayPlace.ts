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

import { useFits, usePhone } from '@/composables/useLayout';

import type { ChatDisplay } from './chatDisplay';

// Whether a line's buttons open inside its row: on a phone, in a feed too narrow to keep a free strip beside
// the text, and with tight rows, which are lower than the buttons.
export function useTrayInRow(feed: MaybeComputedElementRef, display: Ref<ChatDisplay>) {
  const phone = usePhone();
  const { fits } = useFits(feed, 'lineTray');

  return computed(() =>
    phone.value || !fits.value || display.value.spacing === 'tight');
}
