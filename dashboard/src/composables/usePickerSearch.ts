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

import { refDebounced } from '@vueuse/core';
import { computed, ref } from 'vue';

const SEARCH_PAUSE_MS = 300;

// The text a person types in a picker. `asked` follows after a pause in the typing, so one name is one question to
// the server. While `waiting` is true the last answer is not about the typed text.
export function usePickerSearch() {
  const search = ref('');
  const asked = refDebounced(search, SEARCH_PAUSE_MS);
  const waiting = computed(() => search.value !== asked.value);

  return {
    search,
    asked,
    waiting,
  } as const;
}
