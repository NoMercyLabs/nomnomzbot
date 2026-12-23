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

import { useEventListener, useResizeObserver } from '@vueuse/core';
import { onMounted, readonly, ref, type Ref, type ShallowRef } from 'vue';

// How far down the document an element starts. A header or a banner above it changes the page's height, not the
// element's own size, so the page is what is watched.
export function useDocumentTop(
  element: Readonly<ShallowRef<HTMLElement | null>>,
): Readonly<Ref<number>> {
  const top = ref(0);

  function measure(): void {
    if (element.value) {
      top.value = Math.round(element.value.getBoundingClientRect().top + window.scrollY);
    }
  }

  onMounted(measure);
  useResizeObserver(() => document.body, measure);
  useResizeObserver(element, measure);
  useEventListener('resize', measure);

  return readonly(top);
}
